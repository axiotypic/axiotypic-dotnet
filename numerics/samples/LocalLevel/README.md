# Track a changing level from noisy readings

Four monthly readings are 10, 12, 11 and 13. How much of the rise reflects a change in the underlying level?
The `LocalLevel` method allows the level to move each month and each reading to have measurement error.

## Run the sample

From the repository root, run [LocalLevel.cs](LocalLevel.cs) or [LocalLevel.fsx](LocalLevel.fsx) with the SDK
in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/LocalLevel/LocalLevel.cs -c Release --
dotnet fsi numerics/samples/LocalLevel/LocalLevel.fsx
```

## Read the forecast

```text
Period   Forecast  Lower  Upper
-------  --------  -----  -----
Month 1     12.00   9.67  14.33
Month 2     12.00   9.40  14.60
Month 3     12.00   9.15  14.85
Total       36.00  29.74  42.26

Lower and Upper are the limits of a 90% prediction interval.
```

Before the first reading, the estimate is 10 with a variance of 1. Variance measures the spread of possible
values around the estimate. The programs set the variance of a monthly change to 0.5 and the variance of a
measurement error to 1. These are assumptions we supply to the method.

With these settings, each new estimate falls halfway between the previous estimate and the reading. The four
estimates are 10, 11, 11 and 12. The method expects future changes to average zero, so it forecasts 12 for
each of the next three months.

Each extra month brings another possible change, so the prediction intervals widen. A change next month
affects all three future readings. The interval for the total accounts for that shared uncertainty.
