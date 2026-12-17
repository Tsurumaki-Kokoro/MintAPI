using MintAPI.Errors;
using Microsoft.AspNetCore.Mvc;
using MintAPI.Services.Preview;

namespace MintAPI.Controllers;

/// <summary>谱面图片与带音频视频预览。</summary>
[ApiController]
[Route("beatmap/preview")]
public sealed class BeatmapPreviewController(IBeatmapPreviewService preview,
    ILogger<BeatmapPreviewController> logger) : ControllerBase
{
    /// <summary>生成谱面 GIF 或 PNG 预览。</summary>
    /// <remarks>支持四模式与 Standard 转谱；显式 time_points 优先于 selection。</remarks>
    /// <param name="beatmap_id">正整数谱面 ID。</param>
    /// <param name="format">gif（默认）或 png。</param>
    /// <param name="mods">Mod 数组；重复 mods 参数，每项一个 token。</param>
    /// <param name="convert">Standard 转谱目标：standard、taiko、ctb 或 mania。</param>
    /// <param name="time_points">起点秒数或 preview；GIF/Standard PNG 最多四项。</param>
    /// <param name="duration">GIF 每片段时长，默认 6 秒，最多 12 秒；非 Standard PNG 区间最多 60 秒。</param>
    /// <param name="selection">自动选段模式：auto（预览时间加 3 个难段）或 hardest（最多 4 个难段）。</param>
    /// <param name="show_time_labels">是否显示 GIF 片段的时间标签，默认 true。</param>
    /// <response code="200">GIF 或 PNG 文件。</response>
    /// <response code="400">参数组合无效。</response>
    /// <response code="502">预览引擎或依赖失败。</response>
    /// <response code="503">繁忙或超时，可重试。</response>
    [HttpGet("image")]
    [Produces("image/gif", "image/png", "application/json", "application/problem+json")]
    public Task<IActionResult> GetImage([FromQuery] int beatmap_id,
        [FromQuery] string format = "gif", [FromQuery] string[]? mods = null,
        [FromQuery] string? convert = null, [FromQuery] string[]? time_points = null,
        [FromQuery] double? duration = null, [FromQuery] string selection = "auto",
        [FromQuery] bool show_time_labels = true)
    {
        if (!string.Equals(format, "gif", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(format, "png", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<IActionResult>(BadRequest(new { error = "format must be gif or png." }));
        return GenerateAsync(new(beatmap_id, format, convert, mods ?? [], time_points ?? [], duration, selection, show_time_labels));
    }

    /// <summary>生成带音频的谱面 MP4 预览。</summary>
    /// <remarks>同步生成 30 FPS MP4，支持 HTTP Range 请求。</remarks>
    /// <param name="beatmap_id">正整数谱面 ID。</param>
    /// <param name="mods">Mod 数组；重复 mods 参数，每项一个 token。</param>
    /// <param name="convert">Standard 转谱目标：standard、taiko、ctb 或 mania。</param>
    /// <param name="start">游戏时间轴起点秒数或 preview，默认 preview。</param>
    /// <param name="duration">时长，默认 30 秒，最多 60 秒。</param>
    /// <response code="200">带音频 MP4。</response>
    /// <response code="206">MP4 部分内容。</response>
    /// <response code="400">参数组合无效。</response>
    /// <response code="502">预览引擎或依赖失败。</response>
    /// <response code="503">繁忙或超时，可重试。</response>
    [HttpGet("video")]
    [Produces("video/mp4", "application/json", "application/problem+json")]
    [ProducesResponseType(typeof(byte[]), 206, "video/mp4")]
    public Task<IActionResult> GetVideo([FromQuery] int beatmap_id,
        [FromQuery] string[]? mods = null, [FromQuery] string? convert = null,
        [FromQuery] string start = "preview", [FromQuery] double duration = 30) =>
        GenerateAsync(new(beatmap_id, "mp4", convert, mods ?? [], [start], duration));

    private async Task<IActionResult> GenerateAsync(BeatmapPreviewRequest request)
    {
        try
        {
            var result = await preview.GenerateAsync(request, HttpContext.RequestAborted);
            Response.Headers["X-Beatmap-Id"] = request.BeatmapId.ToString();
            if (result.BeatmapsetId is > 0)
                Response.Headers["X-Beatmapset-Id"] = result.BeatmapsetId.Value.ToString();
            return PhysicalFile(result.Path, result.ContentType, enableRangeProcessing: request.Format == "mp4");
        }
        catch (PreviewValidationException ex) { return ApiErrors.Result(ErrorCatalog.InvalidArgument, message: ex.Message); }
        catch (PreviewFailedException ex)
        {
            logger.LogWarning(ex, "Preview failed for {BeatmapId}", request.BeatmapId);
            return ApiErrors.Result(ErrorCatalog.PreviewUnavailable, diagnostic: "Preview service unavailable or generation failed");
        }
    }
}
