# Axiotypic.Measurements.Numerics

Turn measured columns and recorded batches into series and data frames for analysis. Each result keeps its variable
definition and leads back to the rows that it came from. The package references Measurements, DataFrames, Numerics and
Statistics. C# callers need no F# runtime.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and requires `Axiotypic.Measurements`,
`Axiotypic.DataFrames`, `Axiotypic.Numerics` and `Axiotypic.Statistics` at the same version, as every Axiotypic package
shares one version. Update any central pins of them with it. For recorded batches, use `Axiotypic.Observations` at that
version too.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Guides

The documentation site has guides with examples in C# and F#.

- [Select observations][select] covers batches, arrays and missing rows.
- [Summarize a column][summarize] covers counts, means and quantiles.
- [Combine variables][combine] covers data frames of several variables.

[select]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/select-observations.html
[summarize]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/summarize-columns.html
[combine]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/combine-variables.html
