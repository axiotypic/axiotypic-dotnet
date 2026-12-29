# Predict two visits for a new participant

Run the [C# program](GroupFolds.cs) or the [F# script](GroupFolds.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/GroupFolds/GroupFolds.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/GroupFolds/GroupFolds.fsx
```

Six participants each make two visits. Each fold holds out two whole participants. The three training fits
produce six scores, one for each pair of visits. The table lists each participant, the fold that held them out
and the joint log score for both visits. To change which participants are withheld together, edit `folds`.
Keep both visits of a participant in the same fold and keep `participant` as the scoring unit.

## What the fit can learn

The population mean has a standard normal prior. Each participant has a normal intercept centered at that
mean with standard deviation 0.6. Visit noise has standard deviation 1. Each training model assigns indices
to the four participants it sees. `split.PrepareJoint` adds just their eight responses to the training density.

After the sampling checks pass, `unit.NormalLogDensity` integrates one new intercept for both visits at
each draw of the population mean. Averaging the two visit densities separately and multiplying would give
the participant two independent intercepts. Each held-out participant gets a separate predictive density,
even when two participants share a training fit.

For a trend over time, see [VisitTrends](../VisitTrends/README.md). It uses the training days to center the
predictor and gives each visit its own expected reading while keeping the participant effect shared.

## Check the result by hand

The mean of a participant's two visits has variance `s = 0.6² + 1/2` around the population mean. Four training
means update the population mean to a normal posterior with variance `v = 1 / (1 + 4/s)` and mean
`m = v × sum(training means) / s`.

Subtract `m` from both visits to get `x` and `w`. Their difference cancels the shared intercept and their sum doubles it.
With `q = 1 + 2 × (0.6² + v)`, the joint log predictive density is

```text
−log(2π) − log(q)/2 − ((x − w)² + (x + w)²/q)/4
```

| Participant | Fold | Analytic | Sampled |
| ---: | ---: | ---: | ---: |
| 0 | 10 | -2.494963 | -2.494149 |
| 1 | 10 | -2.257623 | -2.258328 |
| 2 | 20 | -2.378118 | -2.378212 |
| 3 | 20 | -2.478290 | -2.479449 |
| 4 | 30 | -2.245636 | -2.244332 |
| 5 | 30 | -2.365636 | -2.364332 |

These programs use seeds 72100 through 72102 in order of first appearance of the fold keys. Each fit retains
2,000 draws per chain across four chains. The test checks both programs against the analytic values with an
absolute tolerance of 0.06 log units for Monte Carlo error. If a fit fails, inspect the fold's `Check` and
`Failure` in `report.Attempts`. The report withholds the total until every fold succeeds.
