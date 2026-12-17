using MintOsuApi.Models;
using Newtonsoft.Json;

namespace MintAPI.Services.PlayerFeatures;

public sealed record SampleStats(int Attempts, int Maps, int Passed, double? PassPercent, double? MedianAcc, double? BestPp);
public sealed record BpChange(int Map, string? Title, int? Before, int Position, double? PreviousPp, double? Pp,
    bool ModsChanged, double? AccGain, bool NewFc, bool PlayedInPeriod);
public sealed record BpWeights(double EntryContribution, double RefreshContribution, double PositionEffect, double RemovedContribution);
public sealed record BpAnalysis(DateTimeOffset SnapshotAt, int Entered, int Improved, int Dropped,
    double? WeightedTop100Delta, BpWeights? Weights, BpChange[] Changes);
public sealed record RecapAnalysis(DateOnly PreviousStart, SampleStats PreviousSevenDays, BpAnalysis? Bp, PracticeAnalysis Practice,
    DifficultyAnalysis Difficulty, RecapFinding[] Findings);

public sealed partial class PlayerReportService
{
    private static int Bid(Score s) => s.Beatmap?.Id ?? s.BeatmapId;
    private static string? Title(Score s) => (s.Beatmapset ?? s.Beatmap?.Beatmapset)?.Title;
    private static string ModsOf(Score s) => s.Mods is not { Count: > 0 } ? "NM" :
        string.Join("+", s.Mods.OrderBy(m => m.Acronym, StringComparer.Ordinal).Select(m =>
            m.Acronym + (m.Settings is { Count: > 0 }
                ? JsonConvert.SerializeObject(new SortedDictionary<string, object?>(m.Settings, StringComparer.Ordinal))
                : "")));

    private static SampleStats Stats(IEnumerable<Score> source)
    {
        var rows = source.ToArray();
        var acc = rows.Where(s => s.Passed).Select(s => s.Accuracy).Order().ToArray();
        int n = acc.Length;
        return new(rows.Length, rows.Select(Bid).Where(id => id > 0).Distinct().Count(), n,
            rows.Length == 0 ? null : Math.Round(100d * n / rows.Length, 2),
            n == 0 ? null : Math.Round(50 * (acc[(n - 1) / 2] + acc[n / 2]), 2),
            rows.Where(s => s.Passed).Max(s => s.Pp));
    }

    private static BpAnalysis CompareBp(List<Score> old, List<Score> current, DateTimeOffset observed, DateTimeOffset since)
    {
        static double? Weighted(List<Score> scores) => scores.Any(s => s.Pp == null) ? null :
            scores.Select((s, i) => s.Pp!.Value * Math.Pow(.95, i)).Sum();
        var changes = new List<BpChange>();
        int entered = 0, improved = 0;
        for (int i = 0; i < current.Count; i++)
        {
            var s = current[i];
            if (Bid(s) <= 0) continue;
            var j = old.FindIndex(x => Bid(x) == Bid(s));
            var prior = j < 0 ? null : old[j];
            var changed = prior != null && prior.Id != s.Id;
            var differentMods = prior != null && ModsOf(prior) != ModsOf(s);
            if (prior == null) entered++;
            else if (changed && s.Pp > prior.Pp) improved++;
            else if (!changed && i >= j) continue;
            changes.Add(new(Bid(s), Title(s), j < 0 ? null : j + 1, i + 1, prior?.Pp, s.Pp, differentMods,
                differentMods || prior == null ? null : Math.Round((s.Accuracy - prior.Accuracy) * 100, 2),
                !differentMods && prior?.IsPerfectCombo == false && s.IsPerfectCombo, s.EndedAt >= since));
        }
        var delta = Weighted(current) - Weighted(old);
        BpWeights? weights = null;
        if (delta.HasValue && old.Concat(current).All(x => Bid(x) > 0) &&
            old.DistinctBy(Bid).Count() == old.Count && current.DistinctBy(Bid).Count() == current.Count)
        {
            double entries = 0, refresh = 0, shift = 0, removed = 0;
            for (int i = 0; i < current.Count; i++)
            {
                var s = current[i];
                var j = old.FindIndex(x => Bid(x) == Bid(s));
                var weight = Math.Pow(.95, i);
                if (j < 0) entries += s.Pp!.Value * weight;
                else
                {
                    var original = old[j].Pp!.Value;
                    refresh += (s.Pp!.Value - original) * weight;
                    shift += original * (weight - Math.Pow(.95, j));
                }
            }
            for (int j = 0; j < old.Count; j++)
                if (current.All(s => Bid(s) != Bid(old[j]))) removed -= old[j].Pp!.Value * Math.Pow(.95, j);
            weights = new(Math.Round(entries, 2), Math.Round(refresh, 2), Math.Round(shift, 2), Math.Round(removed, 2));
        }
        return new(observed, entered, improved, old.Count(s => Bid(s) > 0 && !current.Any(x => Bid(x) == Bid(s))),
            delta.HasValue ? Math.Round(delta.Value, 2) : null, weights,
            changes.OrderByDescending(c => c.PlayedInPeriod).ThenBy(c => c.Position).Take(8).ToArray());
    }
}
