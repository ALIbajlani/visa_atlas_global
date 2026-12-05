using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class MobilityRank
{
    public string Country { get; set; } = string.Empty;
    public int Score { get; set; }
    public int Rank { get; set; }
    public int TotalCountries { get; set; }
}

public class MobilityIndex
{
    private readonly VisaFilterService _filter;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, MobilityRank>? _passportCache;
    private Dictionary<string, MobilityRank>? _welcomingCache;

    public MobilityIndex(VisaFilterService filter) { _filter = filter; }

    public async Task<MobilityRank?> GetPassportRankAsync(string country)
    {
        var map = await EnsureAsync();
        return map.passport.TryGetValue(country, out var r) ? r : null;
    }

    public async Task<MobilityRank?> GetWelcomingRankAsync(string country)
    {
        var map = await EnsureAsync();
        return map.welcoming.TryGetValue(country, out var r) ? r : null;
    }

    public void Invalidate()
    {
        _passportCache = null;
        _welcomingCache = null;
    }

    private async Task<(Dictionary<string, MobilityRank> passport,
                        Dictionary<string, MobilityRank> welcoming)> EnsureAsync()
    {
        if (_passportCache != null && _welcomingCache != null)
            return (_passportCache, _welcomingCache);

        await _gate.WaitAsync();
        try
        {
            if (_passportCache != null && _welcomingCache != null)
                return (_passportCache, _welcomingCache);

            var allTourist = await _filter.QueryAsync(new VisaFilter { Category = VisaCategory.Tourist });

            static bool IsOpenDoor(VisaRule r) =>
                r.Requirement == Requirement.Exempt
             || r.Requirement == Requirement.OnArrival
             || r.Requirement == Requirement.EVisa;

            _passportCache = BuildRanking(allTourist
                .GroupBy(r => r.OriginCountry)
                .Select(g => (Country: g.Key, Score: g.Count(IsOpenDoor))));

            _welcomingCache = BuildRanking(allTourist
                .GroupBy(r => r.DestCountry)
                .Select(g => (Country: g.Key, Score: g.Count(IsOpenDoor))));

            return (_passportCache, _welcomingCache);
        }
        finally { _gate.Release(); }
    }

    private static Dictionary<string, MobilityRank> BuildRanking(
        IEnumerable<(string Country, int Score)> rows)
    {
        var ordered = rows
            .Where(r => !string.IsNullOrEmpty(r.Country))
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Country)
            .ToList();

        var result = new Dictionary<string, MobilityRank>(StringComparer.OrdinalIgnoreCase);
        int rank = 0;
        int? prev = null;
        foreach (var row in ordered)
        {
            if (prev == null || row.Score != prev.Value) rank++;
            result[row.Country] = new MobilityRank
            {
                Country = row.Country,
                Score = row.Score,
                Rank = rank,
                TotalCountries = ordered.Count
            };
            prev = row.Score;
        }
        return result;
    }
}
