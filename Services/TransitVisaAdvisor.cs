using VisaAtlas.Models;

namespace VisaAtlas.Services;

/// <summary>
/// Detects whether a passport is likely to need an Airport Transit Visa
/// (ATV / DATV) for common hub airports — a pain point most visa apps miss.
/// </summary>
public static class TransitVisaAdvisor
{
    // Schengen ATV "Annex I" — passport holders that need a transit visa for
    // any Schengen airport. Source: EU Visa Code (subject to change).
    private static readonly HashSet<string> SchengenAtvList = new(StringComparer.OrdinalIgnoreCase)
    {
        "Afghanistan","Bangladesh","Democratic Republic of the Congo","Eritrea","Ethiopia",
        "Ghana","Iran","Iraq","Nigeria","Pakistan","Somalia","Sri Lanka","Sudan","Syria"
    };

    // UK DATV — passport holders typically required to hold DATV for landside transit.
    private static readonly HashSet<string> UkDatvList = new(StringComparer.OrdinalIgnoreCase)
    {
        "Afghanistan","Albania","Algeria","Bangladesh","Belarus","Burundi","Cameroon",
        "Democratic Republic of the Congo","Eritrea","Ethiopia","Ghana","Iran","Iraq",
        "Ivory Coast","Jamaica","Kosovo","Lebanon","Liberia","Libya","Moldova","Myanmar",
        "Nigeria","Pakistan","Palestinian Territories","Russia","Rwanda","Sierra Leone",
        "Somalia","Sri Lanka","Stateless","Sudan","Syria","Tunisia","Turkey","Uganda",
        "Vietnam","Yemen","Zimbabwe"
    };

    // US-style: any non-US/non-Canadian/non-VWP passport in transit usually needs a visa.
    private static readonly HashSet<string> CommonHubCountries = new(StringComparer.OrdinalIgnoreCase)
    {
        "Germany","France","Netherlands","Belgium","Spain","Italy","Switzerland","Austria",
        "Portugal","Sweden","Denmark","United Kingdom","United States","Canada"
    };

    public record TransitWarning(string PassportCountry, string TransitCountry, string Message, AlertSeverity Severity);

    public static List<TransitWarning> WarningsFor(string passport, string? transitCountry = null)
    {
        var warnings = new List<TransitWarning>();
        if (string.IsNullOrWhiteSpace(passport)) return warnings;

        bool checkSchengen = transitCountry == null || SchengenIsoMatch(transitCountry);
        bool checkUk = transitCountry == null || string.Equals(transitCountry, "United Kingdom", StringComparison.OrdinalIgnoreCase);

        if (checkSchengen && SchengenAtvList.Contains(passport))
        {
            warnings.Add(new TransitWarning(passport,
                "Schengen Area",
                "Schengen ATV required — even airside transit through any Schengen airport (e.g. Frankfurt, Paris CDG, Amsterdam) requires an Airport Transit Visa. Apply at the consulate of the first Schengen airport.",
                AlertSeverity.Critical));
        }
        if (checkUk && UkDatvList.Contains(passport))
        {
            warnings.Add(new TransitWarning(passport,
                "United Kingdom",
                "UK Direct Airside Transit Visa (DATV) required for transfers at LHR, LGW, MAN, etc. — even without leaving the international zone. Apply online via gov.uk.",
                AlertSeverity.Critical));
        }
        return warnings;
    }

    public static bool LikelyNeedsTransitVisa(string passport, string transitCountry) =>
        WarningsFor(passport, transitCountry).Any();

    public static IReadOnlyCollection<string> CommonHubs => CommonHubCountries;

    private static bool SchengenIsoMatch(string country) =>
        ComplianceService.SchengenCountries.Contains(country);
}
