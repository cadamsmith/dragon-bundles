#!/usr/bin/env bash
# Builds a throwaway web app against the packed DragonBundles package with an older SDK (#135):
#   1. a valid app must build with -warnaserror: the packaged DB0001 analyzer loads, with no CS9057;
#   2. a view with <script-bundle /> must fail with DB0001: the analyzer actually runs.
# The analyzer must stay on Roslyn 4.8 for the .NET 8 SDK's compiler (docs/decisions/0011-missing-bundle-name-fails.md);
# the repo builds with a newer SDK, whose compiler loads anything, so only a consumer build on an old SDK catches it.
#
# Usage: eng/check-package-consumer.sh <folder with DragonBundles.*.nupkg> <sdk major, e.g. 8 or 10>
set -euo pipefail

feed="$(cd "$1" && pwd)"
sdk="$2"

package="$(ls "$feed"/DragonBundles.*.nupkg | grep -v '\.snupkg$' | head -n 1)"
version="$(basename "$package" .nupkg)"
version="${version#DragonBundles.}"

work="$(mktemp -d "${TMPDIR:-/tmp}/dragonbundles-consumer-$sdk.XXXXXX")"
trap 'rm -rf "$work"' EXIT
cd "$work"

cat > global.json <<EOF
{ "sdk": { "version": "$sdk.0.100", "rollForward": "latestFeature" } }
EOF

cat > nuget.config <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
EOF

cat > Consumer.csproj <<EOF
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net$sdk.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="DragonBundles" Version="$version" />
  </ItemGroup>
</Project>
EOF

cat > Program.cs <<'EOF'
using DragonBundles;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddBundling();
WebApplication app = builder.Build();
app.UseBundling(b => b.AddScriptBundle("~/bundles/site", "~/js/site.js"));
app.Run();
EOF

mkdir -p Views/Home
echo '@addTagHelper *, DragonBundles' > Views/_ViewImports.cshtml
echo '<script-bundle name="~/bundles/site" />' > Views/Home/Index.cshtml

# A package cache of its own, so a stale copy of this version from an earlier run is never used.
export NUGET_PACKAGES="$work/packages"

echo "== DragonBundles $version, $(dotnet --version) SDK: a valid app builds with -warnaserror"
dotnet build -warnaserror -nodeReuse:false

echo "== a bundle tag without a name fails with DB0001"
echo '<script-bundle />' > Views/Home/Missing.cshtml
if output="$(dotnet build -warnaserror -nodeReuse:false 2>&1)"; then
    echo "$output"
    echo "expected the build to fail with DB0001, but it succeeded" >&2
    exit 1
fi
if ! grep -q 'DB0001' <<< "$output"; then
    echo "$output"
    echo "expected DB0001 in the build output" >&2
    exit 1
fi
echo "ok: DB0001 reported"
