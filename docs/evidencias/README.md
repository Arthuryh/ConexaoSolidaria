# Evidências de validação local

Os registros abaixo foram obtidos em ambientes locais com dados fictícios. Os identificadores das campanhas e dos eventos mudam a cada execução.

| Verificação | Resultado observado | Registro |
|---|---|---|
| Compose, campanha 12 | A API confirmou a publicação de R$ 50 com HTTP 202. Com o Worker parado, o saldo permaneceu em R$ 100. Após o consumo passou a R$ 150. A reentrega manteve R$ 150. | [Aceite no Compose](aceite-compose.txt) |
| Kind, campanha 6 | O mesmo fluxo foi repetido com o Worker em zero réplicas e depois com uma réplica. O total final permaneceu em R$ 150 após a duplicata. | [Aceite no Kind](aceite-kind.txt) e [estado dos pods](pods-kind.txt) |
| Rejeições e falhas | Os dois ambientes registraram as respostas 401 e 403 e o envio de mensagem inválida à fila de erro. Com RabbitMQ indisponível no Compose, a API devolveu 503 e o total permaneceu em R$ 150. | [Compose](aceite-compose.txt) e [Kind](aceite-kind.txt) |
| Monitoramento | O Grafana exibiu a coleta ativa, o contador de 30 requisições e a variação da taxa de tráfego. | [Painel do Compose](grafana-compose.png) |

Para reproduzir, prepare um ambiente exclusivo conforme o [README](../../README.md) e o [guia de operação](../operacao.md). Na raiz, execute `./scripts/aceite.ps1 -FalhaBroker` para o Compose ou `./scripts/aceite.ps1 -Kind` para o cluster local. O [script de aceite](../../scripts/aceite.ps1) pausa o consumidor e, com `-FalhaBroker`, também interrompe o RabbitMQ temporariamente.

Compare o `idDoacao` da mensagem de R$ 50 com o da duplicata. Repetir o POST cria uma nova intenção e não reproduz uma reentrega. O [teste de integração com MySQL](../../ConexaoSolidaria.Tests/Worker/ConcorrenciaMySqlTests.cs) também verifica entregas concorrentes e a reversão da transação em caso de falha.
