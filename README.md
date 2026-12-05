# Visa Atlas

A Windows desktop atlas of visa instructions and requirements for every country.

Visa Atlas keeps visa rules for any passport and destination in a local database and turns them into country profiles, a searchable rule base, side-by-side comparisons, a world map and per-traveler application tracking. The more countries you enter, the more complete your atlas becomes.

It ships with a complete guide for Iraq (five electronic visa routes with costs, processing times, eligible nationalities and document checklists) and a guide for the United Arab Emirates, as worked examples of a fully documented country.

Built with WinUI 3 and .NET 10. Your data stays on your PC.

![Home page: passport access for the United Kingdom and a world map colored by visa requirement](docs/screenshots/home.png)

## How the atlas is built

The atlas has three layers. Fill as many as you need, for as many countries as you like.

| Layer | What it holds | How to fill it |
| --- | --- | --- |
| Requirement grid | For every passport and destination: visa-free (with the number of days), visa on arrival, e-visa or ETA, visa required, or no admission | **Settings → Visa Data Updates → Check for updates** downloads the free [passport-index dataset](https://github.com/ilyankou/passport-index-dataset) (about 199 passports × 199 destinations). You can also point **Data source URL (CSV)** at your own file in the same format. |
| Detailed visa rules | For one passport, destination and purpose: sponsor, allowed activities, stay, validity, entries, processing time, cost, documents, caveats and overstay rules | The **Add visa rule** button in the Visa Search section of the Home page. Rules you add are marked as your own and are never overwritten by data updates. |
| Country briefings | A long-form guide per country: visa routes grouped by length of stay, eligible nationalities, document checklists, overstay steps | One text entry per country in `Services/CountryBriefing.cs` (see [Add a country briefing](#add-a-country-briefing)). Iraq and the UAE are included. |

A new installation starts with detailed rules for travel to Iraq, the Kurdistan Region and the UAE from about 200 passports. Run **Check for updates** once to load the requirement grid for every other country pair.

## Features

### For every country

- **Country profile.** Type any country to see its visa picture from both sides: where its passport can go, who can visit it, and how each visa category (business, work, tourist, residency, pilgrimage and more) is covered. Includes a passport strength score, a "most welcoming" rank and the curated briefing when one exists.
- **Visa search.** Filter rules by passport, destination, purpose and travel date.
- **Compare.** Two destinations side by side for the same passport.
- **Map view.** A world map colored by visa requirement for the selected passport.
- **Airport transit warnings.** Flags hubs where a passport is likely to need an airport transit visa, such as the Schengen ATV or the UK DATV.

![Country profile for Japan, built from the requirement grid](docs/screenshots/country-profile.png)

![World View: destinations grouped by region and colored by visa requirement](docs/screenshots/world-view.png)

### Traveler tracking

- **Travelers.** Each person's passports, profession, purpose of visit and destination. Search by name or passport number.
- **Passport scanning.** Reads the machine-readable zone (MRZ) from a photo of the passport page with Windows' built-in OCR.
- **Visa applications.** Track each application from planning and document gathering through submission, decision and issue to post-arrival registration, with reference numbers, sponsor and allowed activities. Iraq applications also record the route and the approval letter.
- **Timeline and alerts.** Passport and visa expiries and other deadlines, grouped by traveler.
- **Stay calculator.** Counts days used under the Schengen 90-in-180 rule.
- **Document vault.** Attach scans to each traveler. Files can be encrypted with AES-256, using a key protected by Windows (DPAPI, current user).

### Extras

- **AI assistant.** Ask free-form visa questions. It uses the free [Pollinations.ai](https://pollinations.ai/) text API, so no API key or sign-up is needed. Questions you type are sent to that service.
- **Light and dark themes.**

![App features page](docs/screenshots/app-features.png)

## Add a country briefing

Briefings live in the `CuratedNotes` dictionary in `Services/CountryBriefing.cs`, keyed by the country name as it appears in the app. The country profile renders the text into cards, so a plain-text layout is enough:

```text
VISA GUIDE
Region: Europe
Country: Examplestan
Duration: Less Than 30 Days
Last Updated: 2026-12-01

One or two sentences that introduce the routes.

==============================================
ROUTE A  —  ELECTRONIC VISIT VISA  ($60)
==============================================

SPONSOR
No sponsorship required.

PROCESSING TIME
3 business days.

CAVEATS
- Passport valid for 6 months.
   - Indented bullets are supported.

==============================================
DURATION: LESS THAN 90 DAYS
==============================================

Intro for the next length-of-stay group.
```

- The lines before the first separator form the header card (`Region`, `Duration` and `Last Updated` become chips).
- `ROUTE <letter> — <NAME> ($<price>)` becomes a colored route card. A section whose title starts with `DURATION:` becomes a banner. Any other title becomes a plain card.
- Inside a card, short ALL-CAPS lines become field labels and lines starting with `- ` become bullets.

The bundled Iraq briefing shows the result:

![A route card from the Iraq briefing, with its price and fields](docs/screenshots/country-briefing.png)

![A length-of-stay banner followed by the next route](docs/screenshots/visa-routes.png)

Countries without a briefing still get the full country profile from the rule data, with an "at a glance" summary in place of the briefing.

## Requirements

- Windows 10 version 1809 (build 17763) or later, or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Visual Studio 2026 with the **WinUI application development** workload, or the .NET CLI on its own
- Microsoft Edge WebView2 Runtime for the map (already installed on Windows 11)

## Build and run

```powershell
git clone https://github.com/ALIbajlani/visa_atlas_global.git
cd visa_atlas_global
dotnet build VisaAtlas.csproj -c Debug -p:Platform=x64
.\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\VisaAtlas.exe
```

The app runs unpackaged, so there is nothing to install or sign. In Visual Studio, open `visa_atlas_global.sln`, choose the `x64` platform and press F5.

To publish a self-contained, single-file build, use one of the profiles in `Properties/PublishProfiles` (x64, x86, ARM64):

```powershell
dotnet publish VisaAtlas.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
```

The output lands in `bin\Release\net10.0-windows10.0.26100.0\win-x64\publish\`.

## Data and privacy

- The database, settings and logs live in `%LOCALAPPDATA%\VisaAtlas`. Delete that folder to start over.
- The app goes online for three things: downloading the requirement grid when you press **Check for updates** (or on launch, if you turn on auto-check), loading [Leaflet](https://leafletjs.com/) and the country shapes from [datasets/geo-countries](https://github.com/datasets/geo-countries) whenever a map is shown, and sending your questions to the AI assistant.
- Imported grid rows are stored under the Tourist category. Rules for other purposes come from your own entries and the briefings.

Visa rules change often. Treat everything in the app as a starting point, and confirm with the embassy or the official e-visa portal before you travel. Nothing here is legal advice.

## Project layout

```text
Pages/        WinUI pages (Home with Visa Search, Map, Compare, Country Profile, Travelers, Timeline, Assistant, Settings)
Services/     Database, visa filtering, country briefings, alerts, OCR, vault, data updates
Models/       Visa rules, people, passports, applications
Data/         Seed visa rules
Assets/       Icons, flags and the Leaflet world map page
```

## Contributing

Contributions are welcome, especially briefings and rules for more countries. Please cite an official source (embassy, ministry or e-visa portal) for every rule you add or change.

## License

The source code is released under the [MIT License](LICENSE).

Third-party data keeps its own license: the passport-index dataset and datasets/geo-countries are MIT-licensed, and Leaflet is BSD-2-Clause.
