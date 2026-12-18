param([switch]$UserSecrets)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
function New-SegredoLocal {
    $bytes = New-Object byte[] 32
    $gerador = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $gerador.GetBytes($bytes) } finally { $gerador.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}
if (!(Test-Path .env)) {
    $linhas = @('RABBITMQ_DEFAULT_USER=conexao', 'GESTOR_EMAIL=gestor@example.org')
    foreach ($nome in 'MYSQL_ROOT_PASSWORD','MYSQL_API_PASSWORD','MYSQL_WORKER_PASSWORD','RABBITMQ_DEFAULT_PASS','JWT_CHAVE','GESTOR_SENHA','GRAFANA_SENHA','ZABBIX_DB_PASSWORD','ZABBIX_ADMIN_SENHA','DOADOR_SENHA') {
        $linhas += "$nome=$(New-SegredoLocal)"
    }
    Set-Content -Path .env -Value $linhas -Encoding ASCII
    Write-Host 'Arquivo .env local criado. Guarde-o junto aos dados do ambiente.'
} else { Write-Host 'Arquivo .env preservado.' }
if ($UserSecrets) {
    $dados = ConvertFrom-StringData (Get-Content .env -Raw)
    foreach ($projeto in 'Api','Worker') {
        $opcoes = @{RABBITMQ_DEFAULT_USER=$dados.RABBITMQ_DEFAULT_USER; RABBITMQ_DEFAULT_PASS=$dados.RABBITMQ_DEFAULT_PASS}
        $chaves = if ($projeto -eq 'Api') { 'MYSQL_API_PASSWORD','JWT_CHAVE','GESTOR_EMAIL','GESTOR_SENHA' } else { 'MYSQL_WORKER_PASSWORD' }
        foreach ($nome in $chaves) { $opcoes[$nome] = $dados[$nome] }
        if ($projeto -eq 'Api') {
            if (!$dados.DOADOR_SENHA) {
                $dados.DOADOR_SENHA = New-SegredoLocal
                Add-Content -Path .env -Value "DOADOR_SENHA=$($dados.DOADOR_SENHA)" -Encoding ASCII
            }
            $opcoes.DOADOR_SENHA = $dados.DOADOR_SENHA
        }
        $opcoes | ConvertTo-Json | dotnet user-secrets set --project "ConexaoSolidaria.$projeto"
        if ($LASTEXITCODE) { throw "Falha ao configurar User Secrets em $projeto" }
    }
}
