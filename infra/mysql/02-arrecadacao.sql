CREATE DATABASE IF NOT EXISTS Arrecadacao CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci;

CREATE TABLE IF NOT EXISTS Arrecadacao.Campanha (
    IdCampanha BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    Titulo VARCHAR(180) NOT NULL,
    Descricao TEXT NOT NULL,
    DataInicio DATETIME(6) NOT NULL,
    DataFim DATETIME(6) NOT NULL,
    MetaFinanceira DECIMAL(18,2) NOT NULL CHECK (MetaFinanceira > 0),
    Status VARCHAR(20) NOT NULL CHECK (Status IN ('Ativa', 'Concluida', 'Cancelada')),
    TotalArrecadado DECIMAL(18,2) NOT NULL DEFAULT 0 CHECK (TotalArrecadado >= 0),
    IdGestor BIGINT NOT NULL,
    CHECK (DataFim > DataInicio),
    INDEX IX_Campanha_Status (Status, IdCampanha)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS Arrecadacao.DoacaoProcessada (
    IdDoacao CHAR(36) NOT NULL PRIMARY KEY,
    IdCampanha BIGINT NOT NULL,
    IdDoador BIGINT NOT NULL,
    ValorDoacao DECIMAL(18,2) NOT NULL CHECK (ValorDoacao > 0),
    ProcessadaEm DATETIME(6) NOT NULL,
    FOREIGN KEY (IdCampanha) REFERENCES Arrecadacao.Campanha (IdCampanha)
) ENGINE=InnoDB;
