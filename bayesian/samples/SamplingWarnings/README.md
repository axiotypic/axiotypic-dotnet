# An independent development grid for stationary normal chains

This comparison uses 32 development paths per cell and the original error tolerances. The
[main study](../../../docs/bayesian-rhat/Initial.md) uses 48 different paths per cell. Its
[confirmation](../../../docs/bayesian-rhat/README.md) uses tighter tolerances and separate seeds.
Keep these results separate from both studies. The decision to keep 1.01 stands.

The development archive contains [all 3,840 prefixes](development/fits.jsonl.gz), the
[cell and band summaries](development/summaries.jsonl.gz) and the
[ArviZ comparisons](development/arviz.jsonl.gz). Each file contains gzip-compressed JSON lines.
The [digest](development/paths.sha256) identifies the raw draw file generated below on Windows x64.

## Reproduce the comparison

Run [SamplingWarnings.cs](../SamplingWarnings.cs) from the repository root. With no arguments it reproduces the
[guide's warning table](../../src/Axiotypic.Bayesian/README.md#how-often-good-chains-raise-a-warning).
Use `--study` for six development fits or `--grid` for the [single-quantity study][grid].
Choose a new directory for each run. The grid needs about 190 MB. The commands for the main study and its confirmation are
in [Reproduce the R-hat study](../../../docs/bayesian-rhat/Reproduce.md).

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- --study
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- --grid artifacts/n47/grid
uv run --directory bayesian/arviz-export --locked python -m pytest -q -s tests/test_sampling_grid.py --sampling-grid=../../artifacts/n47/grid
```

Only the last command needs Python. See the [ArviZ setup](../../arviz-export/README.md#run-it). The test prints the path
to a temporary `arviz.jsonl` with the raw ArviZ values, comparisons using the .NET conventions where needed, and every
warning decision that changed. Copy it before the test runner clears old temporary files.

## What one row means

The grid uses 32 independent Philox seeds per combination of 2, 4, 8 or 16 chains and lag-one correlation 0, 0.5, 0.6,
0.7, 0.8 or 9/11, in that order. Each chain starts in the standard normal distribution. Seeds 47010001 through 47010768
are for development only. Each path supplies its first 250, 500, 1,000, 2,000 and 4,000 draws per chain. Compare lengths
as paired observations. There are 768 independent paths and 3,840 measured prefixes.

- `paths.bin` stores each full path once, one chain after another, as little-endian binary64 values.
- `fits.jsonl` has one line per prefix. `ByteOffset` points to the full path. The test takes the first requested draws
  **from each chain** and checks their SHA-256 digest against `DrawsSha256` before calling ArviZ.
- `summaries.jsonl` has two breakdowns for each chain count and length. Group by correlation for the 120 design cells.
  Group by observed R-hat band across correlations to inspect errors near the limit. Each breakdown counts every
  observation once. Do not add the two breakdowns together. Each fit has one quantity, so their counts coincide.

For a chain of length n, the covariance sum is n plus twice the sum of (n − k) times the correlation raised to k,
for k from 1 through n − 1. Divide the chain count times n² by that sum to get `FiniteMeanEss`. It describes the
precision of the mean. The record also contains estimated mean, bulk and tail ESS.

Score the mean against zero, the 95th percentile against the standard normal quantile and the fraction strictly above
the reference 97.5th percentile against 0.025. Absolute errors above 0.10, 0.20 or 0.015 respectively count as material.
A fit can miss a reference even with no warning. See the [agreed rules][rules].

`Warnings.Checked` counts rows with all three quantity checks available. `Any` counts the union. Pairwise counts include
the three-way overlap. `RHatAlone` requires R-hat above 1.01 or undefined and both ESS checks to pass at 100 per chain.
`OnAccurate` and `OnMaterialError` repeat these counts by reference outcome. A failed fit stays in the output with a
reason and unknown accuracy. An unavailable check is null. An undefined estimate warns. R-hat bands use unrounded
values and separate infinite, undefined and unavailable results. Medians report their finite denominator. Simulated
chains have no NUTS trajectories or energies.

## Development results

With 1,000 draws per chain and correlation 9/11, mean ESS is close to 100 per chain. Each row has 32 fits. The
estimated diagnostics are medians. The last three columns give mean absolute errors in target SDs for the first two
estimates and percentage points for the probability.

| Chains | Finite mean ESS | Estimated mean ESS | R-hat | R-hat warnings | R-hat alone | Mean | 95th percentile | Upper tail |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 201 | 206 | 1.0098 | 16 | 7 | 0.0440 | 0.0718 | 0.514 |
| 4 | 402 | 412 | 1.0075 | 12 | 7 | 0.0352 | 0.0476 | 0.287 |
| 8 | 804 | 842 | 1.0094 | 13 | 6 | 0.0245 | 0.0357 | 0.250 |
| 16 | 1,608 | 1,625 | 1.0091 | 12 | 7 | 0.0227 | 0.0316 | 0.204 |

The median R-hat stayed close to 1.01 as total ESS rose and mean error fell. Across all six correlations and four
chain counts, short prefixes often failed an ESS check as well. Each row below covers the same 768 paths.

| Draws per chain | Any warning | R-hat warning | R-hat alone | Material error | Error flagged only by R-hat | Error with no warning |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 250 | 626 | 480 | 2 | 134 | 0 | 4 |
| 500 | 391 | 278 | 22 | 65 | 2 | 9 |
| 1,000 | 123 | 94 | 56 | 19 | 1 | 10 |
| 2,000 | 10 | 10 | 10 | 2 | 1 | 1 |
| 4,000 | 0 | 0 | 0 | 0 | 0 | 0 |

All four errors caught by R-hat alone occurred with two chains. These are sampling errors on stationary controls.
Small cells, repeated prefixes and the absence of sampler faults limit what they tell us about a change of default.

### ArviZ comparison

We used .NET SDK 11.0.101 in Release JIT and ArviZ 1.4.0. The test checked the draws, finite-length ESS and all three
estimates on each prefix. For the raw diagnostics we set relative tolerances of 1e-10 for R-hat and 1e-9 for ESS.

- Rank R-hat differed outside tolerance on 204 prefixes. Rounding the median can break the tie between the two nearest
  observations. The [reference calculation](../../arviz-export/tests/test_diagnostics.py) uses exact distances.
- Mean ESS differed on 58 prefixes. The .NET mean calculation can sum more autocorrelation pairs before stopping.
- Bulk ESS differed on 50 prefixes and tail ESS on seven, all at 250 draws. With 125 draws per half, the two methods
  can stop at different pairs. Both use the 5% and 95% tails here.

Using the [same conventions](../../arviz-export/README.md#compare-the-results-with-net) explained every difference
within the original tolerances. No raw difference changed a warning. The [full study][study] reserves fresh
seeds for the decision.

[grid]: https://github.com/axiotypic/axiotypic-dotnet/issues/943
[rules]: https://github.com/axiotypic/axiotypic-dotnet/issues/700#issuecomment-8149057356
[study]: https://github.com/axiotypic/axiotypic-dotnet/issues/700
