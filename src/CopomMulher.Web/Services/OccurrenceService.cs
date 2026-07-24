using CopomMulher.Web.Infrastructure;
using CopomMulher.Web.Models;

namespace CopomMulher.Web.Services;

public sealed class OccurrenceService(MonitoringDatabase database, AttendanceDatabase attendanceDatabase)
{
    public DashboardViewModel GetDashboard(DateTime? dataInicial = null, DateTime? dataFinal = null, string? equipe = null)
    {
        equipe = equipe?.Trim().ToUpperInvariant() ?? "";
        var filters = new List<string> { "1=1" };
        var values = new List<object?>();
        if (dataInicial.HasValue) { filters.Add("o.data_ocorrencia>=?"); values.Add(dataInicial.Value.ToString("yyyy-MM-dd")); }
        if (dataFinal.HasValue) { filters.Add("o.data_ocorrencia<=?"); values.Add(dataFinal.Value.ToString("yyyy-MM-dd")); }
        if (equipe.Length > 0) { filters.Add("UPPER(o.equipe_pendente) LIKE ?"); values.Add($"%EQUIPE {equipe}%"); }
        var where = string.Join(" AND ", filters);
        using var db = database.Open();
        AttachAttendance(db);
        var rows = db.Query($"SELECT o.* FROM occurrences o WHERE {where} ORDER BY o.data_ocorrencia DESC,o.hora_ocorrencia DESC;", values.ToArray()).ToList();
        var agencies = new Dictionary<string, AgencyCounter>(StringComparer.OrdinalIgnoreCase)
        {
            ["COPOM 190"] = new(), ["DMPP"] = new(), ["CIME"] = new(), ["CEPOL"] = new(), ["VIVA FLOR"] = new()
        };
        var cities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var bpms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pendentes = 0;
        var emAndamento = 0;
        var arquivadas = 0;
        var atrasadasDuasHoras = 0;
        var atrasadasQuatroHoras = 0;
        var durations = new List<double>();
        foreach (var row in rows)
        {
            var status = S(row, "status").ToUpperInvariant();
            var origin = S(row, "acionamento").ToUpperInvariant();
            var outcome = $"{status} {S(row, "origem_encaminhamento")}".ToUpperInvariant();
            var agencyName = IdentifyAgency(origin, outcome);
            var counter = agencies[agencyName];
            counter.Total++;
            var pending = IsPending(status);
            if (pending)
            {
                pendentes++;
                if (status.Contains("ANDAMENTO")) emAndamento++;
                counter.Pendentes++;
                if (TryOccurrenceDate(row, out var occurrenceDate))
                {
                    var elapsed = (DateTime.Now - occurrenceDate).TotalMinutes;
                    if (elapsed >= 120) atrasadasDuasHoras++;
                    if (elapsed >= 240) atrasadasQuatroHoras++;
                }
            }
            else
            {
                CountOutcome(outcome, counter, agencyName == "VIVA FLOR");
                if (status.Contains("HISTÓRICO") || !string.IsNullOrWhiteSpace(S(row,"archived_at"))) arquivadas++;
                if (TryOccurrenceDate(row, out var occurrenceDate) && DateTimeOffset.TryParse(S(row,"updated_at"), out var updated))
                    durations.Add(Math.Max(0, (updated.LocalDateTime - occurrenceDate).TotalMinutes));
            }
            var city = S(row, "cidade").Trim();
            if (city.Length == 0) city = "Não informada";
            cities[city] = cities.GetValueOrDefault(city) + 1;
            var bpm = S(row, "bpm").Trim();
            if (bpm.Length == 0) bpm = "Não informado";
            bpms[bpm] = bpms.GetValueOrDefault(bpm) + 1;
        }
        var recent = MapRows(rows.Take(8));
        var currentTeam = Convert.ToString(db.Scalar("SELECT equipe FROM current_shifts WHERE status='ABERTO' LIMIT 1;")) ?? "";
        var filteredForms = Convert.ToInt32(db.Scalar($"""
            SELECT COUNT(*) FROM attendance.domestic_violence_forms f
            INNER JOIN occurrences o ON o.id=f.occurrence_id
            WHERE {where};
            """, values.ToArray()) ?? 0);
        var agencyItems = agencies.Select(pair => pair.Value.ToViewModel(pair.Key)).ToList();
        var cityItems = cities.OrderByDescending(pair => pair.Value).Take(10).Select(pair => new CityDashboardItem(pair.Key, pair.Value)).ToList();
        var bpmItems = bpms.OrderByDescending(pair => pair.Value).Take(10).Select(pair => new CityDashboardItem(pair.Key, pair.Value)).ToList();
        return new DashboardViewModel(
            rows.Count, rows.Count - pendentes, pendentes, emAndamento, filteredForms,
            arquivadas, atrasadasDuasHoras, atrasadasQuatroHoras, durations.Count == 0 ? 0 : durations.Average(),
            currentTeam.Length == 0 ? "Nenhum turno aberto" : $"Equipe {currentTeam}", currentTeam.Length > 0,
            dataInicial?.ToString("yyyy-MM-dd") ?? "", dataFinal?.ToString("yyyy-MM-dd") ?? "", equipe,
            agencyItems, cityItems, bpmItems, recent);
    }

