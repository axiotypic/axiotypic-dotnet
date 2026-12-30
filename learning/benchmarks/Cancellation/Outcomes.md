# Cancellation while permuting outcomes for a model search

Run [Outcomes.cs](Outcomes.cs) from the repository root. To compare builds, copy the same file to the same directory
in each checkout and run each build in three fresh processes.

```shell
dotnet run --file learning/benchmarks/Cancellation/Outcomes.cs -c Release --
```

The first six lines give the block layout, token, median elapsed milliseconds and median bytes allocated on the calling
thread. The trial uses 262,144 rows, outcome `i` for row `i`, one worker, seed 17 and a budget of eight permutations.
One rule allows all rows to exchange outcomes. The other uses integer block labels `i / 2`. The inputs, rules and tokens
are ready before timing starts. Each rule rotates the order of three calls over three warmup rounds and nine measured
rounds. The procedure returns the first outcome so the timings mostly measure the work around the search.

## Results

The table compares commit `3330907fa` with the cancellation checks on Windows x64, SDK 11.0.101, Release JIT with the
default runtime settings. Each time range spans the three process medians. The allocation is the median of the three
medians. The original build ran first in the first and third comparisons. Other builds shared the machine, so small
timing differences between live and default tokens are inconclusive.

| Blocks | Token | Original ms | Updated ms | Original bytes | Updated bytes |
| --- | --- | ---: | ---: | ---: | ---: |
| One | Canceled | 4.44–7.83 | 0.043–0.048 | 6,293,216 | 888 |
| Pairs | Canceled | 48.91–108.57 | 0.038–0.047 | 26,533,408 | 888 |
| One | Default | 56.52–95.25 | 34.34–45.93 | 41,948,040 | 30,411,768 |
| One | Live | 60.69–88.92 | 31.25–51.82 | 41,948,368 | 30,411,768 |
| Pairs | Default | 129.75–137.56 | 25.01–45.17 | 62,187,792 | 31,984,648 |
| Pairs | Live | 113.64–186.16 | 23.09–38.66 | 62,187,800 | 31,984,648 |

Every canceled call threw with the supplied token before any search started. Every uninterrupted call ran nine searches.
The updated code stores blocks in one array and copies outcomes directly from the shuffled groups to the destination
rows. The uninterrupted timings include those savings as well as the cost of checking the token.

## Check the orders

Compare all lines after the first six. A second case has interleaved groups, blocks of two and three groups and a
singleton. The procedure sometimes throws and sometimes returns NaN. All six processes agreed on each source row,
ordered score, failure index and error type. With 11 seeded draws, seven failed and the probability bounds were
5/12 and 1. With all 12 exact orders, eight failed and the bounds were 4/12 and 1.
