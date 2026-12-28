# Forecast a year of monthly income

How much income should we expect next January? `LastSeason(12)` uses last January's income as the forecast.
It does the same for each of the next 12 months. The programs use five years of monthly income from
[Income.cs](../Income.cs) and [Income.fs](../Income.fs).

## Run the sample

From the repository root, run [SeasonalForecast.cs](SeasonalForecast.cs) or [SeasonalForecast.fsx](SeasonalForecast.fsx)
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/SeasonalForecast/SeasonalForecast.cs -c Release --
dotnet fsi numerics/samples/SeasonalForecast/SeasonalForecast.fsx
```

## Read the forecast

```text
Month  Forecast  Lower  Upper
-----  --------  -----  -----
Jan         363    337    389
Feb         366    340    392
Mar         431    405    457
Apr         422    396    448
May         425    399    451
Jun         400    374    426
Jul         355    329    381
Aug         345    319    371
Sep         437    411    463
Oct         451    425    477
Nov         472    446    498
Dec         562    536    588
Year       5029   4939   5119

Lower and Upper are the limits of a 90% prediction interval.
```

The last year supplies the forecasts. All five years help estimate how much a month tends to differ from the
same month a year earlier. The method uses those differences to give a 90% prediction interval for each month.

The annual forecast is the sum of the monthly forecasts. Read its interval from `forecast.Total`. Adding the
monthly lower and upper limits would give too wide a range because high and low errors can cancel.

The method assumes the changes from a year earlier are independent and normally distributed around zero, with
the same variance each month. The [Backtest sample](../Backtest/README.md) checks how often the annual intervals
actually covered the totals in this series.