    public InterventionDashboardViewModel GetInterventionDashboard(DateTime? dataInicial, DateTime? dataFinal,
        string? equipe, string? resultado, string? cidade, string? bpm, string? acionamento,
        string? formaViolencia, string? statusFormulario)
    {
        equipe = equipe?.Trim().ToUpperInvariant() ?? "";
        resultado = resultado?.Trim().ToUpperInvariant() ?? "";
        cidade = cidade?.Trim() ?? "";
        bpm = bpm?.Trim() ?? "";
        acionamento = acionamento?.Trim() ?? "";
        formaViolencia = formaViolencia?.Trim() ?? "";
        statusFormulario = statusFormulario?.Trim().ToUpperInvariant() ?? "";
        var filters = new List<string> { "intervention_code<>''" };
        var values = new List<object?>();
        if (dataInicial.HasValue) { filters.Add("data_ocorrencia>=?"); values.Add(dataInicial.Value.ToString("yyyy-MM-dd")); }
        if (dataFinal.HasValue) { filters.Add("data_ocorrencia<=?"); values.Add(dataFinal.Value.ToString("yyyy-MM-dd")); }
        if (equipe.Length > 0) { filters.Add("UPPER(equipe_pendente) LIKE ?"); values.Add($"%{equipe}%"); }
        if (FormCatalogs.Intervencoes.ContainsKey(resultado)) { filters.Add("intervention_code=?"); values.Add(resultado); }
        if (cidade.Length > 0) { filters.Add("cidade=?"); values.Add(cidade); }
        if (bpm.Length > 0) { filters.Add("bpm LIKE ?"); values.Add($"%{bpm}%"); }
        if (acionamento.Length > 0) { filters.Add("acionamento=?"); values.Add(acionamento); }
        if (formaViolencia.Length > 0) { filters.Add("forma_violencia LIKE ?"); values.Add($"%{formaViolencia}%"); }
        if (statusFormulario is "SIM" or "PENDENTE" or "NÃO") { filters.Add("intervention_form_status=?"); values.Add(statusFormulario); }
        using var db = database.Open();
        var rows = db.Query($"SELECT * FROM occurrences WHERE {string.Join(" AND ", filters)} ORDER BY intervention_at DESC,data_ocorrencia DESC,hora_ocorrencia DESC;", values.ToArray()).ToList();
        var reversed = rows.Count(row => S(row,"intervention_code") == "REV");
        var notReversed = rows.Count(row => S(row,"intervention_code") == "NREV");
        var checkedByCopom = rows.Count(row => S(row,"intervention_code") == "AVER_COPOM");
        var rate = InterventionMetrics.ReversalRate(reversed, notReversed);
        var completed = rows.Count(row => S(row,"intervention_status") == "CONCLUÍDA");
        var fullPending = rows.Count(row => (S(row,"intervention_code") is "REV" or "NREV") &&
            S(row,"intervention_form_status") != "SIM");
        var checkPending = rows.Count(row => S(row,"intervention_code") == "AVER_COPOM" &&
            (S(row,"intervention_form_status") != "SIM" || string.IsNullOrWhiteSpace(S(row,"intervention_observation"))));
        return new InterventionDashboardViewModel(rows.Count, completed, rows.Count - completed,
            reversed, notReversed, checkedByCopom, rate, fullPending + checkPending, fullPending, checkPending,
            dataInicial?.ToString("yyyy-MM-dd") ?? "", dataFinal?.ToString("yyyy-MM-dd") ?? "", equipe,
            resultado, cidade, bpm, acionamento, formaViolencia, statusFormulario,
            Group(rows,"cidade",10,"Não informada"), Group(rows,"bpm",10,"Não informado"),
            Group(rows,"acionamento",10,"Não informado"), Group(rows,"intervention_form_status",10,"Não informado"),
            MapRows(rows.Take(20)));
    }

