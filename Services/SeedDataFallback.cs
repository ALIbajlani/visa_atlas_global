using VisaAtlas.Models;

namespace VisaAtlas.Services;

internal static class SeedDataFallback
{
    public static List<VisaRule> Rules => new()
    {
        new VisaRule
        {
            OriginCountry = "United States", DestCountry = "Japan",
            VisaCategory = VisaCategory.Tourist, Requirement = Requirement.Exempt,
            MaxDuration = 90, EntryType = EntryType.Multiple, SponsorType = SponsorType.None,
            Cost = 0m, PayAtAirport = false, ProcessingTime = "Immediate",
            CancellationReq = false, Notes = "Visa-free entry for tourism."
        },
        new VisaRule
        {
            OriginCountry = "United States", DestCountry = "China",
            VisaCategory = VisaCategory.Tourist, Requirement = Requirement.Required,
            MaxDuration = 60, EntryType = EntryType.Single, SponsorType = SponsorType.Self,
            Cost = 140m, PayAtAirport = false, ProcessingTime = "4-10 business days",
            CancellationReq = false, Notes = "L visa required; apply at embassy."
        },
    };
}
