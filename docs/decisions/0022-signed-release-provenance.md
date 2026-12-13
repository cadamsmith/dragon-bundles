# 0022: Releases carry the package and its signed build provenance

## Context

OpenSSF Scorecard's Signed-Releases check skipped every release: a release counts only when it has assets, and ours
had none (the package went only to NuGet). The repository already has immutable releases on, which the check scores
like provenance once a release has assets.

## Decision

- `release.yml` attests the `.nupkg` with `actions/attest` (SLSA build provenance, signed through Sigstore and stored
  in the repository's attestations), before pushing to NuGet, so a failed attestation publishes nothing.
- The GitHub release gets the `.nupkg` and the attestation's Sigstore bundle, named `{package}.nupkg.sigstore.json`.
  The `.snupkg` is not attached; it lives on NuGet's symbol server.
- Not `slsa-github-generator`: it uploads release assets with `GITHUB_TOKEN`, which would need `contents: write`,
  while every write in this workflow goes through the release app's token. `actions/attest` needs only
  `attestations: write` (job level) and the `id-token: write` NuGet login already has.
- The bundle keeps its real format's extension, `.sigstore.json`, not `.intoto.jsonl`, the SLSA generator's.

## Consequences

- Anyone can check a downloaded package: `gh attestation verify DragonBundles.X.Y.Z.nupkg --repo cadamsmith/dragon-bundles`.
- Releases before this change keep no assets, so Scorecard scores only releases from now on.

## Date

2026-12-12
