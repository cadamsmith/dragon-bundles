namespace DragonBundles;

/// <summary>
/// Renders a JavaScript bundle. In Development, emits one <c>&lt;script&gt;</c> per source file;
/// in production, emits a single minified bundle script with a content-hash cache-busting suffix.
/// </summary>
[HtmlTargetElement("script-bundle", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class ScriptTagHelper(IServiceProvider services, IWebHostEnvironment env) : TagHelper
{
    /// <summary>The bundle name, as registered via <see cref="IBundleConfigurator.AddScriptBundle"/>.</summary>
    [HtmlAttributeName("name")]
    public required string Name { get; set; }

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        ScriptBundleProvider provider = services.GetRequiredService<ScriptBundleProvider>();
        BundlingOptions options = services.GetService<BundlingOptions>() ?? new();
        output.TagName = null;
        output.SuppressOutput();

        if (env.IsEnvironment(Environments.Development))
        {
            foreach (string url in provider.GetSourceUrls(Name))
            {
                output.Content.AppendHtml(BundleTags.Script(url, string.Empty, Name, options));
            }
        }
        else
        {
            // URL (?v=) and integrity from one build, so they can never disagree across a rebuild.
            (string url, string integrity) = provider.GetTag(Name);
            output.Content.AppendHtml($"{BundleTags.Script(url, integrity, Name, options)}\n");
        }
    }

}
