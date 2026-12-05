namespace VisaAtlas.Services;

/// <summary>
/// Maps country names (as used in the passport-index dataset and our seed JSON)
/// to ISO 3166-1 alpha-2 codes. Used for both ImagePath() (real PNG flag bundled
/// in Assets/Flags) and For() (Unicode flag emoji — kept for completeness, but
/// Windows fonts deliberately do NOT render flag emojis as flags).
/// </summary>
public static class CountryFlags
{
    private static readonly Dictionary<string, string> NameToIso =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["Afghanistan"] = "AF",
        ["Albania"] = "AL",
        ["Algeria"] = "DZ",
        ["Andorra"] = "AD",
        ["Angola"] = "AO",
        ["Antigua and Barbuda"] = "AG",
        ["Argentina"] = "AR",
        ["Armenia"] = "AM",
        ["Australia"] = "AU",
        ["Austria"] = "AT",
        ["Azerbaijan"] = "AZ",
        ["Bahamas"] = "BS",
        ["Bahrain"] = "BH",
        ["Bangladesh"] = "BD",
        ["Barbados"] = "BB",
        ["Belarus"] = "BY",
        ["Belgium"] = "BE",
        ["Belize"] = "BZ",
        ["Benin"] = "BJ",
        ["Bhutan"] = "BT",
        ["Bolivia"] = "BO",
        ["Bosnia and Herzegovina"] = "BA",
        ["Botswana"] = "BW",
        ["Brazil"] = "BR",
        ["Brunei"] = "BN",
        ["Bulgaria"] = "BG",
        ["Burkina Faso"] = "BF",
        ["Burundi"] = "BI",
        ["Cambodia"] = "KH",
        ["Cameroon"] = "CM",
        ["Canada"] = "CA",
        ["Cape Verde"] = "CV",
        ["Cabo Verde"] = "CV",
        ["Central African Republic"] = "CF",
        ["Chad"] = "TD",
        ["Chile"] = "CL",
        ["China"] = "CN",
        ["Colombia"] = "CO",
        ["Comoros"] = "KM",
        ["Congo"] = "CG",
        ["Republic of the Congo"] = "CG",
        ["Costa Rica"] = "CR",
        ["Croatia"] = "HR",
        ["Cuba"] = "CU",
        ["Cyprus"] = "CY",
        ["Czech Republic"] = "CZ",
        ["Czechia"] = "CZ",
        ["Denmark"] = "DK",
        ["Djibouti"] = "DJ",
        ["Dominica"] = "DM",
        ["Dominican Republic"] = "DO",
        ["DR Congo"] = "CD",
        ["Democratic Republic of the Congo"] = "CD",
        ["DRC"] = "CD",
        ["Ecuador"] = "EC",
        ["Egypt"] = "EG",
        ["El Salvador"] = "SV",
        ["Equatorial Guinea"] = "GQ",
        ["Eritrea"] = "ER",
        ["Estonia"] = "EE",
        ["Eswatini"] = "SZ",
        ["Swaziland"] = "SZ",
        ["Ethiopia"] = "ET",
        ["Fiji"] = "FJ",
        ["Finland"] = "FI",
        ["France"] = "FR",
        ["Gabon"] = "GA",
        ["Gambia"] = "GM",
        ["Georgia"] = "GE",
        ["Germany"] = "DE",
        ["Ghana"] = "GH",
        ["Greece"] = "GR",
        ["Grenada"] = "GD",
        ["Guatemala"] = "GT",
        ["Guinea"] = "GN",
        ["Guinea-Bissau"] = "GW",
        ["Guyana"] = "GY",
        ["Haiti"] = "HT",
        ["Honduras"] = "HN",
        ["Hong Kong"] = "HK",
        ["Hungary"] = "HU",
        ["Iceland"] = "IS",
        ["India"] = "IN",
        ["Indonesia"] = "ID",
        ["Iran"] = "IR",
        ["Iraq"] = "IQ",
        ["Ireland"] = "IE",
        ["Israel"] = "IL",
        ["Italy"] = "IT",
        ["Ivory Coast"] = "CI",
        ["Cote d'Ivoire"] = "CI",
        ["Cote D'Ivoire"] = "CI",
        ["Jamaica"] = "JM",
        ["Japan"] = "JP",
        ["Jordan"] = "JO",
        ["Kazakhstan"] = "KZ",
        ["Kenya"] = "KE",
        ["Kiribati"] = "KI",
        ["Kosovo"] = "XK",
        ["Kuwait"] = "KW",
        ["Kyrgyzstan"] = "KG",
        ["Laos"] = "LA",
        ["Latvia"] = "LV",
        ["Lebanon"] = "LB",
        ["Lesotho"] = "LS",
        ["Liberia"] = "LR",
        ["Libya"] = "LY",
        ["Liechtenstein"] = "LI",
        ["Lithuania"] = "LT",
        ["Luxembourg"] = "LU",
        ["Macao"] = "MO",
        ["Macau"] = "MO",
        ["Madagascar"] = "MG",
        ["Malawi"] = "MW",
        ["Malaysia"] = "MY",
        ["Maldives"] = "MV",
        ["Mali"] = "ML",
        ["Malta"] = "MT",
        ["Marshall Islands"] = "MH",
        ["Mauritania"] = "MR",
        ["Mauritius"] = "MU",
        ["Mexico"] = "MX",
        ["Micronesia"] = "FM",
        ["Moldova"] = "MD",
        ["Monaco"] = "MC",
        ["Mongolia"] = "MN",
        ["Montenegro"] = "ME",
        ["Morocco"] = "MA",
        ["Mozambique"] = "MZ",
        ["Myanmar"] = "MM",
        ["Burma"] = "MM",
        ["Namibia"] = "NA",
        ["Nauru"] = "NR",
        ["Nepal"] = "NP",
        ["Netherlands"] = "NL",
        ["New Zealand"] = "NZ",
        ["Nicaragua"] = "NI",
        ["Niger"] = "NE",
        ["Nigeria"] = "NG",
        ["North Korea"] = "KP",
        ["Korea, North"] = "KP",
        ["Democratic People's Republic of Korea"] = "KP",
        ["North Macedonia"] = "MK",
        ["Macedonia"] = "MK",
        ["Norway"] = "NO",
        ["Oman"] = "OM",
        ["Pakistan"] = "PK",
        ["Palau"] = "PW",
        ["Palestine"] = "PS",
        ["Palestinian Territories"] = "PS",
        ["State of Palestine"] = "PS",
        ["Panama"] = "PA",
        ["Papua New Guinea"] = "PG",
        ["Paraguay"] = "PY",
        ["Peru"] = "PE",
        ["Philippines"] = "PH",
        ["Poland"] = "PL",
        ["Portugal"] = "PT",
        ["Qatar"] = "QA",
        ["Romania"] = "RO",
        ["Russia"] = "RU",
        ["Russian Federation"] = "RU",
        ["Rwanda"] = "RW",
        ["Saint Kitts and Nevis"] = "KN",
        ["Saint Lucia"] = "LC",
        ["Saint Vincent and the Grenadines"] = "VC",
        ["Samoa"] = "WS",
        ["San Marino"] = "SM",
        ["Sao Tome and Principe"] = "ST",
        ["Saudi Arabia"] = "SA",
        ["Senegal"] = "SN",
        ["Serbia"] = "RS",
        ["Seychelles"] = "SC",
        ["Sierra Leone"] = "SL",
        ["Singapore"] = "SG",
        ["Slovakia"] = "SK",
        ["Slovenia"] = "SI",
        ["Solomon Islands"] = "SB",
        ["Somalia"] = "SO",
        ["South Africa"] = "ZA",
        ["South Korea"] = "KR",
        ["Korea, South"] = "KR",
        ["Republic of Korea"] = "KR",
        ["South Sudan"] = "SS",
        ["Spain"] = "ES",
        ["Sri Lanka"] = "LK",
        ["Sudan"] = "SD",
        ["Suriname"] = "SR",
        ["Sweden"] = "SE",
        ["Switzerland"] = "CH",
        ["Syria"] = "SY",
        ["Taiwan"] = "TW",
        ["Tajikistan"] = "TJ",
        ["Tanzania"] = "TZ",
        ["Thailand"] = "TH",
        ["Timor-Leste"] = "TL",
        ["East Timor"] = "TL",
        ["Togo"] = "TG",
        ["Tonga"] = "TO",
        ["Trinidad and Tobago"] = "TT",
        ["Tunisia"] = "TN",
        ["Turkey"] = "TR",
        ["Turkmenistan"] = "TM",
        ["Tuvalu"] = "TV",
        ["Uganda"] = "UG",
        ["Ukraine"] = "UA",
        ["United Arab Emirates"] = "AE",
        ["UAE"] = "AE",
        ["United Kingdom"] = "GB",
        ["UK"] = "GB",
        ["Great Britain"] = "GB",
        ["United States"] = "US",
        ["United States of America"] = "US",
        ["USA"] = "US",
        ["Uruguay"] = "UY",
        ["Uzbekistan"] = "UZ",
        ["Vanuatu"] = "VU",
        ["Vatican"] = "VA",
        ["Vatican City"] = "VA",
        ["Holy See"] = "VA",
        ["Venezuela"] = "VE",
        ["Vietnam"] = "VN",
        ["Yemen"] = "YE",
        ["Zambia"] = "ZM",
        ["Zimbabwe"] = "ZW",
        ["European Union"] = "EU",
        ["EU"] = "EU",
        ["Schengen"] = "EU",
        ["Schengen Area"] = "EU"
    };

    /// <summary>
    /// Returns the country name unchanged. Visual flags are rendered separately
    /// via &lt;Image Source="{Binding ...FlagPath}" /&gt; against bundled PNGs.
    /// </summary>
    public static string WithName(string? country) => country ?? string.Empty;

    /// <summary>
    /// Returns the bundled flag PNG ms-appx URI, or empty string if unknown.
    /// </summary>
    public static string ImagePath(string? country)
    {
        var iso = Iso(country);
        if (string.IsNullOrEmpty(iso)) return string.Empty;
        return $"ms-appx:///Assets/Flags/{iso.ToLowerInvariant()}.png";
    }

    public static string Iso(string? country)
    {
        if (string.IsNullOrWhiteSpace(country)) return string.Empty;
        return NameToIso.TryGetValue(country.Trim(), out var iso) ? iso : string.Empty;
    }

    public static bool HasFlag(string? country) => !string.IsNullOrEmpty(Iso(country));

    /// <summary>
    /// Returns the Unicode regional-indicator emoji for a country (kept for
    /// completeness — note that Windows fonts don't render these as flags).
    /// </summary>
    public static string For(string? country)
    {
        var iso = Iso(country);
        if (string.IsNullOrEmpty(iso)) return string.Empty;
        if (string.Equals(iso, "EU", StringComparison.OrdinalIgnoreCase))
            return "\U0001F1EA\U0001F1FA";
        if (string.Equals(iso, "XK", StringComparison.OrdinalIgnoreCase))
            return "\U0001F3F3";
        var a = 0x1F1E6 + (char.ToUpperInvariant(iso[0]) - 'A');
        var b = 0x1F1E6 + (char.ToUpperInvariant(iso[1]) - 'A');
        return char.ConvertFromUtf32(a) + char.ConvertFromUtf32(b);
    }
}
