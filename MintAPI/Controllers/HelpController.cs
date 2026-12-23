using Microsoft.AspNetCore.Mvc;
using MintAPI.Errors;
using MintAPI.Rendering.HelpTheme;
using MintAPI.Services;

namespace MintAPI.Controllers;

/// <summary>指令帮助海报。</summary>
[ApiController]
[Route("help")]
public sealed class HelpController(HelpTheme theme, ILogger<HelpController> logger) : ControllerBase
{
    /// <summary>生成指令帮助海报 PNG。</summary>
    /// <param name="variant">海报版本。默认 full 为完整版，qq_official 为 QQ 官方精简版。</param>
    /// <response code="400">不支持的海报版本。</response>
    /// <remarks>无需绑定玩家账号。</remarks>
    /// <response code="200">PNG 帮助海报。</response>
    /// <response code="500">图片生成失败。</response>
    /// <response code="503">渲染服务繁忙，按 Retry-After 重试。</response>
    [HttpGet("image")]
    [Produces("image/png", "application/problem+json")]
    [ProducesResponseType(typeof(byte[]), 200, "image/png")]
    [ProducesResponseType(typeof(ApiError), 500, "application/problem+json")]
    [ProducesResponseType(typeof(ApiError), 503, "application/problem+json")]
    public async Task<IActionResult> Image([FromQuery] string? variant = null)
    {
        if (variant is not (null or "full" or "qq_official"))
            return ApiErrors.Result(ErrorCatalog.InvalidArgument);

        try
        {
            return File(await theme.RenderAsync(HttpContext.RequestAborted, qqOfficial: variant == "qq_official"), "image/png");
        }
        catch (Exception ex) when (ex is not RetryableException && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to render command help poster");
            return ApiErrors.Result(ErrorCatalog.RenderFailed);
        }
    }
}
