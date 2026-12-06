# 0010: Locked NuGet restore in CI

## Context

OpenSSF Scorecard's Pinned-Dependencies check flagged every `dotnet restore` in the workflows: without a lock file,
restore resolves transitive packages afresh on each run, so CI and a release could build against packages nobody
reviewed.

## Decision

- `Directory.Build.props` sets `RestorePackagesWithLockFile`, so every project, `bench/` included, has a committed
  `packages.lock.json`.
- Every CI restore runs `dotnet restore --locked-mode`, which fails if a lock file is out of date instead of updating
  it. Builds after it use `--no-restore`.
- The one exception is the net48 job's MVC floor build (`-p:MvcVersion=5.0.0`, [ADR 0003](0003-net48-dependency-floors.md)):
  the sample's lock file holds MVC 5.3.0, so that build restores unlocked. It uses no floating versions, so NuGet
  still resolves the lowest allowed version of each package.
- Local restores stay unlocked and update the lock files, so a change to a `PackageReference` comes with its lock file
  change in the same commit. Dependabot updates the lock files with the references.

## Consequences

- A `PackageReference` change without the matching lock file change fails CI at the restore step (`NU1004`). Run
  `dotnet restore` and commit the lock files.
- Building `samples/Mvc5Site` locally with `-p:MvcVersion=5.0.0` rewrites its lock file. Don't commit that.

## Date

2026-12-06
