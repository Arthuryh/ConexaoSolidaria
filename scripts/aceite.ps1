# Apenas para ambientes locais e exclusivos de demonstracao, sem outros produtores.
param([switch]$Kind, [int]$PortaApi, [int]$PortaRabbit, [switch]$FalhaBroker)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
Add-Type -AssemblyName System.Net.Http
if ($Kind -and $FalhaBroker) { throw 'Injete falha do broker apenas no Compose.' }
if (!$PortaApi) { $PortaApi = if ($Kind) { 15042 } else { 5042 } }
if (!$PortaRabbit) { $PortaRabbit = if ($Kind) { 25672 } else { 15672 } }
$api = "http://127.0.0.1:$PortaApi/api"
$broker = "http://127.0.0.1:$PortaRabbit/api"
$fila = "$broker/queues/%2F/doacoes.v1"
$kube = @('--kubeconfig', '.local/kubeconfig', '--context', 'kind-conexao', '-n', 'conexao')
if ($Kind) {
    $servidor = kubectl @kube config view --minify -o 'jsonpath={.clusters[0].cluster.server}'
    if ($LASTEXITCODE -or $servidor -notmatch '^https://(127\.0\.0\.1|localhost):[0-9]+$') {
        throw 'Use apenas o cluster Kind local de demonstracao.'
    }
    $quantidade = kubectl @kube get deployment worker -o 'jsonpath={.spec.replicas}'
    if ($LASTEXITCODE -or $quantidade -ne '1') { throw 'Inicie com uma replica do Worker.' }
} else {
    $destino = docker context inspect --format '{{.Endpoints.docker.Host}}'
    if ($env:DOCKER_HOST) { $destino = $env:DOCKER_HOST }
    if ($LASTEXITCODE -or $destino -notmatch '^(npipe|unix)://') {
        throw 'Use o Docker local de demonstracao.'
    }
}
$dados = ConvertFrom-StringData (Get-Content .env -Raw)
$loginBroker = "$($dados.RABBITMQ_DEFAULT_USER):$($dados.RABBITMQ_DEFAULT_PASS)"
$authBroker = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($loginBroker))
$http = [Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromSeconds(20)

function Invoke-PedidoLocal($metodo, $url, $status, $corpo = $null, $auth = $null) {
    $pedido = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($metodo), $url)
    if ($auth) { $pedido.Headers.Add('Authorization', $auth) }
    if ($null -ne $corpo) {
        $json = ConvertTo-Json -InputObject $corpo -Depth 8 -Compress
        $pedido.Content = [Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
    }
    $resposta = $http.SendAsync($pedido).GetAwaiter().GetResult()
    try {
        $codigo = [int]$resposta.StatusCode
        if ($codigo -ne $status) { throw "$metodo $url retornou $codigo, esperado $status." }
        if ($status -ge 400 -or $status -eq 204) { return }
        $texto = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if ($texto) { ConvertFrom-Json -InputObject $texto }
    } finally { $resposta.Dispose(); $pedido.Dispose() }
}

function Wait-CondicaoLocal($motivo, [scriptblock]$condicao) {
    $limite = [DateTime]::UtcNow.AddSeconds(80)
    do {
        if (& $condicao) { return }
        Start-Sleep -Milliseconds 800
    } while ([DateTime]::UtcNow -lt $limite)
    throw "Tempo esgotado aguardando $motivo."
}

function Get-TotalLocal {
    $registro = (Invoke-PedidoLocal GET "$api/campanhas" 200) | Where-Object idCampanha -eq $id
    if ($null -eq $registro) { throw "Campanha $id ausente no painel." }
    return $registro.totalArrecadado
}

function Set-WorkerLocal([int]$replicas) {
    if ($Kind) {
        kubectl @kube scale deployment/worker --replicas=$replicas
        if ($LASTEXITCODE) { throw 'Falha ao escalar o Worker.' }
        if (!$replicas) { kubectl @kube wait --for=delete pod -l app=worker --timeout=60s }
        else { kubectl @kube rollout status deployment/worker --timeout=90s }
    } elseif ($replicas) { docker compose start worker }
    else { docker compose stop worker }
    if ($LASTEXITCODE) { throw 'Falha ao controlar o Worker.' }
}

function Send-EventoLocal($mensagem) {
    $publicacao = @{ properties=@{delivery_mode=2; content_type='application/json'}
        routing_key='doacoes.v1'; payload=$mensagem; payload_encoding='string' }
    $entrega = Invoke-PedidoLocal POST "$broker/exchanges/%2F/amq.default/publish" 200 $publicacao $authBroker
    if (!$entrega.routed) { throw 'RabbitMQ nao roteou a mensagem.' }
}

$chave = [guid]::NewGuid().ToString('N')
$cadastro = @{nomeCompleto='Ana Teste'; cpf='000.000.000-00'; email="ana-$chave@example.org"; senha=[guid]::NewGuid().ToString('N')}
$gestor = @{email=$dados.GESTOR_EMAIL; senha=$dados.GESTOR_SENHA}
$doador = @{email=$cadastro.email; senha=$cadastro.senha}
Invoke-PedidoLocal POST "$api/doadores" 400 (@{cpf='123'; nomeCompleto='Ana Teste'} + $doador)
Invoke-PedidoLocal POST "$api/doadores" 400 ($cadastro + @{perfil='GestorONG'})
$usuario = Invoke-PedidoLocal POST "$api/doadores" 201 $cadastro
Invoke-PedidoLocal POST "$api/doadores" 409 $cadastro
$g = 'Bearer ' + (Invoke-PedidoLocal POST "$api/auth/login" 200 $gestor).token
$d = 'Bearer ' + (Invoke-PedidoLocal POST "$api/auth/login" 200 $doador).token
$agora = [DateTime]::UtcNow
$campanha = @{titulo="Acervo escolar $($chave.Substring(0,6))"; descricao='Livros para a comunidade'
    dataInicio=$agora.AddDays(-2).ToString('o'); dataFim=$agora.AddDays(1).ToString('o')
    metaFinanceira=900; status='Ativa'}
Invoke-PedidoLocal POST "$api/campanhas" 401 $campanha
Invoke-PedidoLocal POST "$api/campanhas" 403 $campanha $d
$invalida = $campanha.Clone()
$invalida.metaFinanceira = 0
Invoke-PedidoLocal POST "$api/campanhas" 400 $invalida $g
$invalida.metaFinanceira = 900
$invalida.dataFim = $agora.AddDays(-1).ToString('o')
Invoke-PedidoLocal POST "$api/campanhas" 400 $invalida $g
$id = (Invoke-PedidoLocal POST "$api/campanhas" 201 $campanha $g).idCampanha
$campanha.metaFinanceira = 1000
Invoke-PedidoLocal PUT "$api/campanhas/$id" 204 $campanha $g
$doacao = @{idCampanha=$id; valorDoacao=100}
Invoke-PedidoLocal POST "$api/doacoes" 401 $doacao
Invoke-PedidoLocal POST "$api/doacoes" 403 $doacao $g
Invoke-PedidoLocal POST "$api/doacoes" 400 ($doacao + @{idDoador=99}) $d
Invoke-PedidoLocal POST "$api/doacoes" 400 @{idCampanha=$id; valorDoacao=0} $d
Invoke-PedidoLocal POST "$api/doacoes" 404 @{idCampanha=9223372036854775807; valorDoacao=1} $d
foreach ($estado in 'Concluida','Cancelada','Futura','Expirada') {
    $outra = $campanha.Clone()
    if ($estado -eq 'Futura') { $outra.dataInicio = $agora.AddHours(1).ToString('o') }
    $outroId = (Invoke-PedidoLocal POST "$api/campanhas" 201 $outra $g).idCampanha
    if ($estado -eq 'Expirada') { $outra.dataFim = $agora.AddDays(-1).ToString('o') }
    elseif ($estado -ne 'Futura') { $outra.status = $estado }
    Invoke-PedidoLocal PUT "$api/campanhas/$outroId" 204 $outra $g
    Invoke-PedidoLocal POST "$api/doacoes" 409 @{idCampanha=$outroId; valorDoacao=50} $d
    if ($outra.status -eq 'Ativa') {
        $outra.status = 'Cancelada'
        Invoke-PedidoLocal PUT "$api/campanhas/$outroId" 204 $outra $g
    }
    Invoke-PedidoLocal PUT "$api/campanhas/$outroId" 409 $campanha $g
    if ((Invoke-PedidoLocal GET "$api/campanhas" 200) | Where-Object idCampanha -eq $outroId) {
        throw 'Campanha encerrada no painel.'
    }
}
Write-Host "Campanha $id. Cadastro, perfis 401/403, edicao, meta, datas, status e painel conferidos."
$primeira = Invoke-PedidoLocal POST "$api/doacoes" 202 $doacao $d
Wait-CondicaoLocal 'total inicial' { (Get-TotalLocal) -eq 100 }
Write-Host "Inicial 100. IdDoacao $($primeira.idDoacao)"
$doacao.valorDoacao = 50
try {
    Set-WorkerLocal 0
    $segunda = Invoke-PedidoLocal POST "$api/doacoes" 202 $doacao $d
    $leitura = @{count=1; ackmode='ack_requeue_true'; encoding='auto'; truncate=4096}
    $retida = Invoke-PedidoLocal POST "$fila/get" 200 $leitura $authBroker
    $evento = $retida.payload | ConvertFrom-Json
    if ($evento.idDoacao -ne $segunda.idDoacao -or $evento.idCampanha -ne $id -or
        $evento.idDoador -ne $usuario.idUsuario -or $evento.valorDoacao -ne 50 -or (Get-TotalLocal) -ne 100) {
        throw 'Evento ou total inesperado com Worker parado. Use um ambiente de teste exclusivo.'
    }
    Write-Host "Worker parado, HTTP 202, total 100, doacoes.v1 com requeue. $($retida.payload)"
} finally { Set-WorkerLocal 1 }
Wait-CondicaoLocal 'total processado' { (Get-TotalLocal) -eq 150 }
Write-Host 'Worker retomado. Total 150.'
Send-EventoLocal $retida.payload
Wait-CondicaoLocal 'registro da reentrega' {
    if ($Kind) { $log = kubectl @kube logs deployment/worker --tail=200 }
    else { $log = docker compose logs --tail 200 worker }
    $log -match "$($segunda.idDoacao).*Nova = False"
}
if ((Get-TotalLocal) -ne 150) { throw 'Reentrega alterou o total.' }
Write-Host "Mesma mensagem $($segunda.idDoacao) confirmada como duplicada. Total 150."
$antes = (Invoke-PedidoLocal GET "$fila.erro" 200 $null $authBroker).messages
Send-EventoLocal '{"valorDoacao":-1}'
Wait-CondicaoLocal 'mensagem na fila de erro' {
    (Invoke-PedidoLocal GET "$fila.erro" 200 $null $authBroker).messages -gt $antes
}
Write-Host 'Mensagem invalida encaminhada para doacoes.v1.erro.'
if ($FalhaBroker) {
    try {
        docker compose stop rabbitmq
        if ($LASTEXITCODE) { throw 'Falha ao parar o broker.' }
        Invoke-PedidoLocal POST "$api/doacoes" 503 $doacao $d
        if ((Get-TotalLocal) -ne 150) { throw 'Total alterado sem broker.' }
        Write-Host 'RabbitMQ indisponivel. HTTP 503, total 150.'
    } finally {
        docker compose up -d --wait rabbitmq
        if ($LASTEXITCODE) { throw 'Falha ao retomar o RabbitMQ.' }
        Wait-CondicaoLocal 'reconexao do Worker' {
            try { (Invoke-RestMethod http://127.0.0.1:5043/health -TimeoutSec 5).status -eq 'ok' }
            catch { $false }
        }
    }
}
$http.Dispose()
