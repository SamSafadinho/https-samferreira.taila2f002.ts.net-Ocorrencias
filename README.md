# COPOM Mulher

Sistema web ASP.NET Core para monitoramento de ocorrências de violência doméstica, preparado para desenvolvimento no Visual Studio e posterior implantação na infraestrutura da PMDF.

## Funcionalidades entregues

- dois painéis independentes:
  - **Acompanhamento Operacional**, com todas as ocorrências, pendências, atrasos, tempo médio e agrupamentos por agência, cidade e BPM;
  - **Atendimentos COPOM Mulher**, somente com ocorrências que tiveram intervenção especializada;
- grade de monitoramento baseada na planilha COPOM Mulher, com letras de colunas, números de linhas, cabeçalhos fixos, cores por tempo, pesquisa, paginação e duplo clique para edição;
- separação entre **origem/encaminhamento operacional** e **intervenção do COPOM Mulher**;
- intervenções disponíveis:
  - `REV` — Revertida;
  - `NREV` — Não Revertida;
  - `AVER_COPOM` — Averiguado pelo COPOM Mulher;
- abertura obrigatória do formulário completo para `REV` e `NREV`;
- formulário simplificado, com observação obrigatória, para `AVER_COPOM`;
- registro de formulário preenchido, data/hora, responsável e observação da intervenção;
- bloqueio da finalização do relatório quando houver intervenção com formulário ou observação pendente;
- consulta protegida ao histórico de atendimentos;
- cadastro e edição de ocorrências;
- dois bancos SQLite fisicamente separados, com auditoria e controle transacional;
- importação idempotente das planilhas `.xlsx` por assinatura SHA-256;
- autenticação por cookie e perfil administrativo.

## Abrir no Visual Studio

1. Abra `CopomMulher.slnx`.
2. Defina `CopomMulher.Web` como projeto de inicialização.
3. Execute o projeto com o perfil de desenvolvimento.
4. Antes da primeira execução em um banco vazio, configure as variáveis de ambiente
   `DevelopmentAdmin__UserName` e `DevelopmentAdmin__Password`.
5. Entre com as credenciais configuradas. O primeiro acesso exige a troca da senha inicial.

Nenhuma senha é armazenada no código ou exibida na tela de login.

## Bancos e planilhas

O desenvolvimento utiliza dois arquivos independentes:

- `src/CopomMulher.Web/App_Data/monitoramento-copom-mulher.db`: ocorrências da planilha **BANCO DE DADOS MONITORAMENTO COPOM MULHER.xlsx**, incluindo as abas `COPOM MULHER` e `ARQUIVO_*`;
- `src/CopomMulher.Web/App_Data/atendimentos-copom-mulher.db`: formulários da planilha **BANCO DE DADOS DO ATENDIMENTO COPOM MULHER.xlsx** e novos atendimentos preenchidos no sistema.

Arquivos `.db`, auxiliares do SQLite e planilhas temporárias estão ignorados pelo Git e não entram no pacote de código porque contêm dados pessoais. A carga pode ser feita pela tela **Administração → Importar planilhas**, escolhendo o banco de destino.

Para carga automatizada, configure `MonitoringWorkbookPath` e `AttendanceWorkbookPath` fora do código e execute:

`dotnet run --project src/CopomMulher.Web -- --import-databases`

O acesso ao SQLite é feito por uma ponte Python local incluída no projeto. Ao mover o sistema para outro computador, atualize `PythonExecutable` para o Python 3 disponível ou substitua a camada pelo provedor de banco homologado pela PMDF.

CPF, telefones e números de ocorrência são persistidos como texto para preservar zeros à esquerda e formatos legados. A planilha original nunca é alterada.

## Regras para fechar o relatório

- `REV` e `NREV`: o formulário completo precisa estar salvo.
- `AVER_COPOM`: a observação da intervenção precisa estar preenchida.
- ocorrências incompletas permanecem no monitoramento e são listadas na mensagem de bloqueio.
- cada ocorrência concluída recebe `archive_status`, `archived_at`, `archived_by` e `report_id`;
- a restrição única em `report_items.occurrence_id` impede o vínculo da mesma ocorrência a dois relatórios;
- ocorrências arquivadas são excluídas dos próximos fechamentos;
- a finalização não apaga as ocorrências e não substitui o status operacional original.

## Separação de estados

- `status`: situação operacional da ocorrência;
- `intervention_status`: situação da intervenção (`INICIADA`, `PENDENTE`, `CONCLUÍDA` ou `CANCELADA`);
- `intervention_form_status`: formalização completa ou simplificada;
- `archive_status` e `archived_at`: arquivamento no fechamento.

Salvar uma intervenção não conclui automaticamente a atuação da viatura.

## Validação local

O projeto `CopomMulher.Tests` é um executor de testes sem bibliotecas externas. Para incluir a leitura da planilha, defina `COPOM_TEST_WORKBOOK` com o caminho do arquivo antes de executá-lo.

## Preparação para o servidor da PMDF

Antes da produção, a equipe técnica deve integrar a identidade institucional, homologar um banco servidor (SQL Server, PostgreSQL ou outro banco aprovado pela PMDF), substituir a ponte Python, configurar HTTPS e segredos, definir backup/retenção e executar testes formais de segurança, concorrência e restauração.
