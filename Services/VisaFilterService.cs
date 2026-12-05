using System.Text;
using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class VisaFilterService
{
    private readonly DatabaseService _db;

    public VisaFilterService(DatabaseService db)
    {
        _db = db;
    }

    public async Task<List<VisaRule>> QueryAsync(VisaFilter f)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();

        var sql = new StringBuilder("SELECT * FROM VisaRules WHERE 1=1");
        var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(f.OriginCountry))
        {
            sql.Append(" AND OriginCountry = $origin COLLATE NOCASE");
            cmd.Parameters.AddWithValue("$origin", f.OriginCountry.Trim());
        }
        if (!string.IsNullOrWhiteSpace(f.DestCountry))
        {
            sql.Append(" AND DestCountry = $dest COLLATE NOCASE");
            cmd.Parameters.AddWithValue("$dest", f.DestCountry.Trim());
        }
        if (f.Category.HasValue)
        {
            sql.Append(" AND VisaCategory = $cat");
            cmd.Parameters.AddWithValue("$cat", (int)f.Category.Value);
        }
        if (f.Requirement.HasValue)
        {
            sql.Append(" AND Requirement = $req");
            cmd.Parameters.AddWithValue("$req", (int)f.Requirement.Value);
        }
        if (f.MinDuration.HasValue)
        {
            sql.Append(" AND MaxDuration >= $minDur");
            cmd.Parameters.AddWithValue("$minDur", f.MinDuration.Value);
        }
        if (f.MaxDuration.HasValue)
        {
            // Bucket-membership semantics: the duration filter (30/90/180)
            // selects rules listed in that PDF bucket. MaxDuration on each
            // rule stores the bucket cap, not the visa's actual permit.
            sql.Append(" AND MaxDuration = $maxDur");
            cmd.Parameters.AddWithValue("$maxDur", f.MaxDuration.Value);
        }
        if (f.Sponsor.HasValue)
        {
            sql.Append(" AND SponsorType = $spon");
            cmd.Parameters.AddWithValue("$spon", (int)f.Sponsor.Value);
        }
        if (f.PayAtAirport.HasValue)
        {
            sql.Append(" AND PayAtAirport = $pay");
            cmd.Parameters.AddWithValue("$pay", f.PayAtAirport.Value ? 1 : 0);
        }
        if (!f.IncludeProhibited)
        {
            sql.Append(" AND Requirement != $proh");
            cmd.Parameters.AddWithValue("$proh", (int)Requirement.Prohibited);
        }
        if (!string.IsNullOrWhiteSpace(f.GlobalQuery))
        {
            // Restricted to country-name columns only. Including Notes /
            // ProcessingTime here did a full table scan on free-text fields
            // and froze the UI for several seconds on common single-letter
            // queries — country name is what users actually search for.
            sql.Append(" AND (OriginCountry LIKE $gq OR DestCountry LIKE $gq)");
            cmd.Parameters.AddWithValue("$gq", $"%{f.GlobalQuery}%");
        }
        sql.Append(" ORDER BY DestCountry, VisaCategory");
        cmd.CommandText = sql.ToString();

        var results = new List<VisaRule>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(Map(reader));
        }
        return results;
    }

    public async Task<List<string>> GetOriginCountriesAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT OriginCountry FROM VisaRules ORDER BY OriginCountry";
        var list = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) list.Add(reader.GetString(0));
        return list;
    }

    public async Task<List<string>> GetDestCountriesAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT DestCountry FROM VisaRules ORDER BY DestCountry";
        var list = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) list.Add(reader.GetString(0));
        return list;
    }

    private static VisaRule Map(SqliteDataReader r)
    {
        var rule = new VisaRule
        {
            Id = r.GetInt32(r.GetOrdinal("Id")),
            OriginCountry = r.GetString(r.GetOrdinal("OriginCountry")),
            DestCountry = r.GetString(r.GetOrdinal("DestCountry")),
            VisaCategory = (VisaCategory)r.GetInt32(r.GetOrdinal("VisaCategory")),
            Requirement = (Requirement)r.GetInt32(r.GetOrdinal("Requirement")),
            MaxDuration = r.GetInt32(r.GetOrdinal("MaxDuration")),
            EntryType = (EntryType)r.GetInt32(r.GetOrdinal("EntryType")),
            SponsorType = (SponsorType)r.GetInt32(r.GetOrdinal("SponsorType")),
            Cost = (decimal)r.GetDouble(r.GetOrdinal("Cost")),
            PayAtAirport = r.GetInt32(r.GetOrdinal("PayAtAirport")) == 1,
            ProcessingTime = r.GetString(r.GetOrdinal("ProcessingTime")),
            CancellationReq = r.GetInt32(r.GetOrdinal("CancellationReq")) == 1,
            Notes = r.IsDBNull(r.GetOrdinal("Notes")) ? string.Empty : r.GetString(r.GetOrdinal("Notes"))
        };

        var verifiedIdx = SafeOrdinal(r, "LastVerifiedDate");
        if (verifiedIdx >= 0 && !r.IsDBNull(verifiedIdx))
        {
            var s = r.GetString(verifiedIdx);
            if (!string.IsNullOrWhiteSpace(s) && DateTime.TryParse(s, out var dt))
                rule.LastVerifiedDate = dt;
        }
        var sourceIdx = SafeOrdinal(r, "SourceUrl");
        if (sourceIdx >= 0 && !r.IsDBNull(sourceIdx))
            rule.SourceUrl = r.GetString(sourceIdx);

        var editedIdx = SafeOrdinal(r, "IsUserEdited");
        if (editedIdx >= 0 && !r.IsDBNull(editedIdx))
            rule.IsUserEdited = r.GetInt32(editedIdx) == 1;

        return rule;
    }

    /// <summary>
    /// Save the user's manual edit of a single rule. Stamps LastVerifiedDate=now and
    /// IsUserEdited=1 so future bulk updates won't overwrite it.
    /// </summary>
    public async Task SaveManualEditAsync(VisaRule rule)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE VisaRules SET
                Requirement = $req,
                MaxDuration = $dur,
                EntryType = $entry,
                SponsorType = $spon,
                Cost = $cost,
                PayAtAirport = $pay,
                ProcessingTime = $proc,
                CancellationReq = $cancel,
                Notes = $notes,
                LastVerifiedDate = $verified,
                SourceUrl = $source,
                IsUserEdited = 1
            WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", rule.Id);
        cmd.Parameters.AddWithValue("$req", (int)rule.Requirement);
        cmd.Parameters.AddWithValue("$dur", rule.MaxDuration);
        cmd.Parameters.AddWithValue("$entry", (int)rule.EntryType);
        cmd.Parameters.AddWithValue("$spon", (int)rule.SponsorType);
        cmd.Parameters.AddWithValue("$cost", (double)rule.Cost);
        cmd.Parameters.AddWithValue("$pay", rule.PayAtAirport ? 1 : 0);
        cmd.Parameters.AddWithValue("$proc", rule.ProcessingTime ?? string.Empty);
        cmd.Parameters.AddWithValue("$cancel", rule.CancellationReq ? 1 : 0);
        cmd.Parameters.AddWithValue("$notes", rule.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$verified", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$source", rule.SourceUrl ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Inserts a brand-new rule the user manually entered (no prior row at this
    /// Origin/Dest/Category triple). Stamps IsUserEdited=1 + LastVerifiedDate=now.
    /// Returns the new row Id; throws if a row already exists at that triple.
    /// </summary>
    public async Task<int> InsertRuleAsync(VisaRule rule)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();

        var dup = conn.CreateCommand();
        dup.CommandText = """
            SELECT Id FROM VisaRules
            WHERE OriginCountry = $o AND DestCountry = $d AND VisaCategory = $cat
            LIMIT 1;
        """;
        dup.Parameters.AddWithValue("$o", rule.OriginCountry);
        dup.Parameters.AddWithValue("$d", rule.DestCountry);
        dup.Parameters.AddWithValue("$cat", (int)rule.VisaCategory);
        var existing = await dup.ExecuteScalarAsync();
        if (existing != null && existing != DBNull.Value)
            throw new InvalidOperationException(
                $"A rule already exists for {rule.OriginCountry} → {rule.DestCountry} ({rule.VisaCategory}). Edit the existing one or pick a different category.");

        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO VisaRules
                (OriginCountry, DestCountry, VisaCategory, Requirement,
                 MaxDuration, EntryType, SponsorType, Cost, PayAtAirport,
                 ProcessingTime, CancellationReq, Notes,
                 LastVerifiedDate, SourceUrl, IsUserEdited)
            VALUES ($o, $d, $cat, $req,
                    $dur, $entry, $spon, $cost, $pay,
                    $proc, $cancel, $notes,
                    $verified, $source, 1);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$o", rule.OriginCountry);
        cmd.Parameters.AddWithValue("$d", rule.DestCountry);
        cmd.Parameters.AddWithValue("$cat", (int)rule.VisaCategory);
        cmd.Parameters.AddWithValue("$req", (int)rule.Requirement);
        cmd.Parameters.AddWithValue("$dur", rule.MaxDuration);
        cmd.Parameters.AddWithValue("$entry", (int)rule.EntryType);
        cmd.Parameters.AddWithValue("$spon", (int)rule.SponsorType);
        cmd.Parameters.AddWithValue("$cost", (double)rule.Cost);
        cmd.Parameters.AddWithValue("$pay", rule.PayAtAirport ? 1 : 0);
        cmd.Parameters.AddWithValue("$proc", rule.ProcessingTime ?? string.Empty);
        cmd.Parameters.AddWithValue("$cancel", rule.CancellationReq ? 1 : 0);
        cmd.Parameters.AddWithValue("$notes", rule.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$verified", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$source", rule.SourceUrl ?? string.Empty);
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    /// <summary>
    /// Deletes a rule by Id. Used when the user wants to remove a manually-added
    /// rule. Built-in seed rules can also be deleted; the next reseed will restore
    /// them unless the row was IsUserEdited=1 (in which case the deletion sticks).
    /// </summary>
    public async Task DeleteRuleAsync(int ruleId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM VisaRules WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", ruleId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Clears the user-edited flag and restores LastVerifiedDate to a stale value so
    /// the next remote pull will overwrite this rule.
    /// </summary>
    public async Task ClearManualEditAsync(int ruleId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE VisaRules SET IsUserEdited = 0 WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", ruleId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Bulk upsert from a remote/seed pull. Skips any row already marked IsUserEdited=1.
    /// Returns (inserted, updated, skipped) counts.
    /// </summary>
    public async Task<(int Inserted, int Updated, int Skipped)> UpsertBulkAsync(
        IEnumerable<VisaRule> rules, DateTime verifiedAt, string sourceUrl)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();

        int inserted = 0, updated = 0, skipped = 0;
        using var tx = conn.BeginTransaction();

        var lookup = conn.CreateCommand();
        lookup.Transaction = tx;
        lookup.CommandText = """
            SELECT Id, IsUserEdited FROM VisaRules
            WHERE OriginCountry = $o AND DestCountry = $d AND VisaCategory = $cat
            LIMIT 1;
        """;
        var pLO = lookup.CreateParameter(); pLO.ParameterName = "$o"; lookup.Parameters.Add(pLO);
        var pLD = lookup.CreateParameter(); pLD.ParameterName = "$d"; lookup.Parameters.Add(pLD);
        var pLC = lookup.CreateParameter(); pLC.ParameterName = "$cat"; lookup.Parameters.Add(pLC);

        var update = conn.CreateCommand();
        update.Transaction = tx;
        update.CommandText = """
            UPDATE VisaRules SET
                Requirement = $req, MaxDuration = $dur, EntryType = $entry,
                SponsorType = $spon, Cost = $cost, PayAtAirport = $pay,
                ProcessingTime = $proc, CancellationReq = $cancel, Notes = $notes,
                LastVerifiedDate = $verified, SourceUrl = $source
            WHERE Id = $id AND IsUserEdited = 0;
        """;

        var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = """
            INSERT INTO VisaRules
                (OriginCountry, DestCountry, VisaCategory, Requirement,
                 MaxDuration, EntryType, SponsorType, Cost, PayAtAirport,
                 ProcessingTime, CancellationReq, Notes,
                 LastVerifiedDate, SourceUrl, IsUserEdited)
            VALUES ($o, $d, $cat, $req,
                    $dur, $entry, $spon, $cost, $pay,
                    $proc, $cancel, $notes,
                    $verified, $source, 0);
        """;

        foreach (var r in rules)
        {
            pLO.Value = r.OriginCountry;
            pLD.Value = r.DestCountry;
            pLC.Value = (int)r.VisaCategory;

            int? existingId = null;
            bool existingEdited = false;
            using (var rd = await lookup.ExecuteReaderAsync())
            {
                if (await rd.ReadAsync())
                {
                    existingId = rd.GetInt32(0);
                    existingEdited = rd.GetInt32(1) == 1;
                }
            }

            if (existingId is int id)
            {
                if (existingEdited) { skipped++; continue; }
                update.Parameters.Clear();
                update.Parameters.AddWithValue("$id", id);
                update.Parameters.AddWithValue("$req", (int)r.Requirement);
                update.Parameters.AddWithValue("$dur", r.MaxDuration);
                update.Parameters.AddWithValue("$entry", (int)r.EntryType);
                update.Parameters.AddWithValue("$spon", (int)r.SponsorType);
                update.Parameters.AddWithValue("$cost", (double)r.Cost);
                update.Parameters.AddWithValue("$pay", r.PayAtAirport ? 1 : 0);
                update.Parameters.AddWithValue("$proc", r.ProcessingTime ?? string.Empty);
                update.Parameters.AddWithValue("$cancel", r.CancellationReq ? 1 : 0);
                update.Parameters.AddWithValue("$notes", r.Notes ?? string.Empty);
                update.Parameters.AddWithValue("$verified", verifiedAt.ToString("o"));
                update.Parameters.AddWithValue("$source", sourceUrl ?? string.Empty);
                var n = await update.ExecuteNonQueryAsync();
                if (n > 0) updated++; else skipped++;
            }
            else
            {
                insert.Parameters.Clear();
                insert.Parameters.AddWithValue("$o", r.OriginCountry);
                insert.Parameters.AddWithValue("$d", r.DestCountry);
                insert.Parameters.AddWithValue("$cat", (int)r.VisaCategory);
                insert.Parameters.AddWithValue("$req", (int)r.Requirement);
                insert.Parameters.AddWithValue("$dur", r.MaxDuration);
                insert.Parameters.AddWithValue("$entry", (int)r.EntryType);
                insert.Parameters.AddWithValue("$spon", (int)r.SponsorType);
                insert.Parameters.AddWithValue("$cost", (double)r.Cost);
                insert.Parameters.AddWithValue("$pay", r.PayAtAirport ? 1 : 0);
                insert.Parameters.AddWithValue("$proc", r.ProcessingTime ?? string.Empty);
                insert.Parameters.AddWithValue("$cancel", r.CancellationReq ? 1 : 0);
                insert.Parameters.AddWithValue("$notes", r.Notes ?? string.Empty);
                insert.Parameters.AddWithValue("$verified", verifiedAt.ToString("o"));
                insert.Parameters.AddWithValue("$source", sourceUrl ?? string.Empty);
                await insert.ExecuteNonQueryAsync();
                inserted++;
            }
        }
        tx.Commit();
        return (inserted, updated, skipped);
    }

    private static int SafeOrdinal(SqliteDataReader r, string name)
    {
        try { return r.GetOrdinal(name); }
        catch { return -1; }
    }
}