    public OccurrencePageViewModel GetPage(string? search, string? status, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        search = search?.Trim() ?? "";
        status = status?.Trim() ?? "";
        var filters = new List<string> { "1=1" };
        var values = new List<object?>();
        if (search.Length > 0)
        {
            filters.Add("(numero_ocorrencia LIKE ? OR cidade LIKE ? OR bpm LIKE ? OR mesa LIKE ? OR viatura_comandante LIKE ? OR numero_ocorrencia_duplicada LIKE ? OR numero_ocorrencia_duplicada_2 LIKE ? OR observacao LIKE ? OR intervention_observation LIKE ? OR intervention_responsible LIKE ?)");
            var term = $"%{search}%";
            values.AddRange([term, term, term, term, term, term, term, term, term, term]);
        }
        if (status.Length > 0)
        {
            if (FormCatalogs.Intervencoes.ContainsKey(status)) filters.Add("intervention_code=?");
            else filters.Add("status=?");
            values.Add(status);
        }
        var where = string.Join(" AND ", filters);
        using var db = database.Open();
        var total = Convert.ToInt32(db.Scalar($"SELECT COUNT(*) FROM occurrences WHERE {where};", values.ToArray()) ?? 0);
        var queryValues = values.Concat([(object?)pageSize, (page - 1) * pageSize]).ToArray();
        var items = MapRows(db.Query($"SELECT * FROM occurrences WHERE {where} ORDER BY data_ocorrencia DESC,hora_ocorrencia DESC LIMIT ? OFFSET ?;", queryValues));
        return new OccurrencePageViewModel(items, search, status, page, pageSize, total);
    }

    public OccurrenceEditViewModel? GetEdit(string id)
    {
        using var db = database.Open();
        var row = db.Query("SELECT * FROM occurrences WHERE id=?;", id).SingleOrDefault();
        if (row is null) return null;
        return new OccurrenceEditViewModel
        {
            Id = S(row, "id"), Acionamento = S(row, "acionamento"), FormaViolencia = S(row, "forma_violencia"),
            NumeroOcorrencia = S(row, "numero_ocorrencia"),
            DataOcorrencia = DateTime.TryParse(S(row, "data_ocorrencia"), out var date) ? date : DateTime.Today,
            HoraOcorrencia = TimeSpan.TryParse(S(row, "hora_ocorrencia"), out var time) ? time : TimeSpan.Zero,
            Bpm = S(row, "bpm"), Mesa = S(row, "mesa"), Cidade = S(row, "cidade"),
            ViaturaComandante = S(row, "viatura_comandante"), OrigemEncaminhamento = S(row, "origem_encaminhamento"),
            NumeroOcorrenciaDuplicada = S(row, "numero_ocorrencia_duplicada"),
            NumeroOcorrenciaDuplicada2 = S(row, "numero_ocorrencia_duplicada_2"), Observacao = S(row, "observacao"),
            EquipePendente = S(row, "equipe_pendente")
        };
    }

