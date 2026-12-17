using MintOsuApi.Models;

namespace MintAPI.Services.PlayerFeatures;

public sealed record AttemptPoint(int Attempt, DateTimeOffset End, double Acc, int? Miss, int Combo, double? Pp);
public sealed record MapPractice(int Map, string? Title, string Mods, string? Keys, int Attempts, int Passed,
    int Improvements, AttemptPoint? FirstPass, AttemptPoint? BestAcc, AttemptPoint? LastPass,
    AttemptPoint? PreviousBest, int? AttemptsAfterBest);
public sealed record PlaySession(DateTimeOffset Start, DateTimeOffset End, int? RecordedSeconds,
    SampleStats Stats, SampleStats? FirstHalf, SampleStats? SecondHalf);
public sealed record PracticeAnalysis(int SessionCount, PlaySession[] Sessions, MapPractice[] Runs, MapPractice[] Trajectories);

public sealed partial class PlayerReportService
{
    private static (int Id, string Mods, string? Keys) Condition(Score s) =>
        (Bid(s), ModsOf(s), s.RulesetId == 3 ? Keys(s) : null);

    private static DateTimeOffset Begin(Score s) =>
        s.StartedAt is { } start && start <= s.EndedAt && start > DateTimeOffset.UnixEpoch ? start : s.EndedAt;

    private static AttemptPoint[] Points(IEnumerable<Score> scores) =>
        scores.Select((s, i) => (s, i)).Where(x => x.s.Passed)
            .Select(x => new AttemptPoint(x.i + 1, x.s.EndedAt, Math.Round(x.s.Accuracy * 100, 3),
                x.s.Statistics?.Miss, x.s.MaxCombo, x.s.Pp)).ToArray();

    private static PracticeAnalysis Practice(Score[] all, Score[] prior, int gapMinutes)
    {
        var sessions = new List<List<Score>>();
        var runs = new List<List<Score>>();
        foreach (var s in all)
        {
            var newSession = sessions.Count == 0 ||
                Begin(s) - sessions[^1][^1].EndedAt > TimeSpan.FromMinutes(gapMinutes);
            if (newSession) sessions.Add([]);
            if (newSession || Condition(runs[^1][^1]) != Condition(s)) runs.Add([]);
            sessions[^1].Add(s);
            runs[^1].Add(s);
        }
        var history = prior.OrderBy(s => s.EndedAt).ToLookup(Condition);
        MapPractice Summarize(List<Score> rows)
        {
            var key = Condition(rows[0]);
            var points = Points(rows);
            AttemptPoint? best = null;
            int improvements = 0;
            foreach (var point in points)
                if (best == null || point.Acc > best.Acc)
                {
                    if (best != null) improvements++;
                    best = point;
                }
            return new(key.Id, Title(rows[0]), key.Mods, key.Keys, rows.Count, points.Length,
                improvements, points.FirstOrDefault(), best, points.LastOrDefault(),
                Points(history[key]).MaxBy(x => x.Acc), rows.Count - best?.Attempt);
        }
        var periods = sessions.OrderByDescending(g => g.Count).Take(6).OrderBy(g => g[0].EndedAt)
            .Select(g => new PlaySession(Begin(g[0]), g[^1].EndedAt,
                g.All(s => Begin(s) < s.EndedAt) ? (int)g.Sum(s => (s.EndedAt - Begin(s)).TotalSeconds) : null,
                Stats(g), g.Count >= 6 ? Stats(g.Take(g.Count / 2)) : null,
                g.Count >= 6 ? Stats(g.Skip(g.Count / 2)) : null)).ToArray();
        var repeated = runs.Where(g => g.Count >= 2 && Bid(g[0]) > 0)
            .OrderByDescending(g => g.Count).Take(5).Select(Summarize).ToArray();
        var tracks = all.GroupBy(Condition).Where(g => g.Key.Id > 0 && (g.Count() > 1 || history.Contains(g.Key)))
            .OrderByDescending(g => g.Count()).Take(5).Select(g => Summarize(g.ToList())).ToArray();
        return new(sessions.Count, periods, repeated, tracks);
    }
}
