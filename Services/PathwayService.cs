using VisaAtlas.Models;

namespace VisaAtlas.Services;

public record PathwayDescriptor(
    string Name,
    string Tagline,
    string Glyph,
    VisaCategory[] Categories,
    string Hint);

/// <summary>
/// Maps high-level intents (Digital Nomad, Investor, Ancestry, etc.) to underlying visa categories
/// and surfaces curated advice.
/// </summary>
public static class PathwayService
{
    public static readonly PathwayDescriptor[] Pathways =
    {
        new("Tourism",        "Short visits, leisure",            "",
            new[] { VisaCategory.Tourist },
            "Standard tourist routes — visa-free / VOA / e-Visa where available."),
        new("Business",       "Meetings, conferences",            "",
            new[] { VisaCategory.Business },
            "Business letters of invitation are typically required for full-visa routes."),
        new("Digital Nomad",  "Remote work, 6-12 month stay",     "",
            new[] { VisaCategory.DigitalNomad, VisaCategory.Residency },
            "Look for income thresholds, health insurance & remote-employer letter."),
        new("Investor",       "Golden visa, residency-by-invest", "",
            new[] { VisaCategory.Investor, VisaCategory.Residency },
            "Capital thresholds vary widely. Often grants long-term renewable residency."),
        new("Ancestry",       "Citizenship-by-descent",           "",
            new[] { VisaCategory.Ancestry, VisaCategory.Family },
            "Birth, marriage & naturalisation records are mandatory."),
        new("High-Skilled",   "Tech, healthcare, research",       "",
            new[] { VisaCategory.HighSkilled, VisaCategory.Work },
            "Employer sponsorship + degree/credential verification typically required."),
        new("Family",         "Spouse, children, dependents",     "",
            new[] { VisaCategory.Family, VisaCategory.Residency },
            "Marriage / birth certs, sponsor income proof, biometrics."),
        new("Student",        "University & language schools",    "",
            new[] { VisaCategory.Student },
            "Acceptance letter, tuition proof, accommodation, financial means."),
        new("Medical",        "Treatment & wellness",             "",
            new[] { VisaCategory.Medical },
            "Hospital invitation + financial means + travel insurance."),
        new("Pilgrimage",     "Hajj, Umrah, holy sites",          "",
            new[] { VisaCategory.Pilgrimage },
            "Official quotas, vaccination, return-ticket."),
        new("Transit",        "Airport transfer / connection",    "",
            new[] { VisaCategory.Transit },
            "Many passports need a transit visa even without leaving the airport."),
    };

    public static PathwayDescriptor? FromCategory(VisaCategory c) =>
        Pathways.FirstOrDefault(p => p.Categories.Contains(c));

    public static IEnumerable<VisaCategory> RelatedCategories(VisaCategory c)
    {
        var p = FromCategory(c);
        return p?.Categories ?? new[] { c };
    }
}
