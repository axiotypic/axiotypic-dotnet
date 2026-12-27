# Validate the Measurements packages

Measurements uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and when
it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages measurements
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming measurements
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser measurements
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | Checks |
| --- | --- |
| Definitions.Tests | Catalog exchange, units, bounds and ordinal categories without recording or Numerics |
| Recording.Tests | Exact conversions, missing responses, attempts and timestamps with full trimming and JSON reflection off |
| Recording.FSharp.Tests | Dataset exchange, a unit conversion and a missing response from F# |
| Projection.Tests | Categories, exact decimals, missing values and frame mapping without Observations |
| Analysis.FSharp.Tests | Measured mean, missing rows and conversion from seconds into minutes |

The second command publishes the two Recording consumers as ordinary, trimmed and Native AOT programs. Each consumer
must write the same dataset in all three forms. Analysis.FSharp.Tests uses the `UnitBinding` union in
Axiotypic.Values.FSharp. The methods that F# adds to a union use reflection that gives trim and Native AOT warnings,
so this check excludes that consumer.

The third command publishes the same two consumers for the browser and runs them in Node.js. Each consumer must match
its own output from an ordinary build.

A separate F# build must reject seconds passed to the minutes binding with FS0001.

Definitions.Tests reads the catalog in [`test/Fixtures`](../test/Fixtures). The two Recording consumers read the
dataset. The package checks use both this checkout's files and those of the baseline release. Recording.Tests is
trimmed, so a run with `--offline` needs the runtime and trimming packages for your platform in the NuGet cache. The
second command also needs the packages for Native AOT, and the third the runtime and build tasks for the browser.

## Maintain the contract

The consumer pins use `$(AxiotypicVersion)`, so they follow [the shared version](../../eng/Version.props) without
edits. Review changes to the expected direct dependencies and consumer graphs independently. To advance the baseline
after a release, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).
