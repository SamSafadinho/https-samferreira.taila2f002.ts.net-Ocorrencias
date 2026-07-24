namespace CopomMulher.Web.Services;

public enum OperationalOutcomeKind
{
    Delegacia,
    FinalizadaVtr,
    NaoLocalizada,
    NaoHouveViolencia,
    Duplicada,
    SemRecurso,
    Cancelada,
    EnderecoIncorreto,
    NaoCabivel,
    VivaFlorTeste,
    NaoClassificado
}

public static class OperationalOutcomeClassifier
{
    public static OperationalOutcomeKind Classify(string? value, bool isVivaFlor)
    {
        var normalized = (value ?? "").ToUpperInvariant();
        if (isVivaFlor && IsVivaFlorTest(normalized)) return OperationalOutcomeKind.VivaFlorTeste;
        if (normalized.Contains("DELEGACIA")) return OperationalOutcomeKind.Delegacia;
        if (normalized.Contains("FINALIZADO PELA VTR") || normalized.Contains("FNZ PELA VTR") ||
            normalized.Contains("FINALIZADA PELA VTR")) return OperationalOutcomeKind.FinalizadaVtr;
        if (normalized.Contains("NÃO LOCALIZADA") || normalized.Contains("NAO LOCALIZADA"))
            return OperationalOutcomeKind.NaoLocalizada;
        if (normalized.Contains("NÃO HOUVE VIOLÊNCIA") || normalized.Contains("NAO HOUVE VIOLENCIA"))
            return OperationalOutcomeKind.NaoHouveViolencia;
        if (normalized.Contains("DUPLICADA")) return OperationalOutcomeKind.Duplicada;
        if (normalized.Contains("SEM RECURSO")) return OperationalOutcomeKind.SemRecurso;
        if (normalized.Contains("CANCELAD")) return OperationalOutcomeKind.Cancelada;
        if (normalized.Contains("ENDEREÇO ERRADO") || normalized.Contains("ENDERECO ERRADO") ||
            normalized.Contains("ENDEREÇO INCORRETO") || normalized.Contains("ENDERECO INCORRETO") ||
            normalized.Contains("ENDEREÇO INCOMPLETO") || normalized.Contains("ENDERECO INCOMPLETO"))
            return OperationalOutcomeKind.EnderecoIncorreto;
        if (normalized.Contains("NÃO CABÍVEL") || normalized.Contains("NAO CABIVEL") ||
            normalized.Contains("NÃO CABIVEL") || normalized.Contains("NAO CABÍVEL"))
            return OperationalOutcomeKind.NaoCabivel;
        return OperationalOutcomeKind.NaoClassificado;
    }

    public static bool IsVivaFlorTest(string? value)
    {
        var normalized = (value ?? "").ToUpperInvariant();
        return normalized.Contains("VIVA-FLOR TESTE") ||
               normalized.Contains("VIVA FLOR TESTE") ||
               normalized.Contains("TESTE VIVA FLOR") ||
               normalized.Contains("TESTE VIVA-FLOR");
    }
}
