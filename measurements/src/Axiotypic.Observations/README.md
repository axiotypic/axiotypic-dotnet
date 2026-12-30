# Axiotypic.Observations

Record observations of `Axiotypic.Measurements` variables, with their case, source and times. A missing response is a
record too, with its reason. Collect the records in batches, and exchange batches and datasets as JSON.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and brings in `Axiotypic.Measurements` at the
same version, as every Axiotypic package shares one version. Existing version 1 batches and datasets remain readable.
Projects that pin both packages should update them together.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** The package is not tested without it. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Guides

The documentation site has guides with examples in C# and F#.

- [Record observations][record] covers quantities, missing responses and context.
- [Exchange definitions and observations][exchange] covers the JSON format and its limits.
- [Select observations][select] prepares a batch for analysis with the optional package
  `Axiotypic.Measurements.Numerics`.

[record]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/record-observations.html
[exchange]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/exchange-data.html
[select]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/select-observations.html
