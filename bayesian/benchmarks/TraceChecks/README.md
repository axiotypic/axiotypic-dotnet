# Checks when tracing every quantity

**Tracing all 64 quantities of a fit took 1.20 s before this change and 2.7 ms after it, if the caller read only the
rows.** Plotting all 64 fell from 1.20 s to 24 ms. Every result stayed the same.

Each trace used to check every quantity of the fit when it was created, so tracing Q quantities made Q² quantity checks.
Now a trace runs its check when `Check` is first read. The fit also keeps the three rank diagnostics of each quantity,
which are R-hat and the bulk and tail effective sample sizes. They depend only on the draws, so later checks reuse them
with any limits.

## Results

[Run.cs](Run.cs) fits one vector parameter with four chains of 1,000 draws, then times each use on all its quantities.
The table gives times in milliseconds. Each is the median over three processes of the median of five trials.

| Use | 4 before | 4 after | 16 before | 16 after | 64 before | 64 after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Rows | 5.16 | 0.19 | 77.5 | 0.67 | 1,205 | 2.71 |
| Rows of responses | 6.29 | 0.18 | 103 | 0.71 | 1,257 | 3.24 |
| Check | 5.02 | 1.55 | 74.6 | 4.86 | 1,189 | 19.4 |
| Check of responses | 6.20 | 3.07 | 79.4 | 11.4 | 1,216 | 48.6 |
| Check of one response | 1.54 | 1.60 | 4.87 | 4.91 | 18.7 | 18.7 |
| Check, all warn | 6.57 | 1.33 | 74.7 | 4.87 | 1,204 | 19.7 |
| Plot | 5.22 | 1.85 | 75.5 | 7.96 | 1,197 | 23.7 |
| Plot twice | 11.2 | 2.15 | 151 | 7.51 | 2,406 | 28.4 |
| `CheckSampling` once | 1.66 | 1.25 | 4.59 | 4.67 | 18.4 | 18.4 |

- **Rows** reads every row of every trace and never reads `Check`. **Check** reads only `Check`.
- **Responses** are the expected responses, one for each quantity. The fit keeps nothing for them, so each of their traces
  still checks its own response.
- **Check of one response** is the first check of a new fit, for one response. The fit's quantities and the response
  share one set of buffers, so the call allocates 234 KB for 64 quantities, against 232 KB before.
- **All warn** sets limits that no quantity can meet, so each check lists findings for every quantity.
- **Plot** creates the figures with `BayesPlots.Trace`, which reads `Check`. It leaves out the layout and the SVG.
- **`CheckSampling` once** is the cost of one check of the whole fit. It did not change beyond the noise.

For 64 quantities, the calling thread allocated 14.8 MB to read the rows before and 13 KB after. For plots it allocated
19.2 MB before and 4.7 MB after. The fit keeps 24 bytes for each quantity once it has been checked.

Each check still compares every kept value with its limits and counts the divergences of every chain. That work also grows
with the number of traces, but it is small next to the diagnostics.

## Repeat the measurements

Each trial gets a new set from `Keep`, which shares the draws of the fit but no earlier results. The program runs the
first case 40 times and waits a second before it times anything, so that the JIT has finished. It prints a digest of
what each use produced. All 27 digests were the same before and after.

The figures come from three processes for each version, which took turns, in Release JIT with default settings. The machine
had four virtual CPUs of an Intel Xeon at 2.30 GHz, Ubuntu 24.04 x64 and runtime 11.0.1. Both versions sometimes ran a
case at one of two speeds about 1.3 times apart. The medians of the three processes differed by up to 1.6 times before
and 3 times after. The largest ratio after is for a case that takes about 0.7 ms. The version before is `631b2eaa`.

```shell
dotnet run --file bayesian/benchmarks/TraceChecks/Run.cs -c Release --
```

The program makes only public calls. To measure an earlier version, copy the file to the same path in a checkout of it.
