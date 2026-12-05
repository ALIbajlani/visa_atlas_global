# Visa Atlas

A Windows desktop app for planning trips to Iraq and keeping track of the travelers you send there. It explains which Iraqi visa fits a trip, what it costs, how long it takes, and which documents the traveler needs. It also follows each traveler's passport, visa applications and deadlines in one place.

Built with WinUI 3 and .NET 10. All data stays on your PC in a local SQLite database.

![Country profile with the Iraq visa briefing](docs/screenshots/country-briefing.png)

## What it does

### Visa intelligence

- **Country profile.** Type a country to see its visa picture from both sides: where its passport can go, who can visit it, and how each visa category (business, work, tourist, residency, pilgrimage and more) is covered.
- **Iraq visa briefing.** A curated guide to the five electronic visa routes for business and work trips to Iraq, grouped by length of stay (up to 30, 90 and 180 days). Each route shows the sponsor, allowed activities, validity, processing time, entries, cost, caveats, eligible nationalities and the traveler's document checklist.
- **UAE briefing.** Transit, tourist, visa-on-arrival and employment routes for the United Arab Emirates.
- **Visa search.** Filter rules by passport, destination, travel purpose and date.
- **Compare.** Put two destinations side by side for the same passport.
- **Map view.** A world map colored by visa requirement for the selected passport.
- **Airport transit warnings.** Flags hubs where a passport is likely to need an airport transit visa (Schengen ATV, UK DATV).
- **Add your own rules.** A detailed form for recording a visa rule you have verified. Your edits are kept when the public data is refreshed.

![Visa routes grouped by length of stay](docs/screenshots/visa-routes.png)

### Traveler tracking

- **Travelers.** Keep each person's passports, profession, purpose of visit and destination site. Search by name or passport number.
- **Passport scanning.** Read the machine-readable zone (MRZ) from a photo of the passport page with Windows' built-in OCR.
- **Visa applications.** Track each application from planning, document gathering and the approval letter through submission, decision and issue to post-arrival registration, with the route, sponsor, reference numbers and allowed activities.
- **Timeline and alerts.** Upcoming passport and visa expiries, approval letters that are about to lapse, and other deadlines, grouped by traveler.
- **Stay calculator.** Counts days used under the Schengen 90-in-180 rule.
- **Document vault.** Attach scans to each traveler. Files can be encrypted with a key protected by Windows (DPAPI, current user).

### Extras

- **AI assistant.** Ask free-form visa questions. It uses the free [Pollinations.ai](https://pollinations.ai/) text API, so no API key is needed. Questions you type are sent to that service.
- **Saved searches** with deadline countdowns.
- **Light and dark themes.**

![App features page](docs/screenshots/app-features.png)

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

## Data

| Data | Source |
| --- | --- |
| Iraq and UAE briefings, Iraq visa routes | Curated by hand in `Services/CountryBriefing.cs` and `Data/seed_visa_rules.json` |
| Passport-to-destination requirements | [passport-index-dataset](https://github.com/ilyankou/passport-index-dataset), bundled in `Data/passport_index.csv` and refreshable from **Settings** |
| Country shapes for the map | [datasets/geo-countries](https://github.com/datasets/geo-countries), loaded at runtime |

On first start the app creates its database and settings in `%LOCALAPPDATA%\VisaAtlas`. Delete that folder to start over.

Visa rules change often. Treat everything in the app as a starting point, and confirm with the embassy or the official e-visa portal before you travel. Nothing here is legal advice.

## Project layout

```text
Pages/        WinUI pages (Home, Search, Map, Compare, Country Profile, Travelers, Timeline, Assistant, Settings)
Services/     Database, visa filtering, briefings, alerts, OCR, vault, data updates
Models/       Visa rules, people, passports, applications
Data/         Seed visa rules and the bundled passport index
Assets/       Icons, flags and the Leaflet world map page
```

## Contributing

Issues and pull requests are welcome, especially corrections to visa rules. Please include an official source for any rule you change.
