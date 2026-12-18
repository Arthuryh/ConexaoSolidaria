# Operação local e observabilidade

Execute os comandos em PowerShell na raiz do projeto. Escolha **Compose** ou **Kind**. Cada ambiente possui dados próprios. Use apenas dados fictícios e mantenha o `.env` local com os volumes correspondentes. Antes de começar, confira se `docker context show` aponta para um Docker local em modo Linux.

## Compose com monitoramento

Requer Docker Compose v2.17 ou posterior e as portas livres indicadas no [README](../README.md). O arquivo adicional usa a mesma rede da API e do Worker. O exemplo usa o projeto `conexao` do arquivo base.

```powershell
./scripts/ambiente.ps1
docker compose -f compose.yaml -f compose.monitoramento.yaml config --quiet
docker compose -f compose.yaml -f compose.monitoramento.yaml up -d --build
docker compose -f compose.yaml -f compose.monitoramento.yaml ps
docker compose -f compose.yaml -f compose.monitoramento.yaml exec -T prometheus promtool check config /etc/prometheus/prometheus.yml
```

Quando o Zabbix Web estiver pronto, vá à seção [Coleta e demonstração](#coleta-e-demonstração). O PostgreSQL 16 guarda exclusivamente a configuração e o histórico do Zabbix, em volume próprio. O MySQL continua independente.

Para pausar o ambiente preservando os dados, execute `docker compose -f compose.yaml -f compose.monitoramento.yaml stop`. Retome com `up -d` usando os mesmos arquivos e nome de projeto.

## Kubernetes local com Kind

Instale [Kind](https://kind.sigs.k8s.io/docs/user/quick-start/) e [kubectl](https://kubernetes.io/docs/tasks/tools/). Reserve memória para o nó, nove pods do MVP e os componentes internos do cluster. Pode-se parar o Compose antes do ensaio. A validação estática com `kubectl kustomize infra` independe de cluster.

### Criar e carregar as imagens

Use o nome `conexao` em uma instalação limpa. Confira `kind get clusters` antes de iniciar. Se já houver um cluster não pertencente ao projeto com esse nome, escolha outro nome e ajuste o contexto em todos os comandos. O arquivo local de acesso fica fora do Git. Use um arquivo novo para a criação.

```powershell
./scripts/ambiente.ps1
docker compose build api worker
New-Item -ItemType Directory -Force .local | Out-Null
kind create cluster --name conexao --kubeconfig .local/kubeconfig --wait 4m
kind load docker-image conexao-api:local conexao-worker:local --name conexao
```

Se a importação falhar com `digest ... not found` no Docker Desktop, exporte somente a plataforma do nó. Este exemplo atende máquinas x64 com Docker Linux. Para ARM64 use `linux/arm64`.

```powershell
docker image save --platform linux/amd64 -o .local/apps.tar conexao-api:local conexao-worker:local
kind load image-archive .local/apps.tar --name conexao
```

O cluster precisa acessar as imagens públicas do MySQL, RabbitMQ, Prometheus, Grafana, PostgreSQL e Zabbix. Se somente o Docker do host tiver acesso, carregue também essas dependências antes de aplicar os manifestos.

```powershell
$imagens = docker compose -f compose.yaml -f compose.monitoramento.yaml config --images |
    Where-Object { $_ -notmatch ':local$' } | Sort-Object -Unique
foreach ($imagem in $imagens) { docker pull $imagem }
docker image save --platform linux/amd64 -o .local/dependencias.tar @imagens
kind load image-archive .local/dependencias.tar --name conexao
```

### Provisionar e verificar

Os comandos usam um arquivo de acesso dedicado e o contexto explícito. Execute a criação do namespace apenas na primeira vez. Aplique o Secret diretamente a partir do `.env` gerado, sem salvar ou exibir o YAML que contém as credenciais. Cada contêiner referencia só as chaves que usa.

```powershell
$k = @('--kubeconfig=.local/kubeconfig', '--context=kind-conexao')
kubectl @k get nodes
kubectl @k create namespace conexao
kubectl @k -n conexao create secret generic conexao-segredos --from-env-file=.env --dry-run=client -o yaml |
    kubectl @k -n conexao apply --server-side -f -
kubectl @k -n conexao apply -k infra
kubectl @k -n conexao wait --for=condition=Available deployments --all --timeout=8m
kubectl @k -n conexao get pods
kubectl @k -n conexao get services,configmaps,pvc
```

Confira nove Deployments disponíveis e três PVCs em `Bound`. Os scripts do MySQL rodam apenas na primeira inicialização com volume vazio. A troca de um Secret, sozinha, não altera as contas já persistidas. Os dados do MySQL, RabbitMQ e PostgreSQL sobrevivem à recriação de pods. O histórico do Prometheus e as alterações locais do Grafana são efêmeros no cluster. A fonte e o painel retornam a partir dos arquivos versionados.

Após alterar o código, repita o build e o carregamento das imagens. Como as tags `:local` permanecem iguais, execute `kubectl @k -n conexao rollout restart deployment/api deployment/worker`. Alterações em arquivos de configuração exigem novo `kubectl @k -n conexao apply -k infra`.

### Acessar localmente

No Windows, com o Kind já provisionado, execute `./scripts/acessos-kind.ps1` na raiz. Ele espera os Deployments do contexto local, abre os seis encaminhamentos em segundo plano, restritos a 127.0.0.1, e guarda os identificadores dos processos em `.local`. Repita o comando para reabrir uma porta depois de recriar um pod ou reiniciar o Docker. Para encerrar só os encaminhamentos iniciados pelo script, execute `./scripts/acessos-kind.ps1 -Parar`. Os pods continuam ativos.

Como alternativa manual, abra um terminal por encaminhamento. Use os de RabbitMQ e Worker quando precisar inspecioná-los. As portas do cluster diferem das do Compose para evitar que o vídeo mostre dados de outro ambiente. Se abrir os dois painéis do Grafana ao mesmo tempo, use uma janela privativa para o segundo ambiente para separar os cookies de sessão.

```powershell
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/api 15042:8080
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/grafana 13000:3000
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/zabbix-web 18081:8080
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/prometheus 19090:9090
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/rabbitmq 25672:15672
kubectl --kubeconfig .local/kubeconfig --context kind-conexao -n conexao port-forward svc/worker 15043:8080
```

Para a prova assíncrona, processe R$ 100 na campanha, pause o Worker com `kubectl @k -n conexao scale deployment/worker --replicas=0` e espere o pod terminar. Envie R$ 50 à API na porta 15042. Confira o total anterior em `GET /api/campanhas` e a mensagem pronta no RabbitMQ na porta 25672. Na inspeção de mensagens, selecione a opção de recolocar na fila. Retome com `kubectl @k -n conexao scale deployment/worker --replicas=1`. Confira o total de R$ 150 após o consumo. A pausa interrompe o encaminhamento do Worker e sua leitura de saúde. Reabra o encaminhamento se necessário.

## Coleta e demonstração

| Componente | Compose | Kind | Verificação |
|---|---|---|---|
| API | [5042](http://127.0.0.1:5042/health) | [15042](http://127.0.0.1:15042/health) | `/health` acessa as duas bases. `/metrics` expõe o contador. |
| Worker | [5043](http://127.0.0.1:5043/health) | [15043](http://127.0.0.1:15043/health) | `/health` verifica o consumidor e o banco. |
| Prometheus | [9090](http://127.0.0.1:9090/targets) | [19090](http://127.0.0.1:19090/targets) | Alvo `api` em `UP`, leitura a cada 5 segundos. |
| Grafana | [3000](http://127.0.0.1:3000/d/conexao-solidaria) | [13000](http://127.0.0.1:13000/d/conexao-solidaria) | Usuário `admin`, senha `GRAFANA_SENHA` do ambiente. |
| Zabbix Web | [8081](http://127.0.0.1:8081/) | [18081](http://127.0.0.1:18081/) | Usuário `Admin`, senha `ZABBIX_ADMIN_SENHA` após o primeiro acesso. |

1. Escolha os parâmetros de um ambiente.

```powershell
# Compose
$portaZabbix = 8081
$portasPainel = @{ PortaApi = 5042; PortaGrafana = 3000 }
```

```powershell
# Kind
$portaZabbix = 18081
$portasPainel = @{ PortaApi = 15042; PortaGrafana = 13000 }
```

2. Quando a página de login do Zabbix abrir na instalação nova, execute o primeiro comando abaixo. Digite a [senha inicial de fábrica](https://www.zabbix.com/documentation/7.0/en/manual/quickstart/basic_config/login) no prompt oculto. O script substitui essa senha pelo valor gerado em `.env`, cria o host `Conexao Solidaria` e configura três [itens HTTP](https://www.zabbix.com/documentation/7.0/en/manual/api/reference/item/create) com período de 15 segundos. Em instalações já configuradas use apenas o segundo comando. Mantenha o acesso restrito ao computador local.

```powershell
# Primeira vez por banco Zabbix
./infra/monitoramento/configurar-zabbix.ps1 -Porta $portaZabbix -PrimeiroAcesso -VerificarColeta

# Em execuções posteriores
./infra/monitoramento/configurar-zabbix.ps1 -Porta $portaZabbix -VerificarColeta
```

3. Abra **Monitoring → Latest data** no Zabbix e filtre pelo host. Verifique a resposta de `/health` dos dois serviços e o valor de `conexao.api.requisicoes`. O Zabbix lê `/metrics` da API e extrai a série usando o pré-processamento Prometheus. O script espera até dois minutos por leituras posteriores à configuração.

4. No Grafana, abra **Conexão Solidária · Tráfego da API**. O [provisionamento](https://grafana.com/docs/grafana/latest/administration/provisioning/) instala a [fonte](../infra/monitoramento/fonte.yaml) e o [dashboard](../infra/monitoramento/conexao.json). Espere duas coletas e mantenha o painel aberto ao executar o teste.

```powershell
./infra/monitoramento/verificar-grafana.ps1 @portasPainel
```

O teste faz 30 leituras públicas de campanhas e executa as consultas do painel pelo proxy do Grafana. Confira a coleta ativa, o contador crescente e a curva da taxa por minuto. O contador `conexao_http_requisicoes_total` inclui as chamadas a `/api` desde a inicialização do processo. Consultas de saúde e coleta ficam fora da contagem. A taxa usa uma janela móvel de um minuto. O ensaio usa uma réplica da API. Se escalar a API, mude o Prometheus para descobrir cada pod e agregue as séries no painel.

## Evidências de execução local

Em 16/12/2026, às 23h00 (Brasília), o Compose do projeto `conexao` executou o Prometheus, o Grafana e o Zabbix 7.0.32. O `promtool check config` aprovou o arquivo. A API do Grafana confirmou o dashboard provisionado com três painéis e a fonte Prometheus em estado `OK`. As consultas usaram as expressões do próprio dashboard pelo proxy da fonte.

| Verificação no Compose | Resultado observado |
|---|---|
| 30 chamadas a `GET /api/campanhas` entre 23h00min07s e 23h00min20s | `/metrics` e contador do painel passaram de 0 para 30 |
| Estado do alvo e taxa de tráfego do painel | `up = 1`, de 0 para 30,17 requisições por minuto |
| Nova execução de `verificar-grafana.ps1` | De 30 para 60, com 32,73 requisições por minuto |
| `configurar-zabbix.ps1 -VerificarColeta` após o primeiro lote | Três amostras novas. API `Healthy`, Worker `{"status":"ok"}` e contador 30 |

No mesmo dia, o ensaio com o cluster local `kind-conexao` usou o namespace `conexao`. Após a implantação, `kubectl get pods` mostrou os nove pods em `1/1 Running`, sem reinícios. Os três PVCs estavam em `Bound`. O teste de tráfego ocorreu das 23h05min14s às 23h05min44s, com encaminhamentos locais das portas da API, do Grafana e do Zabbix Web.

| Verificação no Kind | Resultado observado |
|---|---|
| `verificar-grafana.ps1 -PortaApi 15042 -PortaGrafana 13000` | Dashboard provisionado, coleta ativa, contador de 0 para 30 e taxa de 32,49 requisições por minuto |
| `configurar-zabbix.ps1 -Porta 18081 -VerificarColeta` após a configuração inicial | API `Healthy` às 23h05min40s, Worker `{"status":"ok"}` às 23h05min41s e contador 30 às 23h05min42s |

Em 17/12, o teste em Chromium isolado no Compose também confirmou visualmente a coleta, o contador e a curva de tráfego. A [captura do painel](evidencias/grafana-compose.png) registra o lote de 30 consultas. Na gravação, abra o painel e mostre a mudança ao vivo.

### Recriação de contêineres

Depois de substituir a API e o Worker no Compose, uma amostra do Worker trouxe o texto da API. O [agente HTTP do Zabbix](https://www.zabbix.com/documentation/current/en/manual/config/items/itemtypes/http) reutiliza conexões. Ao atualizar a pilha use os dois arquivos juntos, para que a [reinicialização das dependências](https://docs.docker.com/compose/how-tos/startup-order/) também renove as conexões do coletor. A verificação exige conteúdo distinto para cada serviço e contador numérico. Se os endereços mudarem em outra operação ou se o teste sinalizar uma resposta trocada, execute os comandos abaixo.

```powershell
docker compose -f compose.yaml -f compose.monitoramento.yaml restart zabbix-server
./infra/monitoramento/configurar-zabbix.ps1 -VerificarColeta
```

## Diagnóstico

- Para uma implantação pendente, veja `kubectl @k -n conexao get events --sort-by=.lastTimestamp`. Em `ErrImageNeverPull`, recarregue as imagens locais. Em PVC pendente, confira `kubectl @k get storageclass`.
- Se o painel não tiver dados, confira o alvo do Prometheus e `/metrics`. Confirme que as portas da API e do Grafana pertencem ao mesmo ambiente.
- Se o Zabbix mostrar um item indisponível, confira o endereço e o erro em **Data collection → Hosts → Items**. Após a API e o Worker ficarem saudáveis, aguarde a atualização e repita a verificação.
- Evite exibir o `.env`, a saída expandida de `docker compose config` ou Secrets no vídeo. Feche os encaminhamentos com Ctrl+C. Preserve os volumes e os clusters que contêm dados.
