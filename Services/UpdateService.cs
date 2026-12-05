using System.Net;
using System.Net.Http;
using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public record UpdateOutcome(
    bool Success,
    string Message,
    int Inserted,
    int Updated,
    int Skipped,
    DateTime CheckedAt,
    DateTime? RemoteLastModified,
    string DataVersion);

/// <summary>
/// Free auto-update path. Pulls a tidy CSV from a configurable URL (default:
/// Ilya Yankou's open passport-index dataset on GitHub) and upserts it into
/// the local SQLite. User-edited rules (IsUserEdited=1) are preserved.
/// </summary>
public class UpdateService
{
    public const string DefaultDataUrl =
        "https://raw.githubusercontent.com/ilyankou/passport-index-dataset/master/passport-index-tidy.csv";

    private const string SourceUrlSetting = "DataSourceUrl";
    private const string LastCheckSetting = "DataLastCheck";
    private const string LastSuccessSetting = "DataLastSuccess";
    private const string DataVersionMetaKey = "DataVersion";
    private const string LastModifiedMetaKey = "DataLastModified";

    private readonly DatabaseService _db;
    private readonly VisaFilterService _filter;
    private static readonly HttpClient _client = BuildClient();

    public UpdateService(DatabaseService db, VisaFilterService filter)
    {
        _db = db;
        _filter = filter;
    }

    private static HttpClient BuildClient()
    {
        var c = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("VisaAtlas/1.0 (+https://github.com)");
        c.DefaultRequestHeaders.Accept.ParseAdd("text/csv,text/plain,*/*");
        return c;
    }

    public string DataSourceUrl
    {
        get => AppSettings.Get(SourceUrlSetting) ?? DefaultDataUrl;
        set => AppSettings.Set(SourceUrlSetting, string.IsNullOrWhiteSpace(value) ? DefaultDataUrl : value.Trim());
    }

    public DateTime? LastCheck =>
        DateTime.TryParse(AppSettings.Get(LastCheckSetting), out var dt) ? dt : (DateTime?)null;

    public DateTime? LastSuccess =>
        DateTime.TryParse(AppSettings.Get(LastSuccessSetting), out var dt) ? dt : (DateTime?)null;

    public async Task<string?> GetDataVersionAsync()
    {
        return await GetMetaAsync(DataVersionMetaKey);
    }

    public async Task<UpdateOutcome> CheckAndApplyAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var url = DataSourceUrl;
        progress?.Report($"Fetching {url}…");

        DateTime? remoteLastMod = null;
        string body;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            // If we have a stored Last-Modified, use If-Modified-Since to short-circuit
            var storedLastMod = await GetMetaAsync(LastModifiedMetaKey);
            if (DateTime.TryParse(storedLastMod, out var stored))
                req.Headers.IfModifiedSince = stored.ToUniversalTime();

            using var resp = await _client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            AppSettings.Set(LastCheckSetting, DateTime.UtcNow.ToString("o"));

