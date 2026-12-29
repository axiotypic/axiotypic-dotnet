# Predict growth with and without a cap

Run the [C# program](ModelAveraging.cs) or the [F# script](ModelAveraging.fsx) from the repository root.
The [C# models](Growth.cs) and [F# models](Growth.fs) use the same data, priors and seeds.

```sh
dotnet run --file bayesian/samples/ModelAveraging/ModelAveraging.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/ModelAveraging/ModelAveraging.fsx
```

## What changes after week 2?

A synthetic plant measures 1 and 2 cm in weeks 1 and 2, then 3 and 3.2 cm in weeks 3 and 4.
Measurements have independent normal errors with standard deviation 0.35 cm. Both models start at zero and
give the growth rate a uniform prior from 0.75 to 1.25 cm per week. Give each model prior mass 1.

- Linear growth reaches `rate × time`.
- Capped growth reaches `min(rate × time, cap)`. Its extra parameter is independent of the rate and uniform
  from 2.5 to 4.5 cm. Repeat the comparison with a cap uniform from 3.5 to 5.5 cm.

The first two weeks cannot distinguish the models. Even the largest rate reaches only 2.5 cm by week 2.
In week 4 a cap near 3.2 cm can explain why growth slows. Shifting the cap prior up removes that possibility.
The posterior probability of capped growth falls from about 73% to 56%, and the forecast for week 6 rises by
about 0.9 cm. The first two weeks also illustrate how models with equal odds can predict different futures.

| Cap prior (cm) | Weeks observed | Capped probability | Quadrature | Capped paths | Mean week 5 (cm) | Mean week 6 (cm) |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 2.5–4.5 | 1–2 | 0.499813 | 0.500000 | 32,755 | 4.247 | 4.751 |
| 2.5–4.5 | 1–4 | 0.727531 | 0.728127 | 47,679 | 3.640 | 3.888 |
| 3.5–5.5 | 1–2 | 0.499813 | 0.500000 | 32,755 | 4.678 | 5.242 |
| 3.5–5.5 | 1–4 | 0.556664 | 0.557944 | 36,481 | 4.269 | 4.781 |

Each cap prior has its own table. The first row uses one batch (weeks 1–2) and the second uses both (weeks 1–4).
`P(capped)` gives the posterior probability of capped growth. The two SE columns give the Monte Carlo standard
errors of the linear and capped log evidences. Compare the capped path counts and mean heights for weeks 5 and 6.
The last three columns show the first path's model and its two heights.

## How the prediction works

Use 65,536 independent prior draws per model with seeds 82301 for linear growth and 82302 for capped growth.
The second run repeats the first batch with the same draws. It then integrates the next two readings with the
weights from the first batch. Each observation contributes once. For each model add the log prior mass to the
sum of conditional log evidences and normalize across models. These are posterior probabilities under the given
priors. The separate `ModelRanking` API estimates stacking weights from held-out predictive scores.

`ModelAverage.Predict` resamples joint draws within each model and selects 65,536 whole paths with seed 82303.
Find the model for path `i` in `Predictions.Models[i]`. Potential growth and expected height use the same rate
for both weeks and the same cap throughout a capped path. To simulate noisy measurements, select only the height
outcome and enable `simulate`.

The [independent calculation](../../test/Axiotypic.Statistics.Bayesian.Tests/GrowthAveragingTests.cs) averages the joint
likelihood on a grid of 512 midpoints per prior dimension. The table uses 2,048 midpoints per dimension.
The probabilities differ by less than 0.000001. The simulation tolerance is 0.01.

Repeat the two-batch calculation with 16 independent seed triples. For `i` from 0 through 15, use
`823101 + 3 × i` for the linear model, the next seed for the capped model and the next for mixing.
The capped probabilities average 0.7280 and 0.5576 for the two priors, with standard deviations 0.0012 and
0.0016. The largest absolute difference from quadrature is 0.0029 across the 32 comparisons.

The log evidence standard errors here are below 0.005. Inspect every batch in `Evidence` before using a forecast.
If a positive-mass model fails a weight check, both probabilities and predictions are withheld. Even a passing check can
miss a region of the prior. This small example gives no accuracy guarantee for more complex models.
