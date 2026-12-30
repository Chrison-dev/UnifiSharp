# Branching and release flow

GitFlow, following [Fallout](https://github.com/Fallout-build/Fallout/blob/develop/docs/branching-and-release.md).

## Branches

| Branch | Purpose | From → into | Publishes |
|---|---|---|---|
| `develop` (default) | All work lands here | — | every push: `X.Y.Z-alpha.N` to GitHub Packages |
| `feature/*`, `fix/*`, `docs/*`, `build/*` | Working branches | `develop` → `develop` (squash allowed) | — |
| `release/vX.Y` | Stabilises a release, cut when needed | `develop` → `main` (merge commit) | every push: `X.Y.0-beta.N` to GitHub Packages |
| `main` | What is released | — | nothing until tagged |
| `hotfix/vX.Y.Z` | Urgent fix to a release | `main` → `main`, then forward to `develop` | — |

## Versions

GitVersion computes them from the branch and the tags (`GitVersion.yml`). Nobody edits a
version file for `Chrison.UnifiSharp` or `Chrison.UnifiSharp.Cli`.

`Chrison.UnifiSharp.Api` is different: its version is the UniFi Network API release the
spec came from, written in its csproj. A prerelease adds a suffix such as
`11.0.97-alpha.0.6.0.3`. A release pushes the plain number, and nuget.org skips it when
that number is already there, so **a change to the generated client only ships when the
API version in the csproj changes.**

## Releasing

1. Cut the branch: `git switch -c release/v0.6 origin/develop`, then push it.
2. Optional release candidate, on that branch: `gh release create 0.6.0-rc.1 --target release/v0.6 --prerelease --generate-notes`
3. Open a PR from `release/v0.6` into `main` and merge it with a **merge commit**.
4. Tag it: `gh release create 0.6.0 --target main --generate-notes`
5. Open a PR from `main` into `develop`, so `develop` carries the release commit.

Tags have no `v` prefix (the older `v*` tags stay). The tag starts `publish.yml`, which
waits for approval on the `Nuget.org` environment before pushing to nuget.org. A push to
nuget.org cannot be undone, only unlisted.

To publish an existing tag again after a failure:
`gh workflow run publish.yml --ref main -f tag=0.6.0`

## Using a preview

Add `https://nuget.pkg.github.com/Chrison-dev/index.json` as a package source, with a
GitHub token that has `read:packages`.
