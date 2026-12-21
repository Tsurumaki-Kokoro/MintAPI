using Scriban;

namespace MintAPI.Rendering;

public static class HtmlTemplateContext
{
    // Base64 expands images by 4/3. Allow almost 12 MiB per image and
    // 24 MiB combined (including markup), without disabling allocation guards.
    public static TemplateContext Create() => new()
    {
        LimitToString = 16 * 1024 * 1024,
        OutputLimit = 32 * 1024 * 1024,
        OnStringLimit = ScriptLimitBehavior.Throw,
        OnOutputLimit = ScriptLimitBehavior.Throw
    };
}
