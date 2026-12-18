# Servidor local do Compose ou port-forward de um cluster de demonstracao.
param(
    [ValidateRange(1, 65535)][int]$Porta = 8081,
    [PSCredential]$Credencial,
    [switch]$PrimeiroAcesso,
    [switch]$VerificarColeta
)

$ErrorActionPreference = 'Stop'
$uri = "http://127.0.0.1:$Porta/api_jsonrpc.php"
$cabecalhos = @{}
if ($PrimeiroAcesso -or -not $Credencial) {
    $configuracao = Join-Path $PSScriptRoot '../../.env'
    $chave = Get-Content $configuracao | Where-Object { $_ -match '^ZABBIX_ADMIN_SENHA=' }
    if (-not $chave -or $chave -notmatch '^ZABBIX_ADMIN_SENHA=[a-fA-F0-9]{64}$') {
        throw 'Falta ZABBIX_ADMIN_SENHA no formato gerado por scripts/ambiente.ps1.'
    }
    $senhaLocal = $chave.Split('=', 2)[1]
}
if (-not $Credencial) {
    $senha = if ($PrimeiroAcesso) {
        Read-Host 'Senha inicial do Admin do Zabbix local' -AsSecureString
    } else {
        ConvertTo-SecureString -String $senhaLocal -AsPlainText -Force
    }
    $Credencial = [PSCredential]::new('Admin', $senha)
}

function Invoke-ZabbixLocal([string]$Metodo, $Parametros) {
    $corpo = @{
        jsonrpc = '2.0'
        method = $Metodo
        params = $Parametros
        id = 1
    } | ConvertTo-Json -Compress -Depth 10
    $resposta = Invoke-RestMethod -Uri $uri -Method Post -Headers $cabecalhos `
        -Body ([Text.Encoding]::UTF8.GetBytes($corpo)) -ContentType 'application/json-rpc' `
        -MaximumRedirection 0 -TimeoutSec 15
    if ($resposta.error) {
        throw "Zabbix recusou $Metodo. $($resposta.error.message) $($resposta.error.data)"
    }
    if ($null -eq $resposta.result) {
        throw 'A API do Zabbix ainda nao respondeu em JSON-RPC. Confira a inicializacao do banco.'
    }
    return $resposta.result
}

$sessao = Invoke-ZabbixLocal 'user.login' @{
    username = $Credencial.UserName
    password = $Credencial.GetNetworkCredential().Password
    userData = $true
}
$cabecalhos.Authorization = "Bearer $($sessao.sessionid)"
try {
    if ($PrimeiroAcesso) {
        if ($Credencial.UserName -cne 'Admin') { throw 'Use a conta inicial Admin.' }
        $null = Invoke-ZabbixLocal 'user.update' @{
            userid = $sessao.userid
            current_passwd = $Credencial.GetNetworkCredential().Password
            passwd = $senhaLocal
        }
        Write-Output 'Senha inicial do Admin substituida pela chave local. Nas proximas execucoes omita -PrimeiroAcesso.'
        # O Zabbix invalida a sessao ao trocar a propria senha.
        $cabecalhos.Remove('Authorization')
        $token = Invoke-ZabbixLocal 'user.login' @{ username = 'Admin'; password = $senhaLocal }
        $cabecalhos.Authorization = "Bearer $token"
    }
    $nome = 'Conexao Solidaria'
    $grupo = Invoke-ZabbixLocal 'hostgroup.get' @{ filter = @{ name = $nome } }
    $grupoId = $grupo.groupid
    if (-not $grupoId) {
        $grupoId = (Invoke-ZabbixLocal 'hostgroup.create' @{name = $nome}).groupids[0]
    }

    $maquina = Invoke-ZabbixLocal 'host.get' @{ filter = @{host = 'conexao-solidaria'} }
    $maquinaId = $maquina.hostid
    if (-not $maquinaId) {
        $maquinaId = (Invoke-ZabbixLocal 'host.create' @{
            host = 'conexao-solidaria'
            name = $nome
            groups = @(@{groupid = $grupoId})
        }).hostids[0]
    }

    # Tipos Zabbix 7.0: HTTP agent (19), texto (4), inteiro sem sinal (3), Prometheus pattern (22).
    $itens = @(
        @{ key_ = 'conexao.api.saude'; name = 'API - saude'
           url = 'http://api:8080/health'; value_type = 4 },
        @{ key_ = 'conexao.worker.saude'; name = 'Worker - saude'
           url = 'http://worker:8080/health'; value_type = 4 },
        @{ key_ = 'conexao.api.requisicoes'; name = 'API - requisicoes HTTP'
           url = 'http://api:8080/metrics'; value_type = 3
           preprocessing = @(@{
               type = 22
               params = "conexao_http_requisicoes_total`nvalue`n"
               error_handler = 0
               error_handler_params = ''
           }) }
    )
    foreach ($item in $itens) {
        $item.type = 19
        $item.delay = '15s'
        $item.status_codes = '200'
        $existente = Invoke-ZabbixLocal 'item.get' @{
            hostids = @($maquinaId)
            filter = @{key_ = $item.key_}
        }
        if ($existente) {
            $item.itemid = $existente.itemid
            $null = Invoke-ZabbixLocal 'item.update' $item
        } else {
            $item.hostid = $maquinaId
            $null = Invoke-ZabbixLocal 'item.create' $item
        }
    }
    Write-Output 'Configurados tres itens HTTP no host Conexao Solidaria.'
    if ($VerificarColeta) {
        $inicio = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        do {
            Start-Sleep -Seconds 5
            $amostras = @(Invoke-ZabbixLocal 'item.get' @{
                hostids = @($maquinaId)
                filter = @{key_ = $itens.key_}
                output = @('key_', 'state', 'lastclock', 'lastvalue')
            } | Where-Object { $_.state -eq '0' -and [long]$_.lastclock -gt $inicio })
            $saudeApi = ($amostras | Where-Object key_ -eq 'conexao.api.saude').lastvalue
            $saudeWorker = ($amostras | Where-Object key_ -eq 'conexao.worker.saude').lastvalue
            $contador = ($amostras | Where-Object key_ -eq 'conexao.api.requisicoes').lastvalue
            $valido = $amostras.Count -eq $itens.Count -and $saudeApi -ceq 'Healthy' -and
                $saudeWorker -ceq '{"status":"ok"}' -and $contador -match '^[0-9]+$'
        } until ($valido -or [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() -gt ($inicio + 120))
        $amostras | Select-Object key_, lastclock, lastvalue
        if (!$valido) {
            throw 'Leituras ausentes ou inesperadas. Confira as URLs e reinicie zabbix-server se o Compose mudou os IPs.'
        }
    }
} finally {
    if ($cabecalhos.Authorization) {
        $null = Invoke-ZabbixLocal 'user.logout' @()
    }
}
