namespace VisaAtlas.Services;

public static class CountryRegions
{
    public static string For(string country) => Map.TryGetValue(country, out var r) ? r : "Other";

    public static IEnumerable<string> All => new[]
    {
        "Africa", "Americas", "Asia", "Europe", "Middle East", "Oceania", "Other"
    };

    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        // Middle East
        ["Iraq"] = "Middle East", ["Iran"] = "Middle East", ["Saudi Arabia"] = "Middle East",
        ["United Arab Emirates"] = "Middle East", ["Qatar"] = "Middle East", ["Kuwait"] = "Middle East",
        ["Bahrain"] = "Middle East", ["Oman"] = "Middle East", ["Yemen"] = "Middle East",
        ["Jordan"] = "Middle East", ["Lebanon"] = "Middle East", ["Syria"] = "Middle East",
        ["Israel"] = "Middle East", ["Palestinian Territories"] = "Middle East",
        ["Turkey"] = "Middle East",

        // Asia (East/Southeast/South/Central)
        ["Afghanistan"] = "Asia", ["Pakistan"] = "Asia", ["India"] = "Asia", ["Bangladesh"] = "Asia",
        ["Sri Lanka"] = "Asia", ["Nepal"] = "Asia", ["Bhutan"] = "Asia", ["Maldives"] = "Asia",
        ["China"] = "Asia", ["Hong Kong"] = "Asia", ["Macao"] = "Asia", ["Taiwan"] = "Asia",
        ["Japan"] = "Asia", ["South Korea"] = "Asia", ["North Korea"] = "Asia",
        ["Mongolia"] = "Asia", ["Vietnam"] = "Asia", ["Thailand"] = "Asia", ["Cambodia"] = "Asia",
        ["Laos"] = "Asia", ["Myanmar [Burma]"] = "Asia", ["Myanmar"] = "Asia",
        ["Malaysia"] = "Asia", ["Singapore"] = "Asia", ["Brunei"] = "Asia", ["Indonesia"] = "Asia",
        ["Philippines"] = "Asia", ["Timor-Leste"] = "Asia", ["East Timor"] = "Asia",
        ["Kazakhstan"] = "Asia", ["Uzbekistan"] = "Asia", ["Turkmenistan"] = "Asia",
        ["Kyrgyzstan"] = "Asia", ["Tajikistan"] = "Asia", ["Azerbaijan"] = "Asia",
        ["Armenia"] = "Asia", ["Georgia"] = "Asia",

        // Europe
        ["Albania"] = "Europe", ["Andorra"] = "Europe", ["Austria"] = "Europe",
        ["Belarus"] = "Europe", ["Belgium"] = "Europe", ["Bosnia and Herzegovina"] = "Europe",
        ["Bulgaria"] = "Europe", ["Croatia"] = "Europe", ["Cyprus"] = "Europe",
        ["Czechia"] = "Europe", ["Czech Republic"] = "Europe", ["Denmark"] = "Europe",
        ["Estonia"] = "Europe", ["Finland"] = "Europe", ["France"] = "Europe",
        ["Germany"] = "Europe", ["Greece"] = "Europe", ["Hungary"] = "Europe",
        ["Iceland"] = "Europe", ["Ireland"] = "Europe", ["Italy"] = "Europe",
        ["Kosovo"] = "Europe", ["Latvia"] = "Europe", ["Liechtenstein"] = "Europe",
        ["Lithuania"] = "Europe", ["Luxembourg"] = "Europe",
        ["Malta"] = "Europe", ["Moldova"] = "Europe", ["Monaco"] = "Europe", ["Montenegro"] = "Europe",
        ["Netherlands"] = "Europe", ["North Macedonia"] = "Europe", ["Macedonia"] = "Europe",
        ["Norway"] = "Europe", ["Poland"] = "Europe", ["Portugal"] = "Europe",
        ["Romania"] = "Europe", ["Russia"] = "Europe", ["San Marino"] = "Europe",
        ["Serbia"] = "Europe", ["Slovakia"] = "Europe", ["Slovenia"] = "Europe",
        ["Spain"] = "Europe", ["Sweden"] = "Europe", ["Switzerland"] = "Europe",
        ["Ukraine"] = "Europe", ["United Kingdom"] = "Europe", ["Vatican"] = "Europe",
        ["Schengen"] = "Europe",

