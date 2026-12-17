using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MintAPI.Data;
using MintAPI.Errors;
using MintAPI.Rendering.ScoreTheme;
using MintAPI.Services;
using MintOsuApi.Enums;
using MintOsuApi.Models;

namespace MintAPI.Controllers;

/// <summary>成绩渲染、BP 分析与谱面成绩查询。</summary>
[ApiController]
[Route("score")]
public class ScoreController(
    AppDbContext db,
    IOsuApiService osuApi,
    IBeatmapFileService beatmapFile,
    DefaultScoreTheme scoreTheme,
    HistoryService history,
    ILogger<ScoreController> logger) : ControllerBase
{
    /// <summary>渲染最近游玩成绩或列表 PNG。</summary>
    /// <remarks>省略 recent_end 返回单条横版成绩图，指定 recent_end 返回竖版区间列表（最多 20 条，仅支持 default 主题）。</remarks>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="game_mode">模式 0–3，默认使用绑定模式。</param>
    /// <param name="recent_index">最近成绩序号，1–100。</param>
    /// <param name="recent_end">可选最近成绩区间终点（含），最多 20 条；仅 default 支持列表。</param>
    /// <param name="legacy_only">true 仅 Stable 成绩，false 包含 Lazer，省略使用 API 默认。</param>
    /// <param name="include_fails">包含失败成绩。</param>
    /// <param name="theme">渲染主题：default 或 yaowan。</param>
    /// <response code="200">PNG 成绩图。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="404">用户未绑定，或没有游玩记录。</response>
    /// <response code="500">内部处理或渲染失败。</response>
    /// <response code="502">上游服务查询失败。</response>
    [HttpGet("recent_play")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> RecentPlay(
        [FromQuery] string platform,
        [FromQuery] string platform_uid,
        [FromQuery] int? game_mode = null,
        [FromQuery] bool include_fails = false,
        [FromQuery] string theme = "default",
        [FromQuery] int recent_index = 1,
        [FromQuery] bool? legacy_only = null,
        [FromQuery] int? recent_end = null)
    {
        if (theme is not ("default" or "yaowan")) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "theme 必须为 default 或 yaowan。");
        if (game_mode is < 0 or > 3) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");
        if (recent_index is < 1 or > 100) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "recent_index 必须为 1–100。");
        if (recent_end.HasValue && (recent_end < recent_index || recent_end > 100 || recent_end - recent_index >= 20))
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "recent_end 必须不小于 recent_index、不超过 100，每次最多 20 条。");
        if (recent_end.HasValue && theme != "default") return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "最近游玩列表仅支持 default 主题。");

        var userModel = await db.Users
            .FirstOrDefaultAsync(u => u.Platform == platform && u.PlatformUid == platform_uid);
        if (userModel is null)
            return ApiErrors.Result(ErrorCatalog.UserNotBound, diagnostic: "User not found");

        GameMode? mode = game_mode.HasValue ? (GameMode)game_mode.Value : (GameMode)userModel.GameMode;

        User userInfo;
        try
        {
            userInfo = await osuApi.GetUserAsync(userModel.OsuUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return ApiErrors.Result(ErrorCatalog.OsuUserNotFound);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get user info for {OsuUid}", userModel.OsuUserId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: "Failed to get user info");
        }

        List<Score> scores;
        try
        {
            scores = await osuApi.GetUserScoresAsync(userInfo.Id, ScoreType.Recent, mode, limit: (recent_end ?? recent_index) - recent_index + 1, offset: recent_index - 1, includeFails: include_fails, legacyOnly: legacy_only, cancellationToken: HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get recent scores for user {UserId}", userInfo.Id);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: $"Failed to get scores: {ex.Message}");
        }

        if (scores.Count == 0)
            return ApiErrors.Result(ErrorCatalog.RecentPlayNotFound, diagnostic: "No recent play record found");

        if (recent_end.HasValue)
            return await RenderScoreListAsync(scores, userInfo, recent_index, recent: true);

        return await RenderScoreAsync(scores[0], userInfo, mode, theme, $"RECENT PLAY · #{recent_index}", compact: true);
    }

    /// <summary>渲染单条 BP 成绩 PNG。</summary>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="game_mode">模式 0–3，默认使用绑定模式。</param>
    /// <param name="legacy_only">true 仅 Stable 成绩，false 包含 Lazer，省略使用 API 默认。</param>
    /// <param name="best_index">第几个 BP，从 1 开始。</param>
    /// <param name="theme">渲染主题：default 或 yaowan。</param>
    /// <response code="200">PNG 成绩图。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="404">用户未绑定，或 BP 序号超出成绩数量。</response>
    /// <response code="500">内部处理或渲染失败。</response>
    /// <response code="502">上游 osu! 服务查询失败。</response>
    [HttpGet("best_play")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> BestPlay(
        [FromQuery] string platform,
        [FromQuery] string platform_uid,
        [FromQuery] int? game_mode = null,
        [FromQuery] int best_index = 1,
        [FromQuery] string theme = "default",
        [FromQuery] bool? legacy_only = null)
        => await GetBestPlayAsync(platform, platform_uid, game_mode, best_index, theme, legacy_only, null);

    /// <summary>渲染 BP 区间列表 PNG。</summary>
    /// <remarks>默认第 1–10 条，单次最多 20 条。</remarks>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="game_mode">模式 0–3，默认绑定模式。</param>
    /// <param name="best_index">起点，1–100。</param>
    /// <param name="best_end">区间终点（含），1–100，最多 20 条。</param>
    /// <param name="legacy_only">true 仅 Stable，false 包含 Lazer，省略使用 API 默认。</param>
    /// <response code="200">PNG 列表图。</response>
    /// <response code="400">区间或参数无效。</response>
    /// <response code="404">用户未绑定或没有 BP。</response>
    /// <response code="502">上游服务查询失败。</response>
    [HttpGet("best_plays")]
    [Produces("image/png", "application/problem+json")]
    public Task<IActionResult> BestPlays(
        [FromQuery] string platform, [FromQuery] string platform_uid,
        [FromQuery] int? game_mode = null, [FromQuery] int best_index = 1,
        [FromQuery] int best_end = 10, [FromQuery] bool? legacy_only = null)
        => GetBestPlayAsync(platform, platform_uid, game_mode, best_index, "default", legacy_only, best_end);

    /// <summary>获取前 100 BP 的去重谱面集列表。</summary>
    /// <remarks>返回去重后的谱面集元数据及首个关联难度 ID/模式。</remarks>
    /// <param name="platform">绑定平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="game_mode">模式 0–3，默认使用绑定模式。</param>
    /// <param name="ct">请求取消令牌。</param>
    /// <response code="200">谱面集 JSON；缺少可用谱面集元数据时列表为空。</response>
    /// <response code="400">模式或绑定参数无效。</response>
    /// <response code="404">账号未绑定、osu! 用户不存在或该模式没有 BP。</response>
    /// <response code="502">osu! 成绩查询失败。</response>
    /// <response code="503">服务繁忙，可稍后重试。</response>
    [HttpGet("best_play_beatmapsets")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(BestPlayBeatmapsetsResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> BestPlayBeatmapsets(
        [FromQuery] string platform, [FromQuery] string platform_uid,
        [FromQuery] int? game_mode = null, CancellationToken ct = default)
    {
        if (game_mode is < 0 or > 3)
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");

        var binding = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(user => user.Platform == platform && user.PlatformUid == platform_uid, ct);
        if (binding is null)
            return ApiErrors.Result(ErrorCatalog.UserNotBound);

        var mode = (GameMode)(game_mode ?? binding.GameMode);
        List<Score> scores;
        try
        {
            scores = await osuApi.GetUserScoresAsync(binding.OsuUserId, ScoreType.Best, mode, cancellationToken: ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            logger.LogInformation(ex, "osu! BP lookup did not find user {UserId} in {Mode}", binding.OsuUserId, mode);
            return ApiErrors.Result(ErrorCatalog.OsuUserNotFound);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get best scores for user {UserId} in {Mode}", binding.OsuUserId, mode);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable);
        }

        if (scores.Count == 0)
            return ApiErrors.Result(ErrorCatalog.BestPlayNotFound);

        var beatmapsets = scores
            .Where(score => score.Beatmapset is { Id: > 0 } set &&
                (!string.IsNullOrWhiteSpace(set.Title) || !string.IsNullOrWhiteSpace(set.TitleUnicode)))
            .GroupBy(score => score.Beatmapset!.Id)
            .Select(group =>
            {
                var set = group.First().Beatmapset!;
                var difficulty = group.Select(score => score.Beatmap).FirstOrDefault(map => map is { Id: > 0 });
                return new BestPlayBeatmapset(set.Id, set.Title, set.TitleUnicode, set.Artist, set.ArtistUnicode,
                    difficulty?.Id, (int?)difficulty?.Mode);
            })
            .ToArray();
        var username = scores.Select(score => score.User?.Username)
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
        return Ok(new BestPlayBeatmapsetsResponse(binding.OsuUserId, username, (int)mode, beatmapsets));
    }

    public sealed record BestPlayBeatmapset(int Id, string Title, string TitleUnicode, string Artist, string ArtistUnicode,
        int? BeatmapId, int? BeatmapMode);
    public sealed record BestPlayBeatmapsetsResponse(int UserId, string? Username, int GameMode, BestPlayBeatmapset[] Beatmapsets);

    private async Task<IActionResult> GetBestPlayAsync(string platform, string platform_uid,
        int? game_mode, int best_index, string theme, bool? legacy_only, int? best_end)
    {
        if (theme is not ("default" or "yaowan")) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "theme 必须为 default 或 yaowan。");
        if (game_mode is < 0 or > 3) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");
        if (best_index is < 1 or > 100) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "best_index 必须为 1–100。");

        if (best_end.HasValue && (best_end < best_index || best_end > 100 || best_end - best_index >= 20))
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "best_end 必须不小于 best_index、不超过 100，每次最多 20 条。");
        if (best_end.HasValue && theme != "default") return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "BP 列表仅支持 default 主题。");

        var userModel = await db.Users
            .FirstOrDefaultAsync(u => u.Platform == platform && u.PlatformUid == platform_uid);
        if (userModel is null)
            return ApiErrors.Result(ErrorCatalog.UserNotBound, diagnostic: "User not found");

        GameMode? mode = game_mode.HasValue ? (GameMode)game_mode.Value : (GameMode)userModel.GameMode;

        User userInfo;
        try
        {
            userInfo = await osuApi.GetUserAsync(userModel.OsuUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return ApiErrors.Result(ErrorCatalog.OsuUserNotFound);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get user info for {OsuUid}", userModel.OsuUserId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: "Failed to get user info");
        }

        List<Score> scores;
        try
        {
            scores = await osuApi.GetUserScoresAsync(userInfo.Id, ScoreType.Best, mode, limit: (best_end ?? best_index) - best_index + 1, offset: best_index - 1, legacyOnly: legacy_only, cancellationToken: HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get best scores for user {UserId}", userInfo.Id);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: $"Failed to get scores: {ex.Message}");
        }

        if (scores.Count == 0)
            return ApiErrors.Result(ErrorCatalog.BestPlayNotFound, diagnostic: "No best play record found");

        if (best_end.HasValue)
            return await RenderScoreListAsync(scores, userInfo, best_index, recent: false);

        return await RenderScoreAsync(scores[0], userInfo, mode, theme, $"BEST PLAY · #{best_index}", compact: true);
    }

    /// <summary>渲染近 N 日新增 BP 列表 PNG。</summary>
    /// <remarks>筛选当前前 200 BP 中在窗口内完成且仍在榜的成绩，保留原 BP 排名。</remarks>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="days">回溯天数，1–365，默认近 24 小时。</param>
    /// <param name="game_mode">模式 0–3，默认绑定模式。</param>
    /// <param name="legacy_only">true 仅 Stable，false 包含 Lazer，省略使用 API 默认。</param>
    /// <param name="mods">逗号分隔 Mods，包含匹配；NM 仅无 Mods（忽略 CL）。</param>
    /// <param name="first">筛选结果的起点，从 1 开始。</param>
    /// <param name="last">筛选结果的终点（含），最多 20 条，默认 20。</param>
    /// <response code="200">PNG 新增 BP 列表。</response>
    /// <response code="400">参数无效。</response>
    /// <response code="404">未绑定或没有符合条件的成绩。</response>
    /// <response code="500">查询或渲染失败。</response>
    [HttpGet("new_best_plays")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> NewBestPlays([FromQuery] string platform, [FromQuery] string platform_uid,
        [FromQuery] int days = 1, [FromQuery] int? game_mode = null, [FromQuery] bool? legacy_only = null,
        [FromQuery] string? mods = null, [FromQuery] int first = 1, [FromQuery] int last = 20)
    {
        if (game_mode is < 0 or > 3) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");
        if (days is < 1 or > 365) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "days 必须为 1–365。");
        if (first < 1 || last < first || last > 200 || last - first >= 20)
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "first/last 必须为 1–200，每次最多 20 条。");
        var requiredMods = (mods ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(mod => mod.ToUpperInvariant()).Distinct().ToArray();
        if (requiredMods.Any(mod => mod.Length is < 2 or > 4 || !mod.All(char.IsAsciiLetterOrDigit)) ||
            (requiredMods.Contains("NM") && requiredMods.Length > 1))
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "mods 使用逗号分隔的 Mods 缩写；NM 必须单独使用。");
        var cancellationToken = HttpContext.RequestAborted;
        var binding = await db.Users.FirstOrDefaultAsync(u => u.Platform == platform && u.PlatformUid == platform_uid, cancellationToken);
        if (binding is null) return ApiErrors.Result(ErrorCatalog.UserNotBound, diagnostic: "User not found");
        var now = DateTimeOffset.UtcNow;
        var mode = (GameMode)(game_mode ?? binding.GameMode);
        try
        {
            var user = await osuApi.GetUserAsync(binding.OsuUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode);
            var scores = await osuApi.GetUserScoresAsync(user.Id, ScoreType.Best, mode, limit: 100,
                offset: 0, legacyOnly: legacy_only, cancellationToken: cancellationToken);
            if (scores.Count == 100)
                scores.AddRange(await osuApi.GetUserScoresAsync(user.Id, ScoreType.Best, mode, limit: 100,
                    offset: 100, legacyOnly: legacy_only, cancellationToken: cancellationToken));
            var report = NewBestPlayData.Select(scores, now, days, first, last, requiredMods);
            if (report.Entries.Count == 0) return ApiErrors.Result(ErrorCatalog.RecordNotFound, diagnostic: "未查询到指定时间范围内的新增 BP");
            return File(await scoreTheme.RenderNewBestListAsync(report, user, cancellationToken), "image/png");
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render new BP for {OsuUid}", binding.OsuUserId);
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: "Failed to get or render new best plays");
        }
    }

    /// <summary>渲染 BP 补 FC 收益分析图 PNG。</summary>
    /// <remarks>分析前 100 BP 中可修复的掉连或少量 Miss 成绩，最多展示收益最高的 12 项。</remarks>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="game_mode">模式 0–3，默认绑定模式。</param>
    /// <param name="legacy_only">true 仅 Stable，false 包含 Lazer，省略使用 API 默认。</param>
    /// <param name="fixService">BP Fix 分析服务。</param>
    /// <response code="200">PNG 分析图，最多展示 12 项。</response>
    /// <response code="400">无效模式。</response>
    /// <response code="404">用户未绑定、没有 BP 或没有可修复成绩。</response>
    /// <response code="500">查询、计算或渲染失败。</response>
    [HttpGet("fix")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> Fix([FromQuery] string platform, [FromQuery] string platform_uid,
        [FromServices] BpFixService fixService, [FromQuery] int? game_mode = null,
        [FromQuery] bool? legacy_only = null)
    {
        if (game_mode is < 0 or > 3) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");
        var binding = await db.Users.FirstOrDefaultAsync(u => u.Platform == platform && u.PlatformUid == platform_uid,
            HttpContext.RequestAborted);
        if (binding is null) return ApiErrors.Result(ErrorCatalog.UserNotBound, diagnostic: "User not found");
        var mode = (GameMode)(game_mode ?? binding.GameMode);
        try
        {
            var user = await osuApi.GetUserAsync(binding.OsuUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode);
            var scores = await osuApi.GetUserScoresAsync(user.Id, ScoreType.Best, mode, limit: 100,
                legacyOnly: legacy_only, cancellationToken: HttpContext.RequestAborted);
            if (scores.Count == 0) return ApiErrors.Result(ErrorCatalog.BestPlayNotFound, diagnostic: "No best play record found");
            var report = await fixService.AnalyzeAsync(user, scores, HttpContext.RequestAborted);
            if (report.Entries.Count == 0)
                return report.SkippedCount > 0 ? ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to calculate BP Fix")
                    : ApiErrors.Result(ErrorCatalog.RecordNotFound, message: "BP 中没有符合条件的可修复掉连成绩");
            return File(await scoreTheme.RenderFixAsync(report, user, HttpContext.RequestAborted), "image/png");
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render BP Fix for {OsuUid}", binding.OsuUserId);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to analyze BP Fix");
        }
    }

    /// <summary>渲染指定谱面的玩家成绩 PNG。</summary>
    /// <remarks>有榜谱面取官网成绩，无榜谱面取本地采集最近一条成绩。</remarks>
    /// <param name="platform">平台。</param>
    /// <param name="platform_uid">平台用户 ID。</param>
    /// <param name="beatmap_id">谱面 ID。</param>
    /// <param name="game_mode">模式 0–3，默认使用绑定模式。</param>
    /// <param name="theme">渲染主题：default 或 yaowan。</param>
    /// <response code="200">PNG 成绩图。</response>
    /// <response code="400">请求参数无效。</response>
    /// <response code="404">用户未绑定，或该谱面没有该用户的成绩。</response>
    /// <response code="500">取用户信息或渲染成绩失败。</response>
    /// <response code="502">上游服务查询失败。</response>
    [HttpGet("user_score")]
    [Produces("image/png", "application/json", "text/plain", "application/problem+json")]
    public async Task<IActionResult> UserScore(
        [FromQuery] string platform,
        [FromQuery] string platform_uid,
        [FromQuery] int beatmap_id,
        [FromQuery] int? game_mode = null,
        [FromQuery] string theme = "default")
    {
        if (theme is not ("default" or "yaowan")) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "theme 必须为 default 或 yaowan。");
        if (game_mode is < 0 or > 3) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "game_mode 必须为 0–3。");

        var userModel = await db.Users
            .FirstOrDefaultAsync(u => u.Platform == platform && u.PlatformUid == platform_uid);
        if (userModel is null)
            return ApiErrors.Result(ErrorCatalog.UserNotBound, diagnostic: "User not found");

        GameMode? mode = game_mode.HasValue ? (GameMode)game_mode.Value : (GameMode)userModel.GameMode;

        User userInfo;
        try
        {
            userInfo = await osuApi.GetUserAsync(userModel.OsuUserId.ToString(System.Globalization.CultureInfo.InvariantCulture), mode);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return ApiErrors.Result(ErrorCatalog.OsuUserNotFound);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get user info for {OsuUid}", userModel.OsuUserId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: "Failed to get user info");
        }

        List<Score> userScores;
        try
        {
            var result = await history.GetMapScoresAsync(userInfo.Id, beatmap_id, (int)mode!.Value, HttpContext.RequestAborted);
            userScores = result.Scores;
            if (userScores.Count == 0)
                return result.Source == "local"
                    ? ApiErrors.Result(ErrorCatalog.LocalScoreNotCollected)
                    : ApiErrors.Result(ErrorCatalog.ScoreNotFound);
        }
        catch (ApiLookupException) { throw; }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get user score for beatmap {BeatmapId}", beatmap_id);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: $"Failed to get user score: {ex.Message}");
        }

        if (userScores.Count == 0)
            return ApiErrors.Result(ErrorCatalog.ScoreNotFound, diagnostic: "No score found for this beatmap");

        return await RenderScoreAsync(userScores[0], userInfo, mode, theme, "MAP SCORE", compact: true);
    }

    private async Task<IActionResult> RenderScoreListAsync(List<Score> scores, User user, int firstIndex, bool recent)
    {
        try
        {
            var image = recent
                ? await scoreTheme.RenderRecentListAsync(scores, user, firstIndex, HttpContext.RequestAborted)
                : await scoreTheme.RenderBestListAsync(scores, user, firstIndex, HttpContext.RequestAborted);
            Response.Headers["X-Beatmap-Rows"] = string.Join(",", scores.Select((score, i) =>
                $"{firstIndex + i}:{score.Beatmap?.Id}:{score.Beatmapset?.Id ?? score.Beatmap?.BeatmapsetId}:{score.RulesetId}"));
            return File(image, "image/png");
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render {ListType} list", recent ? "recent play" : "BP");
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: recent ? "Failed to render recent play list" : "Failed to render BP list");
        }
    }

    private async Task<IActionResult> RenderScoreAsync(Score score, User userInfo, GameMode? mode, string theme, string heading,
        bool compact = false)
    {
        var beatmap = score.Beatmap;
        var beatmapset = score.Beatmapset ?? beatmap?.Beatmapset;

        if (beatmap is null)
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Score has no beatmap info");

        int setId = beatmapset?.Id ?? beatmap.BeatmapsetId;

        string osuFilePath;
        try
        {
            osuFilePath = await beatmapFile.GetOsuFilePathAsync(setId, beatmap.Id);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get osu file for beatmap {BeatmapId}", beatmap.Id);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get beatmap file");
        }

        var bgName = beatmapFile.GetBgFilename(osuFilePath);
        byte[] mapBg;
        try
        {
            mapBg = await beatmapFile.GetMapBgAsync(setId, beatmap.Id, bgName);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get map background for beatmap {BeatmapId}", beatmap.Id);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get map background");
        }

        BeatmapDifficultyAttributes? diffAttrs = null;

        byte[] image;
        try
        {
            image = await scoreTheme.RenderAsync(score, userInfo, mapBg, osuFilePath, diffAttrs, theme, heading, compact);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render score image");
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: $"Internal server error: {ex.Message}");
        }

        Response.Headers["X-Beatmap-Id"] = beatmap.Id.ToString();
        Response.Headers["X-Beatmapset-Id"] = setId.ToString();
        Response.Headers["X-Game-Mode"] = (score.RulesetId).ToString();
        return File(image, "image/png");
    }
}
