# Execute com um MySQL isolado iniciado pelo Compose deste projeto.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$dados = ConvertFrom-StringData (Get-Content .env -Raw)
$ambiente = @{
    MYSQL_HOST = '127.0.0.1'
    MYSQL_PORT = '3306'
    MYSQL_API_PASSWORD = $dados.MYSQL_API_PASSWORD
    MYSQL_WORKER_PASSWORD = $dados.MYSQL_WORKER_PASSWORD
    TESTAR_MYSQL = '1'
}
$anterior = @{}
try {
    foreach ($nome in $ambiente.Keys) {
        $anterior[$nome] = [Environment]::GetEnvironmentVariable($nome)
        [Environment]::SetEnvironmentVariable($nome, $ambiente[$nome])
    }
    dotnet test ConexaoSolidaria.slnx -c Release --no-build
    if ($LASTEXITCODE) { throw 'Falha nos testes.' }
} finally {
    foreach ($nome in $anterior.Keys) {
        [Environment]::SetEnvironmentVariable($nome, $anterior[$nome])
    }
}
