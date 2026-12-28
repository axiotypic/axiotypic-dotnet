# Reference values

The Forecasting tests compare their results with three JSON files, which Python scripts write. The .NET build and tests
only read the files, so they do not need Python.

To check or update the values, install [uv](https://docs.astral.sh/uv/) and run these from this directory. With nothing
changed, each script should leave its file as it was.

```shell
uv run --locked simple_forecasts.py
uv run --locked simulations.py
uv run --locked extreme_ranges.py
```

## Forecasts and ranges

`simple_forecasts.json` holds seven simulated series with their forecasts.

| Value | Source |
| --- | --- |
| Forecasts, variance of a step and standard errors | A Kalman filter in [statsmodels](https://www.statsmodels.org/), which skips missing values |
| The same, with no missing values | [StatsForecast](https://github.com/Nixtla/statsforecast), whose methods follow R's `forecast` package |
| Standard error of a total | NumPy, which lists the changes that enter each month and adds them up |
| Ends of the ranges | SciPy's Student t distribution. StatsForecast uses the normal distribution, so the script compares its standard errors and not its ranges |

The script stops if two programs differ by more than a relative 1e-9. The .NET tests allow the same error, relative to the
forecast. Both limits were set before the comparison. The series are simulated in the script, so no dataset needs a
license.

## Changing level

`LocalLevelTests` also checks a synthetic history against statsmodels 0.14.6. Keep this check separate from the
version used by the scripts above. The model is `UnobservedComponents(y, "local level", use_exact_diffuse=True)`
with no burn-in. Call `filter([1.0, 0.5])` with the measurement variance first. Use
`[NaN, 10, NaN, NaN, 14, 9, NaN]` for `y`. Compare `filtered_state`, `filtered_state_cov` and the cumulative sum of
`llf_obs` after the first reading. The absolute tolerance is 1e−12. The initial gap contributes zero and the first
reading contributes `−log(2π)/2`. The finite checks use a separate batch calculation with a Cholesky factorization.

For a local check with the [Nile series](https://www.statsmodels.org/stable/datasets/generated/nile.html), use
`statsmodels.datasets.nile.load_pandas().data.volume` and `filter([15099.0, 1469.1])` with the same initialization.
The 100 observations cover 1871 through 1970. Statsmodels describes the data as public domain. The reference on
December 28, 2026, with statsmodels 0.14.6, was −633.4645636488787. Compare the fixed-variance log likelihood to
1e−9 and separately check that it is within 0.00005 of −633.4646. The observations stay outside the repository.
This checks the likelihood at specified settings. Estimating the settings requires a separate fit.

## Simulations

`simulations.json` holds reference values for the .NET simulations. The tests allow four standard errors plus 0.001
for the shares, and four estimated standard errors for the root mean squared errors.

| Value | Source |
| --- | --- |
| Errors of the [random walk trial](../../../../docs/forecasting-plan.md#results-of-a-trial) | NumPy, from the exact variance of each error |
| How often a range holds the outcome when its assumption is false | 400,000 series for each case, drawn and forecast with NumPy |

## Extreme values

`extreme_ranges.json` holds forecasts of values that differ in size by up to 600 powers of ten, that cancel, or that are
close to the smallest or largest `double`. Some levels are close to 0 or 1. mpmath uses 700 digits for the sums so that
small values survive cancellation. It uses 60 digits to invert Student's t distribution by Newton's method. The .NET tests
allow four units in the last place of an end, plus a relative 1e-12 of its distance from the forecast. That limit was
set before the comparison.
