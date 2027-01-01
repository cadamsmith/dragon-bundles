# source root

Sources are read from `wwwroot` by default. An app that still has its legacy `Scripts/` and `Content/` at the project
root can read them from there:

```csharp
builder.Services.AddBundling(o => o.SourceRoot = ".");   // relative to the content root, or absolute
```

`UseBundling` then also serves, after `wwwroot`, the top-level folders of that root the bundles need: the ones their
source files are in (Development renders a tag per file) and the ones their CSS `url()`s point into, such as `fonts/`.
Nothing else under it is served, so `appsettings.json`, views and code stay private. `dotnet publish` only copies
`wwwroot`, so include the folders:

```xml
<ItemGroup>
  <Content Include="Scripts\**;Content\**;fonts\**" CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```

Moving the folders to `wwwroot` later, and dropping the option, changes no URL. Classic ASP.NET ignores `SourceRoot`.
