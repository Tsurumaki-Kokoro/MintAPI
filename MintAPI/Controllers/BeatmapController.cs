using MintAPI.Errors;
using Microsoft.AspNetCore.Mvc;
using MintAPI.Rendering.BeatmapTheme;
using MintAPI.Services;
using MintOsuApi.Models;

namespace MintAPI.Controllers;

/// <summary>谱面信息图、封面与 BPM 分析。</summary>
[ApiController]
[Route("beatmap")]
public class BeatmapController(
    IOsuApiService osuApi,
    IBeatmapFileService beatmapFile,
    DefaultBeatmapTheme beatmapTheme,
    ILogger<BeatmapController> logger) : ControllerBase
{
    /// <summary>获取谱面背景原图（JPEG）。</summary>
    /// <param name="beatmap_id">谱面 ID，与 beatmapset_id 二选一。</param>
    /// <param name="beatmapset_id">谱面集 ID；取首张谱面背景。</param>
    /// <response code="200">谱面背景图（JPEG）。</response>
    /// <response code="400">两个 ID 都没给。</response>
    /// <response code="404">谱面或谱面集不存在。</response>
    /// <response code="500">读取失败。</response>
    [HttpGet("cover")]
    [Produces("image/jpeg", "application/problem+json")]
    public async Task<IActionResult> GetBeatmapCover(
        [FromQuery] int? beatmap_id = null,
        [FromQuery] int? beatmapset_id = null)
    {
        if (beatmap_id is null && beatmapset_id is null)
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "Either beatmap_id or beatmapset_id is required");

        Beatmapset beatmapsetInfo;
        int resolvedBeatmapId;
        try
        {
            if (beatmap_id.HasValue)
            {
                var beatmap = await osuApi.GetBeatmapAsync(beatmap_id.Value);
                beatmapsetInfo = await osuApi.GetBeatmapsetAsync(beatmap.BeatmapsetId);
                resolvedBeatmapId = beatmap_id.Value;
            }
            else
            {
                beatmapsetInfo = await osuApi.GetBeatmapsetAsync(beatmapset_id!.Value);
                resolvedBeatmapId = beatmapsetInfo.Beatmaps?.FirstOrDefault()?.Id ?? 0;
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        { return ApiErrors.Result(ErrorCatalog.BeatmapNotFound); }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get beatmapset info");
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: $"Internal server error: {ex.Message}");
        }

        if (resolvedBeatmapId == 0)
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Cannot determine beatmap ID");

        string osuFilePath;
        try
        {
            osuFilePath = await beatmapFile.GetOsuFilePathAsync(beatmapsetInfo.Id, resolvedBeatmapId);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get osu file");
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: $"Internal server error: {ex.Message}");
        }

        var bgName = beatmapFile.GetBgFilename(osuFilePath);
        byte[] cover;
        try
        {
            cover = await beatmapFile.GetMapBgAsync(beatmapsetInfo.Id, resolvedBeatmapId, bgName);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get map background");
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: $"Internal server error: {ex.Message}");
        }

        return File(cover, "image/jpeg");
    }

    /// <summary>渲染谱面信息图 PNG。</summary>
    /// <remarks>包含各模式 PP 参考、局部难度曲线、Mods 对比以及模式专属难度与物件信息。</remarks>
    /// <param name="beatmap_id">谱面 ID，必须为正整数。</param>
    /// <param name="theme">渲染主题：default 或 yaowan。</param>
    /// <response code="200">PNG 图片。</response>
    /// <response code="400">参数或谱面无效。</response>
    /// <response code="404">谱面不存在。</response>
    /// <response code="500">读取或渲染失败。</response>
    /// <response code="502">上游 osu! 服务查询失败。</response>
    [HttpGet("beatmap")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> GetBeatmapInfo(
        [FromQuery] int? beatmap_id = null,
        [FromQuery] string theme = "default")
    {
        if (theme is not ("default" or "yaowan")) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "theme 必须为 default 或 yaowan。");
        if (beatmap_id is null or <= 0)
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "beatmap_id 必须为正整数。");

        return await RenderBeatmapInfoAsync(beatmap_id.Value, theme);
    }

    /// <summary>渲染谱面集信息图 PNG。</summary>
    /// <remarks>展示谱面集基础资料与各难度列表。</remarks>
    /// <param name="beatmapset_id">谱面集 ID，必须为正整数。</param>
    /// <param name="theme">渲染主题：default 或 yaowan。</param>
    /// <response code="200">PNG 图片。</response>
    /// <response code="400">参数或谱面集无效。</response>
    /// <response code="404">谱面集不存在。</response>
    /// <response code="500">读取或渲染失败。</response>
    /// <response code="502">上游 osu! 服务查询失败。</response>
    [HttpGet("beatmapset")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> GetBeatmapsetInfo(
        [FromQuery] int? beatmapset_id = null,
        [FromQuery] string theme = "default")
    {
        if (theme is not ("default" or "yaowan")) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "theme 必须为 default 或 yaowan。");
        if (beatmapset_id is null or <= 0)
            return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "beatmapset_id 必须为正整数。");

        return await RenderBeatmapsetInfoAsync(beatmapset_id.Value, theme);
    }

    /// <summary>渲染谱面 BPM 变化图 PNG。</summary>
    /// <remarks>默认渲染阶梯曲线与密集变速区放大图；设置 include_details=true 时附加完整区间明细表，响应头 X-Bpm-Segment-Count 返回区间总数。</remarks>
    /// <param name="beatmap_id">谱面 ID，必须为正整数。</param>
    /// <param name="bpmTheme">BPM 明细渲染服务。</param>
    /// <param name="include_details">是否渲染完整明细表格，默认 false；设为 true 时添加完整明细表格。</param>
    /// <response code="200">PNG BPM 明细图。</response>
    /// <response code="400">参数或谱面无效。</response>
    /// <response code="404">谱面没有可用 BPM 数据。</response>
    /// <response code="500">读取或渲染失败。</response>
    /// <response code="502">上游服务查询失败。</response>
    [HttpGet("bpm")]
    [Produces("image/png", "application/problem+json")]
    public async Task<IActionResult> GetBeatmapBpm(
        [FromServices] BeatmapBpmTheme bpmTheme,
        [FromQuery] int? beatmap_id = null,
        [FromQuery] bool include_details = false)
    {
        if (beatmap_id is null or <= 0) return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: "beatmap_id 必须为正整数。");
        Beatmap map;
        try { map = await osuApi.GetBeatmapAsync(beatmap_id.Value); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        { return ApiErrors.Result(ErrorCatalog.BeatmapNotFound); }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get beatmap {BeatmapId}", beatmap_id);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: "Failed to get beatmap");
        }
        try
        {
            var path = await beatmapFile.GetOsuFilePathAsync(map.BeatmapsetId, map.Id);
            var segments = BeatmapBpmTimeline.ReadAll(path);
            if (segments.Length == 0) return ApiErrors.Result(ErrorCatalog.RecordNotFound, diagnostic: "谱面没有可用 BPM 数据。");
            Response.Headers["X-Bpm-Segment-Count"] = segments.Length.ToString();
            return File(await bpmTheme.RenderAsync(map, segments, include_details, HttpContext.RequestAborted), "image/png");
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render BPM details for beatmap {BeatmapId}", beatmap_id);
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: "Failed to read or render BPM details");
        }
    }

    private async Task<IActionResult> RenderBeatmapInfoAsync(int beatmapId, string theme)
    {
        Beatmap beatmap;
        try
        {
            beatmap = await osuApi.GetBeatmapAsync(beatmapId);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        { return ApiErrors.Result(ErrorCatalog.BeatmapNotFound); }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get beatmap {BeatmapId}", beatmapId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: $"Failed to get beatmap: {ex.Message}");
        }

        var beatmapsetId = beatmap.BeatmapsetId;

        string osuFilePath;
        try
        {
            osuFilePath = await beatmapFile.GetOsuFilePathAsync(beatmapsetId, beatmapId);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get osu file for beatmap {BeatmapId}", beatmapId);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get beatmap file");
        }

        User mapper;
        try
        {
            var mapperId = beatmap.Beatmapset?.UserId ?? 0;
            if (mapperId == 0)
            {
                var fullSet = await osuApi.GetBeatmapsetAsync(beatmapsetId);
                beatmap.Beatmapset = fullSet;
                mapperId = fullSet.UserId;
            }
            mapper = await osuApi.GetUserAsync(mapperId.ToString());
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get mapper info for beatmap {BeatmapId}", beatmapId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: "Failed to get mapper info");
        }

        var bgName = beatmapFile.GetBgFilename(osuFilePath);
        byte[] mapBg;
        try
        {
            mapBg = await beatmapFile.GetMapBgAsync(beatmapsetId, beatmapId, bgName);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get map background for beatmap {BeatmapId}", beatmapId);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get map background");
        }

        byte[] image;
        try
        {
            image = await beatmapTheme.RenderBeatmapAsync(beatmap, mapper, mapBg, osuFilePath, theme);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render beatmap image");
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: $"Internal server error: {ex.Message}");
        }


        Response.Headers["X-Beatmap-Id"] = beatmapId.ToString();
        Response.Headers["X-Beatmapset-Id"] = beatmapsetId.ToString();
        Response.Headers["X-Game-Mode"] = ((int)beatmap.Mode).ToString();
        return File(image, "image/png");
    }

    private async Task<IActionResult> RenderBeatmapsetInfoAsync(int beatmapsetId, string theme)
    {
        Beatmapset beatmapset;
        try
        {
            beatmapset = await osuApi.GetBeatmapsetAsync(beatmapsetId);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        { return ApiErrors.Result(ErrorCatalog.BeatmapNotFound); }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get beatmapset {BeatmapsetId}", beatmapsetId);
            return ApiErrors.Result(ErrorCatalog.OsuApiUnavailable, diagnostic: $"Failed to get beatmapset: {ex.Message}");
        }

        var firstMap = beatmapset.Beatmaps?.FirstOrDefault();
        if (firstMap is null)
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Beatmapset has no beatmaps");

        string osuFilePath;
        try
        {
            osuFilePath = await beatmapFile.GetOsuFilePathAsync(beatmapsetId, firstMap.Id);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get osu file for beatmapset {BeatmapsetId}", beatmapsetId);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get beatmap file");
        }

        var bgName = beatmapFile.GetBgFilename(osuFilePath);
        byte[] coverBg;
        try
        {
            coverBg = await beatmapFile.GetMapBgAsync(beatmapsetId, firstMap.Id, bgName);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to get cover for beatmapset {BeatmapsetId}", beatmapsetId);
            return ApiErrors.Result(ErrorCatalog.InternalError, diagnostic: "Failed to get beatmapset cover");
        }

        byte[] image;
        try
        {
            image = await beatmapTheme.RenderBeatmapsetAsync(beatmapset, coverBg, theme);
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render beatmapset image");
            return ApiErrors.Result(ErrorCatalog.RenderFailed, diagnostic: $"Internal server error: {ex.Message}");
        }

        return File(image, "image/png");
    }
}