    public string SaveOccurrence(OccurrenceEditViewModel model, string username)
    {
        var id = string.IsNullOrWhiteSpace(model.Id) ? Guid.NewGuid().ToString() : model.Id;
        var now = DateTimeOffset.Now.ToString("O");
        using var db = database.Open();
        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            if (string.IsNullOrWhiteSpace(model.Id))
            {
                db.Execute("""
                    INSERT INTO occurrences(id,acionamento,forma_violencia,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,
                    bpm,mesa,cidade,viatura_comandante,origem_encaminhamento,numero_ocorrencia_duplicada,
                    numero_ocorrencia_duplicada_2,observacao,equipe_pendente,status,created_at,updated_at)
                    VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?);
                    """, id, model.Acionamento.Trim(), model.FormaViolencia.Trim(), model.NumeroOcorrencia.Trim(),
                    model.DataOcorrencia.ToString("yyyy-MM-dd"), model.HoraOcorrencia.ToString(@"hh\:mm"), model.Bpm.Trim(),
                    model.Mesa.Trim(), model.Cidade.Trim(), model.ViaturaComandante.Trim(), model.OrigemEncaminhamento.Trim(),
                    model.NumeroOcorrenciaDuplicada.Trim(), model.NumeroOcorrenciaDuplicada2.Trim(), model.Observacao.Trim(),
                    model.EquipePendente.Trim(), "PENDENTE", now, now);
            }
            else
            {
                db.Execute("""
                    UPDATE occurrences SET acionamento=?,forma_violencia=?,numero_ocorrencia=?,data_ocorrencia=?,hora_ocorrencia=?,
                    bpm=?,mesa=?,cidade=?,viatura_comandante=?,origem_encaminhamento=?,numero_ocorrencia_duplicada=?,
                    numero_ocorrencia_duplicada_2=?,observacao=?,equipe_pendente=?,updated_at=?,row_version=row_version+1 WHERE id=?;
                    """, model.Acionamento.Trim(), model.FormaViolencia.Trim(), model.NumeroOcorrencia.Trim(),
                    model.DataOcorrencia.ToString("yyyy-MM-dd"), model.HoraOcorrencia.ToString(@"hh\:mm"), model.Bpm.Trim(),
                    model.Mesa.Trim(), model.Cidade.Trim(), model.ViaturaComandante.Trim(), model.OrigemEncaminhamento.Trim(),
                    model.NumeroOcorrenciaDuplicada.Trim(), model.NumeroOcorrenciaDuplicada2.Trim(), model.Observacao.Trim(),
                    model.EquipePendente.Trim(), now, id);
            }
            Audit(db, username, string.IsNullOrWhiteSpace(model.Id) ? "CRIAR" : "EDITAR", "Ocorrência", id, model.NumeroOcorrencia);
            db.Execute("COMMIT;");
            return id;
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }
    }

    public DomesticViolenceFormViewModel? GetResultForm(string occurrenceId, string result)
    {
        using var db = database.Open();
        AttachAttendance(db);
        var occurrence = db.Query("SELECT * FROM occurrences WHERE id=?;", occurrenceId).SingleOrDefault();
        if (occurrence is null) return null;
        var form = db.Query("SELECT * FROM attendance.domestic_violence_forms WHERE occurrence_id=?;", occurrenceId).SingleOrDefault();
        if (form is not null)
        {
            return new DomesticViolenceFormViewModel
            {
                OccurrenceId = occurrenceId, InterventionCode = result,
                ResultadoMonitoramento = result == "REV" ? "REVERTIDA" : "NÃO REVERTIDA",
                NomeVitima = S(form,"nome_vitima"), NomeDenunciante = S(form,"nome_denunciante"),
                EnderecoVitima = S(form,"endereco_vitima"), PontoReferencia = S(form,"ponto_referencia"),
                CpfVitima = S(form,"cpf_vitima"), GenitoraVitima = S(form,"genitora_vitima"),
                DataNascimentoVitima = ParseDate(S(form,"data_nascimento_vitima")),
                TipoAmeacaAgressao = S(form,"tipo_ameaca_agressao"), RegistroBo = S(form,"registro_bo"),
                RegiaoAdministrativa = S(form,"regiao_administrativa"), EnderecoDenunciante = S(form,"endereco_denunciante"),
                TelefoneVitima = S(form,"telefone_vitima"), TelefoneVitimaSecundario = S(form,"telefone_vitima_secundario"),
                TelefoneDenunciante = S(form,"telefone_denunciante"), DataHoraOcorrencia = ParseDate(S(form,"data_hora_ocorrencia")),
                NomeAgressor = S(form,"nome_agressor"), EnderecoAgressor = S(form,"endereco_agressor"),
                FaixaIdadeAgressor = S(form,"faixa_idade_agressor"),
                EnvolvimentosAgressor = S(form,"envolvimentos_agressor").Split(';', StringSplitOptions.RemoveEmptyEntries).ToList(),
                OutroEnvolvimento = S(form,"outro_envolvimento"), ParentescoAgressorVitima = S(form,"parentesco_agressor_vitima"),
                HistoricoOcorrencia = S(form,"historico_ocorrencia"), ComandanteViatura = S(form,"comandante_viatura"),
                ResponsavelAtendimento = S(form,"responsavel_atendimento"),
                InterventionObservation = S(occurrence,"intervention_observation"),
                NumeroOcorrenciaCad = S(form,"numero_ocorrencia_cad"),
                Desfecho = S(form,"desfecho")
            };
        }
        return new DomesticViolenceFormViewModel
        {
            OccurrenceId = occurrenceId, InterventionCode = result,
            ResultadoMonitoramento = result == "REV" ? "REVERTIDA" : "NÃO REVERTIDA",
            NumeroOcorrenciaCad = S(occurrence,"numero_ocorrencia"), RegiaoAdministrativa = S(occurrence,"cidade"),
            ComandanteViatura = S(occurrence,"viatura_comandante"),
            DataHoraOcorrencia = ParseDate($"{S(occurrence,"data_ocorrencia")} {S(occurrence,"hora_ocorrencia")}")
        };
    }

    public void SaveResult(DomesticViolenceFormViewModel model, string username)
    {
        if (model.InterventionCode is not ("REV" or "NREV"))
            throw new InvalidOperationException("Resultado de monitoramento inválido.");
        model.ResultadoMonitoramento = model.InterventionCode == "REV" ? "REVERTIDA" : "NÃO REVERTIDA";
        var now = DateTimeOffset.Now.ToString("O");
        using var db = database.Open();
        AttachAttendance(db);
        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            var existing = db.Query("""
                SELECT intervention_status,intervention_code,archived_at
                FROM occurrences WHERE id=?;
                """, model.OccurrenceId).SingleOrDefault();
            if (existing is null)
                throw new InvalidOperationException("Ocorrência não localizada.");
            if (!string.IsNullOrWhiteSpace(S(existing,"archived_at")))
                throw new InvalidOperationException("A ocorrência está arquivada e não pode ser alterada.");
            if (S(existing,"intervention_status") == "CONCLUÍDA")
                throw new InvalidOperationException(
                    "Esta intervenção já foi concluída. A alteração exige uma retificação específica por supervisor.");
            if (!string.Equals(S(existing,"intervention_code"), model.InterventionCode, StringComparison.Ordinal))
                throw new InvalidOperationException("O tipo de intervenção não corresponde à intervenção iniciada.");
            db.Execute("""
                UPDATE occurrences SET resultado_monitoramento=?,intervention_code=?,intervention_status='CONCLUÍDA',
                intervention_form_status='SIM',
                intervention_at=CASE WHEN intervention_at='' THEN ? ELSE intervention_at END,
                intervention_responsible=?,intervention_observation=?,updated_at=?,
                row_version=row_version+1 WHERE id=?;
                """, model.ResultadoMonitoramento, model.InterventionCode, now, username,
                model.InterventionObservation.Trim(), now, model.OccurrenceId);

            var values = new object?[]
            {
                Guid.NewGuid().ToString(), model.OccurrenceId, model.ResultadoMonitoramento, now,
                model.NomeVitima.Trim(), model.EnderecoVitima.Trim(), model.TelefoneVitima.Trim(),
                model.DataHoraOcorrencia?.ToString("O") ?? "", model.NomeAgressor.Trim(), model.EnderecoAgressor.Trim(),
                model.HistoricoOcorrencia.Trim(), model.ComandanteViatura.Trim(), model.Desfecho.Trim(),
                model.NomeDenunciante.Trim(), model.EnderecoDenunciante.Trim(), model.TelefoneDenunciante.Trim(),
                model.ResponsavelAtendimento.Trim(), model.ParentescoAgressorVitima.Trim(), model.RegiaoAdministrativa.Trim(),
                model.TipoAmeacaAgressao.Trim(), string.Join(';', model.EnvolvimentosAgressor), model.FaixaIdadeAgressor.Trim(),
                model.RegistroBo.Trim(), model.CpfVitima.Trim(), model.NumeroOcorrenciaCad.Trim(),
                model.DataNascimentoVitima?.ToString("yyyy-MM-dd") ?? "", model.TelefoneVitimaSecundario.Trim(),
                model.PontoReferencia.Trim(), model.GenitoraVitima.Trim(), model.OutroEnvolvimento.Trim(), 0, now, now
            };
            db.Execute("""
                INSERT INTO attendance.domestic_violence_forms(id,occurrence_id,resultado_monitoramento,carimbo_data_hora,
                nome_vitima,endereco_vitima,telefone_vitima,data_hora_ocorrencia,nome_agressor,endereco_agressor,
                historico_ocorrencia,comandante_viatura,desfecho,nome_denunciante,endereco_denunciante,
                telefone_denunciante,responsavel_atendimento,parentesco_agressor_vitima,regiao_administrativa,
                tipo_ameaca_agressao,envolvimentos_agressor,faixa_idade_agressor,registro_bo,cpf_vitima,
                numero_ocorrencia_cad,data_nascimento_vitima,telefone_vitima_secundario,ponto_referencia,
                genitora_vitima,outro_envolvimento,legacy_incomplete,created_at,updated_at)
                VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)
                ON CONFLICT(occurrence_id) DO UPDATE SET
                resultado_monitoramento=excluded.resultado_monitoramento,carimbo_data_hora=excluded.carimbo_data_hora,
                nome_vitima=excluded.nome_vitima,endereco_vitima=excluded.endereco_vitima,telefone_vitima=excluded.telefone_vitima,
                data_hora_ocorrencia=excluded.data_hora_ocorrencia,nome_agressor=excluded.nome_agressor,
                endereco_agressor=excluded.endereco_agressor,historico_ocorrencia=excluded.historico_ocorrencia,
                comandante_viatura=excluded.comandante_viatura,desfecho=excluded.desfecho,nome_denunciante=excluded.nome_denunciante,
                endereco_denunciante=excluded.endereco_denunciante,telefone_denunciante=excluded.telefone_denunciante,
                responsavel_atendimento=excluded.responsavel_atendimento,parentesco_agressor_vitima=excluded.parentesco_agressor_vitima,
                regiao_administrativa=excluded.regiao_administrativa,tipo_ameaca_agressao=excluded.tipo_ameaca_agressao,
                envolvimentos_agressor=excluded.envolvimentos_agressor,faixa_idade_agressor=excluded.faixa_idade_agressor,
                registro_bo=excluded.registro_bo,cpf_vitima=excluded.cpf_vitima,numero_ocorrencia_cad=excluded.numero_ocorrencia_cad,
                data_nascimento_vitima=excluded.data_nascimento_vitima,telefone_vitima_secundario=excluded.telefone_vitima_secundario,
                ponto_referencia=excluded.ponto_referencia,genitora_vitima=excluded.genitora_vitima,
                outro_envolvimento=excluded.outro_envolvimento,legacy_incomplete=0,updated_at=excluded.updated_at;
                """, values);
            Audit(db, username, "REGISTRAR RESULTADO", "Ocorrência", model.OccurrenceId, model.ResultadoMonitoramento);
            db.Execute("COMMIT;");
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }
    }

    public void StartIntervention(StartInterventionInput input, string username)
    {
        if (!FormCatalogs.Intervencoes.ContainsKey(input.InterventionCode))
            throw new InvalidOperationException("Selecione o resultado da intervenção: Revertida, Não Revertida ou Averiguado pelo COPOM Mulher.");
        using var db = database.Open();
        var occurrence = db.Query("""
            SELECT intervention_status,intervention_form_status,archived_at
            FROM occurrences WHERE id=?;
            """, input.OccurrenceId).SingleOrDefault();
        if (occurrence is null)
            throw new InvalidOperationException("Ocorrência não localizada.");
        if (!string.IsNullOrWhiteSpace(S(occurrence,"archived_at")))
            throw new InvalidOperationException("A ocorrência está arquivada e não pode receber nova intervenção.");
        if (S(occurrence,"intervention_status") == "CONCLUÍDA" ||
            S(occurrence,"intervention_form_status") == "SIM")
            throw new InvalidOperationException(
                "Esta intervenção já foi concluída. A alteração exige uma retificação específica por supervisor.");
        var now = DateTimeOffset.Now.ToString("O");
        var result = input.InterventionCode switch { "REV" => "REVERTIDA", "NREV" => "NÃO REVERTIDA", _ => "AVERIGUADO PELO COPOM MULHER" };
        db.Execute("""
            UPDATE occurrences SET intervention_code=?,intervention_status='INICIADA',
            intervention_form_status='PENDENTE',intervention_at=?,
            intervention_responsible=?,resultado_monitoramento=?,updated_at=?,row_version=row_version+1 WHERE id=?;
            """, input.InterventionCode, now, username, result, now, input.OccurrenceId);
    }

    public AveriguadoInterventionViewModel? GetAveriguadoForm(string occurrenceId)
    {
        using var db = database.Open();
        var row = db.Query("SELECT * FROM occurrences WHERE id=?;", occurrenceId).SingleOrDefault();
        if (row is null) return null;
        return new AveriguadoInterventionViewModel
        {
            OccurrenceId = occurrenceId, NumeroOcorrencia = S(row,"numero_ocorrencia"),
            DataHora = $"{S(row,"data_ocorrencia")} {S(row,"hora_ocorrencia")}", Cidade = S(row,"cidade"),
            Viatura = S(row,"viatura_comandante"), FormaViolencia = S(row,"forma_violencia"),
            Equipe = S(row,"equipe_pendente"), InterventionObservation = S(row,"intervention_observation")
        };
    }

    public void SaveAveriguado(AveriguadoInterventionViewModel model, string username)
    {
        var now = DateTimeOffset.Now.ToString("O");
        using var db = database.Open();
        AttachAttendance(db);
        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            var occurrence = db.Query("SELECT * FROM occurrences WHERE id=?;", model.OccurrenceId).SingleOrDefault();
            if (occurrence is null) throw new InvalidOperationException("A ocorrência não foi localizada.");
            db.Execute("""
                UPDATE occurrences SET intervention_code='AVER_COPOM',intervention_status='CONCLUÍDA',
                intervention_form_status='SIM',
                intervention_at=CASE WHEN intervention_at='' THEN ? ELSE intervention_at END,
                intervention_responsible=?,intervention_observation=?,resultado_monitoramento='AVERIGUADO PELO COPOM MULHER',
                updated_at=?,row_version=row_version+1
                WHERE id=? AND intervention_code='AVER_COPOM'
                  AND intervention_status<>'CONCLUÍDA' AND archived_at='';
                """, now, username, model.InterventionObservation.Trim(), now, model.OccurrenceId);
            if (Convert.ToInt32(db.Scalar("SELECT changes();") ?? 0) == 0)
                throw new InvalidOperationException("A ocorrência está arquivada ou a intervenção já foi concluída.");
            db.Execute("""
                INSERT INTO attendance.domestic_violence_forms(
                    id,occurrence_id,resultado_monitoramento,carimbo_data_hora,historico_ocorrencia,
                    comandante_viatura,responsavel_atendimento,regiao_administrativa,numero_ocorrencia_cad,
                    created_at,updated_at)
                VALUES(?,?,?,?,?,?,?,?,?,?,?)
                ON CONFLICT(occurrence_id) DO UPDATE SET
                    resultado_monitoramento=excluded.resultado_monitoramento,
                    carimbo_data_hora=excluded.carimbo_data_hora,
                    historico_ocorrencia=excluded.historico_ocorrencia,
                    responsavel_atendimento=excluded.responsavel_atendimento,
                    updated_at=excluded.updated_at;
                """, Guid.NewGuid().ToString(), model.OccurrenceId, "AVERIGUADO PELO COPOM MULHER", now,
                model.InterventionObservation.Trim(), S(occurrence, "viatura_comandante"), username,
                S(occurrence, "cidade"), S(occurrence, "numero_ocorrencia"), now, now);
            db.Execute("COMMIT;");
        }
        catch
        {
            db.Execute("ROLLBACK;");
            throw;
        }
    }

    private static void Audit(SqliteConnectionLite db, string username, string action, string entity, string entityId, string summary) =>
        db.Execute("INSERT INTO audit_logs(id,username,action,entity,entity_id,summary,created_at) VALUES(?,?,?,?,?,?,?);",
            Guid.NewGuid().ToString(), username, action, entity, entityId, summary, DateTimeOffset.Now.ToString("O"));

    private void AttachAttendance(SqliteConnectionLite db) =>
        db.Execute("ATTACH DATABASE ? AS attendance;", attendanceDatabase.Path);

    private static List<OccurrenceListItem> MapRows(IEnumerable<Dictionary<string, object?>> rows) => rows.Select(row =>
        new OccurrenceListItem(S(row,"id"), S(row,"acionamento"), S(row,"forma_violencia"), S(row,"numero_ocorrencia"),
            S(row,"data_ocorrencia"), S(row,"hora_ocorrencia"), S(row,"bpm"), S(row,"mesa"), S(row,"cidade"),
            S(row,"viatura_comandante"), S(row,"origem_encaminhamento"),
            S(row,"intervention_code"), S(row,"intervention_status"), S(row,"intervention_form_status"), S(row,"intervention_at"),
            S(row,"intervention_responsible"), S(row,"intervention_observation"),
            S(row,"numero_ocorrencia_duplicada"), S(row,"numero_ocorrencia_duplicada_2"),
            S(row,"observacao"), S(row,"equipe_pendente"),
            S(row,"status"), S(row,"resultado_monitoramento"),
            S(row,"carimbo_fechamento"), S(row,"updated_at"))).ToList();

    private static string S(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToString(row.GetValueOrDefault(key)) ?? "";
    private static DateTime? ParseDate(string value) => DateTime.TryParse(value, out var result) ? result : null;
    private static bool IsPending(string status) => string.IsNullOrWhiteSpace(status) || status == "PENDENTE" || status.Contains("ANDAMENTO");
    private static bool TryOccurrenceDate(IReadOnlyDictionary<string, object?> row, out DateTime date) =>
        DateTime.TryParse($"{S(row,"data_ocorrencia")} {S(row,"hora_ocorrencia")}", out date);
    private static List<CityDashboardItem> Group(IEnumerable<Dictionary<string, object?>> rows, string field, int take, string fallback) =>
        rows.GroupBy(row => string.IsNullOrWhiteSpace(S(row,field)) ? fallback : S(row,field).Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new CityDashboardItem(group.Key, group.Count())).OrderByDescending(item => item.Total).Take(take).ToList();

    private static string IdentifyAgency(string origin, string outcome)
    {
        if (origin.Contains("DMPP")) return "DMPP";
        if (origin.Contains("CIME")) return "CIME";
        if (origin.Contains("CEPOL")) return "CEPOL";
        if (origin.Contains("VIVA FLOR") || outcome.Contains("VIVA-FLOR") || outcome.Contains("VIVA FLOR")) return "VIVA FLOR";
        return "COPOM 190";
    }

    private static void CountOutcome(string value, AgencyCounter counter, bool isVivaFlor)
    {
        counter.Completed++;
        switch (OperationalOutcomeClassifier.Classify(value, isVivaFlor))
        {
            case OperationalOutcomeKind.Delegacia: counter.Delegacia++; break;
            case OperationalOutcomeKind.FinalizadaVtr: counter.FinalizadaVtr++; break;
            case OperationalOutcomeKind.NaoLocalizada: counter.NaoLocalizadas++; break;
            case OperationalOutcomeKind.NaoHouveViolencia: counter.NaoHouveViolencia++; break;
            case OperationalOutcomeKind.Duplicada: counter.Duplicadas++; break;
            case OperationalOutcomeKind.SemRecurso: counter.SemRecurso++; break;
            case OperationalOutcomeKind.Cancelada: counter.Canceladas++; break;
            case OperationalOutcomeKind.EnderecoIncorreto: counter.EnderecoIncorreto++; break;
            case OperationalOutcomeKind.NaoCabivel: counter.NaoCabivel++; break;
            case OperationalOutcomeKind.VivaFlorTeste: counter.Tests++; break;
            default: counter.NaoClassificado++; break;
        }
    }

    private sealed class AgencyCounter
    {
        public int Total, Completed, Pendentes, Delegacia, FinalizadaVtr, NaoLocalizadas,
            NaoHouveViolencia, Duplicadas, SemRecurso, Canceladas, EnderecoIncorreto,
            NaoCabivel, NaoClassificado, Tests;
        public AgencyDashboardItem ToViewModel(string name) => new(name, Total, Pendentes, Delegacia,
            FinalizadaVtr, NaoLocalizadas, NaoHouveViolencia, Duplicadas, SemRecurso,
            Canceladas, EnderecoIncorreto, NaoCabivel, NaoClassificado, Tests);
    }
}
