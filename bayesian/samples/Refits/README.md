# Refit an influential observation

Run the [C# program](Refits.cs) or the [F# script](Refits.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/Refits/Refits.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/Refits/Refits.fsx
```

The six observations have predictors −2, −1, 0, 1, 2 and 3. The mean is an unknown intercept plus half the
centered predictor. The intercept has a standard normal prior. The first five responses are −1, −0.5, 0, 0.5
and 1, each with known noise standard deviation 1. Row `f` has standard deviation 0.35. Change its response
from 2.25 to 2.50 and repeat the analysis.

The full fit centers at 0.5. Its approximate leave-one-out score for `f` has a Pareto warning. In the builder,
`split.Training(x)` gives the first five predictors, whose mean is zero. Apply that center to both training and
prediction. `split.Prepare` adds the five training responses to the model and keeps the sixth for scoring.
A model that reused the full-data center would answer a different question.

Each run uses seed 7140 for the full fit and reserves 7150 through 7155 for refits. Position 5 receives 7155
regardless of worker order. We deliberately replay these seeds in the second run to isolate the response
change. With the same training data, the training draws and predicted means match exactly. Only the evaluation
of the withheld response changes in the refit.

| Response at f | Original log score | Pareto k | Refit log score | Analytic log score |
| ---: | ---: | ---: | ---: | ---: |
| 2.25 | −1.4210 | 0.765 | −1.3117 | −1.2712 |
| 2.50 | −2.0053 | 0.904 | −2.0682 | −2.0277 |

These are sampled results from one run. If a check fails or a diagnostic is unavailable, inspect the reported
findings. `report.Original` preserves the warning even after success. `report.Score` keeps the original value
for every unresolved unit. Refitting corrects the log score only.

## Check against the normal predictive density

Each training response minus half its centered predictor is zero. Adding five unit precisions to the prior
precision gives an intercept posterior with mean zero and variance 1/6. The predictive mean at 3 is 1.5 and
the predictive variance is 1/6 + 0.35².

Let `d(v)` be the normal density at the withheld value with mean 1.5 and variance `v`. For noise standard
deviation `s = 0.35`, the mean likelihood is `m = d(1/6 + s²)`. Squaring the conditional normal density and
integrating over the training posterior gives the second moment `q = d(1/6 + s²/2) / (2 sqrt(π) s)`.

The C# and F# tests compare `exp(refit log score)` with `m` on the density scale. The prespecified allowance
is `5 sqrt((q − m²) / 500)` for 8,000 retained draws across four chains. The budget of 500 effective draws
sets the numerical tolerance. Each fit must also pass the default sampling checks.
