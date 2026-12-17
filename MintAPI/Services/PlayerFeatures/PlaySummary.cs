using Microsoft.EntityFrameworkCore;
using MintOsuApi.Enums;
using MintOsuApi.Models;

namespace MintAPI.Services.PlayerFeatures;

public sealed record PlayHighlight(string? Title, string? Difficulty, double AccuracyPercent, double? Pp, int Combo);
public sealed record PlayDay(DateOnly Date, int Samples, int Passed);
public sealed record PlaySummary(int Mode, DateOnly Start, DateOnly End, string TimeZone,
    DateTimeOffset AsOf, DateTimeOffset? BaselineAt, double? Pp, double? PpChange, int? RankGain,
    int? PlayCountChange, int? PlaySecondsChange, int Samples, int Passed, int Maps,
    double? PassedAccuracyPercent, bool RecentLimitReached, PlayDay[] Days,
    Dictionary<string, int?> PassedJudgments, Dictionary<string, int>? ManiaKeys,
    PlayHighlight[] Highlights, Dictionary<string, double?> ModeMetrics, RecapAnalysis Analysis);

public sealed partial class PlayerReportService
{
    public async Task<PlaySummary> SummaryAsync(int userId, int mode, bool week, CancellationToken ct)
    {
        var settings = options.Value;
        var zone = settings.Zone;
        var user = await UserAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode, ct);
        var today = settings.Today(DateTimeOffset.UtcNow);
        var start = today.AddDays(week ? -6 : 0);
        DateTimeOffset since = TimeZoneInfo.ConvertTimeToUtc(start.ToDateTime(TimeOnly.MinValue), zone);
        var previousStart = start.AddDays(-7);
        DateTimeOffset previousSince = TimeZoneInfo.ConvertTimeToUtc(previousStart.ToDateTime(TimeOnly.MinValue), zone);
        var baseline = await db.UserOsuInfoHistories.AsNoTracking().SingleOrDefaultAsync(
            x => x.OsuUserId == userId && x.GameMode == mode && x.Date == start, ct);

        var recent = new List<Score>();
        var capped = false;
        for (var offset = 0; offset < settings.RecentLimit; offset += 100)
        {
            var limit = Math.Min(100, settings.RecentLimit - offset);
            var page = await api.GetUserScoresAsync(userId, ScoreType.Recent, (GameMode)mode,
                limit: limit, offset: offset, includeFails: true, legacyOnly: false, cancellationToken: ct);
            recent.AddRange(page);
            if (page.Count < limit || page.Any(s => s.EndedAt < previousSince)) break;
            capped = recent.Count >= settings.RecentLimit;
        }
        var now = DateTimeOffset.UtcNow;
        var tomorrow = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
        if (now >= tomorrow) now = tomorrow.AddTicks(-1);
        var scores = new Dictionary<long, Score>();
        foreach (var s in recent)
            if (s.UserId == userId && s.RulesetId == mode && s.EndedAt >= previousSince && s.EndedAt <= now && s.Id is > 0)
                scores.TryAdd(s.Id.Value, s);

        if (settings.Enabled && settings.ScoreCollectionEnabled && settings.SummaryCollectionEnabled && scores.Count > 0)
            await history.SaveScoresAsync(scores.Values, ct, includeRanked: true);

        // SQLite cannot compare DateTimeOffset. Filter its projected timestamps in memory.
        var local = db.ScoreHistories.AsNoTracking().Where(x => x.UserId == userId && x.GameMode == mode);
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite")
            local = local.Where(x => x.EndedAt >= previousSince && x.EndedAt <= now);
        await foreach (var row in local.AsAsyncEnumerable().WithCancellation(ct))
            if (row.EndedAt >= previousSince && row.EndedAt <= now && !scores.ContainsKey(row.ScoreId))
                scores[row.ScoreId] = HistoryService.RestoreScore(row.Payload);

