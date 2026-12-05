using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace VisaAtlas.Services;

public record PassportScan(
    string? FullName,
    string? PassportNumber,
    string? Nationality,
    DateTime? DateOfBirth,
    DateTime? Expiry,
    string? Sex,
    string RawText);

/// <summary>
/// Runs Windows.Media.Ocr on a passport-page image and parses the ICAO 9303
/// Machine-Readable Zone (MRZ) when present. Falls back to returning raw text.
/// Built into Windows 10/11 — no third-party dependency.
/// </summary>
public static class PassportOcrService
{
    public static async Task<PassportScan> ScanAsync(StorageFile file)
    {
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync();

        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
            return new PassportScan(null, null, null, null, null, null,
                "OCR engine not available on this system.");

        var result = await engine.RecognizeAsync(bitmap);
        var rawLines = result.Lines.Select(l => l.Text.Trim()).ToList();
        var raw = string.Join("\n", rawLines);

        return Parse(raw, rawLines);
    }

    /// <summary>Public for unit-test-style use; works on any text.</summary>
    public static PassportScan Parse(string raw, IReadOnlyList<string>? rawLines = null)
    {
        rawLines ??= raw.Split('\n').Select(l => l.Trim()).ToList();

        // Find MRZ — two consecutive 44-character lines starting with P< (TD3 passport).
        var mrz = FindMrz(rawLines);
        if (mrz != null)
        {
            return ParseMrz(mrz.Value.line1, mrz.Value.line2, raw);
        }

        // Fallback heuristic — pull a plausible passport number + dates from raw text.
        return Heuristic(raw);
    }

    private static (string line1, string line2)? FindMrz(IReadOnlyList<string> lines)
    {
        for (int i = 0; i < lines.Count - 1; i++)
        {
            var a = NormaliseMrz(lines[i]);
            var b = NormaliseMrz(lines[i + 1]);
            if (a.Length >= 30 && a.StartsWith("P<") && b.Length >= 30)
                return (a, b);
        }
        return null;
    }

    private static string NormaliseMrz(string s) =>
        new string(s.Where(c => char.IsLetterOrDigit(c) || c == '<').ToArray()).ToUpperInvariant();

    private static PassportScan ParseMrz(string l1, string l2, string raw)
    {
        // Line 1: P<COUNTRY<<SURNAME<<GIVENNAMES<<<...
        string? nationality = l1.Length >= 5 ? l1.Substring(2, 3) : null;
        string? fullName = null;
        if (l1.Length > 5)
        {
            var nameZone = l1.Substring(5);
            var parts = nameZone.Split("<<", 2);
            if (parts.Length == 2)
            {
                var surname = parts[0].Replace("<", " ").Trim();
                var given = parts[1].Replace("<", " ").Trim();
                fullName = (given + " " + surname).Trim();
            }
            else
            {
                fullName = nameZone.Replace("<", " ").Trim();
            }
        }

        // Line 2 (TD3): pos 0-8 passport no, 10-12 nationality, 13-18 DOB, 21-26 expiry, 20 sex
        string? passportNumber = null;
        DateTime? dob = null;
        DateTime? expiry = null;
        string? sex = null;
        if (l2.Length >= 28)
        {
            passportNumber = l2.Substring(0, 9).Replace("<", "").Trim();
            dob = ParseMrzDate(l2.Substring(13, 6), pastBias: true);
            sex = l2.Substring(20, 1) switch { "M" => "Male", "F" => "Female", _ => null };
            expiry = ParseMrzDate(l2.Substring(21, 6), pastBias: false);
        }

        return new PassportScan(fullName, passportNumber, nationality, dob, expiry, sex, raw);
    }

    private static DateTime? ParseMrzDate(string yymmdd, bool pastBias)
    {
        if (yymmdd.Length != 6 || !yymmdd.All(char.IsDigit)) return null;
        int yy = int.Parse(yymmdd.Substring(0, 2));
        int mm = int.Parse(yymmdd.Substring(2, 2));
        int dd = int.Parse(yymmdd.Substring(4, 2));
        if (mm is < 1 or > 12 || dd is < 1 or > 31) return null;
        // ICAO heuristic: DOB → 19YY if YY > current 2-digit year+5, else 20YY.
        // Expiry → always 20YY (or 19YY only if the result is in the past — avoid).
        int curYy = DateTime.UtcNow.Year % 100;
        int year = pastBias
            ? (yy > curYy + 5 ? 1900 + yy : 2000 + yy)
            : 2000 + yy;
        try { return new DateTime(year, mm, dd); }
        catch { return null; }
    }

    /// <summary>
    /// Best-effort fallback when no MRZ is present — pulls candidate dates and
    /// a 9-char alphanumeric passport-number-like token. Quality varies.
    /// </summary>
    private static PassportScan Heuristic(string raw)
    {
        // Date patterns: dd/mm/yyyy, dd-mm-yyyy, dd MMM yyyy
        var dateMatches = Regex.Matches(raw,
            @"\b(\d{1,2})[\s/.\-](\d{1,2}|[A-Z]{3})[\s/.\-](\d{2,4})\b",
            RegexOptions.IgnoreCase);
        var dates = new List<DateTime>();
        foreach (Match m in dateMatches)
        {
            if (DateTime.TryParse(m.Value.Replace('.', '/').Replace('-', '/'), out var d))
                dates.Add(d);
        }
        var dob = dates.Where(d => d.Year < DateTime.UtcNow.Year - 5).OrderBy(d => d).FirstOrDefault();
        var expiry = dates.Where(d => d.Year >= DateTime.UtcNow.Year).OrderBy(d => d).FirstOrDefault();

        var pnMatch = Regex.Match(raw, @"\b[A-Z][A-Z0-9]{6,8}\b");
        return new PassportScan(
            null,
            pnMatch.Success ? pnMatch.Value : null,
            null,
            dob == default ? null : dob,
            expiry == default ? null : expiry,
            null,
            raw);
    }
}