            if (resp.StatusCode == HttpStatusCode.NotModified)
            {
                return new UpdateOutcome(true, "Already up to date.", 0, 0, 0,
                    DateTime.UtcNow, stored, await GetMetaAsync(DataVersionMetaKey) ?? "—");
            }
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateOutcome(false, $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}",
                    0, 0, 0, DateTime.UtcNow, null, "—");
            }
            remoteLastMod = resp.Content.Headers.LastModified?.UtcDateTime;
            body = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (TaskCanceledException)
        {
            return new UpdateOutcome(false, "Request timed out (network slow or unreachable).",
                0, 0, 0, DateTime.UtcNow, null, "—");
        }
        catch (HttpRequestException ex)
        {
            return new UpdateOutcome(false, "Network error: " + ex.Message,
                0, 0, 0, DateTime.UtcNow, null, "—");
        }

        progress?.Report("Parsing rows…");
        var rules = ParseTidyCsv(body, url).ToList();
        if (rules.Count == 0)
        {
            return new UpdateOutcome(false, "Downloaded file contained no valid rows.",
                0, 0, 0, DateTime.UtcNow, remoteLastMod, "—");
        }

        progress?.Report($"Upserting {rules.Count} rules into local DB…");
        var verifiedAt = remoteLastMod ?? DateTime.UtcNow;
        var (inserted, updated, skipped) = await _filter.UpsertBulkAsync(rules, verifiedAt, url);

        var version = $"{verifiedAt:yyyyMMdd}-{rules.Count}";
        await SetMetaAsync(DataVersionMetaKey, version);
        if (remoteLastMod.HasValue)
            await SetMetaAsync(LastModifiedMetaKey, remoteLastMod.Value.ToString("o"));
        AppSettings.Set(LastSuccessSetting, DateTime.UtcNow.ToString("o"));

        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VisaAtlas");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "update.log"),
                $"[{DateTime.Now:O}] {url} → version={version} inserted={inserted} updated={updated} skipped={skipped}{Environment.NewLine}");
        }
        catch { /* ignore */ }

        var msg = inserted + updated == 0
            ? skipped > 0
                ? $"No changes — {skipped} user-edited rule(s) preserved."
                : "Already up to date (no rule diffs)."
            : $"Applied {inserted} new + {updated} updated rules. {skipped} user-edited rule(s) preserved.";
        return new UpdateOutcome(true, msg, inserted, updated, skipped, DateTime.UtcNow, remoteLastMod, version);
    }

    /// <summary>
    /// Parses the ilyankou tidy-CSV (Passport,Destination,Requirement) and produces
    /// VisaRule entries. The Requirement column accepts both numeric (days) and labels.
    /// </summary>
    public static IEnumerable<VisaRule> ParseTidyCsv(string body, string sourceUrl)
    {
        using var reader = new StringReader(body);
        var first = reader.ReadLine();
        if (first == null) yield break;
        // The header may or may not be present. If first line looks like a header, skip.
        bool isHeader = first.Contains("Passport", StringComparison.OrdinalIgnoreCase)
                        && first.Contains("Destination", StringComparison.OrdinalIgnoreCase);
        string? line = isHeader ? reader.ReadLine() : first;
        while (line != null)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                var parts = SplitCsv(line);
                if (parts.Length >= 3)
                {
                    var origin = parts[0].Trim();
                    var dest = parts[1].Trim();
                    var raw = parts.Length == 3
                        ? parts[2].Trim()
                        : string.Join(",", parts, 2, parts.Length - 2).Trim();
                    if (!string.IsNullOrEmpty(origin) && !string.IsNullOrEmpty(dest)
                        && origin != dest && raw != "-1")
                    {
                        yield return MapRow(origin, dest, raw, sourceUrl);
                    }
                }
            }
            line = reader.ReadLine();
        }
    }

    private static string[] SplitCsv(string line)
    {
        // The dataset has no quoted commas in fields we care about; the simple split is fine,
        // but if a quoted field appears we fall back to a tiny state machine.
        if (!line.Contains('"')) return line.Split(',');
        var parts = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;
        foreach (var ch in line)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }
            if (ch == ',' && !inQuotes) { parts.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(ch);
        }
        parts.Add(sb.ToString());
        return parts.ToArray();
    }

    private static VisaRule MapRow(string origin, string dest, string raw, string source)
    {
        var rule = new VisaRule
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
            SourceUrl = source
        };
        if (int.TryParse(raw, out var days))
        {
            rule.Requirement = Requirement.Exempt;
            rule.MaxDuration = days;
            rule.Notes = $"Visa-free up to {days} days.";
            return rule;
        }
        switch (raw.ToLowerInvariant())
        {
            case "visa free":
                rule.Requirement = Requirement.Exempt;
                rule.Notes = "Visa-free entry.";
                break;
            case "visa on arrival":
                rule.Requirement = Requirement.OnArrival;
                rule.PayAtAirport = true;
                rule.Notes = "Visa on arrival — verify fee/document requirements.";
                break;
            case "e-visa":
                rule.Requirement = Requirement.EVisa;
                rule.Notes = "Electronic visa required — apply online before travel.";
                break;
            case "eta":
                rule.Requirement = Requirement.EVisa;
                rule.Notes = "Electronic Travel Authorization required — apply online.";
                break;
            case "visa required":
                rule.Requirement = Requirement.Required;
                rule.SponsorType = SponsorType.Self;
                rule.Notes = "Standard visa required — apply at consulate/embassy.";
                break;
            case "no admission":
                rule.Requirement = Requirement.Prohibited;
                rule.Notes = "Entry not permitted on this passport.";
                break;
            case "covid ban":
            case "covid-ban":
                rule.Requirement = Requirement.Prohibited;
                rule.Notes = "Entry suspended (COVID-era restriction — verify).";
                break;
            default:
                rule.Requirement = Requirement.Required;
                rule.Notes = $"Verify requirement (raw value: {raw}).";
                break;
        }
        return rule;
    }

    private async Task<string?> GetMetaAsync(string key)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM Meta WHERE Key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return (await cmd.ExecuteScalarAsync()) as string;
    }

    private async Task SetMetaAsync(string key, string value)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO Meta (Key, Value) VALUES ($k, $v)";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        await cmd.ExecuteNonQueryAsync();
    }
}
