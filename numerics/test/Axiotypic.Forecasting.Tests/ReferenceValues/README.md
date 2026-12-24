# Reference values

The Forecasting tests compare their results with `simple_forecasts.json`, which `simple_forecasts.py` writes. The .NET
build and tests only read the file, so they do not need Python.

To check or update the values, install [uv](https://docs.astral.sh/uv/) and run this from this directory. With nothing
changed, the script should leave the file as it was.

```shell
uv run --locked simple_forecasts.py
```

| Value | Source |
| --- | --- |
| Forecasts, variance of a step and standard errors | A Kalman filter in [statsmodels](https://www.statsmodels.org/), which skips missing values |
| The same, with no missing values | [StatsForecast](https://github.com/Nixtla/statsforecast), whose methods follow R's `forecast` package |
| Standard error of a total | NumPy, which lists the changes that enter each month and adds them up |
| Ends of the ranges | SciPy's Student t distribution. StatsForecast uses the normal distribution, so the script compares its standard errors and not its ranges |

The script stops if two programs differ by more than a relative 1e-9. The .NET tests allow the same error, relative to the
forecast. Both limits were set before the comparison. The series are simulated in the script, so no dataset needs a
license.
