using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class DatabaseService
{
    private readonly string _connectionString;
    private const int CurrentSchemaVersion = 31;

    public DatabaseService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VisaAtlas");
        Directory.CreateDirectory(folder);
        var dbPath = Path.Combine(folder, "visa_atlas.db");
        _connectionString = $"Data Source={dbPath}";
    }

    public string ConnectionString => _connectionString;

    public async Task InitializeAsync()
    {
        using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();

        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS VisaRules (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                OriginCountry TEXT NOT NULL,
                DestCountry TEXT NOT NULL,
                VisaCategory INTEGER NOT NULL,
                Requirement INTEGER NOT NULL,
                MaxDuration INTEGER NOT NULL,
                EntryType INTEGER NOT NULL,
                SponsorType INTEGER NOT NULL,
                Cost REAL NOT NULL,
                PayAtAirport INTEGER NOT NULL,
                ProcessingTime TEXT NOT NULL,
                CancellationReq INTEGER NOT NULL,
                Notes TEXT NOT NULL DEFAULT '',
                LastVerifiedDate TEXT NOT NULL DEFAULT '',
                SourceUrl TEXT NOT NULL DEFAULT '',
                IsUserEdited INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS IX_VisaRules_Origin ON VisaRules(OriginCountry);
            CREATE INDEX IF NOT EXISTS IX_VisaRules_Dest ON VisaRules(DestCountry);

            CREATE TABLE IF NOT EXISTS SavedSearches (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Label TEXT NOT NULL,
                OriginCountry TEXT,
                DestCountry TEXT,
                Category INTEGER,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Persons (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL,
                PassportNumber TEXT NOT NULL DEFAULT '',
                Nationality TEXT NOT NULL DEFAULT '',
                PassportIssued TEXT,
                PassportExpiry TEXT,
                DateOfBirth TEXT,
                Notes TEXT NOT NULL DEFAULT '',
                DocumentVaultPath TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS TravelLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PersonId INTEGER NOT NULL,
                DestinationCountry TEXT NOT NULL,
                EntryDate TEXT NOT NULL,
                ExitDate TEXT,
                VisaType INTEGER NOT NULL DEFAULT 0,
                VisaReference TEXT NOT NULL DEFAULT '',
                Notes TEXT NOT NULL DEFAULT '',
                FOREIGN KEY(PersonId) REFERENCES Persons(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_TravelLogs_Person ON TravelLogs(PersonId);

            CREATE TABLE IF NOT EXISTS ApplicationTrackers (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PersonId INTEGER NOT NULL,
                DestinationCountry TEXT NOT NULL,
                VisaCategory INTEGER NOT NULL,
                Stage INTEGER NOT NULL,
                PlannedTravelDate TEXT,
                AppointmentDate TEXT,
                SubmittedDate TEXT,
                DecisionDate TEXT,
                IssuedDate TEXT,
                VisaExpiryDate TEXT,
                ReferenceNumber TEXT NOT NULL DEFAULT '',
                Notes TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                FOREIGN KEY(PersonId) REFERENCES Persons(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_AppTrackers_Person ON ApplicationTrackers(PersonId);

            CREATE TABLE IF NOT EXISTS ApplicationDocuments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ApplicationId INTEGER NOT NULL,
                FileName TEXT NOT NULL,
                FilePath TEXT NOT NULL,
                DocumentType TEXT NOT NULL DEFAULT '',
                Notes TEXT NOT NULL DEFAULT '',
                AddedAt TEXT NOT NULL,
                FOREIGN KEY(ApplicationId) REFERENCES ApplicationTrackers(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_AppDocs_App ON ApplicationDocuments(ApplicationId);

            CREATE TABLE IF NOT EXISTS Passports (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PersonId INTEGER NOT NULL,
                Country TEXT NOT NULL DEFAULT '',
                Number TEXT NOT NULL DEFAULT '',
                Issued TEXT,
                Expiry TEXT,
                IsPrimary INTEGER NOT NULL DEFAULT 0,
                Notes TEXT NOT NULL DEFAULT '',
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY(PersonId) REFERENCES Persons(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_Passports_Person ON Passports(PersonId);

            CREATE TABLE IF NOT EXISTS PersonDocuments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PersonId INTEGER NOT NULL,
                FileName TEXT NOT NULL,
                FilePath TEXT NOT NULL,
                DocumentType TEXT NOT NULL DEFAULT '',
                Notes TEXT NOT NULL DEFAULT '',
                IsEncrypted INTEGER NOT NULL DEFAULT 0,
                AddedAt TEXT NOT NULL,
                FOREIGN KEY(PersonId) REFERENCES Persons(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_PersonDocs_Person ON PersonDocuments(PersonId);

            CREATE TABLE IF NOT EXISTS MutedAlerts (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AlertKey TEXT NOT NULL UNIQUE,
                MutedUntil TEXT,
                MutedAt TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_MutedAlerts_Key ON MutedAlerts(AlertKey);

            CREATE TABLE IF NOT EXISTS Meta (
                Key TEXT PRIMARY KEY,
                Value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ApplicationHistory (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ApplicationId INTEGER NOT NULL,
                FromStage INTEGER NOT NULL,
                ToStage INTEGER NOT NULL,
                ChangedAt TEXT NOT NULL,
                ChangedBy TEXT NOT NULL DEFAULT '',
                Note TEXT NOT NULL DEFAULT '',
                FOREIGN KEY(ApplicationId) REFERENCES ApplicationTrackers(Id) ON DELETE CASCADE
            );
            CREATE INDEX IF NOT EXISTS IX_AppHistory_App ON ApplicationHistory(ApplicationId);
        """;
        await cmd.ExecuteNonQueryAsync();

        var version = await GetSchemaVersionAsync(conn);
        if (version < CurrentSchemaVersion)
        {
            await EnsureColumnsAsync(conn);
            // v3→v4 reseed introduces LastVerifiedDate/SourceUrl defaults.
            // v6→v7 reseed picks up the expanded Iraq seed entries.
            // v7→v8 reseed picks up MoFA-aligned fees + Note rewrites for Iraq.
            // v9→v10 reseed picks up Greenland destination rows (199 origins).
            // v10→v11 reseed updates Iraq→Bahrain Tourist (corrected USD 24 fee,
            // 5-day processing) and adds Iraq→Bahrain Business e-Visa entry.
            // v11→v12 reseed CLEARS all non-Iraq visa rules. Seed data was
            // reduced to Iraq-only (origin or destination); the rest will be
            // filled in manually via the app's Add Rule dialog.
            // v12→v13 reseed restructures Iraq to the official routes only — three
            // routes per nationality based on VOA-eligibility (Routes A/B/C
            // with $202/$118/$156 fees). Outbound rules dropped.
            // v13→v14 reseed adds Route D — Electronic Ordinary Visa ($159,
            // 60-day stay, company sponsor, 30-32 business days processing) for
            // non-VOA nationalities, covering the Less-Than-90-Days bucket.
            // v14→v15 reseed adds Route E — Electronic Work Visa ($242,
            // 180-day stay, MULTIPLE entries, company sponsor, 30-32 business days,
            // 4:1 Iraqi/Expat quota), covering Less-Than-180-Days bucket.
            // v15→v16 reseed aligns Route C MaxDuration to 30-day bucket and
            // Route D MaxDuration to 90-day bucket per the duration buckets.
            // v16→v17 reseed adds Routes A, B, D, E to VOA-eligible passports
            // (previously had only Route C); UK/USA/EU etc. now get all 5 routes.
            // v17→v18 reseed fixes invalid `EndCustomer` SponsorType values that
            // were silently dropping ~half the JSON rules through enum-parse failure.
            // v18→v28 reseed iterations: bucket-membership filter (Route C duped
            // into both ≤30 and ≤90 buckets), Kurdistan Region rules (199
            // illustrative VOA / pre-approval entries flagged "VERIFY"), CSV
            // Iraq stubs purged. PDF-aligned route names exposed via VisaRule.
            // v29→v30 reseed: Route C ≤90 bucket twin (VisaCategory=Pilgrimage)
            // so it shows for ≤90 day queries — exact bucket-match semantics now.
            // v30→v31 reseed adds United Arab Emirates as a destination (~960 rules)
            // mirroring the Iraq 5-route schema. Route C is the Emirates VOA branch:
            // 14 nations get a 30-day single VOA, 74 get a 90-day multi VOA, Mexico
            // gets a 180-day multi VOA, Indian nationals with qualifying permits get
            // a $63 14-day VOA. Routes A/B/D/E mirror UAE's transit/tourism/work
            // tracks. Long-term residence (Route E) is illustrative — marked VERIFY.
            // All passes preserve user-edited rules (IsUserEdited=1).
            if (version < CurrentSchemaVersion)
                await ReseedAsync(conn);
            await SetSchemaVersionAsync(conn, CurrentSchemaVersion);
        }
    }

    private static async Task EnsureColumnsAsync(SqliteConnection conn)
    {
        var columns = await GetColumnsAsync(conn, "VisaRules");
        if (!columns.Contains("LastVerifiedDate"))
        {
            var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE VisaRules ADD COLUMN LastVerifiedDate TEXT NOT NULL DEFAULT ''";
            await alter.ExecuteNonQueryAsync();
        }
        if (!columns.Contains("SourceUrl"))
        {
            var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE VisaRules ADD COLUMN SourceUrl TEXT NOT NULL DEFAULT ''";
            await alter.ExecuteNonQueryAsync();
        }
        if (!columns.Contains("IsUserEdited"))
        {
            var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE VisaRules ADD COLUMN IsUserEdited INTEGER NOT NULL DEFAULT 0";
            await alter.ExecuteNonQueryAsync();
        }

        // v8 → v9: TravelLogs gains ApplicationTrackerId / EntryPort / ExitPort.
        var tlCols = await GetColumnsAsync(conn, "TravelLogs");
        if (!tlCols.Contains("ApplicationTrackerId"))
            await ExecAsync(conn, "ALTER TABLE TravelLogs ADD COLUMN ApplicationTrackerId INTEGER NULL");
        if (!tlCols.Contains("EntryPort"))
            await ExecAsync(conn, "ALTER TABLE TravelLogs ADD COLUMN EntryPort TEXT NOT NULL DEFAULT ''");
        if (!tlCols.Contains("ExitPort"))
            await ExecAsync(conn, "ALTER TABLE TravelLogs ADD COLUMN ExitPort TEXT NOT NULL DEFAULT ''");

        // v18 → v19: Persons gains the full set of visa-application criteria fields.
        // Existing rows default to empty / null so no migration of data is required.
        var pCols = await GetColumnsAsync(conn, "Persons");
        string[][] personAdds =
        {
            new[] { "Sex",                  "TEXT NOT NULL DEFAULT ''" },
            new[] { "PlaceOfBirth",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "MaritalStatus",        "TEXT NOT NULL DEFAULT ''" },
            new[] { "PassportIssuePlace",   "TEXT NOT NULL DEFAULT ''" },
            new[] { "PassportBlankPages",   "INTEGER NULL" },
            new[] { "EmailAddress",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "PhoneNumber",          "TEXT NOT NULL DEFAULT ''" },
            new[] { "HomeAddress",          "TEXT NOT NULL DEFAULT ''" },
            new[] { "CityOfResidence",      "TEXT NOT NULL DEFAULT ''" },
            new[] { "CountryOfResidence",   "TEXT NOT NULL DEFAULT ''" },
            new[] { "Profession",           "TEXT NOT NULL DEFAULT ''" },
            new[] { "EmployerName",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "SponsorInIraq",        "TEXT NOT NULL DEFAULT ''" },
            new[] { "IntendedVisaCategory", "INTEGER NULL" },
            new[] { "PurposeOfVisit",       "TEXT NOT NULL DEFAULT ''" },
            new[] { "DestinationSite",      "TEXT NOT NULL DEFAULT ''" },
            new[] { "PlannedTravelStart",   "TEXT NULL" },
            new[] { "PlannedDurationDays",  "INTEGER NULL" },
            new[] { "HasIsraeliStamp",      "INTEGER NOT NULL DEFAULT 0" },
            new[] { "TravelingToKurdistan", "INTEGER NOT NULL DEFAULT 0" },
            new[] { "PriorIraqVisa",        "INTEGER NOT NULL DEFAULT 0" },
            new[] { "FatherName",           "TEXT NOT NULL DEFAULT ''" },
            new[] { "MotherName",           "TEXT NOT NULL DEFAULT ''" },
            new[] { "Religion",             "TEXT NOT NULL DEFAULT ''" },
            new[] { "OtherNationalities",   "TEXT NOT NULL DEFAULT ''" },
            new[] { "AddressInIraq",        "TEXT NOT NULL DEFAULT ''" },
            new[] { "InviterName",          "TEXT NOT NULL DEFAULT ''" },
            new[] { "InviterPhone",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "ArrivalPortOfEntry",   "TEXT NOT NULL DEFAULT ''" },
            new[] { "EmergencyContactName", "TEXT NOT NULL DEFAULT ''" },
            new[] { "EmergencyContactPhone","TEXT NOT NULL DEFAULT ''" },
            new[] { "PreviousIraqVisitDates","TEXT NOT NULL DEFAULT ''" },
            new[] { "MeansOfSupport",       "TEXT NOT NULL DEFAULT ''" },
        };
        foreach (var add in personAdds)
        {
            if (!pCols.Contains(add[0]))
                await ExecAsync(conn, $"ALTER TABLE Persons ADD COLUMN {add[0]} {add[1]}");
        }

        // v21 → v22: ApplicationTrackers gains the full Iraq application-process field set.
        var atCols = await GetColumnsAsync(conn, "ApplicationTrackers");
        string[][] appAdds =
        {
            new[] { "RouteLetter",                "TEXT NOT NULL DEFAULT ''" },
            new[] { "ApplicationChannel",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "ApplicationPortalUrl",       "TEXT NOT NULL DEFAULT ''" },
            new[] { "SponsorOnApplication",       "TEXT NOT NULL DEFAULT ''" },
            new[] { "ApprovalLetterNumber",       "TEXT NOT NULL DEFAULT ''" },
            new[] { "ApprovalLetterDate",         "TEXT NULL" },
            new[] { "ApprovalLetterExpiry",       "TEXT NULL" },
            new[] { "ApprovalLetterRequestDate",  "TEXT NULL" },
            new[] { "ApprovalLetterRequestRef",   "TEXT NOT NULL DEFAULT ''" },
            new[] { "DecisionOutcome",            "TEXT NOT NULL DEFAULT ''" },
            new[] { "AppealEligible",             "INTEGER NOT NULL DEFAULT 0" },
            new[] { "AppealDeadline",             "TEXT NULL" },
            new[] { "GovernmentFee",              "REAL NOT NULL DEFAULT 0" },
            new[] { "GovernmentFeePaid",          "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ServiceFee",                 "REAL NOT NULL DEFAULT 0" },
            new[] { "ServiceFeePaid",             "INTEGER NOT NULL DEFAULT 0" },
            new[] { "PaymentReference",           "TEXT NOT NULL DEFAULT ''" },
            new[] { "EntriesGranted",             "TEXT NOT NULL DEFAULT ''" },
            new[] { "StayDaysGranted",            "INTEGER NULL" },
            new[] { "RefusalReason",              "TEXT NOT NULL DEFAULT ''" },
            new[] { "PortOfEntryUsed",            "TEXT NOT NULL DEFAULT ''" },
            new[] { "PostMobRegistrationDone",    "INTEGER NOT NULL DEFAULT 0" },
            new[] { "InCountryExtensionApplied",  "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ExtensionDate",              "TEXT NULL" },
            new[] { "ExitClearanceRequired",      "INTEGER NOT NULL DEFAULT 0" },
            new[] { "DocChecklistStatus",         "TEXT NOT NULL DEFAULT ''" },
            new[] { "ActivityHandsOnWork",        "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ActivityClassroomTraining",  "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ActivityOJT",                "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ActivityProvideTraining",    "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ActivityBusinessMeetings",   "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ActivityTechnicalAdvice",    "INTEGER NOT NULL DEFAULT 0" },
            new[] { "VisaStickerNumber",          "TEXT NOT NULL DEFAULT ''" },
            new[] { "PhotoProvided",              "INTEGER NOT NULL DEFAULT 0" },
            new[] { "PoliceClearanceProvided",    "INTEGER NOT NULL DEFAULT 0" },
            new[] { "MedicalClearanceProvided",   "INTEGER NOT NULL DEFAULT 0" },
            new[] { "InsuranceProvided",          "INTEGER NOT NULL DEFAULT 0" },
            new[] { "ReturnTicketProvided",       "INTEGER NOT NULL DEFAULT 0" },
            new[] { "AccommodationProofProvided", "INTEGER NOT NULL DEFAULT 0" },
            new[] { "FinancialProofProvided",     "INTEGER NOT NULL DEFAULT 0" },
            new[] { "YellowFeverCertProvided",    "INTEGER NOT NULL DEFAULT 0" },
        };
        foreach (var add in appAdds)
        {
            if (!atCols.Contains(add[0]))
                await ExecAsync(conn, $"ALTER TABLE ApplicationTrackers ADD COLUMN {add[0]} {add[1]}");
        }
    }

    private static async Task ExecAsync(SqliteConnection conn, string sql)
    {
        var c = conn.CreateCommand();
        c.CommandText = sql;
        await c.ExecuteNonQueryAsync();
    }

    private static async Task<HashSet<string>> GetColumnsAsync(SqliteConnection conn, string table)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table})";
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) cols.Add(r.GetString(1));
        return cols;
    }

    private static async Task<int> GetSchemaVersionAsync(SqliteConnection conn)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM Meta WHERE Key = 'SchemaVersion'";
        var result = await cmd.ExecuteScalarAsync();
        if (result is string s && int.TryParse(s, out var v)) return v;
        var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM VisaRules";
        var count = (long)(await checkCmd.ExecuteScalarAsync() ?? 0L);
        return count > 0 ? 1 : 0;
    }

    private static async Task SetSchemaVersionAsync(SqliteConnection conn, int version)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO Meta (Key, Value) VALUES ('SchemaVersion', $v)";
        cmd.Parameters.AddWithValue("$v", version.ToString());
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task ReseedAsync(SqliteConnection conn)
    {
        // Wipe non-user-edited rules; rows the user has manually verified survive.
        var clear = conn.CreateCommand();
        clear.CommandText = "DELETE FROM VisaRules WHERE IsUserEdited = 0";
        await clear.ExecuteNonQueryAsync();

        var rules = BuildSeed();

        using var tx = conn.BeginTransaction();

        // For each seed row, skip insertion if a user-edited row at the same
        // (Origin, Dest, Category) exists — keeps the user's override authoritative.
        var lookup = conn.CreateCommand();
        lookup.Transaction = tx;
        lookup.CommandText = """
            SELECT 1 FROM VisaRules
            WHERE OriginCountry=$o AND DestCountry=$d AND VisaCategory=$cat
              AND IsUserEdited=1 LIMIT 1;
        """;
        var lO = lookup.CreateParameter(); lO.ParameterName = "$o"; lookup.Parameters.Add(lO);
        var lD = lookup.CreateParameter(); lD.ParameterName = "$d"; lookup.Parameters.Add(lD);
        var lC = lookup.CreateParameter(); lC.ParameterName = "$cat"; lookup.Parameters.Add(lC);

        var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = """
            INSERT INTO VisaRules (
                OriginCountry, DestCountry, VisaCategory, Requirement,
                MaxDuration, EntryType, SponsorType, Cost, PayAtAirport,
                ProcessingTime, CancellationReq, Notes,
                LastVerifiedDate, SourceUrl
            ) VALUES (
                $origin, $dest, $cat, $req,
                $dur, $entry, $spon, $cost, $pay,
                $proc, $cancel, $notes,
                $verified, $source
            );
        """;
        var pOrigin = insert.CreateParameter(); pOrigin.ParameterName = "$origin"; insert.Parameters.Add(pOrigin);
        var pDest = insert.CreateParameter(); pDest.ParameterName = "$dest"; insert.Parameters.Add(pDest);
        var pCat = insert.CreateParameter(); pCat.ParameterName = "$cat"; insert.Parameters.Add(pCat);
        var pReq = insert.CreateParameter(); pReq.ParameterName = "$req"; insert.Parameters.Add(pReq);
        var pDur = insert.CreateParameter(); pDur.ParameterName = "$dur"; insert.Parameters.Add(pDur);
        var pEntry = insert.CreateParameter(); pEntry.ParameterName = "$entry"; insert.Parameters.Add(pEntry);
        var pSpon = insert.CreateParameter(); pSpon.ParameterName = "$spon"; insert.Parameters.Add(pSpon);
        var pCost = insert.CreateParameter(); pCost.ParameterName = "$cost"; insert.Parameters.Add(pCost);
        var pPay = insert.CreateParameter(); pPay.ParameterName = "$pay"; insert.Parameters.Add(pPay);
        var pProc = insert.CreateParameter(); pProc.ParameterName = "$proc"; insert.Parameters.Add(pProc);
        var pCancel = insert.CreateParameter(); pCancel.ParameterName = "$cancel"; insert.Parameters.Add(pCancel);
        var pNotes = insert.CreateParameter(); pNotes.ParameterName = "$notes"; insert.Parameters.Add(pNotes);
        var pVerified = insert.CreateParameter(); pVerified.ParameterName = "$verified"; insert.Parameters.Add(pVerified);
        var pSource = insert.CreateParameter(); pSource.ParameterName = "$source"; insert.Parameters.Add(pSource);

        foreach (var r in rules)
        {
            lO.Value = r.OriginCountry;
            lD.Value = r.DestCountry;
            lC.Value = (int)r.VisaCategory;
            var existsUserEdit = await lookup.ExecuteScalarAsync();
            if (existsUserEdit != null && existsUserEdit != DBNull.Value) continue;

            pOrigin.Value = r.OriginCountry;
            pDest.Value = r.DestCountry;
            pCat.Value = (int)r.VisaCategory;
            pReq.Value = (int)r.Requirement;
            pDur.Value = r.MaxDuration;
            pEntry.Value = (int)r.EntryType;
            pSpon.Value = (int)r.SponsorType;
            pCost.Value = (double)r.Cost;
            pPay.Value = r.PayAtAirport ? 1 : 0;
            pProc.Value = r.ProcessingTime;
            pCancel.Value = r.CancellationReq ? 1 : 0;
            pNotes.Value = r.Notes;
            pVerified.Value = r.LastVerifiedDate.ToString("o");
            pSource.Value = r.SourceUrl ?? string.Empty;
            await insert.ExecuteNonQueryAsync();
        }
        tx.Commit();
    }

    private static List<VisaRule> BuildSeed()
    {
        var rules = new Dictionary<(string Origin, string Dest, VisaCategory Cat), VisaRule>();

        foreach (var rule in LoadCsvSeed())
        {
            rules[(rule.OriginCountry, rule.DestCountry, rule.VisaCategory)] = rule;
        }

        foreach (var rule in LoadJsonSeed())
        {
            rules[(rule.OriginCountry, rule.DestCountry, rule.VisaCategory)] = rule;
        }

        return rules.Values.ToList();
    }

    private static IEnumerable<VisaRule> LoadCsvSeed()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "passport_index.csv");
        if (!File.Exists(path)) yield break;

        using var reader = new StreamReader(path);
        var header = reader.ReadLine();
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split(',');
            if (parts.Length < 3) continue;
            var origin = parts[0].Trim();
            var dest = parts[1].Trim();
            var requirement = string.Join(",", parts.Skip(2)).Trim();
            if (origin == dest) continue;
            if (requirement == "-1") continue;
            yield return MapCsvRow(origin, dest, requirement);
        }
    }

    private static VisaRule MapCsvRow(string origin, string dest, string raw)
    {
        var r = new VisaRule
        {
            OriginCountry = origin,
            DestCountry = dest,
            VisaCategory = VisaCategory.Tourist,
            EntryType = EntryType.Single,
            SponsorType = SponsorType.None,
            Cost = 0m,
            PayAtAirport = false,
            ProcessingTime = string.Empty,
            CancellationReq = false,
            Notes = string.Empty,
            MaxDuration = 0,
            LastVerifiedDate = DateTime.UtcNow.AddDays(-30),
            SourceUrl = "https://github.com/ilyankou/passport-index-dataset"
        };

        if (int.TryParse(raw, out var days))
        {
            r.Requirement = Requirement.Exempt;
            r.MaxDuration = days;
            r.Notes = $"Visa-free up to {days} days.";
            return r;
        }

        switch (raw.ToLowerInvariant())
        {
            case "visa free":
                r.Requirement = Requirement.Exempt;
                r.Notes = "Visa-free entry.";
                break;
            case "visa on arrival":
                r.Requirement = Requirement.OnArrival;
                r.PayAtAirport = true;
                r.Notes = "Visa on arrival — verify fee/document requirements.";
                break;
            case "e-visa":
                r.Requirement = Requirement.EVisa;
                r.Notes = "Electronic visa required — apply online before travel.";
                break;
            case "eta":
                r.Requirement = Requirement.EVisa;
                r.Notes = "Electronic Travel Authorization required — apply online.";
                break;
            case "visa required":
                r.Requirement = Requirement.Required;
                r.SponsorType = SponsorType.Self;
                r.Notes = "Standard visa required — apply at consulate/embassy.";
                break;
            case "no admission":
                r.Requirement = Requirement.Prohibited;
                r.Notes = "Entry not permitted on this passport.";
                break;
            default:
                r.Requirement = Requirement.Required;
                r.Notes = $"Verify requirement (raw value: {raw}).";
                break;
        }
        return r;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "VisaRule is a POCO with public properties — trim-safe.")]
    private static IEnumerable<VisaRule> LoadJsonSeed()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "seed_visa_rules.json");
        if (!File.Exists(path)) return SeedDataFallback.Rules;
        try
        {
            var json = File.ReadAllText(path);
            var opts = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            };
            var rules = JsonSerializer.Deserialize<List<VisaRule>>(json, opts) ?? SeedDataFallback.Rules;
            foreach (var r in rules)
            {
                if (r.LastVerifiedDate == default || r.LastVerifiedDate.Year < 2000)
                    r.LastVerifiedDate = DateTime.UtcNow.AddDays(-7);
            }
            return rules;
        }
        catch
        {
            return SeedDataFallback.Rules;
        }
    }
}
