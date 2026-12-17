using MintOsuApi.Models;

namespace MintAPI.Services.PlayerFeatures;

public sealed record RecapFinding(string Kind, string Confidence, string Evidence);

public sealed partial class PlayerReportService
{
    private static RecapFinding[] Findings(Score[] all, Score[] previous, BpAnalysis? bp,
        PracticeAnalysis practice, DifficultyAnalysis difficulty, double? ppChange, int? playSeconds, bool capped)
    {
        if (all.Length == 0) return [];
        var result = new List<RecapFinding>();
        if (ppChange.HasValue)
            result.Add(new("account", "snapshot", $"较起始日快照 PP 变化 {ppChange:+0.##;-0.##;0}" +
                (playSeconds > 0 ? $"，同期游玩 {playSeconds / 60} 分钟" : "")));
        if (bp != null)
            result.Add(new("bp", "snapshot", $"对比前100快照：新进 {bp.Entered}，旧图更高PP {bp.Improved}，移出 {bp.Dropped}。" +
                (bp.WeightedTop100Delta is double d ? $"前100加权差约 {d:+0.##;-0.##;0} PP，不能视为账户净增。" : "")));

        // Equal weight per matching chart/setting; repeated retries cannot dominate the comparison.
        var past = previous.Where(s => s.Passed).ToLookup(Condition);
        var matched = all.Where(s => s.Passed).GroupBy(Condition)
            .Where(g => g.Key.Id > 0 && g.Key.Keys != "unknown" && past.Contains(g.Key))
            .GroupBy(g => (g.Key.Keys, g.Key.Mods)).OrderByDescending(g => g.Count()).Take(2);
        foreach (var group in matched)
        {
            var deltas = group.Select(g => Stats(g).MedianAcc!.Value - Stats(past[g.Key]).MedianAcc!.Value).ToArray();
            var confidence = capped || deltas.Length < 3 ? "low" : "medium";
            result.Add(new("matchedAccuracy", confidence,
                $"{group.Key.Keys} {group.Key.Mods} 有 {deltas.Length} 张两期均通过的同图，逐图中位 ACC 相对此前七日平均变化 {deltas.Average():+0.##;-0.##;0} 个百分点，{deltas.Count(x => x > 0)} 张提高，{deltas.Count(x => x < 0)} 张下降。"));
        }
        foreach (var run in practice.Runs.Where(r => r.Attempts >= 4).Take(2))
        {
            var observation = run.BestAcc == null ? "没有收录到通过成绩" :
                $"第 {run.FirstPass!.Attempt} 次收录到首次通过，第 {run.BestAcc.Attempt} 次达到最高 ACC，之后 {run.AttemptsAfterBest} 次未超过";
            result.Add(new("retry", "sample", $"谱面 {run.Map} {run.Mods} 连续收录 {run.Attempts} 次，占全部样本 {100d * run.Attempts / all.Length:0.#}%，{observation}。"));
        }
        foreach (var b in difficulty.Bands.Where(b => b.Profile != null && b.Previous is { Attempts: >= 5, Maps: >= 3 })
                     .OrderByDescending(b => Math.Abs(b.Current.PassPercent!.Value - b.Previous!.PassPercent!.Value)).Take(2))
        {
            var delta = b.Current.PassPercent - b.Previous!.PassPercent;
            result.Add(new("bandPassRate", capped ? "low" : "medium",
                $"{b.Keys} {b.Mods} [{b.LowerStar},{b.LowerStar + .5})★ 样本通过率相对此前七日变化 {delta:+0.##;-0.##;0} 个百分点，谱面组成可能不同。"));
        }
        return result.Take(8).ToArray();
    }
}
