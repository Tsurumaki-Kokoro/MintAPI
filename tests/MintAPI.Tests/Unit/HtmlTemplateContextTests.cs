using MintAPI.Rendering;
using Scriban;
using Scriban.Runtime;
using Scriban.Syntax;

namespace MintAPI.Tests.Unit;

public class HtmlTemplateContextTests
{
    [Theory]
    [InlineData(750491)]
    [InlineData(1187918)]
    [InlineData(2273011)]
    [InlineData(6466856)]
    public async Task Large_images_preserve_avatar_and_score_markup(int bytes)
    {
        var context = HtmlTemplateContext.Create();
        var cover = Convert.ToBase64String(new byte[bytes]);
        var avatar = Convert.ToBase64String(new byte[86744]);
        context.PushGlobal(new ScriptObject { ["cover"] = cover, ["avatar"] = avatar });
        var html = await Template.Parse("<body>{{ cover }}|{{ avatar }}|score</body>").RenderAsync(context);
        Assert.Equal(cover.Length + avatar.Length + "<body>||score</body>".Length, html.Length);
        Assert.EndsWith("|score</body>", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Overflow_throws_instead_of_returning_partial_html(bool singleValue)
    {
        var context = HtmlTemplateContext.Create();
        if (singleValue) context.LimitToString = 8;
        else context.OutputLimit = 20;
        context.PushGlobal(new ScriptObject { ["value"] = new string('a', 16) });
        var template = Template.Parse("{{ value }}{{ value }}");
        await Assert.ThrowsAsync<ScriptRuntimeException>(async () => await template.RenderAsync(context));
    }
}
