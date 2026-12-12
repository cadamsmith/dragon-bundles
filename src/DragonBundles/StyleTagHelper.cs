namespace DragonBundles;

/// <summary>
/// Renders a CSS bundle. In Development, emits one <c>&lt;link&gt;</c> per source file;
/// in production, emits a single minified bundle link with a content-hash cache-busting suffix.
/// </summary>
[HtmlTargetElement("style-bundle", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class StyleTagHelper(IServiceProvider services, IWebHostEnvironment env) : TagHelper
{
    /// <summary>The bundle name, as registered via <see cref="IBundleConfigurator.AddStyleBundle(string, string[])"/>.</summary>
    /// <remarks>
    /// Razor doesn't require it (#120): an element without it fails to build with DB0001 when the view is compiled
    /// at build time, and <see cref="Process"/> throws when it renders.
    /// </remarks>
    [HtmlAttributeName("name")]
    public string? Name { get; set; }

    /// <summary>The current view context, supplied by Razor. Used to prefix the request's <c>PathBase</c>.</summary>
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext? ViewContext { get; set; }

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        StyleBundleProvider provider = services.GetRequiredService<StyleBundleProvider>();
        BundlingOptions options = services.GetService<BundlingOptions>() ?? new();
        string name = BundleElementName.Require(Name, "style-bundle", "AddStyleBundle", ViewContext, output);
        output.TagName = null;
        output.SuppressOutput();

        // Bundle and source URLs are root-relative; an app under a virtual directory or UsePathBase("/myapp")
        // serves them under its PathBase, so the tags must point there (#92).
        string pathBase = ViewContext?.HttpContext.Request.PathBase.Value ?? string.Empty;

        if (env.IsEnvironment(Environments.Development))
        {
            foreach (string url in provider.GetDevelopmentUrls(name))
            {
                output.Content.AppendHtml(BundleTags.Link(pathBase + url, string.Empty, name, options));
            }
        }
        else
        {
            // URL (?v=) and integrity from one build, so they can never disagree across a rebuild.
            (string url, string integrity) = provider.GetTag(name);
            output.Content.AppendHtml($"{BundleTags.Link(pathBase + url, integrity, name, options)}\n");
        }
    }
}
