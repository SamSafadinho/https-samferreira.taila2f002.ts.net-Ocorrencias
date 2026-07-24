using CopomMulher.Web.Services;

namespace CopomMulher.Web.Infrastructure;

public sealed class DatabaseInitializer(
    MonitoringDatabase monitoringDatabase,
    AttendanceDatabase attendanceDatabase,
    IConfiguration configuration)
{
    public void Initialize()
    {
        using var db = monitoringDatabase.Open();
        db.Execute("PRAGMA journal_mode=WAL;");
        db.Execute("PRAGMA foreign_keys=ON;");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                display_name TEXT NOT NULL,
                password_hash TEXT NOT NULL,
                role TEXT NOT NULL,
                active INTEGER NOT NULL DEFAULT 1,
                must_change_password INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL
            );
            """);
        var hadPasswordChangeColumn = db.Query("PRAGMA table_info(users);")
            .Any(row => string.Equals(Convert.ToString(row.GetValueOrDefault("name")), "must_change_password",
                StringComparison.OrdinalIgnoreCase));
        EnsureColumn(db, "users", "must_change_password", "INTEGER NOT NULL DEFAULT 0");
        if (!hadPasswordChangeColumn)
            db.Execute("UPDATE users SET must_change_password=1;");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS occurrences (
                id TEXT PRIMARY KEY,
                acionamento TEXT NOT NULL,
                forma_violencia TEXT NOT NULL,
                numero_ocorrencia TEXT NOT NULL,
                data_ocorrencia TEXT NOT NULL,
                hora_ocorrencia TEXT NOT NULL,
                bpm TEXT NOT NULL DEFAULT '',
                mesa TEXT NOT NULL DEFAULT '',
                cidade TEXT NOT NULL DEFAULT '',
                viatura_comandante TEXT NOT NULL DEFAULT '',
                origem_encaminhamento TEXT NOT NULL DEFAULT '',
                intervention_code TEXT NOT NULL DEFAULT '',
                intervention_status TEXT NOT NULL DEFAULT '',
                intervention_form_status TEXT NOT NULL DEFAULT '',
                intervention_at TEXT NOT NULL DEFAULT '',
                intervention_responsible TEXT NOT NULL DEFAULT '',
                intervention_observation TEXT NOT NULL DEFAULT '',
                numero_ocorrencia_duplicada TEXT NOT NULL DEFAULT '',
                numero_ocorrencia_duplicada_2 TEXT NOT NULL DEFAULT '',
                observacao TEXT NOT NULL DEFAULT '',
                equipe_pendente TEXT NOT NULL DEFAULT '',
                carimbo_fechamento TEXT NOT NULL DEFAULT '',
                resultado_monitoramento TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL DEFAULT 'PENDENTE',
                archive_status TEXT NOT NULL DEFAULT '',
                archived_at TEXT NOT NULL DEFAULT '',
                archived_by TEXT NOT NULL DEFAULT '',
                report_id TEXT NOT NULL DEFAULT '',
                import_batch_id TEXT NOT NULL DEFAULT '',
                source_sheet TEXT NOT NULL DEFAULT '',
                source_row INTEGER,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                row_version INTEGER NOT NULL DEFAULT 1
            );
            """);
        EnsureColumn(db, "occurrences", "numero_ocorrencia_duplicada_2", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_code", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_status", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_form_status", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_at", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_responsible", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "intervention_observation", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "archive_status", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "archived_at", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "archived_by", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "report_id", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "import_batch_id", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "source_sheet", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(db, "occurrences", "source_row", "INTEGER");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_occurrences_number ON occurrences(numero_ocorrencia);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_occurrences_status ON occurrences(status);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_occurrences_date ON occurrences(data_ocorrencia);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_occurrences_intervention ON occurrences(intervention_code);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_occurrences_archive ON occurrences(archived_at,report_id);");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS import_batches (
                id TEXT PRIMARY KEY,
                file_name TEXT NOT NULL,
                file_hash TEXT NOT NULL UNIQUE,
                description TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL,
                rows_read INTEGER NOT NULL DEFAULT 0,
                rows_imported INTEGER NOT NULL DEFAULT 0,
                rows_skipped INTEGER NOT NULL DEFAULT 0,
                rows_errors INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL,
                completed_at TEXT
            );
            """);
        InitializeAttendance();
        db.Execute("ATTACH DATABASE ? AS attendance;", attendanceDatabase.Path);
        MigrateInterventions(db);
        db.Execute("DETACH DATABASE attendance;");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS report_runs (
                id TEXT PRIMARY KEY,
                equipe TEXT NOT NULL,
                integrantes TEXT NOT NULL,
                inicio TEXT NOT NULL,
                fim TEXT NOT NULL,
                concluidas INTEGER NOT NULL,
                pendentes INTEGER NOT NULL,
                volumetria INTEGER NOT NULL,
                alteracoes_servico TEXT NOT NULL DEFAULT '',
                texto_completo TEXT NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            """);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS report_items (
                report_id TEXT NOT NULL,
                occurrence_id TEXT NOT NULL UNIQUE,
                status_fechamento TEXT NOT NULL,
                PRIMARY KEY(report_id, occurrence_id),
                FOREIGN KEY(report_id) REFERENCES report_runs(id),
                FOREIGN KEY(occurrence_id) REFERENCES occurrences(id)
            );
            """);
        db.Execute("CREATE UNIQUE INDEX IF NOT EXISTS ux_report_items_occurrence ON report_items(occurrence_id);");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS current_shifts (
                id TEXT PRIMARY KEY,
                equipe TEXT NOT NULL,
                integrantes TEXT NOT NULL,
                inicio_turno TEXT NOT NULL,
                usuario_abertura TEXT NOT NULL,
                status TEXT NOT NULL,
                encerrado_at TEXT NOT NULL DEFAULT '',
                report_id TEXT NOT NULL DEFAULT ''
            );
            """);
        db.Execute("CREATE UNIQUE INDEX IF NOT EXISTS ux_current_shift_open ON current_shifts(status) WHERE status='ABERTO';");
        MigrateArchives(db);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS audit_logs (
                id TEXT PRIMARY KEY,
                username TEXT NOT NULL,
                action TEXT NOT NULL,
                entity TEXT NOT NULL,
                entity_id TEXT NOT NULL,
                summary TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            """);

        MigrateLegacyUsers(db);
        SeedAdmin(db);
    }

    private void InitializeAttendance()
    {
        using var db = attendanceDatabase.Open();
        db.Execute("PRAGMA journal_mode=WAL;");
        db.Execute("PRAGMA foreign_keys=ON;");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS import_batches (
                id TEXT PRIMARY KEY,
                file_name TEXT NOT NULL,
                file_hash TEXT NOT NULL UNIQUE,
                description TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL,
                rows_read INTEGER NOT NULL DEFAULT 0,
                rows_imported INTEGER NOT NULL DEFAULT 0,
                rows_skipped INTEGER NOT NULL DEFAULT 0,
                rows_errors INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL,
                completed_at TEXT
            );
            """);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS domestic_violence_forms (
                id TEXT PRIMARY KEY,
                occurrence_id TEXT NOT NULL UNIQUE,
                resultado_monitoramento TEXT NOT NULL,
                carimbo_data_hora TEXT NOT NULL,
                nome_vitima TEXT NOT NULL DEFAULT '', endereco_vitima TEXT NOT NULL DEFAULT '',
                telefone_vitima TEXT NOT NULL DEFAULT '', data_hora_ocorrencia TEXT NOT NULL DEFAULT '',
                nome_agressor TEXT NOT NULL DEFAULT '', endereco_agressor TEXT NOT NULL DEFAULT '',
                historico_ocorrencia TEXT NOT NULL DEFAULT '', comandante_viatura TEXT NOT NULL DEFAULT '',
                desfecho TEXT NOT NULL DEFAULT '', nome_denunciante TEXT NOT NULL DEFAULT '',
                endereco_denunciante TEXT NOT NULL DEFAULT '', telefone_denunciante TEXT NOT NULL DEFAULT '',
                responsavel_atendimento TEXT NOT NULL DEFAULT '', parentesco_agressor_vitima TEXT NOT NULL DEFAULT '',
                regiao_administrativa TEXT NOT NULL DEFAULT '', tipo_ameaca_agressao TEXT NOT NULL DEFAULT '',
                envolvimentos_agressor TEXT NOT NULL DEFAULT '', faixa_idade_agressor TEXT NOT NULL DEFAULT '',
                registro_bo TEXT NOT NULL DEFAULT '', cpf_vitima TEXT NOT NULL DEFAULT '',
                numero_ocorrencia_cad TEXT NOT NULL DEFAULT '', data_nascimento_vitima TEXT NOT NULL DEFAULT '',
                telefone_vitima_secundario TEXT NOT NULL DEFAULT '', ponto_referencia TEXT NOT NULL DEFAULT '',
                genitora_vitima TEXT NOT NULL DEFAULT '', outro_envolvimento TEXT NOT NULL DEFAULT '',
                import_batch_id TEXT, source_row INTEGER, legacy_incomplete INTEGER NOT NULL DEFAULT 0,
                created_at TEXT NOT NULL, updated_at TEXT NOT NULL,
                FOREIGN KEY(import_batch_id) REFERENCES import_batches(id)
            );
            """);
        db.Execute("CREATE INDEX IF NOT EXISTS ix_forms_number ON domestic_violence_forms(numero_ocorrencia_cad);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_forms_result ON domestic_violence_forms(resultado_monitoramento);");
        db.Execute("CREATE INDEX IF NOT EXISTS ix_forms_timestamp ON domestic_violence_forms(carimbo_data_hora);");
    }

    private static void EnsureColumn(SqliteConnectionLite db, string table, string column, string definition)
    {
        var exists = db.Query($"PRAGMA table_info({table});")
            .Any(row => string.Equals(Convert.ToString(row.GetValueOrDefault("name")), column, StringComparison.OrdinalIgnoreCase));
        if (!exists) db.Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
    }

    private static void MigrateInterventions(SqliteConnectionLite db)
    {
        db.Execute("""
            UPDATE occurrences SET intervention_code=CASE
                WHEN UPPER(resultado_monitoramento) IN ('NÃO REVERTIDA','NAO REVERTIDA') THEN 'NREV'
                WHEN UPPER(resultado_monitoramento)='REVERTIDA' THEN 'REV'
                WHEN UPPER(resultado_monitoramento) LIKE '%AVERIGUADO%COPOM%' THEN 'AVER_COPOM'
                ELSE intervention_code END
            WHERE intervention_code='';
            """);
        db.Execute("""
            UPDATE occurrences SET intervention_form_status=CASE
                WHEN EXISTS(SELECT 1 FROM attendance.domestic_violence_forms f WHERE f.occurrence_id=occurrences.id) THEN 'SIM'
                WHEN intervention_code<>'' THEN 'PENDENTE' ELSE intervention_form_status END
            WHERE intervention_form_status='';
            """);
        db.Execute("""
            UPDATE occurrences SET intervention_status=CASE
                WHEN intervention_form_status='SIM' THEN 'CONCLUÍDA'
                WHEN intervention_code<>'' THEN 'PENDENTE'
                ELSE intervention_status END
            WHERE intervention_status='';
            """);
        db.Execute("""
            UPDATE occurrences SET
                intervention_at=COALESCE((SELECT f.carimbo_data_hora FROM attendance.domestic_violence_forms f WHERE f.occurrence_id=occurrences.id),'')
            WHERE intervention_code<>'' AND intervention_at='';
            """);
        db.Execute("""
            UPDATE occurrences SET
                intervention_responsible=COALESCE((SELECT f.responsavel_atendimento FROM attendance.domestic_violence_forms f WHERE f.occurrence_id=occurrences.id),'')
            WHERE intervention_code<>'' AND intervention_responsible='';
            """);
        db.Execute("""
            UPDATE occurrences SET status='PENDENTE'
            WHERE intervention_code<>'' AND UPPER(status) IN ('REVERTIDA','NÃO REVERTIDA','NAO REVERTIDA');
            """);
    }

    private static void MigrateArchives(SqliteConnectionLite db)
    {
        db.Execute("""
            UPDATE occurrences SET
                archive_status='ARQUIVADA',
                archived_at=COALESCE((SELECT rr.created_at FROM report_items ri
                    JOIN report_runs rr ON rr.id=ri.report_id WHERE ri.occurrence_id=occurrences.id LIMIT 1),updated_at),
                archived_by=COALESCE((SELECT rr.created_by FROM report_items ri
                    JOIN report_runs rr ON rr.id=ri.report_id WHERE ri.occurrence_id=occurrences.id LIMIT 1),'MIGRAÇÃO'),
                report_id=COALESCE((SELECT ri.report_id FROM report_items ri
                    WHERE ri.occurrence_id=occurrences.id LIMIT 1),'')
            WHERE EXISTS(SELECT 1 FROM report_items ri WHERE ri.occurrence_id=occurrences.id)
              AND archived_at='';
            """);
    }

    private void SeedAdmin(SqliteConnectionLite db)
    {
        if (Convert.ToInt64(db.Scalar("SELECT COUNT(*) FROM users;") ?? 0) > 0) return;
        var username = configuration["DevelopmentAdmin:UserName"];
        var password = configuration["DevelopmentAdmin:Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException(
                "Não há usuário inicial configurado. Defina DevelopmentAdmin__UserName e DevelopmentAdmin__Password nas variáveis de ambiente.");
        db.Execute("INSERT INTO users(id,username,display_name,password_hash,role,active,must_change_password,created_at) VALUES(?,?,?,?,?,?,?,?);",
            Guid.NewGuid().ToString(), username, "Administrador COPOM", PasswordHasher.Hash(password), "Administrador", 1, 1,
            DateTimeOffset.Now.ToString("O"));
    }

    private void MigrateLegacyUsers(SqliteConnectionLite db)
    {
        if (Convert.ToInt64(db.Scalar("SELECT COUNT(*) FROM users;") ?? 0) > 0) return;
        var legacyPath = configuration["LegacyDatabasePath"];
        if (string.IsNullOrWhiteSpace(legacyPath) || !File.Exists(legacyPath)) return;
        db.Execute("ATTACH DATABASE ? AS legacy;", legacyPath);
        try
        {
            var hasUsers = Convert.ToInt64(db.Scalar(
                "SELECT COUNT(*) FROM legacy.sqlite_master WHERE type='table' AND name='users';") ?? 0) > 0;
            if (!hasUsers) return;
            var hasFlag = db.Query("PRAGMA legacy.table_info(users);")
                .Any(row => string.Equals(Convert.ToString(row.GetValueOrDefault("name")), "must_change_password",
                    StringComparison.OrdinalIgnoreCase));
            var flag = hasFlag ? "must_change_password" : "1";
            db.Execute($"""
                INSERT OR IGNORE INTO users(id,username,display_name,password_hash,role,active,must_change_password,created_at)
                SELECT id,username,display_name,password_hash,role,active,{flag},created_at FROM legacy.users;
                """);
        }
        finally { db.Execute("DETACH DATABASE legacy;"); }
    }

    private static void SeedMonitoringSamples(SqliteConnectionLite db)
    {
        if (Convert.ToInt64(db.Scalar("SELECT COUNT(*) FROM occurrences;") ?? 0) > 0) return;
        var rows = new[]
        {
            new[] { "COPOM 190", "20260722062152-127", "06:21", "BPRural", "12", "Sobradinho", "VTR 4542 - SGT JUBER", "DELEGACIA DE POLÍCIA", "E" },
            new[] { "COPOM 190", "20260722062735-128", "06:27", "2º BPM", "7", "Taguatinga", "VTR 3743 - CB R. CARVALHO", "AVERIGUADO - FINALIZADO PELA VTR", "E" },
            new[] { "COPOM 190", "20260722064327-131", "06:43", "11º BPM", "8", "Samambaia", "VTR 3366 - ST SERGIO PIRES", "AVERIGUADO - NÃO HOUVE VIOLÊNCIA", "E" },
            new[] { "CIME", "20260722071641-3-", "07:51", "20º BPM", "9", "Paranoá", "VTR 4660 SD REBUSTNE", "AVERIGUADO - FINALIZADO PELA VTR", "" },
            new[] { "VIVA FLOR", "20260722084017-158", "08:40", "3º BPM", "2", "Asa Norte", "", "VIVA-FLOR TESTE", "" }
        };
        foreach (var row in rows)
        {
            var now = DateTimeOffset.Now.ToString("O");
            db.Execute("""
                INSERT INTO occurrences(id,acionamento,forma_violencia,numero_ocorrencia,data_ocorrencia,hora_ocorrencia,
                bpm,mesa,cidade,viatura_comandante,origem_encaminhamento,equipe_pendente,status,created_at,updated_at)
                VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?);
                """, Guid.NewGuid().ToString(), row[0], "Violência doméstica geral", row[1], "2026-07-22", row[2],
                row[3], row[4], row[5], row[6], row[7], row[8], "PENDENTE", now, now);
        }
    }
}
