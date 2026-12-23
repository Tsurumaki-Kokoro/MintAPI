using Microsoft.Extensions.Logging.Abstractions;
using MintAPI.Rendering.HelpTheme;
using MintAPI.Services;
using MintAPI.Tests.TestDoubles;

namespace MintAPI.Tests.Integration;

public sealed class HelpRenderingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_pipeline_renders_help_without_overflow_or_missing_assets(bool official)
    {
        var name = official ? "minthelp-qq" : "minthelp";
        var width = official ? HelpTheme.OfficialWidth : HelpTheme.Width;
        await using var provider = new PlaywrightBrowserProvider(NullLogger<PlaywrightBrowserProvider>.Instance);
        await provider.StartAsync();
        var capture = new Capture(new PlaywrightRenderer(provider));
        var png = await new HelpTheme(capture).RenderAsync(qqOfficial: official);
        Assert.True(png.Length > 1000);
        await using var context = await provider.Browser.NewContextAsync(new() { ViewportSize = new() { Width = width, Height = 1800 } });
        var page = await context.NewPageAsync();
        var previewHtml = Path.Combine(AppContext.BaseDirectory, $"{name}-inspection.html");
        await File.WriteAllTextAsync(previewHtml, capture.Html);
        await page.GotoAsync(new Uri(previewHtml).AbsoluteUri);
        await page.EvaluateAsync("document.fonts.ready");
        Assert.True(await page.EvaluateAsync<bool>("document.fonts.check('24px Harmony')"));
        Assert.Equal(0, await page.EvaluateAsync<int>("() => [...document.images].filter(i => !i.complete || i.naturalWidth === 0).length"));
        Assert.Equal(official ? 2 : 3, await page.Locator(".grid > .column").CountAsync());
        Assert.Equal("grid", await page.Locator(".grid").EvaluateAsync<string>("e => getComputedStyle(e).display"));
        Assert.Empty(await page.EvaluateAsync<string[]>("""() => [...document.querySelectorAll('.grid *, footer')].filter(e => e.scrollWidth > e.clientWidth + 2).map(e => e.textContent)"""));
        if (official)
            await RenderingAttributionAssertions.CheckAsync(page);
        else
        {
            // The original poster intentionally keeps its 64px bottom margin.
            var stamp = page.Locator(".mint-attribution");
            Assert.True(await stamp.IsVisibleAsync());
            Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('footer').getBoundingClientRect().bottom < document.querySelector('.mint-attribution').getBoundingClientRect().top"));
        }
        if (Environment.GetEnvironmentVariable("MINTHELP_PREVIEW_DIR") is not string output) return;
        Directory.CreateDirectory(output);
        await File.WriteAllBytesAsync(Path.Combine(output, $"{name}.png"), png);
        await File.WriteAllTextAsync(Path.Combine(output, $"{name}.html"), capture.Html);
        await page.EvaluateAsync("zoom => document.body.style.zoom = zoom", 720d / width);
        var chatHeight = await page.Locator("body").EvaluateAsync<int>("e => Math.ceil(e.getBoundingClientRect().height)");
        await page.SetViewportSizeAsync(720, chatHeight);
        var chat = await page.ScreenshotAsync(new() { Path = Path.Combine(output, $"{name}-chat.png") });
        Assert.Equal(chatHeight, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(chat.AsSpan(20, 4)));
    }

    private sealed class Capture(IRenderService inner) : IRenderService
    {
        public string Html = "";
        public Task<byte[]> RenderHtmlAsync(string html, int width, int height, CancellationToken cancellationToken = default)
        {
            Html = html;
            return inner.RenderHtmlAsync(html, width, height, cancellationToken);
        }
    }
}
