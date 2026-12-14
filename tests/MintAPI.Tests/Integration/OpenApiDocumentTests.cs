using System.Text.Json;
using MintAPI.Controllers;
using MintAPI.OpenApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MintAPI.Tests.Integration;

/// <summary>
/// 起一个只挂控制器和 OpenAPI 的最小宿主机，取回真实生成的文档。
/// 它同时证明三件事：XML 文件被复制到了输出目录、成员 ID 对得上、转换器挂进了管道。
///
/// 断言只钉住"哪条注释落到了哪个位置"，不钉住文案本身 ——
/// 改注释措辞是编辑文档，不该让测试变红。
/// </summary>
public class OpenApiDocumentTests
{
    [Fact]
    public async Task Direct_user_info_query_does_not_require_binding_parameters()
    {
        var operation = await GetOperationAsync("/user_info", "get");
        foreach (var name in new[] { "platform", "platform_uid", "user_name" })
        {
            var parameter = operation.GetProperty("parameters").EnumerateArray()
                .Single(p => p.GetProperty("name").GetString() == name);
            Assert.False(parameter.TryGetProperty("required", out var required) && required.GetBoolean());
        }
    }

    private static async Task<JsonDocument> GetDocumentAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(BeatmapController).Assembly);
        builder.Services.AddOpenApi(options => options.AddXmlComments(typeof(BeatmapController).Assembly));

        var app = builder.Build();
        app.MapControllers();
        app.MapOpenApi();

        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        try
        {
            // 端口写 0 由内核分配，启动后回读真实地址。
            var addresses = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!;

            using var http = new HttpClient();
            var json = await http.GetStringAsync($"{addresses.Addresses.First()}/openapi/v1.json");
            return JsonDocument.Parse(json);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task History_routes_replace_external_update_task_and_expose_json_and_png()
    {
        using var document = await GetDocumentAsync();
        var paths = document.RootElement.GetProperty("paths");
        Assert.False(paths.TryGetProperty("/task/update_user_info", out _));
        foreach (var path in new[] { "/user_info/history", "/score/history" })
        {
            var content = paths.GetProperty(path).GetProperty("get").GetProperty("responses")
                .GetProperty("200").GetProperty("content");
            Assert.True(content.TryGetProperty("application/json", out _));
            Assert.True(content.TryGetProperty("image/png", out _));
        }
    }

    [Fact]
    public async Task Beatmap_info_is_split_into_map_and_set_routes()
    {
        using var document = await GetDocumentAsync();
        var paths = document.RootElement.GetProperty("paths");
        Assert.False(paths.TryGetProperty("/beatmap/info", out _));
        foreach (var (path, id) in new[] { ("/beatmap/beatmap", "beatmap_id"), ("/beatmap/beatmapset", "beatmapset_id") })
        {
            var operation = paths.GetProperty(path).GetProperty("get");
            Assert.Equal(new[] { id, "theme" }, operation.GetProperty("parameters").EnumerateArray()
                .Select(parameter => parameter.GetProperty("name").GetString()).ToArray());
            Assert.True(operation.GetProperty("responses").GetProperty("200").GetProperty("content")
                .TryGetProperty("image/png", out _));
            Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()));
        }
    }

    [Fact]
    public async Task Bpm_details_have_their_own_png_endpoint()
    {
        var operation = await GetOperationAsync("/beatmap/bpm", "get");
        Assert.Equal(new[] { "beatmap_id", "include_details" }, operation.GetProperty("parameters").EnumerateArray()
            .Select(parameter => parameter.GetProperty("name").GetString()).ToArray());
        var flag = operation.GetProperty("parameters").EnumerateArray()
            .Single(parameter => parameter.GetProperty("name").GetString() == "include_details");
        Assert.False(flag.GetProperty("schema").GetProperty("default").GetBoolean());
        Assert.True(operation.GetProperty("responses").GetProperty("200").GetProperty("content")
            .TryGetProperty("image/png", out _));
    }

    private static async Task<JsonElement> GetOperationAsync(string path, string method)
    {
        using var document = await GetDocumentAsync();
        return document.RootElement
            .GetProperty("paths").GetProperty(path).GetProperty(method)
            .Clone();
    }

    // 新增端点忘了写注释，这条会先红：文档的价值全在有描述。
    [Fact]
    public async Task Every_operation_carries_a_summary()
    {
        using var document = await GetDocumentAsync();

        var undocumented = (
            from path in document.RootElement.GetProperty("paths").EnumerateObject()
            from operation in path.Value.EnumerateObject()
            where !operation.Value.TryGetProperty("summary", out var summary)
                  || string.IsNullOrWhiteSpace(summary.GetString())
            select $"{operation.Name.ToUpperInvariant()} {path.Name}").ToList();

        Assert.Empty(undocumented);
    }

    [Fact]
    public async Task Operation_carries_the_summary_from_the_xml_comment()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        Assert.StartsWith("渲染谱面信息图", operation.GetProperty("summary").GetString());
    }

    // 每个参数要拿到自己那条注释，而不是全部为空或全部一样。
    [Fact]
    public async Task Each_query_parameter_carries_its_own_description()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        var descriptions = operation.GetProperty("parameters").EnumerateArray()
            .ToDictionary(
                p => p.GetProperty("name").GetString()!,
                p => p.GetProperty("description").GetString());

        Assert.StartsWith("谱面 ID", descriptions["beatmap_id"]);
        Assert.StartsWith("渲染主题", descriptions["theme"]);
    }

    [Fact]
    public async Task Response_carries_its_description()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        var ok = operation.GetProperty("responses").GetProperty("200").GetProperty("description").GetString();

        Assert.Contains("PNG", ok);
    }

    // 图片接口返回 File(...)，生成器猜不出内容类型，得靠 [Produces] 声明。
    [Fact]
    public async Task Image_response_declares_its_content_type()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        var content = operation.GetProperty("responses").GetProperty("200").GetProperty("content");

        Assert.True(content.TryGetProperty("image/png", out _));
    }

    [Fact]
    public async Task Performance_routes_keep_their_separate_response_types()
    {
        var control = await GetOperationAsync("/user_info/extra/performance_control", "get");
        var analyze = await GetOperationAsync("/user_info/extra/performance_analyze", "get");

        var controlResponse = control.GetProperty("responses").GetProperty("200");
        var analyzeContent = analyze.GetProperty("responses").GetProperty("200").GetProperty("content");
        Assert.Contains("JSON", controlResponse.GetProperty("description").GetString());
        Assert.False(controlResponse.TryGetProperty("content", out var controlContent)
            && controlContent.TryGetProperty("image/png", out _));
        Assert.True(analyzeContent.TryGetProperty("image/png", out _));
    }

    // 请求体参数的注释要落在 requestBody 上，而不是被当成查询参数丢掉。
    [Fact]
    public async Task Request_body_carries_the_description_of_its_parameter()
    {
        var operation = await GetOperationAsync("/users/bind", "post");

        var description = operation.GetProperty("requestBody").GetProperty("description").GetString();

        Assert.StartsWith("绑定信息", description);
    }

    // 源码里的注释折成多行带缩进，换行漏进 JSON 会在 UI 里变成断行。
    [Fact]
    public async Task Descriptions_carry_no_line_breaks_from_the_source()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        var texts = new List<string?> { operation.GetProperty("summary").GetString() };
        texts.AddRange(operation.GetProperty("parameters").EnumerateArray()
            .Select(p => p.GetProperty("description").GetString()));
        texts.Add(operation.GetProperty("responses").GetProperty("200").GetProperty("description").GetString());

        Assert.All(texts, text =>
        {
            Assert.NotNull(text);
            Assert.DoesNotContain('\n', text);
            Assert.Equal(text.Trim(), text);
        });
    }

    [Fact]
    public async Task Document_populates_tag_descriptions_from_controller_summaries()
    {
        using var document = await GetDocumentAsync();
        var tags = document.RootElement.GetProperty("tags").EnumerateArray()
            .ToDictionary(
                t => t.GetProperty("name").GetString()!,
                t => t.GetProperty("description").GetString());

        Assert.False(string.IsNullOrWhiteSpace(tags["Beatmap"]));
        Assert.False(string.IsNullOrWhiteSpace(tags["User"]));
        Assert.False(string.IsNullOrWhiteSpace(tags["MatchLive"]));
    }

    [Fact]
    public async Task Documented_error_responses_are_emitted_as_problem_json()
    {
        using var document = await GetDocumentAsync();
        Assert.True(document.RootElement.GetProperty("components").GetProperty("schemas")
            .TryGetProperty("ApiError", out _));

        var responses = document.RootElement.GetProperty("paths")
            .GetProperty("/beatmap/beatmap").GetProperty("get").GetProperty("responses");

        foreach (var status in new[] { "400", "404", "500", "502" })
        {
            var problemJson = responses.GetProperty(status).GetProperty("content")
                .GetProperty("application/problem+json");
            Assert.Equal("#/components/schemas/ApiError",
                problemJson.GetProperty("schema").GetProperty("$ref").GetString());
        }
    }

    [Fact]
    public async Task Operation_places_details_in_description_from_remarks()
    {
        var operation = await GetOperationAsync("/beatmap/beatmap", "get");

        Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("description").GetString()));
    }
}