        var all = scores.Values.Where(s => s.EndedAt >= since).OrderBy(s => s.EndedAt).ToArray();
        var previous = scores.Values.Where(s => s.EndedAt < since).ToArray();
        var snapshot = await db.BestPlaySnapshots.AsNoTracking().SingleOrDefaultAsync(
            x => x.UserId == userId && x.GameMode == mode && x.Date == start, ct);
        BpAnalysis? bp = null;
        if (snapshot != null && all.Length > 0)
        {
            var live = await api.GetUserScoresAsync(userId, ScoreType.Best, (GameMode)mode,
                limit: 100, legacyOnly: false, cancellationToken: ct);
            bp = CompareBp(Restore(snapshot.Payload), live, snapshot.ObservedAt, since);
        }
        var practice = Practice(all, previous, settings.SummarySessionGapMinutes);
        var difficulty = await DifficultyAsync(all, previous, ct);
        var analysis = new RecapAnalysis(previousStart, Stats(previous), bp, practice, difficulty,
            Findings(all, previous, bp, practice, difficulty, user.Statistics?.Pp - baseline?.Pp,
                user.Statistics?.PlayTime - baseline?.PlayTime, capped));
        var passed = all.Where(x => x.Passed).ToArray();
        var days = all.GroupBy(s => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(s.EndedAt, zone).DateTime))
            .OrderBy(g => g.Key).Select(g => new PlayDay(g.Key, g.Count(), g.Count(s => s.Passed))).ToArray();
        var best = passed.OrderByDescending(s => s.Pp).ThenByDescending(s => s.Accuracy)
            .DistinctBy(s => s.Beatmap?.Id ?? s.BeatmapId).Take(5)
            .Select(s => new PlayHighlight((s.Beatmapset ?? s.Beatmap?.Beatmapset)?.Title,
                s.Beatmap?.Version, Math.Round(s.Accuracy * 100, 2), s.Pp, s.MaxCombo)).ToArray();
        var stats = user.Statistics;
        var keys = mode == 3 ? passed.GroupBy(Keys).ToDictionary(g => g.Key, g => g.Count()) : null;
        var judgments = Judgments(mode, passed);
        return new(mode, start, today, settings.TimeZone, now, baseline?.ObservedAt,
            stats?.Pp, stats?.Pp - baseline?.Pp, baseline?.GlobalRank - stats?.GlobalRank,
            stats?.PlayCount - baseline?.PlayCount, stats?.PlayTime - baseline?.PlayTime,
            all.Length, passed.Length, all.Select(s => s.Beatmap?.Id ?? s.BeatmapId).Where(id => id > 0).Distinct().Count(),
            passed.Length == 0 ? null : Math.Round(passed.Average(s => s.Accuracy) * 100, 2),
            capped, days, judgments, keys, best, ModeMetrics(mode, passed, judgments), analysis);
    }

    private static Dictionary<string, double?> ModeMetrics(int mode, Score[] passed, Dictionary<string, int?> counts)
    {
        static double? Ratio(int? value, int? total) => value.HasValue && total > 0
            ? Math.Round((double)value.Value / total.Value, 4) : null;
        return mode switch
        {
            0 => new()
            {
                ["zeroMissPlays"] = passed.Length > 0 && passed.All(s => s.Statistics?.Miss != null)
                    ? passed.Count(s => s.Statistics?.Miss == 0) : null,
                ["highestCombo"] = passed.Max(s => (int?)s.MaxCombo)
            },
            1 => new() { ["greatShareOfHits"] = Ratio(counts["300"], counts["300"] + counts["100"]) },
            2 => new() { ["tinyDropletHitRate"] = Ratio(counts["tinyDroplet"], counts["tinyDroplet"] + counts["tinyDropletMiss"]) },
            _ => new() { ["maxTo300"] = Ratio(counts["MAX"], counts["300"]) }
        };
    }

    private static string Keys(Score score)
    {
        var key = score.Mods?.Select(m => m.Acronym).FirstOrDefault(m => m.Length == 2 && m[1] == 'K' && char.IsAsciiDigit(m[0]));
        if (key != null) return key;
        return score.Beatmap is { ModeInt: 3, Cs: >= 1 and <= 18 } map ? $"{Math.Round(map.Cs)}K" : "unknown";
    }

    private static Dictionary<string, int?> Judgments(int mode, Score[] passed)
    {
        int? Sum(Func<Statistics, int?> select)
        {
            if (passed.Length == 0 || passed.Any(s => s.Statistics == null)) return null;
            var counts = passed.Select(s => select(s.Statistics!)).ToArray();
            return counts.All(x => x == null) ? null : counts.Sum();
        }
        var result = new Dictionary<string, int?> { ["miss"] = Sum(s => s.Miss) };
        if (mode == 2)
        {
            result["fruit"] = Sum(s => s.Great);
            result["droplet"] = Sum(s => s.LargeTickHit);
            result["tinyDroplet"] = Sum(s => s.SmallTickHit);
            result["tinyDropletMiss"] = Sum(s => s.SmallTickMiss);
            return result;
        }
        result["300"] = Sum(s => s.Great);
        result["100"] = Sum(s => s.Ok);
        if (mode != 1) result["50"] = Sum(s => s.Meh);
        if (mode == 3)
        {
            result["MAX"] = Sum(s => s.Perfect);
            result["200"] = Sum(s => s.Good);
        }
        if (mode == 0) result["sliderTailHit"] = Sum(s => s.SliderTailHit);
        return result;
    }
}
