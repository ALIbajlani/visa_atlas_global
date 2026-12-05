namespace VisaAtlas.Models;

public class Passport
{
    public int Id { get; set; }
    public int PersonId { get; set; }
    public string Country { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public DateTime? Issued { get; set; }
    public DateTime? Expiry { get; set; }
    public bool IsPrimary { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? DaysRemaining =>
        Expiry.HasValue
            ? (int)Math.Floor((Expiry.Value.Date - DateTime.UtcNow.Date).TotalDays)
            : (int?)null;

    public string Status
    {
        get
        {
            if (DaysRemaining is not int d) return "Unknown";
            if (d < 0) return "EXPIRED";
            if (d < 90) return "EXPIRING SOON";
            if (d < 180) return "Renew Soon";
            return "Valid";
        }
    }

    public string FlagPath => Services.CountryFlags.ImagePath(Country);

    public string DisplayLine =>
        string.IsNullOrEmpty(Number)
            ? $"{Country} passport"
            : $"{Country} · {Number}";
}
