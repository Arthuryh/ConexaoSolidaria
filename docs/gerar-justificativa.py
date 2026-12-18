"""Gera o PDF com Python 3.14 e ReportLab 5.1.3, sem fontes externas."""

from pathlib import Path

from reportlab.lib.colors import HexColor
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import ParagraphStyle
from reportlab.pdfgen.canvas import Canvas
from reportlab.platypus import Paragraph


DESTINO = Path(__file__).resolve().parents[1] / "output/pdf/justificativa-bancos.pdf"
LARGURA, ALTURA = A4
MARGEM = 44
UTIL = LARGURA - 2 * MARGEM
TINTA, TEXTO, CINZA = "#102C42", "#233E51", "#456074"
VERDE, CLARO, GELO = "#006B59", "#DBF3EC", "#EAF1F7"


def texto(x, topo, conteudo, largura=UTIL, tamanho=11, cor=TEXTO, negrito=False, limite=None):
    estilo = ParagraphStyle(
        "paragrafo", fontName="Helvetica-Bold" if negrito else "Helvetica",
        fontSize=tamanho, leading=tamanho * 1.34, textColor=HexColor(cor),
        splitLongWords=False,
    )
    bloco = Paragraph(conteudo, estilo)
    _, altura = bloco.wrap(largura, ALTURA)
    if limite is not None and topo + altura > limite:
        raise ValueError(f"Texto ultrapassa a área reservada em {topo}: {conteudo}")
    bloco.drawOn(pdf, x, ALTURA - topo - altura)


def linha(topo, inicio=MARGEM, fim=LARGURA - MARGEM):
    pdf.setStrokeColor(HexColor("#C1D3DA"))
    pdf.line(inicio, ALTURA - topo, fim, ALTURA - topo)


def faixa(x, topo, largura, altura, cor):
    pdf.setFillColor(HexColor(cor))
    pdf.rect(x, ALTURA - topo - altura, largura, altura, fill=True, stroke=False)


def pagina(numero, secao, titulo, resumo):
    faixa(MARGEM, 35, 9, 9, VERDE)
    texto(MARGEM + 16, 32, "CONEXÃO SOLIDÁRIA", 200, 10, TINTA, True)
    texto(351, 32, "JUSTIFICATIVA DOS BANCOS DE DADOS", 202, 9, VERDE, True)
    linha(58)
    texto(MARGEM, 78, secao, UTIL, 10, VERDE, True)
    texto(MARGEM, 98, titulo, UTIL, 27, TINTA, True, 138)
    texto(MARGEM, 147, resumo, UTIL, 13, TEXTO, False, 205)
    linha(781)
    texto(MARGEM, 792, "ONG Esperança Solidária   /   MVP   /   Fase 5", 360, 9, CINZA)
    texto(516, 792, f"0{numero} / 02", 36, 9, TINTA, True)


def item(topo, titulo, corpo, limite):
    linha(topo)
    texto(MARGEM, topo + 12, titulo, 139, 11, VERDE, True, limite)
    texto(194, topo + 12, corpo, LARGURA - MARGEM - 194, 11, TEXTO, False, limite)


