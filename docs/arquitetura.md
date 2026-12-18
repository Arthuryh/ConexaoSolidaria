# Arquitetura do Conexão Solidária

A API confirma que a intenção chegou ao RabbitMQ. **Somente o Worker atualiza a arrecadação.** Até o processamento terminar, o painel público mostra o último total confirmado no MySQL.

```mermaid
flowchart TB
    C["Visitante, Doador ou GestorONG"] -->|HTTP| A["API .NET 10<br/>JWT e perfis"]
    A -.-> P["Prometheus"]
    A -.-> Z["Zabbix"]
    A -->|Publica| Q["RabbitMQ 4<br/>doacoes.v1"]
    Q -->|Rejeição| E["Fila de erro<br/>doacoes.v1.erro"]
    Q -->|Entrega| W["Worker .NET 10<br/>Doações"]
    subgraph dados["MySQL 8.4 · InnoDB"]
        I[("Identidade<br/>Usuario")]
        R[("Arrecadacao<br/>Campanha e DoacaoProcessada")]
    end
    A -->|Cadastro e login| I
    A -->|Gerencia campanhas| R
    W -->|Grava e soma| R
    subgraph operacao["Observabilidade"]
        P --> G["Grafana"]
        Z --> B[("PostgreSQL 16")]
    end
    W -.-> Z
    style dados fill:#f1f8fc,stroke:#7894a8,color:#103047
    style operacao fill:#f0fbf8,stroke:#66b9ac,color:#103047
    classDef servico fill:#103047,color:#ffffff,stroke:#103047
    classDef base fill:#dbf3ec,color:#103047,stroke:#006b59
    classDef fila fill:#fff3d7,color:#523500,stroke:#996600
    class A,W servico
    class I,R,B base
    class Q,E fila
```

As setas tracejadas indicam o caminho das métricas coletadas por HTTP. O Prometheus consulta `/metrics` da API e fornece ao [painel do Grafana](../infra/monitoramento/conexao.json) o contador `conexao_http_requisicoes_total`. Ele conta as requisições em `/api` desde a inicialização de cada processo. O [Zabbix](../infra/monitoramento/configurar-zabbix.ps1) verifica `/health` dos dois serviços e coleta o contador em separado. Seu PostgreSQL é exclusivo do monitoramento.

## Da intenção ao painel

1. A API identifica o doador pelo JWT. A [campanha](../ConexaoSolidaria.Api/Campanhas/Campanha.cs) precisa estar ativa e dentro do período, com início inclusivo e fim exclusivo. O [evento v1](../ConexaoSolidaria.Contracts/DoacaoRecebidaEvent.cs) contém `idDoacao`, `idCampanha`, `idDoador` e `valorDoacao`. O valor em reais deve ser positivo e caber em `DECIMAL(18,2)`.
2. A API publica na [fila durável](../ConexaoSolidaria.Contracts/Mensageria.cs). O HTTP 202 depende da confirmação do RabbitMQ. Se faltar confirmação, o cliente não pode concluir que o evento foi descartado. Repetir o POST cria outra intenção.
3. O Worker respeita a validação feita na entrada, mesmo se a campanha terminar antes do consumo. Ele bloqueia a linha da campanha, registra a doação e incrementa o total na [mesma transação](../ConexaoSolidaria.Worker/TransacaoMySql.cs). Depois do commit, confirma o consumo.
4. Se o broker reenviar o evento, a chave primária `IdDoacao` impede uma segunda soma. Se o mesmo identificador vier com outros dados, o Worker rejeita a mensagem. Falhas permanentes ou [tentativas esgotadas](../ConexaoSolidaria.Worker/ProcessadorDoacoes.cs) encaminham a mensagem à fila de erro.
5. A [consulta pública](../ConexaoSolidaria.Api/Campanhas/CampanhasMySql.cs) lista as campanhas com status `Ativa`. Com o Worker pausado, uma intenção de R$ 50,00 mantém o total de R$ 100,00. O processamento leva o total a R$ 150,00. A reentrega do mesmo evento preserva os R$ 150,00.

## Limites de escrita

| Conta MySQL | [Identidade](../infra/mysql/01-identidade.sql) | [Arrecadacao](../infra/mysql/02-arrecadacao.sql) |
|---|---|---|
| `api` | Lê e insere usuários | Lê campanhas, insere os dados da campanha e edita seus campos de gestão. O total começa em zero por padrão no banco. |
| `worker` | Sem acesso | Lê a chave e o total da campanha, atualiza só o total e lê e insere doações processadas. |

Os [privilégios por coluna](../infra/mysql/03-acessos.sh) protegem o total também no banco. `IdGestor` e `IdDoador` são referências lógicas a `Usuario`. A chave estrangeira de `DoacaoProcessada.IdCampanha` fica em Arrecadação.

A API e o Worker usam MySqlConnector com SQL explícito. O projeto `ConexaoSolidaria.Contracts` reúne o contrato, a validação monetária e a configuração de mensageria. Cada serviço mantém seu próprio código de persistência. Como ambos dependem de `Campanha`, mudanças de esquema devem preservar as versões em execução.

## Execução e documentação

A [esteira](../.github/workflows/ci.yml) compila a solução, roda os testes e gera uma imagem de cada serviço. O [Compose](../compose.yaml) e o [Kubernetes](../infra/k8s/) usam os mesmos serviços. Consulte o [README](../README.md) para a execução e a [operação](operacao.md) para o monitoramento e o cluster.

O [PDF de justificativa](../output/pdf/justificativa-bancos.pdf) compara as alternativas de persistência e explica a transação do Worker. Edite [a fonte](gerar-justificativa.py) e gere o documento novamente a partir da raiz, em um ambiente Python 3.14 isolado.

```sh
python -m pip install reportlab==5.1.3
python docs/gerar-justificativa.py
```

O desenho segue o enunciado do Hackathon 11NETT (páginas 2 a 5) e os modelos de domínio e de dados da Fase 5. As [evidências de validação](evidencias/README.md) mostram como o processamento assíncrono afeta o saldo da campanha.
