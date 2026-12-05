namespace VisaAtlas.Models;

public class Person
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PassportNumber { get; set; } = string.Empty;
    public string Nationality { get; set; } = string.Empty;
    public DateTime? PassportIssued { get; set; }
    public DateTime? PassportExpiry { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string DocumentVaultPath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // --- Identity extras (visa-application criteria) ---
    public string Sex { get; set; } = string.Empty;                 // Male / Female / Other
    public string PlaceOfBirth { get; set; } = string.Empty;
    public string MaritalStatus { get; set; } = string.Empty;       // Single / Married / Divorced / Widowed
    public string FatherName { get; set; } = string.Empty;
    public string MotherName { get; set; } = string.Empty;
    public string Religion { get; set; } = string.Empty;
    public string OtherNationalities { get; set; } = string.Empty;  // comma-separated for dual/triple nationals

    // --- Passport extras ---
    public string PassportIssuePlace { get; set; } = string.Empty;  // Authority / city of issue
    public int? PassportBlankPages { get; set; }                    // Iraq commonly requires 2 blank pages

    // --- Contact ---
    public string EmailAddress { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string HomeAddress { get; set; } = string.Empty;
    public string CityOfResidence { get; set; } = string.Empty;
    public string CountryOfResidence { get; set; } = string.Empty;
    public string EmergencyContactName { get; set; } = string.Empty;
    public string EmergencyContactPhone { get; set; } = string.Empty;

    // --- Employment / Purpose (drives Iraqi visa category & sponsor checks) ---
    public string Profession { get; set; } = string.Empty;
    public string EmployerName { get; set; } = string.Empty;
    public string SponsorInIraq { get; set; } = string.Empty;       // Employer / End Customer / Self / etc.
    public VisaCategory? IntendedVisaCategory { get; set; }
    public string PurposeOfVisit { get; set; } = string.Empty;
    public string DestinationSite { get; set; } = string.Empty;     // e.g. site name / city / facility in Iraq
    public string AddressInIraq { get; set; } = string.Empty;       // hotel / sponsor address while in country
    public string InviterName { get; set; } = string.Empty;         // person or company inviting traveler
    public string InviterPhone { get; set; } = string.Empty;
    public string ArrivalPortOfEntry { get; set; } = string.Empty;  // Baghdad / Basra / Erbil / Najaf / Sulaymaniyah / etc.
    public string MeansOfSupport { get; set; } = string.Empty;      // Self / Employer / Sponsor / Family / Other
    public DateTime? PlannedTravelStart { get; set; }
    public int? PlannedDurationDays { get; set; }

    // --- Iraq-specific risk flags (from rule caveats) ---
    public bool HasIsraeliStamp { get; set; }                       // Iraq refuses passports with Israeli stamps
    public bool TravelingToKurdistan { get; set; }                  // KRG region requires separate KRG visa
    public bool PriorIraqVisa { get; set; }                         // Prior Iraq visa / overstay / denial
    public string PreviousIraqVisitDates { get; set; } = string.Empty; // free text: most-recent visit dates / refusals

    public int? PassportDaysRemaining =>
        PassportExpiry.HasValue
            ? (int)Math.Floor((PassportExpiry.Value.Date - DateTime.UtcNow.Date).TotalDays)
            : (int?)null;

    public string PassportStatus
    {
        get
        {
            if (PassportDaysRemaining is not int d) return "Unknown";
            if (d < 0) return "EXPIRED";
            if (d < 90) return "EXPIRING SOON";
            if (d < 180) return "Renew Soon";
            return "Valid";
        }
    }

    public string DisplayLine =>
        string.IsNullOrWhiteSpace(Nationality)
            ? FullName
            : $"{FullName} · {Nationality}";

    public string NationalityFlagPath => Services.CountryFlags.ImagePath(Nationality);
    public string NationalityDisplay => Nationality;
}
