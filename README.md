# Conexão Solidária

MVP de arrecadação da ONG Esperança Solidária. O gestor cria campanhas, o doador envia uma intenção e qualquer visitante consulta o total processado. **Somente o Worker altera a arrecadação.** A API responde 202 após confirmação do RabbitMQ. Não há processamento de pagamentos.

[Arquitetura e diagrama](docs/arquitetura.md) · [Justificativa em PDF](output/pdf/justificativa-bancos.pdf) · [Operação e cluster](docs/operacao.md) · [Coleção do Postman](docs/ConexaoSolidaria.postman_collection.json) · [Evidências de validação](docs/evidencias/README.md)

## 1. Preparar uma máquina limpa

Para obter o projeto, clone a branch principal do [repositório público](https://github.com/Arthuryh/ConexaoSolidaria). Se já tem uma cópia local, use a pasta existente.

```powershell
git clone --branch main https://github.com/Arthuryh/ConexaoSolidaria.git
Set-Location ConexaoSolidaria
```

Use Git, Docker em modo Linux com Compose v2.17 ou posterior e PowerShell 7 ou Windows PowerShell 5.1. Para compilar e testar no host, instale o SDK .NET 10 estável. A solução `ConexaoSolidaria.slnx` abre no Visual Studio 2026 com a carga ASP.NET e desenvolvimento Web. Para executar só os contêineres basta o Docker com Compose e o PowerShell. Os exemplos partem da raiz do repositório obtido por clone ou ZIP. Use Docker local e dados fictícios.

| Serviço | Endereço local do Compose |
|---|---|
| API, saúde e contrato | [Campanhas](http://localhost:5042/api/campanhas), [saúde](http://localhost:5042/health), [OpenAPI JSON](http://localhost:5042/openapi/v1.json) |
| Worker | [Saúde e assinatura da fila](http://localhost:5043/health) |
| MySQL 8.4 | 127.0.0.1 porta 3306, bases Identidade e Arrecadacao |
| RabbitMQ 4 | AMQP na porta 5672 e [console](http://localhost:15672) |
| Com monitoramento | [Grafana](http://localhost:3000/d/conexao-solidaria), [Prometheus](http://localhost:9090), [Zabbix](http://localhost:8081) |

Confira se as portas estão livres. Se o Windows bloquear arquivos de script, execute o arquivo individual com `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\ambiente.ps1` depois de revisar seu conteúdo. A opção vale só para esse processo.

```powershell
docker context show
docker compose version
./scripts/ambiente.ps1
docker compose config --quiet
docker compose up -d --build --wait
docker compose ps
Invoke-RestMethod http://localhost:5042/health
Invoke-RestMethod http://localhost:5043/health
```

Aguarde a conexão do consumidor se a primeira verificação do Worker retornar 503. O script gera senhas aleatórias e chave JWT em `.env` ignorado pelo Git. Preserva um arquivo existente. A API provisiona o gestor definido por `GESTOR_EMAIL` e `GESTOR_SENHA`. Reiniciar não troca sua senha nem promove um doador existente. O console do RabbitMQ usa `RABBITMQ_DEFAULT_USER` e `RABBITMQ_DEFAULT_PASS`. Não exponha o arquivo, o ambiente do Postman, a saída expandida do Compose, os User Secrets ou o kubeconfig.

O MySQL executa [01-identidade.sql](infra/mysql/01-identidade.sql), [02-arrecadacao.sql](infra/mysql/02-arrecadacao.sql) e [03-acessos.sh](infra/mysql/03-acessos.sh) na criação do volume. Os usuários `api` e `worker` têm permissões distintas. Preserve o arquivo de configuração junto com os volumes. Alterar o arquivo não atualiza contas já persistidas. Para evoluir o esquema, adicione o próximo script numerado e aplique-o explicitamente nas bases existentes após backup. Para pausar sem perder dados, use `docker compose stop`. Se também iniciou a observabilidade, use os dois arquivos conforme o [guia](docs/operacao.md).

## 2. Compilar, testar e executar sem contêineres de aplicação

Para rodar os executáveis no host, mantenha só as dependências do MVP no Compose. Se iniciou a pilha completa, pare a API e o Worker de contêiner primeiro para evitar conflito de portas e consumidores extras.

```powershell
docker compose stop api worker
./scripts/ambiente.ps1 -UserSecrets
docker compose up -d --wait mysql rabbitmq
dotnet --version
dotnet restore ConexaoSolidaria.slnx
dotnet build ConexaoSolidaria.slnx -c Release --no-restore
./scripts/testar.ps1
```

O script de testes usa o MySQL isolado na porta 3306 e cria uma campanha fictícia concluída. Sem banco, `dotnet test ConexaoSolidaria.slnx -c Release --no-build` executa os testes independentes e indica o caso MySQL como ignorado. A [esteira](.github/workflows/ci.yml) está configurada para executar a suíte completa, inclusive a integração com MySQL, e construir as duas imagens em push ou pull request para a branch principal `main`. O filtro também aceita o nome anterior `master`. Não publica imagens nem faz deploy.

**Visual Studio 2026.** Abra a solução, clique com o botão direito na solução, escolha configurar projetos de inicialização e selecione múltiplos projetos. Defina a ação Iniciar para `ConexaoSolidaria.Api` (perfil `http`) e `ConexaoSolidaria.Worker`. Use F5 ou Ctrl+F5. Abra o [arquivo HTTP](ConexaoSolidaria.Api/ConexaoSolidaria.Api.http), selecione o ambiente `local` e execute os blocos em ordem. O [arquivo de ambiente](ConexaoSolidaria.Api/http-client.env.json) lê os valores privados nos User Secrets. O cadastro do exemplo usa um e-mail fixo. Na repetição, pule esse cadastro ou troque o e-mail.

**Terminal.** Em dois terminais na raiz, execute um comando por terminal. Os perfis de desenvolvimento carregam os mesmos User Secrets.

```powershell
dotnet run --project ConexaoSolidaria.Api --launch-profile http
dotnet run --project ConexaoSolidaria.Worker
```

Pare os dois processos do host antes de retomar o Compose. O monitoramento em contêineres usa os nomes dos serviços do Compose.

## 3. Demonstrar o fluxo

No ambiente Compose exclusivo para ensaio, sem outros consumidores ou produtores, execute em PowerShell.

```powershell
docker compose up -d --build --wait
./scripts/aceite.ps1 -FalhaBroker
```

O script cadastra dados fictícios, verifica acessos e rejeições, cria e edita uma campanha, doa R$ 100 e para o Worker. Envia R$ 50, lê a mensagem no RabbitMQ com reposição na fila e verifica o total ainda em R$ 100. Retoma o consumo, confere R$ 150, republica o mesmo evento, espera a confirmação de duplicidade e confere R$ 150 novamente. Também envia uma mensagem inválida à fila de erro. A opção `-FalhaBroker` interrompe e reinicia o broker para validar 503 e a reconexão do Worker. O ensaio deixa os dados disponíveis para inspeção.

**Postman.** Importe a [coleção](docs/ConexaoSolidaria.postman_collection.json). Crie um ambiente privado com `GESTOR_SENHA` e `DOADOR_SENHA` geradas em `.env`. Se necessário ajuste `GESTOR_EMAIL` e `baseUrl`. A coleção gera um e-mail fictício por execução e encadeia JWT e identificadores. Para o ensaio manual, rode 01 a 07, faça `docker compose stop worker`, envie 08 e confira a fila `doacoes.v1` com requeue. Repita 07, faça `docker compose start worker` e execute 09. Repita apenas o GET até o consumo terminar. Não exporte as credenciais ou os tokens.

| Método e caminho | Acesso | Resultado esperado |
|---|---|---|
| POST /api/doadores | Público | 201, dados inválidos 400, e-mail repetido 409 |
| POST /api/auth/login | Público | 200 com JWT, credenciais inválidas 401 |
| POST /api/campanhas | GestorONG | 201 com idCampanha |
| PUT /api/campanhas/{id} | GestorONG | 204, ausente 404, encerrada por status 409 |
| GET /api/campanhas | Público | 200 com id, título, meta e total processado das campanhas Ativa |
| POST /api/doacoes | Doador | 202 com idDoacao, dados inválidos 400, campanha ausente 404, impedida 409, sem confirmação 503 |

Nas rotas protegidas envie `Authorization: Bearer <jwt>`. Token ausente ou inválido produz 401. Perfil insuficiente produz 403. O JWT vale 30 minutos. A API valida assinatura, emissor, audiência, prazo e identificador. O cadastro aceita CPF com 11 algarismos ou máscara, valida o formato e usa hash do ASP.NET Core Identity. Campos desconhecidos, inclusive perfil e idDoador no corpo, são rejeitados.

### Regras adotadas para o MVP

- Use datas ISO 8601 com `Z` ou deslocamento explícito. Os serviços persistem UTC. O início é inclusivo e o fim exclusivo. A criação recusa fim passado e o fim precisa ser posterior ao início. Meta e valor devem ser positivos, com no máximo duas casas decimais e limite de DECIMAL(18,2).
- Qualquer GestorONG pode editar uma campanha Ativa e mudar seu status para Concluida ou Cancelada. Ambos os estados são finais. O painel segue o status cadastrado, inclusive para campanhas futuras ou expiradas ainda marcadas como Ativa. O período também é obrigatório para aceitar doações.
- A API confere o período e o status novamente com o canal disponível. Essa última leitura é o instante de decisão. O Worker honra a intenção aceita mesmo após o encerramento. Não há transação distribuída entre MySQL e RabbitMQ.
- A fila é durável e as mensagens são persistentes. Um 503 sem confirmação pode deixar o resultado incerto. Guarde o idDoacao e consulte a operação antes de reenviar. Cada novo POST produz outra intenção. Na reentrega do mesmo evento, o Worker verifica os dados, não soma outra vez e confirma após commit. Reutilização do identificador com dados diferentes, mensagem inválida ou falha após três tentativas transitórias vai para `doacoes.v1.erro`. A correção e a eventual reentrega são manuais.
- As portas e credenciais destinam-se ao ambiente local. Para exposição externa são necessários TLS, gestão e rotação de segredos, controle de acesso ao monitoramento e políticas de retenção e backup.

## 4. Kubernetes, Zabbix e Grafana

Para a pilha local completa, use `docker compose -f compose.yaml -f compose.monitoramento.yaml up -d --build --wait`. Para o Kind, siga o [passo a passo de provisionamento, port-forward, configuração do Zabbix e verificação do Grafana](docs/operacao.md). O painel é provisionado por arquivo. O script de primeiro acesso do Zabbix cadastra os itens e troca a senha inicial. O PostgreSQL serve apenas ao Zabbix.

Com o Kind local configurado, a API encaminhada à porta 15042 e o console RabbitMQ à 25672, execute `./scripts/aceite.ps1 -Kind`. O script usa `.local/kubeconfig`, contexto `kind-conexao` e namespace `conexao`. A prova escala o Worker de uma réplica para zero e de volta para uma. Confira os [registros de execução](docs/evidencias/README.md) e a [captura do Grafana](docs/evidencias/grafana-compose.png).
