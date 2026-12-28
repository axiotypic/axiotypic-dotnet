# Test a straight-line forecast on past income

Does a straight line predict income better than repeating the last month or the same month a year earlier?
Both programs use the [SeasonalForecast](../SeasonalForecast/README.md) data to test all three methods.

## Run the sample

From the repository root, run [Backtest.cs](Backtest.cs) or [Backtest.fsx](Backtest.fsx) with the SDK in
`global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/Backtest/Backtest.cs -c Release --
dotnet fsi numerics/samples/Backtest/Backtest.fsx
```

## Compare the forecasts

The first forecast uses the first 25 months to predict months 26 through 37. The next uses 26 months to
predict months 27 through 38. At each of 24 starting points, both programs use `LinearRegression.Fit` to fit
a new line to all the monthly values available then. They extend it 12 months into the future.

The first two tables in the report give the average size of the errors. A miss of 10 counts as 10 whether
the forecast was too high or too low.

| Method | Monthly error | Error in the 12-month total |
| --- | ---: | ---: |
| Straight line | 46.34 | 138.4 |
| Last value | 65.79 | 558.7 |
| Last season (12) | 13.66 | 116.7 |

Repeating the same month from last year gave the smallest errors here. Its 90% prediction intervals held only
38% of the annual totals. That gives a reason to question the range even when the forecast itself looks useful.
The straight line gives no interval, so the report shows a dash for its coverage.

The starting points overlap. Only two of the 24 forecasts can cover separate years, so the comparison gives
less evidence than 24 independent years would.
