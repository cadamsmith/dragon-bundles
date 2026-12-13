# 0022: Releases carry the package and its SLSA Build Level 3 provenance

## Context

OpenSSF Scorecard's Signed-Releases check skipped every release: a release counts only when it has assets, and ours
had none (the package went only to NuGet). The repository already has immutable releases on, which the check scores
like provenance once a release has assets.

Provenance from `actions/attest` in the job that builds is SLSA Build Level 2: any step of that job, a compromised
build dependency included, runs next to the signing. GitHub's attestations reach Level 3 when the build and the
attestation run in a reusable workflow, whose path becomes the signer identity in the certificate.

## Decision

- `release.yml` runs three jobs: `tag` bumps the version and pushes the tag, `build` calls the reusable
  `build-package.yml`, which builds the tag, packs, and attests the `.nupkg` with `actions/attest` (SLSA provenance,
  signed through Sigstore, stored in the repository's attestations), and `publish` pushes the package to NuGet and
  creates the GitHub release. Nothing is published unless the attestation succeeded.
- The GitHub release gets the `.nupkg` and the attestation's Sigstore bundle, `{package}.nupkg.sigstore.json`. The
  `.snupkg` is not attached; it lives on NuGet's symbol server.
- Releases run only from `main` (an `if` on `tag`), so the signer is always main's `build-package.yml`.
- `GITHUB_TOKEN` stays read-only apart from `id-token` and `attestations`; tag pushes and the release use the app token.
- Not `slsa-github-generator`, which reaches Level 3 too: it adds a hash hand-off between jobs, is referenced by tag
  rather than commit SHA, and is checked with `slsa-verifier` instead of `gh attestation verify`. `actions/attest`
  is SHA-pinned like every other action here.
- The bundle keeps its real format's extension, `.sigstore.json`, not `.intoto.jsonl`, the SLSA generator's.

## Consequences

- Check a downloaded package, including that it came from the reusable workflow:
  `gh attestation verify DragonBundles.X.Y.Z.nupkg --repo cadamsmith/dragon-bundles --signer-workflow cadamsmith/dragon-bundles/.github/workflows/build-package.yml`
- The `build` job in `release.yml` must grant every permission `build-package.yml` asks for.
- Releases before this change keep no assets, so Scorecard scores only releases from now on.

## Date

2026-12-12
