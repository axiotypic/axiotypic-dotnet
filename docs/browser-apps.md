# Use the packages in a browser app

If an app targets .NET 11 and runs in the browser, such as a Blazor WebAssembly app, set `UseMonoRuntime` to `false` in
the app's project file. The [installation guide](../README.md#use-a-package-in-a-browser-app) shows how.

**Without the property, an app that uses `Axiotypic.Numerics` does not build, and gives the error `AXNU0001`.** The same
is true if another package brings in Numerics.

**Versions up to 0.22.0 do not stop the build.** An app that uses one of them without the property can get the wrong
values, with no error.

## Why the property is needed

.NET 11 runs these apps on the Mono runtime by default, and a fault there makes comparisons return wrong values. In a test
app, every call to `series.GreaterThan(50)` on `double` values gave a wrong answer after the first 512 calls.

The property selects the CoreCLR runtime, which gave the right answer each time. The packages are not supported on Mono.
.NET 12 removes Mono for the browser, so an app that targets .NET 12 will not need the property.

Microsoft [planned an early preview](https://github.com/dotnet/runtime/issues/121511) of CoreCLR in the browser for
.NET 11, so test your app well before you release it.

## Packages that we test

CI runs small programs on CoreCLR in Node.js. They use the packages below. The other packages are not tested for the
browser.

| Family | Packages, without the `Axiotypic.` prefix |
| --- | --- |
| Causal | Causal, Causal.Modeling, Causal.Plot, Causal.Regression |
| Content | Content |
| Drawing | Drawing, Drawing.Raster, Drawing.Text |
| Machine learning | MachineLearning, MachineLearning.Bayesian, MachineLearning.Explainability, MachineLearning.Explainability.Plot, MachineLearning.GaussianProcesses, MachineLearning.Modeling |
| Measurements | Measurements, Observations |
| Numerics | DataFrames, DataFrames.Csv, DataFrames.FSharp, DataFrames.Import, DataFrames.Spss, Numerics, Statistics, Statistics.FSharp, Statistics.GaussianProcesses, Statistics.Modeling, Statistics.Regression |
| Bayesian | Statistics.Bayesian |
| Plot | Plot, Plot.FSharp, Plot.Raster |
| Values | Values, only to record a quantity in seconds and read it back in minutes |
| Typography | Typography, Typography.Fonts.DejaVuSans, Typography.Fonts.NotoSansMath |
