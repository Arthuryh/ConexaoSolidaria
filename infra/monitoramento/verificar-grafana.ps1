param(
    [ValidateRange(1, 65535)][int]$PortaApi = 5042,
    [ValidateRange(1, 65535)][int]$PortaGrafana = 3000
)

$ErrorActionPreference = 'Stop'
$api = "http://127.0.0.1:$PortaApi"
$grafana = "http://127.0.0.1:$PortaGrafana/api"
$configuracao = Join-Path $PSScriptRoot '../../.env'
$chave = Get-Content $configuracao | Where-Object { $_ -match '^GRAFANA_SENHA=' }
if (-not $chave) { throw 'Falta GRAFANA_SENHA no .env.' }
$login = [Text.Encoding]::UTF8.GetBytes("admin:$($chave.Split('=', 2)[1])")
$cabecalhos = @{ Authorization = 'Basic ' + [Convert]::ToBase64String($login) }

function Get-GrafanaLocal([string]$Caminho) {
    Invoke-RestMethod -Uri "$grafana/$Caminho" -Headers $cabecalhos -TimeoutSec 10 -MaximumRedirection 0
}

function Get-ValorPainel([int]$Id) {
    $painel = $documento.dashboard.panels | Where-Object { $_.id -eq $Id }
    $fonte = $painel.datasource.uid
    $consulta = [Uri]::EscapeDataString($painel.targets[0].expr)
    $resposta = Get-GrafanaLocal "datasources/proxy/uid/$fonte/api/v1/query?query=$consulta"
    if ($resposta.status -ne 'success' -or $resposta.data.result.Count -ne 1) {
        throw "Sem amostra unica para o painel $Id. Verifique o alvo api no Prometheus."
    }
    return [double]$resposta.data.result[0].value[1]
}

$documento = Get-GrafanaLocal 'dashboards/uid/conexao-solidaria'
if (-not $documento.meta.provisioned) { throw 'O dashboard nao foi provisionado.' }
if ((Get-ValorPainel 1) -ne 1) { throw 'Falha na leitura de /metrics pelo Prometheus.' }
$antes = Get-ValorPainel 2
1..30 | ForEach-Object {
    $null = Invoke-RestMethod "$api/api/campanhas" -TimeoutSec 10
    Start-Sleep -Milliseconds 200
}
# O Prometheus coleta a cada 5s. Pode haver trafego concorrente no mesmo processo.
Start-Sleep -Seconds 7
$depois = Get-ValorPainel 2
$taxa = Get-ValorPainel 3
if (($depois - $antes) -lt 30 -or $taxa -le 0) {
    throw 'A fonte do dashboard nao refletiu as 30 requisicoes. Confira as portas e o contador.'
}
Write-Output "Dashboard provisionado. Coleta ativa. Contador $antes -> $depois. Taxa $taxa req/min."
