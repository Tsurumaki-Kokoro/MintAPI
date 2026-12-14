using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi.Models;
using MintAPI.Errors;

namespace MintAPI.OpenApi;

/// <summary>将控制器类注释写入 OpenAPI Tags，并在需要时补充 ApiError Schema。</summary>
public sealed class XmlCommentsDocumentTransformer(XmlCommentsProvider comments) : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        var descriptions = context.DescriptionGroups.SelectMany(g => g.Items).ToList();

        // 若已有端点通过 [ProducesResponseType(typeof(ApiError), ...)] 声明，
        // AspNetCore.OpenApi 会在后续步骤自动写入 ApiError Schema；仅在未声明时手动补充，避免重复键冲突。
        var hasApiErrorMetadata = descriptions.Any(d =>
            d.SupportedResponseTypes.Any(r => r.Type == typeof(ApiError)));

        if (!hasApiErrorMetadata)
        {
            document.Components ??= new OpenApiComponents();
            document.Components.Schemas ??= new Dictionary<string, OpenApiSchema>();
            if (!document.Components.Schemas.ContainsKey("ApiError"))
            {
                document.Components.Schemas["ApiError"] = new OpenApiSchema
                {
                    Type = "object",
                    Required = new HashSet<string> { "status", "code", "message", "traceId" },
                    Properties = new Dictionary<string, OpenApiSchema>
                    {
                        ["status"] = new() { Type = "integer", Format = "int32", Description = "HTTP 状态码" },
                        ["code"] = new() { Type = "string", Description = "稳定业务错误码" },
                        ["message"] = new() { Type = "string", Description = "面向用户的错误提示" },
                        ["traceId"] = new() { Type = "string", Description = "服务端日志追踪 ID" }
                    }
                };
            }
        }

        document.Tags ??= new List<OpenApiTag>();
        var controllers = descriptions
            .Select(d => d.ActionDescriptor)
            .OfType<ControllerActionDescriptor>()
            .Select(a => (Name: a.ControllerName, Type: a.ControllerTypeInfo.AsType()))
            .DistinctBy(x => x.Name, StringComparer.Ordinal);

        foreach (var (name, type) in controllers)
        {
            if (!comments.TryGet(type, out var member) || string.IsNullOrWhiteSpace(member?.Summary))
                continue;

            var existing = document.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));
            if (existing is not null)
                existing.Description = member.Summary;
            else
                document.Tags.Add(new OpenApiTag { Name = name, Description = member.Summary });
        }

        return Task.CompletedTask;
    }
}
