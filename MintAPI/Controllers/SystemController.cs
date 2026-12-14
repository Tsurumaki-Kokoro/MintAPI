using Microsoft.AspNetCore.Mvc;
using MintAPI.Errors;
using MintAPI.Services;

namespace MintAPI.Controllers;

/// <summary>服务信息与健康检查。</summary>
[ApiController]
public sealed class SystemController(ServiceInformation information) : ControllerBase
{
    /// <summary>获取服务版本、已启用功能与组件信息。</summary>
    /// <remarks>需携带 access_token 请求头；客户端应按 features 判断可用能力。</remarks>
    /// <response code="200">服务信息 JSON。</response>
    [HttpGet("api/info")]
    [Produces("application/json", "application/problem+json")]
    public IActionResult Info() => Ok(information.Get());

    /// <summary>进程存活检查（无需鉴权）。</summary>
    /// <response code="200">进程存活。</response>
    [HttpGet("health/live")]
    [Produces("application/json")]
    public IActionResult Live() => Ok(new { status = "alive" });

    /// <summary>服务就绪检查（无需鉴权）。</summary>
    /// <remarks>检查数据库、Redis、浏览器与预览工具是否就绪，不请求 osu! API。</remarks>
    /// <response code="200">服务就绪。</response>
    /// <response code="503">依赖未就绪，按 Retry-After 重试。</response>
    [HttpGet("health/ready")]
    [Produces("application/json", "application/problem+json")]
    [ProducesResponseType(typeof(ApiError), 503, "application/problem+json")]
    public async Task<IActionResult> Ready([FromServices] IReadinessProbe readiness)
    {
        if (await readiness.IsReadyAsync(HttpContext.RequestAborted)) return Ok(new { status = "ready" });
        Response.Headers.RetryAfter = "10";
        return ApiErrors.Result(ErrorCatalog.ServiceNotReady);
    }
}
