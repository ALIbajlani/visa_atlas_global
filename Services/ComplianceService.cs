using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class ComplianceReport
{
    public string Zone { get; set; } = string.Empty;
    public int WindowDays { get; set; }
    public int MaxStayDays { get; set; }
    public int DaysUsed { get; set; }
    public int DaysRemaining => Math.Max(0, MaxStayDays - DaysUsed);
    public DateTime AsOf { get; set; } = DateTime.UtcNow.Date;
    public DateTime? MustExitBy { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public bool IsBreach => DaysUsed > MaxStayDays;
    public List<TravelLog> ContributingLogs { get; set; } = new();
}

public class ComplianceService
{
    public static readonly HashSet<string> SchengenCountries = new(StringComparer.OrdinalIgnoreCase)
    {
        "Austria","Belgium","Czech Republic","Croatia","Denmark","Estonia","Finland","France",
        "Germany","Greece","Hungary","Iceland","Italy","Latvia","Liechtenstein","Lithuania",
        "Luxembourg","Malta","Netherlands","Norway","Poland","Portugal","Slovakia","Slovenia",
        "Spain","Sweden","Switzerland","Bulgaria","Romania"
    };

    /// <summary>
    /// Compute Schengen 90-in-180 stay used for a person, as of `asOf`.
    /// Caps any open log at `asOf`.
    /// </summary>
    public ComplianceReport SchengenReport(IEnumerable<TravelLog> logs, DateTime? asOfArg = null)
    {
        var asOf = (asOfArg ?? DateTime.UtcNow).Date;
        var windowStart = asOf.AddDays(-179); // 180-day window inclusive
        var report = new ComplianceReport
        {
            Zone = "Schengen Area",
            WindowDays = 180,
            MaxStayDays = 90,
            AsOf = asOf
        };
        var schengenLogs = logs.Where(l =>
            SchengenCountries.Contains(l.DestinationCountry)
            && l.EntryDate.Date <= asOf
            && (!l.ExitDate.HasValue || l.ExitDate.Value.Date >= windowStart)).ToList();

        int used = 0;
        foreach (var l in schengenLogs)
        {
            var s = l.EntryDate.Date < windowStart ? windowStart : l.EntryDate.Date;
            var e = (l.ExitDate?.Date ?? asOf);
            if (e > asOf) e = asOf;
            if (e < s) continue;
            used += (int)(e - s).TotalDays + 1; // both endpoints inclusive
            report.ContributingLogs.Add(l);
        }
        report.DaysUsed = used;

        if (report.IsBreach)
        {
            report.Verdict = $"Breach: {used} days used in last 180 (limit {report.MaxStayDays}).";
        }
        else if (report.DaysRemaining < 14)
        {
            report.Verdict = $"Critical: only {report.DaysRemaining} day(s) remaining in current 180-day window.";
        }
        else if (report.DaysRemaining < 30)
        {
            report.Verdict = $"Warning: {report.DaysRemaining} days remaining — plan exit carefully.";
        }
        else
        {
            report.Verdict = $"OK — {report.DaysRemaining} days available out of 90.";
        }

        // If currently inside Schengen with an open log, project must-exit-by
        var openLog = schengenLogs.FirstOrDefault(l => !l.ExitDate.HasValue);
        if (openLog != null && !report.IsBreach)
        {
            report.MustExitBy = asOf.AddDays(report.DaysRemaining - 1);
        }
        return report;
    }

    /// <summary>
    /// Generic stay-balance for any country with a fixed days-per-year (default 180).
    /// </summary>
    public ComplianceReport CountryStayReport(IEnumerable<TravelLog> logs, string country, int maxDays = 180, int windowDays = 365, DateTime? asOfArg = null)
    {
        var asOf = (asOfArg ?? DateTime.UtcNow).Date;
        var windowStart = asOf.AddDays(-(windowDays - 1));
        var report = new ComplianceReport
        {
            Zone = country,
            WindowDays = windowDays,
            MaxStayDays = maxDays,
            AsOf = asOf
        };
        var matching = logs.Where(l =>
            string.Equals(l.DestinationCountry, country, StringComparison.OrdinalIgnoreCase)
            && l.EntryDate.Date <= asOf
            && (!l.ExitDate.HasValue || l.ExitDate.Value.Date >= windowStart)).ToList();
        int used = 0;
        foreach (var l in matching)
        {
            var s = l.EntryDate.Date < windowStart ? windowStart : l.EntryDate.Date;
            var e = (l.ExitDate?.Date ?? asOf);
            if (e > asOf) e = asOf;
            if (e < s) continue;
            used += (int)(e - s).TotalDays + 1;
            report.ContributingLogs.Add(l);
        }
        report.DaysUsed = used;
        report.Verdict = report.IsBreach
            ? $"Overstay: {used}/{maxDays} days in {windowDays}-day window."
            : $"Used {used}/{maxDays} ({report.DaysRemaining} remaining).";
        return report;
    }

    /// <summary>
    /// Estimated visa-application deadline given travel date and processing string.
    /// </summary>
    public DateTime? EstimateApplicationDeadline(DateTime travelDate, string processingTime)
    {
        var days = ParseProcessingDays(processingTime);
        if (days <= 0) return null;
        // add 7-day safety buffer
        return travelDate.Date.AddDays(-(days + 7));
    }

    public record TravelEligibility(
        bool Ok,
        string Verdict,
        DateTime? PassportExpiry,
        int? DaysShort);

    /// <summary>
    /// 6-month passport-validity rule: most countries require a passport valid for at
    /// least 6 months beyond intended date of entry (or sometimes return). Picks the
    /// best passport from the supplied list (longest remaining validity at travelDate).
    /// </summary>
    public TravelEligibility CanTravel(
        IEnumerable<Passport> passports,
        string destination,
        DateTime travelDate,
        DateTime? returnDate = null,
        int requiredMonths = 6)
    {
        var checkDate = (returnDate ?? travelDate).Date;
        var threshold = checkDate.AddMonths(requiredMonths);
        var best = passports
            .Where(p => p.Expiry.HasValue)
            .OrderByDescending(p => p.Expiry!.Value)
            .FirstOrDefault();
        if (best?.Expiry == null)
        {
            return new TravelEligibility(false,
                "No passport expiry on file. Add a passport before checking eligibility.",
                null, null);
        }
        var exp = best.Expiry.Value.Date;
        if (exp >= threshold)
        {
            return new TravelEligibility(true,
                $"OK — passport valid until {exp:yyyy-MM-dd}, " +
                $"which is past the {requiredMonths}-month-after-{(returnDate.HasValue ? "return" : "entry")} threshold of {threshold:yyyy-MM-dd}.",
                exp, null);
        }
        var shortBy = (threshold - exp).Days;
        return new TravelEligibility(false,
            $"Passport expires {exp:yyyy-MM-dd} — {shortBy} day(s) short of the {requiredMonths}-month rule for {destination}. Renew before travel.",
            exp, shortBy);
    }

    /// <summary>Convenience overload using a single Person (legacy single-passport).</summary>
    public TravelEligibility CanTravel(Person person, string destination, DateTime travelDate,
        DateTime? returnDate = null, int requiredMonths = 6)
    {
        var pp = new Passport
        {
            Country = person.Nationality,
            Number = person.PassportNumber,
            Expiry = person.PassportExpiry,
            Issued = person.PassportIssued
        };
        return CanTravel(new[] { pp }, destination, travelDate, returnDate, requiredMonths);
    }

    public static int ParseProcessingDays(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        var lower = s.ToLowerInvariant();
        var nums = System.Text.RegularExpressions.Regex.Matches(lower, "\\d+")
            .Select(m => int.Parse(m.Value)).ToList();
        if (nums.Count == 0) return 0;
        var max = nums.Max();
        if (lower.Contains("week")) return max * 7;
        if (lower.Contains("month")) return max * 30;
        if (lower.Contains("hour")) return Math.Max(1, max / 24);
        return max; // default to days
    }
}
