# verifying a package

Each [GitHub release](https://github.com/cadamsmith/dragon-bundles/releases) carries the `.nupkg` and its SLSA Build
Level 3 provenance, built and signed by [`build-package.yml`](../.github/workflows/build-package.yml)
([ADR 0022](decisions/0022-signed-release-provenance.md)). Check a package downloaded from the release with the
GitHub CLI:

```bash
gh attestation verify DragonBundles.0.9.0.nupkg --repo cadamsmith/dragon-bundles \
  --signer-workflow cadamsmith/dragon-bundles/.github/workflows/build-package.yml
```

The copy on nuget.org won't pass this check: nuget.org adds its own repository signature, `.signature.p7s`, which
changes the file's hash. NuGet verifies that signature when it installs a package, and `dotnet nuget verify --all
DragonBundles.0.9.0.nupkg` checks it by hand. Apart from `.signature.p7s`, the two copies have the same contents.
