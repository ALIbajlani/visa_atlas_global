namespace VisaAtlas.Models;

public class VisaRule
{
    public int Id { get; set; }
    public string OriginCountry { get; set; } = string.Empty;
    public string DestCountry { get; set; } = string.Empty;
    public VisaCategory VisaCategory { get; set; }
    public Requirement Requirement { get; set; }
    public int MaxDuration { get; set; }
    public EntryType EntryType { get; set; }
    public SponsorType SponsorType { get; set; }
    public decimal Cost { get; set; }
    public bool PayAtAirport { get; set; }
    public string ProcessingTime { get; set; } = string.Empty;
    public bool CancellationReq { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime LastVerifiedDate { get; set; } = DateTime.UtcNow;
    public string SourceUrl { get; set; } = string.Empty;
    public bool IsUserEdited { get; set; }

    public string RequirementDisplay => Requirement switch
    {
        Requirement.Exempt => "Visa-Free",
        Requirement.OnArrival => "On-Arrival",
        Requirement.EVisa => "E-Visa",
        Requirement.Required => "Required",
        Requirement.Prohibited => "Prohibited",
        _ => Requirement.ToString()
    };

    public string RouteCode
    {
        get
        {
            if (string.IsNullOrEmpty(Notes) || !Notes.StartsWith("ROUTE ", StringComparison.Ordinal))
                return string.Empty;
            var rest = Notes.Substring(6);
            var stop = rest.IndexOfAny(new[] { ' ', '-' });
            return stop > 0 ? rest.Substring(0, stop) : rest;
        }
    }

    public string RouteName => RouteCode switch
    {
        "A" => "ELECTRONIC EMERGENCY VISA",
        "B" => "ELECTRONIC VISIT VISA",
        "C" => "ELECTRONIC VISA ON ARRIVAL (60 DAYS)",
        "D" => "ELECTRONIC ORDINARY VISA",
        "E" => "ELECTRONIC WORK VISA",
        "K1" => "KRG VISA ON ARRIVAL",
        "K2" => "KRG SPONSORED PRE-APPROVAL",
        _ => Requirement == Requirement.Prohibited ? "PROHIBITED" : "—"
    };

    public string RouteLabel => string.IsNullOrEmpty(RouteCode) ? RouteName : $"{RouteCode} · {RouteName}";

    public string BucketLabel => MaxDuration switch
    {
        <= 0 => "—",
        <= 30 => "≤30 days",
        <= 90 => "≤90 days",
        _ => "≤180 days"
    };

    public string CostDisplay => Cost == 0m ? "—" : $"${Cost:0}";
    public string PayAtAirportDisplay => PayAtAirport ? "Yes" : "No";
    public string SponsorDisplay => SponsorType.ToString();

    public bool IsProhibited => Requirement == Requirement.Prohibited;

    public string OriginFlagPath => Services.CountryFlags.ImagePath(OriginCountry);
    public string DestFlagPath => Services.CountryFlags.ImagePath(DestCountry);
    public string OriginDisplay => OriginCountry;
    public string DestDisplay => DestCountry;
    public string PairDisplay => $"{OriginCountry} → {DestCountry}";

    public int AgeInDays => (int)(DateTime.UtcNow - LastVerifiedDate).TotalDays;

    public bool IsStale => AgeInDays > 180;

    public string FreshnessLabel => AgeInDays switch
    {
        < 30 => "Fresh",
        < 90 => "Recent",
        < 180 => "Aging",
        < 365 => "Stale",
        _ => "Outdated"
    };
}
