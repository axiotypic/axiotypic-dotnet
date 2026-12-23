# Validate the Measurements packages

Run the [repository checks](../../README.md#validate-packages) from a Git checkout with
the SDK in [global.json](../../global.json). The
[validation workflow](../../.github/workflows/measurements-packages.yml) runs the same scripts on a
GitHub-hosted runner for changes to Measurements, the Collections, Values and Numerics libraries, the
package checks and shared build inputs. The [publish workflow](../../.github/workflows/publish.yml) runs
them again before every release, and publishes nothing unless they pass. Validation never pushes a package.

The validator prints a fresh directory under `artifacts/measurements` for each run. Use
`./measurements/eng/Validate-Packages.ps1 -Offline` to use an existing NuGet cache as the source
of third-party packages. The cache must include the runtime and trimming packages for your platform.
Both modes resolve every `Axiotypic.*` dependency from a local feed.

## Baseline

The [package contract](PackageContract.psd1) names the release whose APIs and version 1 exchange fixtures the
checks compare against. It is `v0.20.0`. After each release, advance it to that release's tag, `v<version>`, in a
follow-up change.

An intended breaking change needs an entry in the project's `CompatibilitySuppressions.xml`. Rerun the failed
`dotnet pack` with `-p:ApiCompatGenerateSuppressionFile=true` to write it, and check that it lists only the changes
you meant. Then add a comment that says why. The SDK drops comments each time it writes the file. Delete these files
when you advance the baseline, because the SDK rejects entries it no longer needs.

## What the checks cover

1. Rebuild the API baselines from the tag in [PackageContract.psd1](PackageContract.psd1).
   The SDK compares each package with its baseline even when both have the same version. A new
   library with no project in that tag skips only its API comparison. Builds of tagged source
   allow new SDK warnings. The checkout still treats warnings as errors.
2. Check each manifest against the [consumer pins](../test/PackageConsumers/Directory.Packages.props)
   and the [repository versions](../../Directory.Packages.props). Inspect the repository commit, license,
   README, assembly, XML documentation and symbols. Stable packages must have release notes and stable dependencies.
3. Build the Collections, Values and Numerics packages that the consumers need from the checkout, at the
   shared version, since they ship in the same release. Restore the consumers from a local feed with a clean
   cache, check the resolved dependency graph and compare the restored Axiotypic archives with the local packages
   by SHA-256. Run the consumers twice: once with this checkout's exchange fixtures and once with the baseline's.

The [consumer applications](../test/PackageConsumers) use only package references and run outside
the solution. Their build settings leave transitive versions to NuGet.

| Consumer | Checks |
| --- | --- |
| Definitions.Tests | Catalog exchange, units, bounds and ordinal categories without recording or Numerics |
| Recording.Tests | Exact conversions, missing responses, attempts and timestamps with full trimming and JSON reflection off |
| Projection.Tests | Categories, exact decimals, missing values and frame mapping without Observations |
| Analysis.FSharp.Tests | Measured mean, missing rows and conversion from seconds into minutes |

A separate F# build must reject seconds passed to the minutes binding with FS0001.

## Maintain the contract

The consumer pins use `$(AxiotypicVersion)`, so they follow [the shared version](../../eng/Version.props) without
edits. Review changes to the expected direct dependencies and consumer graphs independently.
Every package in a release shares one set of release notes, on the GitHub release that the
[publish workflow](../../.github/workflows/publish.yml) creates. To release, follow the
[versioning policy](../../docs/versioning.md#publish-a-release).
