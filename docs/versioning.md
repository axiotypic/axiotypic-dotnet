# Versioning and releases

Every Axiotypic package shares one version, and a release publishes all of them together to a public feed on
feedz.io. This page sets out how the version changes, how pre-releases work and how to publish a release.

## One version

- [`eng/Version.props`](../eng/Version.props) holds the version, `AxiotypicVersion`. Every project takes it. No
  project or family sets its own.
- A release publishes every package at that version, including packages that have not changed. Packages with the
  same version were built and tested together.
- Reference every Axiotypic package at the same version. Mixing versions is not supported.
- A library that is not ready to ship sets `IsPackable` to `false`. When it ships, it takes the current version.

## Version numbers

Versions follow [Semantic Versioning 2.0.0](https://semver.org/spec/v2.0.0.html): `MAJOR.MINOR.PATCH`, with an
optional pre-release label and no build metadata. Each release increments the last release's version by the most
significant change in any package since then.

| Change in any package | Before 1.0.0 | From 1.0.0 |
| --- | --- | --- |
| A breaking change | Increment MINOR | Increment MAJOR |
| A new feature or API that is backward compatible | Increment MINOR | Increment MINOR |
| Fixes only | Increment PATCH | Increment PATCH |

A change is breaking when code that builds and runs against the last release could fail to build, fail to run or
behave differently from its documentation. Examples include:

- removing or renaming a public type or member, or changing its signature;
- changing documented behavior, other than to fix a defect;
- dropping a target framework, or moving a dependency to a new major version;
- changing a stored or exchanged format, such as a Measurements catalog, so that existing data no longer reads;
- adding a case to a union, or a class that derives from a `closed` class such as `Response`, because a caller's
  `switch` over the present ones is then incomplete.

The [public API baselines](../CONTRIBUTING.md#public-api-baselines) show every API change in its pull request, which
helps to tell a breaking change from an addition. They do not show a change between `abstract` and `closed`, so
describe one in the pull request.

[Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/) record the size of each change. `feat`
means a new feature, `fix` and `perf` mean a fix, and `!` after the type or a `BREAKING CHANGE:` footer means a
breaking change. The most significant commit since the last release decides the next version.

Only the latest release is supported, and most fixes go into the next one. When a fix cannot wait for callers to take a
new MINOR or MAJOR version, the maintainers can [release it for an older line](#fix-an-older-line). A line is the
releases that share a MAJOR and MINOR version, such as 0.23.

### Breaking changes before 1.0.0

The APIs are still settling, so until 1.0.0 a breaking change is acceptable. Document each one, so that callers know
what to change:

- Put `!` after the type in the commit message and in the pull request's title.
- Add a `BREAKING CHANGE:` footer to the commit message. Say what stops working and how to update the code.
- Say the same in the pull request, under "Public API changes".
- Describe it in the [release notes](#publish-a-release).

Saved files keep a stronger promise at any version: a newer library
[reads every version that a stable release has written](saved-files.md#versions).

From 1.0.0, a breaking change waits for the next MAJOR version.

## Pre-releases

A pre-release lets people try a release before it is final. Its version is the version of the release it leads to,
followed by one of two labels.

| Label | Meaning | Example |
| --- | --- | --- |
| `preview.N` | Work in progress. Any new API may still change or be removed. | `0.20.0-preview.1` |
| `rc.N` | Release candidate. The release is complete, and only fixes may follow. | `0.20.0-rc.1` |

- `N` starts at 1 for each label and increments by one with each pre-release. Versions sort by the rules of
  Semantic Versioning: `0.20.0-preview.2` < `0.20.0-preview.10` < `0.20.0-rc.1` < `0.20.0`.
- The publish workflow rejects any other label, such as `alpha`, `beta` or `dev`.
- Previews and release candidates are optional. A release can follow the last release directly.
- If a pre-release series needs a larger increment, continue with the larger version. For example, after
  `0.19.1-preview.2`, a new feature leads to `0.20.0-preview.1`.
- Pre-releases go to the same feed. NuGet ignores them unless a consumer asks for one, with `--prerelease` or a
  pre-release version in a reference.
- A stable package never depends on a pre-release package. The publish workflow checks this.
- Pre-releases have no support once their release is out. There are no nightly or per-commit packages. To try
  `main`, build it from source.

## Publish a release

1. Open a pull request titled `chore: release <version>`. In it, set `AxiotypicVersion` in `eng/Version.props`,
   and run `dotnet run --project eng/src/Axiotypic.Engineering -- ship-api` to move every published library's API
   changes to its shipped list. Move any rules in the `AnalyzerReleases.Unshipped.md` files of the published generators
   and analyzers to `AnalyzerReleases.Shipped.md`, under a heading for the release. Merge it into `main`.
2. Optionally, rehearse the release. In Actions, run **Publish** from `main`. The run makes every check, packs
   every package and compares them with the feed, but pushes nothing.
3. Tag the merge commit `v<version>` and push the tag:

   ```shell
   git tag -a v<version> -m <version>
   git push origin v<version>
   ```

   Only an organization owner can push a `v*` tag, and the repository's rules stop everyone from moving or deleting
   one. Check the version and the commit before you push.

4. Check the [Publish workflow](../.github/workflows/publish.yml). It checks that the tag is on `main`, matches
   `eng/Version.props`, advances past every earlier release and leaves no unshipped API changes. It packs every
   package and runs two sets of checks on the tagged commit:

   - The [full checks](../.github/workflows/full.yml) build and test the solution on every platform, run the tests
     that need a SQL Server and [validate the packages](../eng/packages/README.md) of each family that has a package
     contract. They also run each night, so look at the last run before you tag.
   - The [long calibration](numerical-validation.md#what-the-committed-check-does) checks the Bayesian library.

   When everything passes, it pushes the packages to feedz.io in dependency order and checks each one on the feed.
   Last, it creates a GitHub release with generated notes, marked as a pre-release for a pre-release version. Every
   package's release notes link to that page.
5. Edit the GitHub release to describe breaking changes and how to upgrade.
6. In a follow-up pull request, set `Baseline` to the new tag in each family's `eng/PackageContract.jsonc`, such as
   [the one for Measurements](../measurements/eng/PackageContract.jsonc). Delete the `CompatibilitySuppressions.xml` files
   under the `src` directories of those families.

The `release` environment holds the `FEEDZ_PUBLISH_TOKEN` secret and accepts only `v*` tags. Only the job that pushes
the packages uses that environment.

### Fix an older line

A fix to an older line increments PATCH, such as from `0.23.0` to `0.23.1` after `0.24.0` is out. The version need only
be later than the others in its line. A new feature or a breaking change is never released this way.

1. Fix `main` first, unless `main` no longer has the problem.
2. If the line has no branch yet, create one from its last release and push it:

   ```shell
   git push origin 'v0.23.0^{commit}:refs/heads/release/0.23'
   ```

   The line has no branch until it needs a fix. An organization owner can protect it with the same rules as `main`.
3. Open a pull request to that branch. Cherry-pick the fix, and set `Baseline` in each family's
   `eng/PackageContract.jsonc` to the line's last release, so that the checks compare the API with it.
4. [Publish it](#publish-a-release) in the same way, with `release/0.23` in place of `main`. The workflow accepts the tag
   only if the line's first release came from `main` and the version is later than every other in the line. The GitHub
   release is not marked as the latest.

A tag runs the workflow and the release rules of its own commit. The branch of a line that began before 0.25.0 has the
older rules, which accept only `main`, so first cherry-pick the change that added this section.

The next release from `main` must still be later than every release, including the fixes to older lines.

### Recover from a failed release

- Nothing is pushed until every check passes. If a run fails before the push, fix the problem and release a new
  version. The failed tag can stay.
- Only an organization owner can remove a tag. In the repository's settings, under Rules, disable the **immutable tags**
  ruleset, delete the tag and enable the ruleset again. Do this only for a tag whose run pushed nothing.
- About 3 calibration runs in 1,000 fail by chance. Rerunning the failed job repeats the same seed, so it fails again.
  A new tag gets a new seed. [Look for the cause](numerical-validation.md#what-the-committed-check-does) before you
  push one, and do not push one only to get another seed.
- If the push fails partway, rerun the failed jobs on the same run. The rerun reuses the packed archives, skips each
  package that is already on the feed with the same contents and pushes the rest. A package on the feed with
  different contents stops the run before anything else is pushed.
- Once a package is on the feed, never move or delete its tag, and never delete or replace the package. If a
  published version is broken, release a fixed version. Unlist the broken one on feedz.io only if using it causes
  harm. Unlisting hides a version from searches, but projects that reference it still restore.

## Use the feed

The feed is public and needs no sign-in:

```text
https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json
```

Add it to your `NuGet.config` with package source mapping, so that only Axiotypic packages come from it:

```xml
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
    <add key="axiotypic" value="https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget/index.json"
         protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
    <packageSource key="axiotypic">
      <package pattern="Axiotypic.*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

With central package management, one property keeps every Axiotypic package at the same version:

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <AxiotypicVersion>0.27.0</AxiotypicVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Axiotypic.Numerics" Version="$(AxiotypicVersion)" />
    <PackageVersion Include="Axiotypic.Values" Version="$(AxiotypicVersion)" />
  </ItemGroup>
</Project>
```

## Packages with new names

After version 0.24.0, series and data frames, statistics, and machine learning have packages and namespaces with names of
their own. The guides here use the new names. If you use version 0.24.0 or earlier, read the names on the left instead.

| Up to version 0.24.0 | Later versions |
| --- | --- |
| `Axiotypic.Numerics` | `Axiotypic.DataFrames` for series and data frames, `Axiotypic.Statistics` for statistics, tests and distributions, and `Axiotypic.Numerics` for the rest |
| `Axiotypic.Numerics.FSharp` | `Axiotypic.DataFrames.FSharp` for data frames, and `Axiotypic.Statistics.FSharp` for units of measure |
| `Axiotypic.Modeling` | `Axiotypic.Statistics.Modeling` |
| `Axiotypic.Numerics.Regression` | `Axiotypic.Statistics.Regression` |
| `Axiotypic.Numerics.GaussianProcesses` | `Axiotypic.Statistics.GaussianProcesses` |
| `Axiotypic.Bayesian` | `Axiotypic.Statistics.Bayesian` |
| `Axiotypic.Bayesian.FSharp` | `Axiotypic.Statistics.Bayesian.FSharp` |
| `Axiotypic.Learning` | `Axiotypic.MachineLearning` |
| `Axiotypic.Learning.GaussianProcesses` | `Axiotypic.MachineLearning.GaussianProcesses` |

To move a project, replace each package on the left with those on the right that you use. Then change the namespaces in
the same way. The formats of saved files did not change, so files from the old packages still load.

## Earlier versions

Up to and including 0.18.0, each family had its own version and its packages went to GitHub Packages. This repository
does not hold the tags of those releases. Version 0.19.0 is the first shared version and the first release on feedz.io.
It is higher than every family's last version, so no package's version goes backwards. Earlier versions remain on GitHub
Packages. To move to feedz.io, change the feed and reference every Axiotypic package at 0.19.0 or later.
