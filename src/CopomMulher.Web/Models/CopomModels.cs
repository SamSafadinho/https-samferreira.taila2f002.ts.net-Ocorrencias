using System.ComponentModel.DataAnnotations;

namespace CopomMulher.Web.Models;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Informe o usuário.")]
    [Display(Name = "Usuário")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Informe a senha.")]
    [DataType(DataType.Password)]
    [Display(Name = "Senha")]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed record AgencyDashboardItem(string Name, int Total, int Pendentes, int Delegacia,
    int FinalizadaVtr, int NaoLocalizadas, int NaoHouveViolencia, int Duplicadas,
    int SemRecurso, int Canceladas, int EnderecoIncorreto, int NaoCabivel,
    int NaoClassificado, int TestesVivaFlor);

public sealed record CityDashboardItem(string Name, int Total);

public sealed record DashboardViewModel(int Total, int Concluidas, int Pendentes, int EmAndamento,
    int Formularios, int Arquivadas,
    int AtrasadasDuasHoras, int AtrasadasQuatroHoras, double TempoMedioMinutos, string EquipeAtual,
    bool TurnoAberto,
    string DataInicial, string DataFinal, string EquipeFiltro,
    IReadOnlyList<AgencyDashboardItem> Agencias, IReadOnlyList<CityDashboardItem> Cidades,
    IReadOnlyList<CityDashboardItem> Bpms,
    IReadOnlyList<OccurrenceListItem> Recentes);

public sealed record InterventionDashboardViewModel(int Total, int Concluidas, int Iniciadas,
    int Revertidas, int NaoRevertidas, int Averiguadas, double TaxaReversao,
    int RegistrosPendentes, int FormulariosCompletosPendentes, int AveriguacoesPendentes,
    string DataInicial, string DataFinal, string Equipe, string Resultado, string Cidade,
    string Bpm, string Acionamento, string FormaViolencia, string StatusFormulario,
    IReadOnlyList<CityDashboardItem> Cidades, IReadOnlyList<CityDashboardItem> Bpms,
    IReadOnlyList<CityDashboardItem> Acionamentos, IReadOnlyList<CityDashboardItem> FormStatus,
    IReadOnlyList<OccurrenceListItem> Recentes);

public sealed record OccurrenceListItem(string Id, string Acionamento, string FormaViolencia,
    string NumeroOcorrencia, string DataOcorrencia, string HoraOcorrencia, string Bpm, string Mesa,
    string Cidade, string ViaturaComandante, string OrigemEncaminhamento,
    string InterventionCode, string InterventionStatus, string InterventionFormStatus, string InterventionAt,
    string InterventionResponsible, string InterventionObservation,
    string NumeroOcorrenciaDuplicada, string NumeroOcorrenciaDuplicada2, string Observacao,
    string EquipePendente, string Status,
    string ResultadoMonitoramento, string CarimboFechamento, string UpdatedAt);

public sealed record OccurrencePageViewModel(IReadOnlyList<OccurrenceListItem> Items, string Search,
    string Status, int Page, int PageSize, int Total);

public sealed record HistoryListItem(string OccurrenceId, string Carimbo, string NomeVitima,
    string TelefoneVitima, string DataHoraOcorrencia, string NomeAgressor, string NumeroOcorrencia,
    string Historico, string ComandanteViatura, string Desfecho, string Responsavel,
    string Parentesco, string Regiao, string TipoAgressao, string RegistroBo, string Resultado);

public sealed record HistoryPageViewModel(IReadOnlyList<HistoryListItem> Items, string Search,
    string Resultado, int Page, int PageSize, int Total);

public sealed class FinalizeReportInput
{
    [Required(ErrorMessage = "Selecione a equipe responsável.")]
    [Display(Name = "Equipe")]
    public string Equipe { get; set; } = "";

    [Display(Name = "Alterações do serviço")]
    public string AlteracoesServico { get; set; } = "";
}

public sealed class StartShiftInput
{
    [Required(ErrorMessage = "Selecione a equipe que está iniciando o turno.")]
    [Display(Name = "Equipe")]
    public string Equipe { get; set; } = "";
}

public sealed class StartInterventionInput
{
    [Required] public string OccurrenceId { get; set; } = "";
    [Required(ErrorMessage = "Selecione o resultado da intervenção.")]
    public string InterventionCode { get; set; } = "";
}

public sealed class AveriguadoInterventionViewModel
{
    [Required] public string OccurrenceId { get; set; } = "";
    public string NumeroOcorrencia { get; set; } = "";
    public string DataHora { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Viatura { get; set; } = "";
    public string FormaViolencia { get; set; } = "";
    public string Equipe { get; set; } = "";

    [Required(ErrorMessage = "Descreva o contato realizado e o motivo pelo qual não foi constatada violência.")]
    [Display(Name = "Observação da intervenção")]
    public string InterventionObservation { get; set; } = "";
}

public sealed record ReportAgencySummary(string Name, int Total, int Delegacia, int FinalizadaVtr,
    int NaoLocalizadas, int NaoHouveViolencia, int Duplicadas, int SemRecurso,
    int Canceladas, int EnderecoIncorreto, int NaoCabivel, int NaoClassificado,
    int TestesVivaFlor);

public sealed class ChangePasswordViewModel
{
    [Required(ErrorMessage = "Informe a senha atual.")]
    [DataType(DataType.Password)]
    [Display(Name = "Senha atual")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Informe a nova senha.")]
    [MinLength(12, ErrorMessage = "A nova senha deve ter pelo menos 12 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Nova senha")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Confirme a nova senha.")]
    [Compare(nameof(NewPassword), ErrorMessage = "A confirmação não corresponde à nova senha.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirmar nova senha")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed record FinalizedReportViewModel(string Id, string Equipe, string Integrantes,
    string Inicio, string Fim, int Concluidas, int Pendentes, int Volumetria,
    IReadOnlyList<string> ListaPendencias, IReadOnlyList<ReportAgencySummary> Agencias,
    string AlteracoesServico, string TextoCompleto);

public sealed class OccurrenceEditViewModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Informe o acionamento.")]
    [Display(Name = "Acionamento")]
    public string Acionamento { get; set; } = "COPOM 190";

    [Required(ErrorMessage = "Informe a forma da violência.")]
    [Display(Name = "Forma da violência")]
    public string FormaViolencia { get; set; } = "Violência doméstica geral";

    [Required(ErrorMessage = "Informe o número da ocorrência.")]
    [Display(Name = "Nº da ocorrência")]
    public string NumeroOcorrencia { get; set; } = "";

    [Required(ErrorMessage = "Informe a data.")]
    [DataType(DataType.Date)]
    [Display(Name = "Data")]
    public DateTime DataOcorrencia { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Informe a hora.")]
    [DataType(DataType.Time)]
    [Display(Name = "Hora")]
    public TimeSpan HoraOcorrencia { get; set; } = DateTime.Now.TimeOfDay;

    [Display(Name = "BPM")] public string Bpm { get; set; } = "";
    [Display(Name = "Mesa")] public string Mesa { get; set; } = "";
    [Display(Name = "Cidade / RA")] public string Cidade { get; set; } = "";
    [Display(Name = "Viatura e comandante")] public string ViaturaComandante { get; set; } = "";
    [Display(Name = "Origem / encaminhamento")] public string OrigemEncaminhamento { get; set; } = "";
    [Display(Name = "Número da ocorrência duplicada")] public string NumeroOcorrenciaDuplicada { get; set; } = "";
    [Display(Name = "N° da ocorrência duplicada")] public string NumeroOcorrenciaDuplicada2 { get; set; } = "";
    [Display(Name = "Observação (não obrigatório)")] public string Observacao { get; set; } = "";
    [Display(Name = "Equipe que deixou em andamento / em branco")] public string EquipePendente { get; set; } = "";
}

public sealed class DomesticViolenceFormViewModel
{
    [Required] public string OccurrenceId { get; set; } = "";
    [Required] public string InterventionCode { get; set; } = "";
    [Required(ErrorMessage = "Escolha REVERTIDA ou NÃO REVERTIDA.")]
    [Display(Name = "Resultado do monitoramento")] public string ResultadoMonitoramento { get; set; } = "";
    [Required(ErrorMessage = "Informe o nome da vítima.")]
    [Display(Name = "Nome da Vítima")] public string NomeVitima { get; set; } = "";
    [Display(Name = "Nome do Denunciante")] public string NomeDenunciante { get; set; } = "";
    [Display(Name = "Endereço da Vítima")] public string EnderecoVitima { get; set; } = "";
    [Required(ErrorMessage = "Informe o ponto de referência.")]
    [Display(Name = "Ponto de Referência")] public string PontoReferencia { get; set; } = "";
    [Display(Name = "CPF da Vítima")] public string CpfVitima { get; set; } = "";
    [Display(Name = "Genitora da Vítima")] public string GenitoraVitima { get; set; } = "";
    [DataType(DataType.Date)]
    [Display(Name = "Data Nascimento da Vítima")] public DateTime? DataNascimentoVitima { get; set; }
    [Required(ErrorMessage = "Escolha o tipo de ameaça ou agressão.")]
    [Display(Name = "Tipo de Ameaça ou Agressão")] public string TipoAmeacaAgressao { get; set; } = "";
    [Required(ErrorMessage = "Informe se houve registro de BO.")]
    [Display(Name = "Registrou BO na DP?")] public string RegistroBo { get; set; } = "";
    [Required(ErrorMessage = "Escolha a Região Administrativa.")]
    [Display(Name = "Região Administrativa da Ocorrência")] public string RegiaoAdministrativa { get; set; } = "";
    [Display(Name = "Endereço do Denunciante")] public string EnderecoDenunciante { get; set; } = "";
    [Display(Name = "Telefone da Vítima")] public string TelefoneVitima { get; set; } = "";
    [Display(Name = "Telefone da Vítima Secundário")] public string TelefoneVitimaSecundario { get; set; } = "";
    [Display(Name = "Telefone do Denunciante")] public string TelefoneDenunciante { get; set; } = "";
    [DataType(DataType.DateTime)]
    [Display(Name = "Data/Hora da Ocorrência")] public DateTime? DataHoraOcorrencia { get; set; }
    [Display(Name = "Nome do Agressor")] public string NomeAgressor { get; set; } = "";
    [Display(Name = "Endereço do Agressor")] public string EnderecoAgressor { get; set; } = "";
    [Display(Name = "Idade do Agressor")] public string FaixaIdadeAgressor { get; set; } = "";
    [Display(Name = "Agressor possui algum envolvimento com")] public List<string> EnvolvimentosAgressor { get; set; } = [];
    [Display(Name = "Outro envolvimento")] public string OutroEnvolvimento { get; set; } = "";
    [Required(ErrorMessage = "Escolha o parentesco.")]
    [Display(Name = "Parentesco do agressor com a Vítima")] public string ParentescoAgressorVitima { get; set; } = "";
    [Required(ErrorMessage = "Informe o histórico da ocorrência.")]
    [Display(Name = "Histórico da Ocorrência")] public string HistoricoOcorrencia { get; set; } = "";
    [Display(Name = "Comandante/Viatura do atendimento")] public string ComandanteViatura { get; set; } = "";
    [Required(ErrorMessage = "Informe o responsável pelo atendimento.")]
    [Display(Name = "Responsável pelo Atendimento")] public string ResponsavelAtendimento { get; set; } = "";
    [Display(Name = "Observação da intervenção")] public string InterventionObservation { get; set; } = "";
    [Required(ErrorMessage = "Informe o número da ocorrência CAD.")]
    [Display(Name = "Número Ocorrência CAD COPOM PMDF")] public string NumeroOcorrenciaCad { get; set; } = "";
    [Required(ErrorMessage = "Escolha o desfecho.")]
    [Display(Name = "Desfecho")] public string Desfecho { get; set; } = "";
}

public sealed record ImportResult(string BatchId, int Read, int Imported, int Skipped,
    int Errors, bool AlreadyImported, string Message);

public static class FormCatalogs
{
    public static readonly string[] Acionamentos = ["COPOM 190", "CIME", "VIVA FLOR"];
    public static readonly string[] Resultados = ["REVERTIDA", "NÃO REVERTIDA"];
    public static readonly IReadOnlyDictionary<string, string> Intervencoes = new Dictionary<string, string>
    {
        ["REV"] = "😍 REVERTIDA – REGISTROU LOGO APÓS COPOM MULHER",
        ["NREV"] = "😢 NÃO REVERTIDA – NÃO REGISTROU DE FORMA NENHUMA",
        ["AVER_COPOM"] = "✅ AVERIGUADO PELO COPOM MULHER"
    };
    public static readonly string[] TiposAgressao = ["Física", "Moral", "Psicológica", "Sexual", "Patrimonial", "Outros"];
    public static readonly string[] RegistrosBo = ["REGISTROU LOGO APÓS 190 MULHER", "NÃO REGISTROU DE FORMA NENHUMA", "AVERIGUADO E NADA CONSTATADO"];
    public static readonly string[] FaixasIdade = ["16 a 24", "25 a 34", "35 a 44", "45 a 49", "mais 50 anos"];
    public static readonly string[] Envolvimentos = ["Agressão Física", "Ameaça", "Drogas", "Porte de Arma", "Desacato", "Homicídio", "Roubo/Furto", "Estelionato", "Crime de Trânsito", "Outro"];
    public static readonly string[] Parentescos = ["Companheiro", "Ex Companheiro", "Marido", "Ex Marido", "Namorado", "Ex Namorado", "Pai", "Irmão", "Filho", "Tio", "Primo", "Vizinho", "Outros"];
    public static readonly string[] Desfechos = ["Primeira Denuncia", "Nova Denuncia da mesma pessoa", "Nova Denuncia de outra pessoa", "Acompanhando", "Finalizada"];
    public static readonly string[] RegioesAdministrativas = ["Água Quente", "Arapoanga", "Águas Claras", "Arniqueira", "Brazlândia", "Candangolândia", "Ceilândia", "Cruzeiro", "Fercal", "Gama", "Guará", "Itapoã", "Jardim Botânico", "Lago Norte", "Lago Sul", "Núcleo Bandeirante", "Paranoá", "Park Way", "Planaltina", "Plano Piloto", "Recanto das Emas", "Riacho Fundo", "Riacho Fundo II", "Samambaia", "Santa Maria", "São Sebastião", "SCIA/Estrutural", "SIA", "Sobradinho", "Sobradinho II", "Sol Nascente e Pôr do Sol", "Sudoeste/Octogonal", "Taguatinga", "Varjão", "Vicente Pires"];
    public static readonly string[] Responsaveis = ["ST SUELY", "ST CLAUDIA", "ST GINA", "ST MARGARETE", "SGT DULCE", "SGT ELAINE", "SGT ROSILENI", "SGT KELLY", "SGT ROBSON VERNEQUE", "SGT RODRIGUES", "SGT JUED", "SGT RACHID", "SGT JOANA", "SGT SIRLEI", "SGT CARLOS", "SGT ALTAMIRA", "CB R.MARINHO", "SD LUCIANA", "SD AMANDA", "SD LETICIA", "SD GABRIELLE", "SGT EREN"];
    public static readonly IReadOnlyDictionary<string, string> Equipes = new Dictionary<string, string>
    {
        ["A"] = "ST CLÁUDIA, SGT A. RODRIGUES, SGT CARLOS e SD ANGÉLICA",
        ["B"] = "ST MARGARETE, SGT JOANA DARC, SGT RACHID e SGT SIRLEI",
        ["C"] = "SGT DULCE, SGT ELAINE LUCAS, SD GABRIELLE e SD LETÍCIA",
        ["D"] = "SGT ROSILENIR, SGT ALTAMIRA, CB MARINHO e SD AMANDA",
        ["E"] = "ST SUELY, ST GINA e SGT JUED"
    };
}
