# 🐉 dragon-bundles: contributing

## prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download), plus the .NET 8 and .NET 10 runtimes to run the net8.0 and net10.0 tests
- On macOS/Linux: net48 compiles via `Microsoft.NETFramework.ReferenceAssemblies`, but net48 tests only run on Windows
- Optional, for the browser checks in `eng/e2e/`: Node 22 (see [docs/testing.md](docs/testing.md))

## build

```bash
dotnet build
```

Every project has a committed `packages.lock.json`, and CI restores in locked mode. When you change a
`PackageReference`, run `dotnet restore` and commit the lock file changes with it
([ADR 0010](docs/decisions/0010-locked-nuget-restore.md)).

## test

```bash
dotnet test                                            # all tests (net8.0 + net10.0 on macOS/Linux; net48 too on Windows)
dotnet test --framework net10.0                        # one target
dotnet test --filter "FullyQualifiedName~StyleBundle"  # single test class
```

net48 tests (including the live System.Web host) and the IIS/browser checks run in CI on `windows-latest` runners.
[docs/testing.md](docs/testing.md) explains every test layer and how to run each.

## code style

Format is enforced by `dotnet format`. CI will reject unformatted code.

```bash
dotnet format          # fix
dotnet format --verify-no-changes  # check only
```

A pre-commit hook runs the check automatically. Enable it once after cloning:

```bash
git config core.hooksPath .githooks
```

## project layout

```
src/DragonBundles/              # library (net8.0 + net10.0 + net48)
  SystemWeb/                    # net48-only source files
tests/DragonBundles.Tests/      # tests (net8.0 + net10.0 + net48)
  SystemWeb/                    # net48-only tests, including LiveHost/ (real System.Web pipeline)
samples/Mvc5Site/               # MVC 5 sample (net48): test host and the "before" of the migration walkthrough
samples/CoreSite/               # ASP.NET Core sample (net10.0): the "after"
eng/                            # CI scripts: view precompilation, IIS/Kestrel hosting, browser checks (e2e/)
bench/MinifyComparison/         # NUglify vs WebGrease comparison (not in the solution)
docs/                           # testing guide, migration walkthrough, decision records
```

The targets share a single `.csproj` with MSBuild `Condition` guards: net8.0/net10.0 use ASP.NET Core, net48 uses
`System.Web.Optimization`.

## submitting changes

1. Fork the repository and create a branch off `main`.
2. Make your changes and add or update tests as needed.
3. Run `dotnet build`, `dotnet test` and `dotnet format --verify-no-changes` locally before pushing.
4. Record non-obvious decisions as a new ADR in `docs/decisions/` and note user-visible changes in `CHANGELOG.md`.
5. Open a pull request against `main`.
