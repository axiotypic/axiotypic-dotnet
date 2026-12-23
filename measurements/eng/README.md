# Validate the Measurements packages

Measurements uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when
it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages measurements
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Definitions.Tests | Catalog exchange, units, bounds and ordinal categories without recording or Numerics |
| Recording.Tests | Exact conversions, missing responses, attempts and timestamps with full trimming and JSON reflection off |
| Projection.Tests | Categories, exact decimals, missing values and frame mapping without Observations |
| Analysis.FSharp.Tests | Measured mean, missing rows and conversion from seconds into minutes |

A separate F# build must reject seconds passed to the minutes binding with FS0001.

The consumers read the version 1 exchange files in [`test/Fixtures`](../test/Fixtures), from this checkout and from the
baseline release. Recording.Tests is trimmed, so a run with `--offline` needs the runtime and trimming packages for your
platform in the NuGet cache.

## Maintain the contract

The consumer pins use `$(AxiotypicVersion)`, so they follow [the shared version](../../eng/Version.props) without
edits. Review changes to the expected direct dependencies and consumer graphs independently. To advance the baseline
after a release, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).
