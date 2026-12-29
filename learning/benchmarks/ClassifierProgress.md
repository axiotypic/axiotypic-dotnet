# Progress during a boosted classifier fit

A monitor with no reader added a median of 800 bytes to a fixed fit and 720 bytes to a weighted fit with early
stopping at one worker. These are differences between fits with the same seed. All monitored fits reported eight
completed trees, including when the reader paused for 5 ms between reads.

The table gives median elapsed milliseconds and allocated bytes per fit over 12 seeds. Other builds shared the
machine. The times varied too much to resolve a small cost. For example, one weighted fit with an unread monitor
and one worker took 112 ms, almost four times the median.

| Plan | Workers | Reader | Milliseconds | Bytes |
| --- | ---: | --- | ---: | ---: |
| Fixed | 1 | No monitor | 23.29 | 1,997,800 |
| Fixed | 1 | Unread | 25.55 | 1,998,600 |
| Fixed | 1 | Poll | 24.24 | 1,998,600 |
| Fixed | 4 | No monitor | 37.54 | 2,034,968 |
| Fixed | 4 | Unread | 42.25 | 2,035,344 |
| Fixed | 4 | Poll | 40.10 | 2,035,572 |
| Weighted with early stopping | 1 | No monitor | 27.85 | 2,965,712 |
| Weighted with early stopping | 1 | Unread | 29.26 | 2,971,920 |
| Weighted with early stopping | 1 | Poll | 27.84 | 2,970,484 |
| Weighted with early stopping | 4 | No monitor | 30.28 | 2,986,980 |
| Weighted with early stopping | 4 | Unread | 27.15 | 2,994,580 |
| Weighted with early stopping | 4 | Poll | 28.38 | 2,987,428 |

## Repeat the trial

Run [ClassifierProgress.cs](ClassifierProgress.cs) from the repository root. This run used Release JIT with the
default runtime settings, SDK 11.0.101 and .NET 11.0.1 on Windows x64 with an Intel Core Ultra 9 285H.

```shell
dotnet run --file learning/benchmarks/ClassifierProgress.cs -c Release --
```

Each plan uses 8,192 rows, 12 features, up to eight trees and a positive weight of two. The weighted plan holds
out 20% of the rows with positive weight and watches log loss and average precision with patience three. Both
plans reached the tree limit. Three warm-up groups precede seeds 136901 through 136912 for each plan and worker
limit. Each group rotates the order of the three modes.

The [training probe](Cancellation/Probe.cs) measures the synchronous fit. Setup, monitor construction, task
dispatch and the final read fall outside the measurement. The polling loop runs on the caller's thread. The
`elapsed` column excludes any wait for that reader to wake after training ends. The `bytes` column includes
allocations across the process, including workers and runtime activity. Group by `case` and `workers` to repeat
the table. To compare within a seed, subtract the plain fit's count before taking the median.
