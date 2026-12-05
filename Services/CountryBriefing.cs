using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class CountryProfile
{
    public string Country { get; set; } = string.Empty;
    public string Iso { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;

    // Outbound — what this passport faces visiting other countries
    public int OutVisaFree { get; set; }
    public int OutOnArrival { get; set; }
    public int OutEVisa { get; set; }
    public int OutRequired { get; set; }
    public int OutProhibited { get; set; }
    public int OutTotal => OutVisaFree + OutOnArrival + OutEVisa + OutRequired + OutProhibited;

    // Inbound — what foreign passports face visiting this country
    public int InVisaFree { get; set; }
    public int InOnArrival { get; set; }
    public int InEVisa { get; set; }
    public int InRequired { get; set; }
    public int InProhibited { get; set; }
    public int InTotal => InVisaFree + InOnArrival + InEVisa + InRequired + InProhibited;

    public List<VisaRule> TopVisaFreeDestinations { get; set; } = new();
    public List<VisaRule> TopVisaFreeOrigins { get; set; } = new();

    /// <summary>Rules grouped by category where this country is the origin (passport).</summary>
    public Dictionary<VisaCategory, List<VisaRule>> OutboundByCategory { get; set; } = new();

    /// <summary>Rules grouped by category where this country is the destination.</summary>
    public Dictionary<VisaCategory, List<VisaRule>> InboundByCategory { get; set; } = new();

    public bool IsSchengen { get; set; }

    // Mobility Score = count of destinations open to this passport (Exempt + OnArrival + EVisa)
    // Global Rank = dense rank across all origin countries by Mobility Score (1 = best).
    public int MobilityScore { get; set; }
    public int GlobalRank { get; set; }
    // Welcoming Score = count of foreign passports allowed in (Exempt + OnArrival + EVisa).
    // Welcoming Rank = dense rank across all destinations (1 = most welcoming).
    public int WelcomingScore { get; set; }
    public int WelcomingRank { get; set; }
    public int TotalCountriesRanked { get; set; }

    public List<TransitVisaAdvisor.TransitWarning> TransitWarnings { get; set; } = new();

    /// <summary>
    /// Returns the hand-curated long-form briefing if one exists for this country
    /// (Iraq today; expandable via the dictionary in CountryBriefing).
    /// </summary>
    public string? CuratedNotes { get; set; }
}

/// <summary>
/// Generates a CountryProfile for any country by running a few queries against
/// VisaFilterService and then enriching with curated content where available.
/// </summary>
public class CountryBriefing
{
    private readonly VisaFilterService _filter;
    private readonly MobilityIndex _mobility;
    public CountryBriefing(VisaFilterService filter, MobilityIndex mobility)
    {
        _filter = filter;
        _mobility = mobility;
    }

    public async Task<CountryProfile> BuildAsync(string country)
    {
        var profile = new CountryProfile
        {
            Country = country,
            Iso = CountryFlags.Iso(country),
            Region = CountryRegions.For(country),
            IsSchengen = ComplianceService.SchengenCountries.Contains(country),
            TransitWarnings = TransitVisaAdvisor.WarningsFor(country),
            CuratedNotes = LookupCurated(country)
        };

        // All-category sweep so we can build the per-category breakdown.
        var allOutRules = await _filter.QueryAsync(new VisaFilter { OriginCountry = country });
        var allInRules = await _filter.QueryAsync(new VisaFilter { DestCountry = country });
        profile.OutboundByCategory = allOutRules
            .GroupBy(r => r.VisaCategory)
            .ToDictionary(g => g.Key, g => g.ToList());
        profile.InboundByCategory = allInRules
            .GroupBy(r => r.VisaCategory)
            .ToDictionary(g => g.Key, g => g.ToList());

        // Tourist-only stats for the headline cards (most familiar use case).
        var outRules = await _filter.QueryAsync(new VisaFilter
        {
            OriginCountry = country,
            Category = VisaCategory.Tourist
        });
        profile.OutVisaFree = outRules.Count(r => r.Requirement == Requirement.Exempt);
        profile.OutOnArrival = outRules.Count(r => r.Requirement == Requirement.OnArrival);
        profile.OutEVisa = outRules.Count(r => r.Requirement == Requirement.EVisa);
        profile.OutRequired = outRules.Count(r => r.Requirement == Requirement.Required);
        profile.OutProhibited = outRules.Count(r => r.Requirement == Requirement.Prohibited);

        profile.TopVisaFreeDestinations = outRules
            .Where(r => r.Requirement == Requirement.Exempt
                     || r.Requirement == Requirement.OnArrival
                     || r.Requirement == Requirement.EVisa)
            .OrderByDescending(r => r.MaxDuration)
            .ThenBy(r => r.DestCountry)
            .Take(10)
            .ToList();

        // Inbound — country as the destination
        var inRules = await _filter.QueryAsync(new VisaFilter
        {
            DestCountry = country,
            Category = VisaCategory.Tourist
        });
        profile.InVisaFree = inRules.Count(r => r.Requirement == Requirement.Exempt);
        profile.InOnArrival = inRules.Count(r => r.Requirement == Requirement.OnArrival);
        profile.InEVisa = inRules.Count(r => r.Requirement == Requirement.EVisa);
        profile.InRequired = inRules.Count(r => r.Requirement == Requirement.Required);
        profile.InProhibited = inRules.Count(r => r.Requirement == Requirement.Prohibited);

        profile.TopVisaFreeOrigins = inRules
            .Where(r => r.Requirement == Requirement.Exempt
                     || r.Requirement == Requirement.OnArrival
                     || r.Requirement == Requirement.EVisa)
            .OrderByDescending(r => r.MaxDuration)
            .ThenBy(r => r.OriginCountry)
            .Take(10)
            .ToList();

        var passportRank = await _mobility.GetPassportRankAsync(country);
        var welcomingRank = await _mobility.GetWelcomingRankAsync(country);
        if (passportRank != null)
        {
            profile.MobilityScore = passportRank.Score;
            profile.GlobalRank = passportRank.Rank;
            profile.TotalCountriesRanked = passportRank.TotalCountries;
        }
        if (welcomingRank != null)
        {
            profile.WelcomingScore = welcomingRank.Score;
            profile.WelcomingRank = welcomingRank.Rank;
            if (profile.TotalCountriesRanked == 0)
                profile.TotalCountriesRanked = welcomingRank.TotalCountries;
        }

        return profile;
    }

    private static string? LookupCurated(string country)
    {
        if (CuratedNotes.TryGetValue(country, out var text)) return text;
        return null;
    }

    /// <summary>
    /// Hand-written long-form notes for specific countries. Add more entries here
    /// over time. Plain text — UI renders paragraphs split on blank lines.
    /// </summary>
    private static readonly Dictionary<string, string> CuratedNotes =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["Iraq"] = """
VISA GUIDE
Region: Middle East
Country: Iraq
Duration: Less Than 30 Days
Last Updated: 2026-02-27

Three electronic visa routes cover stays of 30 days or less. The right one depends on what you will do in Iraq, who sponsors the visa, and your nationality.


==============================================
ROUTE A  —  ELECTRONIC EMERGENCY VISA  ($202)
==============================================

SPONSOR
A company in Iraq: your employer's local entity or the client you are visiting.

ALLOWED ACTIVITIES
Hands-on Work, Receive Classroom Training, OJT, Provide Training, Attend Business Meetings, Technical Advice.

MAX DURATION / VALIDITY
Allowed to stay in country 30 days from entry date. The visa approval letter must be used within its validity period.

TIME ALLOWED PER VISIT
30 days.

PROCESSING TIME
2-3 weeks. Applications go through a security check by the Iraqi authorities, so processing times vary.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
No.

CAN IT BE EXTENDED IN COUNTRY?
No.

MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR
Unlimited.

ON ARRIVAL
Travel with the visa approval letter and present it to the immigration officer at the airport to receive the visa sticker and entry stamp. No further fees are paid on arrival.

COST
USD 202, paid online when the application is submitted.

CAVEATS
- Passport must NOT contain any Israeli stamp or visa sticker.
- The following sites/cities require a KURDISTAN visa, not an Iraq visa:
   - Sites: Erbil, Sulaymaniyah, Qaiwan, Bazyan, Dohok
   - Cities: Erbil, Sulaymaniya, Dohok


==============================================
ROUTE B  —  ELECTRONIC VISIT VISA  ($118)
==============================================

SPONSOR
A company in Iraq: your employer's local entity or the client you are visiting.

ALLOWED ACTIVITIES
Receive Classroom Training, OJT, Provide Training, Attend Business Meetings, Technical Advice.
(NO hands-on work.)

MAX DURATION / VALIDITY
Allowed to stay in country 30 days from entry date. The visa approval letter must be used within its validity period.

TIME ALLOWED PER VISIT
30 days.

PROCESSING TIME
2-3 weeks. Applications go through a security check by the Iraqi authorities, so processing times vary.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
No.

CAN IT BE EXTENDED IN COUNTRY?
No.

MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR
Unlimited.

ON ARRIVAL
Travel with the visa approval letter and present it to the immigration officer at the airport to receive the visa sticker and entry stamp. No further fees are paid on arrival.

COST
USD 118, paid online when the application is submitted.

CAVEATS
- Passport must NOT contain any Israeli stamp or visa sticker.
- The following sites/cities require a KURDISTAN visa, not an Iraq visa:
   - Sites: Erbil, Sulaymaniyah, Qaiwan, Bazyan, Dohok
   - Cities: Erbil, Sulaymaniya, Dohok


==============================================
ROUTE C  —  ELECTRONIC VOA (60 DAYS)  ($156)
==============================================

SPONSOR
No sponsorship required.

ALLOWED ACTIVITIES
Hands-on Work, Receive Classroom Training, OJT, Provide Training, Attend Business Meetings, Technical Advice.

MAX DURATION / VALIDITY
60 days. The visa must be used within 60 days from the date of issue.

TIME ALLOWED PER VISIT
60 days.

PROCESSING TIME
1 business day.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
No.

CAN IT BE EXTENDED IN COUNTRY?
No.

MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR
Unlimited.

HOW TO APPLY
1. Apply on the Iraq government e-visa portal before travel and pay the fee online.
2. The visa-on-arrival sticker is stamped in your passport when you land.

COST
USD 156, paid online by the traveler when applying on the portal.

CAVEATS
- Passport must NOT contain any Israeli stamp or visa sticker.
- The following sites/cities require a KURDISTAN visa, not an Iraq visa:
   - Sites: Erbil, Sulaymaniyah, Qaiwan, Bazyan, Dohok
   - Cities: Erbil, Sulaymaniya, Dohok


==============================================
NATIONALITIES
==============================================

VOA / EXEMPT CITIZENS
- Routes A and B: None.
- Route C — Iraq VOA-eligible (44 nationalities):
  USA, UK, France, Russia, China, Germany, Italy, Belgium, Luxembourg, Holland (Netherlands), Denmark, Ireland, Switzerland, Greece, Spain, Portugal, Sweden, Austria, Finland, Estonia, Poland, Czech Republic, Slovakia, Slovenia, Cyprus, Latvia, Lithuania, Malta, Hungary, Bulgaria, Romania, Croatia, Australia, Canada, South Korea, Japan, Lebanon, New Zealand, UAE, Saudi Arabia, Oman, Bahrain, Kuwait, Qatar.

CAN BE PROCESSED IN HOST COUNTRY
- Routes A and B: all countries whose citizens are NOT eligible for VOA (e.g. Egypt, Pakistan, India, Algeria, Argentina, Mexico, Brazil, Malaysia, etc.).
- Route C: apply on the Iraq government e-visa portal to get approval before travel.

CONSULAR VISA REQUIRED
None (all three routes are electronic).

RESTRICTED CITIZENSHIPS
- Routes A and B: citizens of Afghanistan and Bangladesh may experience longer processing times.
- Route C: None.

PROHIBITED CITIZENSHIPS
Israel — and anyone holding an Israeli stamp or visa sticker on their passport.


==============================================
DOCUMENT CHECKLIST
==============================================

TRAVELER — Routes A and B
1. Passport copy — valid for at least 6 months from departure date and with at least 2 blank side-by-side pages.
2. Indian nationality: include first and last pages of the passport.
3. Photo with white background.
** For Egyptian nationals (in some cases): original birth certificate attested by the home-country Ministry of Foreign Affairs and the Iraqi Embassy in the home country, submitted with the application. **

TRAVELER — Route C
1. Original passport — valid for at least 6 months from departure date and with at least 2 blank side-by-side pages.
2. Photo with white background.

SPONSOR — Routes A and B
The sponsoring company in Iraq submits the application together with its own company documents.

SPONSOR — Route C
None. The traveler applies directly.


==============================================
OVERSTAY AND EXIT VISA
==============================================

IS AN EXIT VISA NEEDED?
- Routes A and B: Yes — only for overstay cases. An exit visa must be issued.
- Route C: Yes — only for overstay cases. The departure visa is obtained at the airport.

WHEN
- Routes A and B: if the visa expires and the traveler overstays. The exit visa allows 10 more days in the country.
- Route C: only for overstay cases. The departure visa is obtained at the airport.

STEPS TO BE TAKEN
- Routes A and B: the exit visa is issued by the Iraqi immigration authorities on presentation of:
  1. Original passport.
  2. A support letter from the sponsoring company.
- Route C: the traveler applies for the departure visa at the airport and pays the fee.


Date Last Updated (YYYY-MM-DD): 2026-02-27

==============================================
DURATION: LESS THAN 90 DAYS
==============================================

Two visa routes are available for stays of 31-90 days. The VOA route (Route C, same as in the ≤30 bucket) is the only option for the 44 VOA-eligible nationalities; all other nationalities use the Ordinary route.


----------------------------------------------
ROUTE D  —  ELECTRONIC ORDINARY VISA  ($159)
----------------------------------------------

SPONSOR
A company registered in Iraq.

ALLOWED ACTIVITIES
Hands-on Work, Receive Classroom Training, OJT, Provide Training, Attend Business Meetings, Technical Advice.

MAX DURATION / VALIDITY
The visa approval letter must be used within 60 days from the date of issue. Stay duration: up to 60 days from entry date.

TIME ALLOWED PER VISIT
60 days.

PROCESSING TIME
30-32 business days from document submission.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
No.

CAN IT BE EXTENDED IN COUNTRY?
No.

MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR
Unlimited.

ON ARRIVAL
Travel with the visa approval letter and present it to the immigration officer at the airport to receive the visa sticker and entry stamp. No further fees are paid on arrival.

COST
USD 159, paid online when the application is submitted.

CAVEATS
- Passport must NOT contain any Israeli stamp or visa sticker.
- The following sites/cities require a KURDISTAN visa, not an Iraq visa:
   - Sites: Erbil, Sulaymaniyah, Qaiwan, Bazyan, Dohok
   - Cities: Erbil, Sulaymaniya, Dohok

ELIGIBILITY (for the ≤90-day bucket)
- Used by all nationalities NOT on the VOA-eligible list (e.g. Egypt, Pakistan, India, Algeria, Argentina, Mexico, Brazil, Malaysia, etc.).
- VOA-eligible nationalities use Route C (Electronic VOA) instead.

RESTRICTED / PROHIBITED CITIZENSHIPS
- Restricted (longer processing time): Afghanistan, Bangladesh.
- Prohibited: Israel and anyone holding an Israeli stamp/visa.

DOCUMENT CHECKLIST
Traveler: passport copy valid 6+ months with 2 blank side-by-side pages; photo with white background. Indian nationals: first and last pages of passport. Egyptian nationals (in some cases): original birth certificate attested by the home-country Ministry of Foreign Affairs and the Iraqi Embassy.
Sponsor: the sponsoring company submits the application with its own company documents.

OVERSTAY
An exit visa is needed only for overstay cases; it allows 10 more days in the country. It is issued on presentation of the original passport and a support letter from the sponsoring company.


----------------------------------------------
ROUTE C  —  ELECTRONIC VOA (60 DAYS)  ($156)
----------------------------------------------

Same as the Route C documented in the ≤30 days bucket above:
- VOA-eligible 44 nationalities only.
- 60-day stay, single entry, $156, no sponsor required.
- 1 business day processing via the Iraq government e-visa portal.
- Departure visa obtained at the airport for overstay cases.

==============================================
DURATION: LESS THAN 180 DAYS
==============================================

One visa route is available for stays of 91-180 days: the Electronic Work Visa. There is no VOA option at this duration. It is used by all nationalities NOT on the VOA-eligible list.


----------------------------------------------
ROUTE E  —  ELECTRONIC WORK VISA  ($242)
----------------------------------------------

SPONSOR
A company in Iraq: your employer's local entity or the client you are visiting.

ALLOWED ACTIVITIES
Hands-on Work, Receive Classroom Training, OJT, Provide Training, Attend Business Meetings, Technical Advice.

MAX DURATION / VALIDITY
The visa approval letter must be used within 90 days from the date of issue. Stay duration: up to 180 days from entry date.

TIME ALLOWED PER VISIT
180 days.

PROCESSING TIME
30-32 business days from document submission.

NUMBER OF ENTRIES
Multiple.

CAN THE VISA BE EXTENDED?
No.

CAN IT BE EXTENDED IN COUNTRY?
No.

MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR
Unlimited.

ON ARRIVAL
Travel with the visa approval letter and present it to the immigration officer at the airport to receive the visa sticker and entry stamp. No further fees are paid on arrival.

COST
USD 242, paid online when the application is submitted.

CAVEATS
- Passport must NOT contain any Israeli stamp or visa sticker.
- The following sites/cities require a KURDISTAN visa, not an Iraq visa:
   - Sites: Erbil, Sulaymaniyah, Qaiwan, Bazyan, Dohok
   - Cities: Erbil, Sulaymaniya, Dohok

EMPLOYER REQUIREMENTS
- A local hiring quota applies: 4 Iraqi employees for every 1 foreign employee.

ELIGIBILITY (for the ≤180-day bucket)
- Used by all nationalities NOT on the VOA-eligible list (e.g. Egypt, Pakistan, India, Algeria, Argentina, Mexico, Brazil, Malaysia, etc.).
- VOA-eligible nationalities have no visa-on-arrival option at this duration.

RESTRICTED / PROHIBITED CITIZENSHIPS
- Restricted (longer processing time): Afghanistan, Bangladesh.
- Prohibited: Israel and anyone holding an Israeli stamp/visa.

DOCUMENT CHECKLIST
Traveler: passport copy valid 6+ months with 2 blank side-by-side pages; photo with white background. Indian nationals: first and last pages of passport. Egyptian nationals (in some cases): original birth certificate attested by the home-country Ministry of Foreign Affairs and the Iraqi Embassy.
Sponsor: the sponsoring company submits the application with its own company documents.

OVERSTAY
An exit visa is needed only for overstay cases; it allows 10 more days in the country. It is issued on presentation of the original passport and a support letter from the sponsoring company.


""",
        ["United Arab Emirates"] = """
VISA GUIDE
Region: Middle East
Country: United Arab Emirates
Duration: Less Than 30 Days
Last Updated: 2026-05-18

Three visa pathways cover stays of 30 days or less. Pick the one matching your nationality and activity. VOA is the simplest and free; transit and prearranged tourism cover everyone else.


==============================================
ROUTE A  —  UAE 96-HOUR TRANSIT VISA  ($49)
==============================================

SPONSOR
Emirates Airline (carrier-sponsored transit).

ALLOWED ACTIVITIES
Short stopover, sightseeing during transit. No work permitted.

MAX DURATION / VALIDITY
Visa valid 30 days from issue date. Stay duration: 96 hours from arrival.

TIME ALLOWED PER VISIT
4 days.

PROCESSING TIME
3-4 business days via Emirates / VFS Global.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
No.

HOW TO APPLY
Apply online through emirates.com Manage Booking. Visa is issued electronically — no consular visit required.

COST
USD 49 (inclusive of VAT and processing fees).

CAVEATS
- Only available to passengers with a confirmed Emirates ticket transiting through Dubai.
- Itinerary into and out of Dubai must be on a single PNR with Emirates flights.
- Other-carrier itineraries are not eligible.


==============================================
ROUTE B  —  UAE TOURISM 30-DAY SINGLE-ENTRY VISA  ($90)
==============================================

SPONSOR
Self-sponsored OR UAE-resident relative.

ALLOWED ACTIVITIES
Tourism, family visits, business meetings. No employment permitted.

MAX DURATION / VALIDITY
Valid 60 days from issue date. Stay duration: 30 days from entry. Extendable +30 days for USD 230 at the airport extension office.

TIME ALLOWED PER VISIT
30 days (extendable to 60).

PROCESSING TIME
3-4 business days via Emirates / VFS Global.

NUMBER OF ENTRIES
Single.

CAN THE VISA BE EXTENDED?
Yes — one 30-day extension allowed (USD 230). Extension can be done at airport office only.

HOW TO APPLY
Apply online through emirates.com Manage Booking; no consular visit required. Visa stamped at DXB on arrival.

COST
USD 90 + VFS processing fee. Non-refundable once issued and utilised.

CAVEATS
- Passport must be valid 6+ months from arrival date.
- Machine-readable passports only; handwritten passports rejected.
- Confirmed hotel reservation OR valid tenancy contract with sponsor required.
- Return Emirates ticket required (must start with code "EK", ticket number starts with "176").


==============================================
ROUTE C  —  UAE VISA ON ARRIVAL (FREE)
==============================================

SPONSOR
No sponsorship required.

ALLOWED ACTIVITIES
Tourism, family visits, business meetings. No employment permitted.

MAX DURATION / VALIDITY
Three tiers based on nationality:
- 30-day single entry (Andorra, Brunei, Hong Kong, Kazakhstan, Macau, Malaysia, Mauritius, Monaco, Mongolia, Ireland, Ukraine, Uzbekistan, Vatican City — 14 nations).
- 90-day multi-entry, valid 6 months from issue (74 nations including USA, UK, EU, Japan, China, Australia, Israel, Korea, Singapore, Russia, Canada).
- 180-day multi-entry, valid 6 months from issue (Mexico only).

TIME ALLOWED PER VISIT
30, 90, or 180 days depending on tier (see above).

PROCESSING TIME
Immediate — stamped at DXB on arrival, free of charge.

NUMBER OF ENTRIES
Single (30-day tier) OR Multiple (90- and 180-day tiers).

CAN THE VISA BE EXTENDED?
European 90-day VOA holders can apply for a pre-arranged visit visa after the VOA is fully utilised. Others: re-apply through Route B/D as needed.

HOW TO APPLY
Disembark, proceed to immigration, present passport — visa stamped on arrival, no fee.

COST
Free (USD 0).

INDIA — SPECIAL CASE (USD 63, 14-day single)
Indian passport holders with one of these qualifying permits/visas can obtain a 14-day single-entry VOA at DXB for USD 63 (apply via emirates.com Manage Booking):
- US Green Card OR valid US visa (min 6-month validity).
- UK residence permit OR valid UK visa (incl. e-Visa).
- EU residence permit OR valid EU visa (Austria, Belgium, Bulgaria, Croatia, Cyprus, Czech Republic, Denmark, Estonia, Finland, France, Germany, Greece, Hungary, Ireland, Italy, Latvia, Lithuania, Luxembourg, Malta, Netherlands, Poland, Portugal, Romania, Slovakia, Slovenia, Spain, Sweden).
- Residence permit from Australia, Canada, Japan, New Zealand, Republic of Korea, or Singapore (min 6 months).

CAVEATS
- Passport must be valid 6+ months from arrival date.
- Dubai Immigration may conduct random eye screening; visitors asked must present a hard copy of their visa number confirmation page (AED 30 fee for on-site reprint, AED only).
- As of 29 April 2016, GCC residence permit holders must apply for a UAE visa before arriving in Dubai.
- Israel: ELIGIBLE for 90-day multi-entry VOA per Emirates' published list (verify against latest UAE federal policy before travel).


==============================================
NATIONALITIES
==============================================

VOA / EXEMPT CITIZENS
- 30-day VOA (14 nations): Andorra, Brunei, Hong Kong, Kazakhstan, Macau, Malaysia, Mauritius, Monaco, Mongolia, Republic of Ireland, Ukraine, Uzbekistan, Vatican City.
- 90-day VOA (74 nations): Albania, Argentina, Armenia, Austria, Australia, Azerbaijan, Bahamas, Barbados, Belarus, Belgium, Bosnia, Brazil, Bulgaria, Canada, Chile, China, Colombia, Costa Rica, Croatia, Cyprus, Czech Republic, Denmark, Ecuador, El Salvador, Estonia, Fiji, Finland, France, Georgia, Germany, Greece, Honduras, Hungary, Iceland, Israel, Italy, Japan, Kiribati, Kosovo, Latvia, Liechtenstein, Lithuania, Luxembourg, Macedonia, Maldives, Malta, Moldova, Montenegro, Nauru, Netherlands, New Zealand, Norway, Paraguay, Peru, Poland, Portugal, Guyana, Romania, Russian Federation, Saint Vincent and the Grenadines, San Marino, Serbia, Seychelles, Singapore, Slovakia, Slovenia, Solomon Islands, South Korea, Spain, Sweden, Switzerland, United Kingdom, United States, Uruguay.
- 180-day VOA: Mexico only.
- India: $63 / 14-day VOA if holding qualifying foreign permit/visa (see Route C above).

CAN BE PROCESSED IN HOST COUNTRY
- Routes A and B: all nationalities — apply through Emirates / VFS Global.
- Route C VOA: stamped on arrival, no processing in host country needed.

ADDITIONAL DOCUMENTS BY NATIONALITY
- Afghanistan: National ID Card (Tazkira ID) required.
- Iraq: National ID Card required.
- Pakistan: National ID Card required.

RESTRICTED / PROHIBITED CITIZENSHIPS
None published by UAE federal policy as of last update. Entry remains subject to immigration approval on arrival.


==============================================
DOCUMENT CHECKLIST
==============================================

TRAVELER — All routes
1. Passport valid 6+ months from arrival, machine-readable, with the external cover page copied.
2. Recent colour photograph (white background).
3. Confirmed hotel reservation OR tenancy contract with UAE-resident sponsor (with proof of relationship — birth certificate, marriage certificate, family book if applicable).
4. Return Emirates ticket (or codeshare EK flight, ticket starting with "176"). Hotel dates must match ticket dates.

SPONSOR (Route B if family-sponsored)
- Emirates / dnata staff: valid Staff ID (front & back) + UAE residency.
- Govt / semi-govt: valid Salary Certificate in Arabic + UAE residency.
- Free zone: Salary Certificate from Free Zone Authority + UAE residency.
- Private sector: Labour Contract copy from MOHRE + UAE residency.
- Investor/Partner: valid Trade Licence + UAE residency.
- UAE Golden Visa holder: Salary Certificate + UAE residency.

MINIMUM SPONSOR SALARY (for family-sponsored Route B)
- Wife / Children / Parents / Parents-in-law: AED 4,000.
- Brothers / Sisters / Dependants: AED 5,500.
- Brothers / Sisters-in-law: AED 7,000.
- Friends and other relatives: AED 10,000 + refundable AED 1,000 deposit (claimable within 2 years).


==============================================
OVERSTAY AND CANCELLATION
==============================================

IS CANCELLATION NEEDED?
- Routes A, B, C, D: No (short-stay visas auto-expire). Overstay triggers a daily fine — clear at the airport before departure.
- Route E (Employment/Residence): Yes — sponsor must initiate cancellation through MOHRE / ICA when employment ends; Emirates ID and residency cancellation required before exit.

OVERSTAY FINES
AED 100 per day from the day after the visa expires. Sponsor or applicant liable. Refund of visa fee before processing: AED 50 deducted on refund; visa fees non-refundable once issued and utilised.


Date Last Updated (YYYY-MM-DD): 2026-05-18

==============================================
DURATION: LESS THAN 90 DAYS
==============================================

Two pathways cover 31-90 day stays. Route C (90-day VOA) covers 74 nationalities at no cost. Route D (prearranged tourism) is open to anyone for $231.


----------------------------------------------
ROUTE D  —  UAE TOURISM 60-DAY MULTI-ENTRY VISA  ($231)
----------------------------------------------

SPONSOR
Self-sponsored OR UAE-resident relative.

ALLOWED ACTIVITIES
Tourism, family visits, business meetings, multi-trip access. No employment permitted.

MAX DURATION / VALIDITY
Valid 60 days from issue date. Stay duration: 60 days from first entry. Extendable +30 days for USD 230 at the airport extension office.

TIME ALLOWED PER VISIT
60 days from first entry (extendable to 90).

PROCESSING TIME
3-4 business days via Emirates / VFS Global.

NUMBER OF ENTRIES
Multiple.

HOW TO APPLY
Apply online through emirates.com Manage Booking; visa stamped at DXB on arrival.

COST
USD 231 + VFS processing fee. Non-refundable once issued and utilised.

CAVEATS
- Passport must be valid 6+ months from arrival.
- Machine-readable passports only.
- Confirmed hotel reservation OR tenancy contract with sponsor required.

ELIGIBILITY (for the ≤90-day bucket)
- Open to all nationalities — Route D is the universal prearranged option.
- VOA-eligible 74 nations (see Route C) may prefer the free Route C instead.


----------------------------------------------
ROUTE C  —  UAE VOA 90-DAY MULTI-ENTRY (FREE)
----------------------------------------------

Same as Route C documented in the ≤30 days bucket above (90-day tier):
- 74 VOA-eligible nationalities only.
- 90-day stay, multi-entry, free, valid 6 months from issue.
- Stamped at DXB on arrival, no advance processing.


==============================================
DURATION: LESS THAN 180 DAYS
==============================================

Two pathways cover 91-180 day stays. Route C (180-day VOA) is Mexico-only and free. Route E (employment/residence) requires a UAE sponsor and is the only path for everyone else needing >90 days.


----------------------------------------------
ROUTE E  —  UAE EMPLOYMENT / RESIDENCE VISA  (~$1000)
----------------------------------------------

SPONSOR
UAE employer (mainland LLC, free-zone entity, or Golden Visa sponsor).

ALLOWED ACTIVITIES
Hands-on work, long-term residence, Emirates ID issuance, dependent sponsorship.

MAX DURATION / VALIDITY
Residency visa initially valid 2-3 years (renewable). The "180-day" reference is the entry permit window — the employee must enter the UAE within 6 months of approval letter issuance and complete medical + biometrics within 60 days of entry.

TIME ALLOWED PER VISIT
Multi-entry, unlimited stays during residency validity.

PROCESSING TIME
4-8 weeks: entry permit → arrival → medical fitness test → biometrics → residency stamping → Emirates ID issuance.

NUMBER OF ENTRIES
Multiple.

HOW TO APPLY
1. Sponsor applies for entry permit through MOHRE / ICA / free zone authority.
2. The employee arrives on the entry permit.
3. The employee completes medical fitness (AED 350-1,000).
4. Tawjeeh orientation (private sector).
5. Emirates ID biometrics.
6. Residency stamp + Emirates ID card delivery.

COST
Varies by emirate, free zone, and sponsor — typical employer-borne range: USD 1,000-3,000 (entry permit + medical + Emirates ID + stamping + status change if already in-country). VERIFY against current sponsor quotation.

CAVEATS
- Sponsor-driven — the employee cannot self-apply.
- Background check, medical fitness, and Tawjeeh orientation required.
- Free zones (DIFC, DMCC, ADGM, etc.) have separate streamlined processes vs. mainland LLCs.
- Check the current ICA / MOHRE fee schedule before applying.

EMPLOYER REQUIREMENTS
- QUOTA: Mainland LLCs subject to Emiratisation quotas in certain sectors.
- RATIO: Varies by sector and emirate; consult MOHRE Emiratisation policy.
- CONTRACTUAL: MOHRE-registered labour contract required for private sector.
- Other: Free-zone entities exempt from Emiratisation.

ELIGIBILITY (for the ≤180-day bucket)
- Used by anyone needing employment in the UAE.
- Mexico holders have the alternative free Route C VOA (180-day multi-entry) for tourism.

CANCELLATION / OVERSTAY
Yes — sponsor must cancel through MOHRE/ICA when employment ends. The employee has a grace period (typically 30 days) to exit or transfer sponsorship before fines accrue.


----------------------------------------------
ROUTE C  —  UAE VOA 180-DAY MULTI-ENTRY (FREE, MEXICO ONLY)
----------------------------------------------

Same as Route C documented in the ≤30 days bucket above (180-day tier):
- Mexico only.
- 180-day stay, multi-entry, free, valid 6 months from issue.
- Stamped at DXB on arrival, no advance processing.


""",
    };
}
