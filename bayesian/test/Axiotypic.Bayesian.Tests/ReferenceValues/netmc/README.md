# NetMC files

[`NetMCImportTests`](../../NetMCImportTests.cs) imports these files. [NetMC](https://github.com/frankbuckley/netmc) wrote
them in its format 1. All the data are made up. The .NET build and tests only read the files, so they do not need NetMC.

| File | Contents | SHA-256 |
| --- | --- | --- |
| `original.json` | A Beta(2, 2) prior for `p`, and `twice`, which is 2p. 2 chains of 32 draws, seed 1. | `41a59fd8adb48675ef5b62974794055825b6a39daf0e87ab492ac833c16bba1b` |
| `weighted.json` | The same draws after an update with 3 successes in 10 | `9cd213fdee40735642f036592dbe47503d99371ed8cbe3e4ec08f20980857894` |
| `trimmed.json` | The updated draws of `p` only | `4e01773c555e4fc16c8404d6f1f5f82ef4b6438669f48c7f7304eb1ccc96cffd` |
| `curve.json` | A curve with 4 basis functions, and its values at 1, 5 and 9. 2 chains of 5 draws, seed 4. | `d9cbb63bad6b519c50709d78076713f2cb55ec68a97ee84e3b3038503d5b8e81` |

## Origin

The first three are exact copies from the NetMC commit `c73a1b9884f2`, where they are in
[`test/NetMC.Tests/Migration`](https://github.com/frankbuckley/netmc/tree/c73a1b9884f2/test/NetMC.Tests/Migration). NetMC
has another license. Its author [agreed](https://github.com/axiotypic/axiotypic-dotnet/issues/52) that this repository
can use the files under the MIT license.

This program made `curve.json` with NetMC at commit `8ab0ff35f58d`:

```csharp
var model = new Model();
var amplitude = model.HalfNormal("amplitude", 1);
var curve = model.GaussianProcess("curve", new Hsgp(centre: 5, halfWidth: 12.5, waves: 4), lengthScale: 3, amplitude);
model.Deterministic("at", curve.At(1, 5, 9));
model.Normal("y", curve.At(1, 5, 9), 0.5, observed: new double[] { 0.2, 1.1, -0.3 });
using var file = new FileStream("curve.json", FileMode.CreateNew);
model.Sample(draws: 5, tune: 40, chains: 2, seed: 4).Save(file);
```

## Expected values

The summaries in the tests come from NetMC at the same commit, which loaded each file and printed `Summary()`,
`Weights()` and `ParetoK` with all digits. The tolerances are relative. They are 1e-12 for a mean, a standard deviation
or a quantile, and 1e-10 for a diagnostic or a fitted tail. They allow for the rounding of sums with 64 terms.

With weights, NetMC smooths the largest 12 of the 64 weights, and Axiotypic the largest 13. The test of these summaries
allows 1% of the Monte Carlo standard error. Another test repeats the calculation with 12 and compares it within 1e-10.
