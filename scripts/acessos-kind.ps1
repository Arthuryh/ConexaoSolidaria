# Encaminhamentos locais da demonstracao. Nao altera nenhum objeto do cluster.
param([switch]$Parar)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$pasta = Join-Path $raiz '.local'
$config = Join-Path $pasta 'kubeconfig'
$portas = [ordered]@{
    api = '15042:8080'
    worker = '15043:8080'
    rabbitmq = '25672:15672'
    grafana = '13000:3000'
    prometheus = '19090:9090'
    'zabbix-web' = '18081:8080'
}
if (!$Parar) {
    $k = @('--kubeconfig', $config, '--context', 'kind-conexao', '-n', 'conexao')
    $servidor = kubectl @k config view --minify -o 'jsonpath={.clusters[0].cluster.server}'
    if ($LASTEXITCODE -or $servidor -notmatch '^https://(127\.0\.0\.1|localhost):[0-9]+$') {
        throw 'Confira o kubeconfig do Kind local em .local/kubeconfig.'
    }
    kubectl @k wait --for=condition=Available deployment --all --timeout=120s
    if ($LASTEXITCODE) { throw 'Verifique os pods do Kind antes de abrir os acessos.' }
}
foreach ($nome in $portas.Keys) {
    $arquivo = Join-Path $pasta "acesso-$nome.json"
    $mapa = $portas[$nome]
    $porta = [int]$mapa.Split(':')[0]
    if (Test-Path -LiteralPath $arquivo) {
        $anterior = Get-Content -LiteralPath $arquivo -Raw | ConvertFrom-Json
        $processo = Get-Process -Id $anterior.id -ErrorAction SilentlyContinue
        if ($processo -and $processo.ProcessName -eq 'kubectl' -and
            $processo.StartTime.ToUniversalTime().Ticks -eq $anterior.inicio) {
            if ($Parar) {
                Stop-Process -InputObject $processo
                Write-Host "Encerrado o acesso local a $nome."
            } else { Write-Host "$nome disponivel na porta $porta." }
            continue
        }
    }
    if ($Parar) { continue }
    $opcoes = @{
        FilePath = 'kubectl'
        ArgumentList = "--kubeconfig `"$config`" --context kind-conexao -n conexao port-forward --address 127.0.0.1 svc/$nome $mapa"
        PassThru = $true
        RedirectStandardError = (Join-Path $pasta "acesso-$nome.err")
        RedirectStandardOutput = (Join-Path $pasta "acesso-$nome.log")
    }
    if ($env:OS -eq 'Windows_NT') { $opcoes.WindowStyle = 'Hidden' }
    $processo = Start-Process @opcoes
    $inicio = $processo.StartTime.ToUniversalTime().Ticks
    if ($processo.WaitForExit(800)) {
        throw "Falha ao abrir a porta $porta. Confira .local/acesso-$nome.err."
    }
    @{id=$processo.Id; inicio=$inicio} | ConvertTo-Json | Set-Content -LiteralPath $arquivo -Encoding ASCII
    Write-Host "$nome encaminhado para 127.0.0.1 na porta $porta."
}