def escolha():
    pagina(
        1, "01   /   ESCOLHA DE ARMAZENAMENTO", "Duas bases em uma instância MySQL",
        "O MVP usa MySQL 8.4 com InnoDB. Cada base tem permissões próprias. A equipe "
        "opera um único servidor para os dados da aplicação e mantém CPF e credenciais "
        "fora do processamento de doações.",
    )
    largura = (UTIL - 14) / 2
    bases = [
        (MARGEM, CLARO, "Identidade", "Usuario",
         "A API guarda nome, CPF, e-mail, perfil e hash da senha. A restrição "
         "<b>UNIQUE</b> no e-mail impede dois cadastros com o mesmo endereço, "
         "mesmo que as requisições cheguem juntas. O Worker não acessa essa base."),
        (MARGEM + largura + 14, GELO, "Arrecadacao", "Campanha e DoacaoProcessada",
         "A chave estrangeira vincula a doação à campanha. <b>DECIMAL(18,2)</b> "
         "representa os valores em reais com centavos. A transação do InnoDB "
         "grava a doação e incrementa o total como uma só operação."),
    ]
    for x, fundo, base, tabelas, corpo in bases:
        faixa(x, 220, largura, 185, fundo)
        texto(x + 15, 233, base, largura - 30, 17, TINTA, True)
        texto(x + 15, 260, tabelas, largura - 30, 10, VERDE, True)
        texto(x + 15, 284, corpo, largura - 30, 11, TEXTO, False, 396)

    texto(MARGEM, 431, "Alternativas e custos de operação", UTIL, 17, TINTA, True)
    item(469, "Um único esquema",
         "Também permitiria transações locais. Duas bases deixam explícitos os "
         "limites de acesso e permitem aplicar scripts de evolução separados "
         "para cadastro e arrecadação.", 541)
    item(546, "Um servidor por base",
         "Isolaria falhas e permitiria ampliar a capacidade de cada base "
         "separadamente. A instância única do MVP usa menos recursos, mas uma "
         "falha nela pode afetar os dois serviços.", 626)
    item(630, "Dois motores para os dados da ONG",
         "Os dois domínios precisam de restrições relacionais. Um segundo "
         "motor exigiria procedimentos próprios de atualização, cópia e "
         "restauração sem resolver uma necessidade adicional do MVP.", 709)
    texto(MARGEM, 723,
          "O <b>Zabbix</b> usa PostgreSQL 16 para seu histórico e configuração. "
          "Essa instância separa a coleta operacional das tabelas de campanha e de usuários.",
          UTIL, 10, CINZA, False, 773)
    pdf.showPage()


def processamento():
    pagina(
        2, "02   /   CONSISTÊNCIA E RESPONSABILIDADES", "Quem pode atualizar o total?",
        "Só o Worker pode alterar TotalArrecadado. A API cadastra e edita campanhas, "
        "consulta o valor processado e publica a intenção de doação. O MySQL limita a escrita "
        "por coluna para preservar essa divisão.",
    )
    faixa(MARGEM, 220, UTIL, 113, TINTA)
    texto(MARGEM + 16, 232, "EXEMPLO   /   INTENÇÃO DE R$ 50,00", UTIL - 32, 10, CLARO, True)
    for indice, (etapa, valor) in enumerate([
        ("Na fila", "100,00"),
        ("Após o commit", "150,00"),
        ("Após a reentrega", "150,00"),
    ]):
        x = MARGEM + 16 + indice * UTIL / 3
        if indice:
            faixa(x - 16, 261, 1, 55, CINZA)
        texto(x, 260, etapa, 144, 11, CLARO)
        texto(x, 283, "R$ " + valor, 144, 20, "#FFFFFF", True)

    texto(MARGEM, 360, "Uma soma por IdDoacao", UTIL, 17, TINTA, True)
    item(395, "1   Publicação",
         "A API só responde HTTP 202 após a confirmação do RabbitMQ. "
         "Até o Worker processar a mensagem, a consulta pública continua a "
         "mostrar o total anterior.", 466)
    item(471, "2   Transação",
         "O Worker insere a doação e incrementa o total em SQL na mesma "
         "transação. O incremento usa o valor atual da linha e evita perder "
         "somas concorrentes. Se a transação falhar, as duas operações são "
         "desfeitas juntas.", 551)
    item(556, "3   Reentrega",
         "O Worker confirma o consumo após o commit. Se a confirmação se perder, "
         "a chave primária IdDoacao impede repetir a soma. Um novo envio HTTP "
         "gera outro identificador e conta como outra intenção.", 638)
    texto(MARGEM, 650, "O custo de compartilhar a base", UTIL, 15, TINTA, True)
    texto(MARGEM, 682,
          "Os dois serviços dependem do esquema de Campanha. Mudanças de coluna exigem "
          "migrações compatíveis com ambos. Manter uma cópia do total em outra base para "
          "leitura exigiria sincronizar as duas versões e tratar possíveis defasagens.",
          UTIL, 11, TEXTO, False, 738)
    texto(MARGEM, 751,
          "<b>Referências</b>   HACKATHON 11NETT.pdf, pp. 2 a 5   /   Modelo de dados da Fase 5   /   infra/mysql",
          UTIL, 9, CINZA, False, 775)
    pdf.showPage()


if __name__ == "__main__":
    DESTINO.parent.mkdir(parents=True, exist_ok=True)
    pdf = Canvas(str(DESTINO), pagesize=A4, invariant=True, lang="pt-BR")
    pdf.setTitle("Conexão Solidária | Justificativa dos bancos de dados")
    pdf.setAuthor("Conexão Solidária")
    escolha()
    processamento()
    pdf.save()
