using MintOsuApi.Enums;
using Newtonsoft.Json;
using Fixture = MintAPI.Tests.Integration.PlayerFeatureTests.Fixture;

namespace MintAPI.Tests.Integration;

public class RecapTests
{
    [Fact]
    public async Task Bp_changes_separate_entries_refreshes_and_displaced_scores()
    {
        await using var f = new Fixture(); await f.InitAsync();
        var now = DateTimeOffset.UtcNow;
        var before = Fixture.Score(1);
        var dropped = Fixture.Score(2); dropped.Beatmap!.Id = 22;
        var after = Fixture.Score(3); after.Pp = 400; after.IsPerfectCombo = true;
        var entry = Fixture.Score(4); entry.Beatmap!.Id = 33;
        f.Db.BestPlaySnapshots.Add(new() { UserId = 42, GameMode = 0,
            Date = f.HistoryOptions.Value.Today(now), ObservedAt = now,
            Payload = JsonConvert.SerializeObject(new[] { before, dropped }) });
        await f.Db.SaveChangesAsync();
        f.Api.ScoresHandler = (_, type, _, _, _, _, _) => type == ScoreType.Best ? [after, entry] : [after];
        var result = await f.Reports.SummaryAsync(42, 0, false, default);
        var bp = result.Analysis.Bp!;
        Assert.Equal((1, 1, 1), (bp.Entered, bp.Improved, bp.Dropped));
        Assert.True(bp.Changes[0].NewFc);
        Assert.Equal(43.58, bp.WeightedTop100Delta);
        Assert.Equal(43.58, bp.Weights!.RefreshContribution);
        Assert.Equal(-bp.Weights.EntryContribution, bp.Weights.RemovedContribution);
    }

    [Fact]
    public async Task Continuous_runs_split_on_gaps_and_speed_settings_but_tracks_span_sessions()
    {
        await using var f = new Fixture(); await f.InitAsync();
        var now = DateTimeOffset.UtcNow;
        var rows = Enumerable.Range(1, 6).Select(i =>
        {
            var s = Fixture.Score(i);
            s.EndedAt = now.AddMinutes(i - 6 - (i < 5 ? 30 : 0));
            s.StartedAt = s.EndedAt.AddSeconds(-40);
            s.Mods = [new() { Acronym = "DT", Settings = new() { ["speed_change"] = i == 4 ? 1.3 : 1.2 } }];
            s.Passed = i != 1;
            s.Accuracy = i == 2 ? .99 : .95;
            return s;
        }).Reverse().ToList();
        f.Api.ScoresHandler = (_, _, _, _, _, _, _) => rows;
        var result = (await f.Reports.SummaryAsync(42, 0, true, default)).Analysis.Practice;
        Assert.Equal(2, result.SessionCount);
        Assert.Equal(160, result.Sessions[0].RecordedSeconds);
        Assert.Equal(2, result.Runs.Length);
        Assert.Equal(1, result.Runs[0].AttemptsAfterBest);
        Assert.Equal(2, result.Runs[0].FirstPass!.Attempt);
        Assert.Equal(5, Assert.Single(result.Trajectories).Attempts);
    }

    [Fact]
    public async Task Effective_stars_use_mod_attributes_and_omit_unsupported_custom_rates()
    {
        await using var f = new Fixture(); await f.InitAsync();
        var nm = Fixture.Score(1); nm.Beatmap!.DifficultyRating = 4.25;
        var dt = Fixture.Score(2); dt.Mods = [new() { Acronym = "DT" }];
        var custom = Fixture.Score(3);
        custom.Mods = [new() { Acronym = "DT", Settings = new() { ["speed_change"] = 1.2 } }];
        f.Api.ScoresHandler = (_, _, _, _, _, _, _) => [nm, dt, custom];
        f.Api.StarsHandler = (_, _, mask) => { Assert.Equal(64, mask); return 6.73; };
        var difficulty = (await f.Reports.SummaryAsync(42, 0, true, default)).Analysis.Difficulty;
        Assert.Equal(3, difficulty.Mods.Length);
        Assert.Equal(1, difficulty.Requests);
        Assert.Equal(1, difficulty.UnknownStarAttempts);
        Assert.Equal(4, difficulty.Bands.Single(b => b.Mods == "NM").LowerStar);
        Assert.Equal(6.5, difficulty.Bands.Single(b => b.Mods == "DT").LowerStar);
    }

    [Fact]
    public async Task Evidence_compares_same_chart_and_settings_without_counting_retries_as_extra_maps()
    {
        await using var f = new Fixture(); await f.InitAsync();
        var rows = Enumerable.Range(1, 7).Select(i =>
        {
            var s = Fixture.Score(i);
            s.EndedAt = DateTimeOffset.UtcNow.AddDays(i < 3 ? -8 : 0).AddSeconds(i - 7);
            s.Accuracy = i < 3 ? .99 : .97;
            if (i == 1) s.Mods = [new() { Acronym = "HD" }];
            return s;
        }).ToList();
        f.Api.ScoresHandler = (_, _, _, _, _, _, _) => rows;
        var report = await f.Reports.SummaryAsync(42, 0, true, default);
        var matched = Assert.Single(report.Analysis.Findings, x => x.Kind == "matchedAccuracy");
        Assert.Equal("low", matched.Confidence);
        Assert.Contains("-2 个百分点", matched.Evidence);
        Assert.Contains(report.Analysis.Findings, x => x.Kind == "retry");
        Assert.Null(report.Analysis.Bp);
    }
}
