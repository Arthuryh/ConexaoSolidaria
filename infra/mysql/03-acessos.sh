#!/bin/bash
# Executado pelo entrypoint do MySQL apenas no primeiro provisionamento.
(
set -eu
for senha in "$MYSQL_API_PASSWORD" "$MYSQL_WORKER_PASSWORD"; do
    [[ "$senha" =~ ^[A-Za-z0-9_-]{24,128}$ ]] || { echo 'Formato de senha MySQL inválido' >&2; exit 1; }
done
MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql --protocol=socket -uroot <<SQL
CREATE USER IF NOT EXISTS 'api'@'%' IDENTIFIED BY '$MYSQL_API_PASSWORD';
CREATE USER IF NOT EXISTS 'worker'@'%' IDENTIFIED BY '$MYSQL_WORKER_PASSWORD';
GRANT SELECT, INSERT ON Identidade.Usuario TO 'api'@'%';
GRANT SELECT, INSERT (Titulo,Descricao,DataInicio,DataFim,MetaFinanceira,Status,IdGestor),
    UPDATE (Titulo,Descricao,DataInicio,DataFim,MetaFinanceira,Status)
    ON Arrecadacao.Campanha TO 'api'@'%';
GRANT SELECT (IdCampanha,TotalArrecadado), UPDATE (TotalArrecadado)
    ON Arrecadacao.Campanha TO 'worker'@'%';
GRANT SELECT, INSERT ON Arrecadacao.DoacaoProcessada TO 'worker'@'%';
SQL
)
