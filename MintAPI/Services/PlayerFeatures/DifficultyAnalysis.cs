using Microsoft.Extensions.Caching.Memory;
using MintOsuApi.Models;
using MintOsuApi.Mods;

namespace MintAPI.Services.PlayerFeatures;

public sealed record PerformanceBand(string Mods, string? Keys, double? LowerStar, SampleStats Current,
    SampleStats? Previous, string? Profile);
public sealed record DifficultyAnalysis(int UnknownStarAttempts, int Requests, int CacheHits,
    PerformanceBand[] Mods, PerformanceBand[] Bands);

public sealed partial class PlayerReportService
{
    private async Task<DifficultyAnalysis> DifficultyAsync(Score[] all, Score[] previous, CancellationToken ct)
    {
        var rows = all.Concat(previous).ToArray();
        var stars = new Dictionary<Score, double>();
        int requests = 0, hits = 0;
        var current = all.ToHashSet();
        foreach (var group in rows.Where(s => Bid(s) > 0).GroupBy(s => (Condition(s), s.Beatmap?.Checksum))
                     .OrderByDescending(g => g.Count(current.Contains)))
        {
            ct.ThrowIfCancellationRequested();
            var s = group.First();
            if (s.Mods is not { Count: > 0 } && s.Beatmap is { Convert: false, DifficultyRating: > 0 } map && map.ModeInt == s.RulesetId)
            {
                foreach (var row in group)
                    if (row.Beatmap?.DifficultyRating is > 0 and < 100)
                        stars[row] = row.Beatmap.DifficultyRating;
                continue;
            }
            // Legacy bitmasks cannot encode custom speeds, DA or other lazer settings.
            if (s.Beatmap == null || s.Beatmap.BeatmapsetId <= 0) continue;
            if (s.Mods?.Any(m => m.Settings?.Count > 0 || m.Acronym.Length != 2) == true) continue;
            int mask;
            try { mask = s.Mods is { Count: > 0 } ? Mod.Parse(string.Concat(s.Mods.Select(m => m.Acronym))).Value : 0; }
            catch (ArgumentException) { continue; }
            var key = ("recap-stars", Bid(s), s.RulesetId, mask, s.Beatmap?.Checksum);
            double value;
            if (starCache != null && starCache.TryGetValue(key, out value)) hits++;
            else
            {
                if (requests >= options.Value.SummaryStarRequests || !group.Any(current.Contains)) continue;
                requests++;
                value = await api.GetModStarsAsync(Bid(s), s.RulesetId, mask, ct);
                if (value is not (> 0 and < 100)) continue;
                starCache?.Set(key, value, TimeSpan.FromHours(12));
            }
            foreach (var score in group) stars[score] = value;
        }

        PerformanceBand[] Group(bool byStar, int max) => rows.Where(s => !byStar || stars.ContainsKey(s))
            .GroupBy(s => (Mods: ModsOf(s), Keys: s.RulesetId == 3 ? Keys(s) : null,
                Lower: byStar ? Math.Floor(stars[s] * 2) / 2 : (double?)null))
            .Where(g => g.Any(current.Contains)).OrderByDescending(g => g.Count(current.Contains)).Take(max)
            .Select(g =>
            {
                var now = Stats(g.Where(current.Contains));
                var past = Stats(g.Where(s => !current.Contains(s)));
                string? profile = !byStar || now.Maps < 3 || now.Attempts < 5 ? null :
                    now.PassPercent >= 90 ? "stable" : now.PassPercent >= 60 ? "developing" :
                    now.PassPercent >= 25 ? "challenge" : "limit";
                return new PerformanceBand(g.Key.Mods, g.Key.Keys, g.Key.Lower, now, past.Attempts > 0 ? past : null, profile);
            }).ToArray();
        return new(all.Count(s => !stars.ContainsKey(s)), requests, hits, Group(false, 8), Group(true, 10));
    }
}
