using VisaAtlas.Models;

namespace VisaAtlas.Services;

public static class DocumentChecklist
{
    public static List<string> Build(VisaRule rule)
    {
        var items = new List<string>
        {
            "Passport with at least 6 months validity beyond travel date",
            "At least 2 blank passport pages"
        };

        switch (rule.Requirement)
        {
            case Requirement.Exempt:
                items.Add("Return / onward ticket");
                items.Add("Proof of accommodation (hotel booking or invitation)");
                items.Add("Sufficient funds for the stay");
                break;

            case Requirement.OnArrival:
                items.Add("Return / onward ticket");
                items.Add("Proof of accommodation");
                items.Add($"Visa fee in cash or accepted card (~${rule.Cost:0} USD)");
                items.Add("Passport-size photographs (typically 2)");
                if (rule.PayAtAirport) items.Add("Local currency for airport fees / arrival card");
                break;

            case Requirement.EVisa:
                items.Add("Online visa application via official portal");
                items.Add($"Visa fee paid online (~${rule.Cost:0} USD)");
                items.Add("Recent digital passport photo (white background)");
                items.Add("Travel itinerary and accommodation confirmation");
                items.Add("Email-able device to display approval at check-in");
                break;

            case Requirement.Required:
                items.Add("Visa application form (signed)");
                items.Add("Recent passport-size photographs (typically 2)");
                items.Add("Travel itinerary (flights + hotel bookings)");
                items.Add("Bank statements (last 3-6 months)");
                items.Add("Letter of invitation (if applicable)");
                items.Add("Travel insurance covering medical / repatriation");
                if (rule.SponsorType == SponsorType.Employer)
                    items.Add("Employer sponsorship letter / employment contract");
                if (rule.SponsorType == SponsorType.Family)
                    items.Add("Sponsor's ID, residence permit and invitation letter");
                items.Add($"Visa fee (~${rule.Cost:0} USD)");
                items.Add("Biometrics appointment (where required)");
                break;

            case Requirement.Prohibited:
                items.Clear();
                items.Add("Travel is not permitted on this passport for the selected destination/category.");
                items.Add("Consider an alternate route, dual-citizenship passport, or seek case-specific guidance.");
                return items;
        }

        if (rule.CancellationReq)
            items.Add("Plan for formal exit / cancellation procedure on departure (residency/work visas)");

        if (!string.IsNullOrWhiteSpace(rule.Notes))
            items.Add($"Note: {rule.Notes}");

        return items;
    }
}