        // Americas
        ["Antigua and Barbuda"] = "Americas", ["Argentina"] = "Americas", ["Bahamas"] = "Americas",
        ["Barbados"] = "Americas", ["Belize"] = "Americas", ["Bolivia"] = "Americas",
        ["Brazil"] = "Americas", ["Canada"] = "Americas", ["Chile"] = "Americas",
        ["Colombia"] = "Americas", ["Costa Rica"] = "Americas", ["Cuba"] = "Americas",
        ["Dominica"] = "Americas", ["Dominican Republic"] = "Americas", ["Ecuador"] = "Americas",
        ["El Salvador"] = "Americas", ["Grenada"] = "Americas", ["Guatemala"] = "Americas",
        ["Guyana"] = "Americas", ["Haiti"] = "Americas", ["Honduras"] = "Americas",
        ["Jamaica"] = "Americas", ["Mexico"] = "Americas", ["Nicaragua"] = "Americas",
        ["Panama"] = "Americas", ["Paraguay"] = "Americas", ["Peru"] = "Americas",
        ["Saint Kitts and Nevis"] = "Americas", ["Saint Lucia"] = "Americas",
        ["Saint Vincent and the Grenadines"] = "Americas", ["Suriname"] = "Americas",
        ["Trinidad and Tobago"] = "Americas", ["United States"] = "Americas",
        ["Uruguay"] = "Americas", ["Venezuela"] = "Americas",

        // Africa
        ["Algeria"] = "Africa", ["Angola"] = "Africa", ["Benin"] = "Africa", ["Botswana"] = "Africa",
        ["Burkina Faso"] = "Africa", ["Burundi"] = "Africa", ["Cameroon"] = "Africa",
        ["Cape Verde"] = "Africa", ["Central African Republic"] = "Africa", ["Chad"] = "Africa",
        ["Comoros"] = "Africa", ["Congo (Brazzaville)"] = "Africa", ["Congo"] = "Africa",
        ["Congo (Kinshasa)"] = "Africa", ["DR Congo"] = "Africa", ["Djibouti"] = "Africa",
        ["Egypt"] = "Africa", ["Equatorial Guinea"] = "Africa", ["Eritrea"] = "Africa",
        ["Eswatini"] = "Africa", ["Swaziland"] = "Africa", ["Ethiopia"] = "Africa",
        ["Gabon"] = "Africa", ["Gambia"] = "Africa", ["Ghana"] = "Africa", ["Guinea"] = "Africa",
        ["Guinea-Bissau"] = "Africa", ["Ivory Coast"] = "Africa", ["Kenya"] = "Africa",
        ["Lesotho"] = "Africa", ["Liberia"] = "Africa", ["Libya"] = "Africa",
        ["Madagascar"] = "Africa", ["Malawi"] = "Africa", ["Mali"] = "Africa",
        ["Mauritania"] = "Africa", ["Mauritius"] = "Africa", ["Morocco"] = "Africa",
        ["Mozambique"] = "Africa", ["Namibia"] = "Africa", ["Niger"] = "Africa",
        ["Nigeria"] = "Africa", ["Rwanda"] = "Africa", ["Sao Tome and Principe"] = "Africa",
        ["Senegal"] = "Africa", ["Seychelles"] = "Africa", ["Sierra Leone"] = "Africa",
        ["Somalia"] = "Africa", ["South Africa"] = "Africa", ["South Sudan"] = "Africa",
        ["Sudan"] = "Africa", ["Tanzania"] = "Africa", ["Togo"] = "Africa", ["Tunisia"] = "Africa",
        ["Uganda"] = "Africa", ["Zambia"] = "Africa", ["Zimbabwe"] = "Africa",

        // Oceania
        ["Australia"] = "Oceania", ["Fiji"] = "Oceania", ["Kiribati"] = "Oceania",
        ["Marshall Islands"] = "Oceania", ["Micronesia"] = "Oceania", ["Nauru"] = "Oceania",
        ["New Zealand"] = "Oceania", ["Palau"] = "Oceania", ["Papua New Guinea"] = "Oceania",
        ["Samoa"] = "Oceania", ["Solomon Islands"] = "Oceania", ["Tonga"] = "Oceania",
        ["Tuvalu"] = "Oceania", ["Vanuatu"] = "Oceania",
    };
}
