# Axiotypic.Measurements

Define variables with a measurement scale, the values they accept and an optional unit. Check answers and quantities
against the definitions, and exchange catalogs of them as JSON. The package depends on Axiotypic.Values and has no
recording, statistics or F# runtime dependency.

Install it from the Axiotypic feed on feedz.io. It targets .NET 11 and uses `Axiotypic.Values` at the
same version, as every Axiotypic package shares one version. Version 1 JSON catalogs remain readable.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** The package is not tested without it. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Guides

The documentation site has guides with examples in C# and F#.

- [Define variables][define] covers scales, domains, units and revisions.
- [Exchange definitions and observations][exchange] covers the JSON format and its limits.

[define]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/define-variables.html
[exchange]: https://axiotypic.github.io/axiotypic-dotnet/guides/measurements/exchange-data.html
