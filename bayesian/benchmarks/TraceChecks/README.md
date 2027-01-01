# Checks when tracing every quantity

**Tracing all 64 quantities of a fit took 1.19 s before this change and 2.6 ms after it, if the caller read only the
rows.** Plotting all 64 fell from 1.27 s to 23 ms. Every result stayed the same.

Each trace used to check every quantity of the fit when it was created, so tracing Q quantities made Q² quantity checks.
Now a trace runs its check when `Check` is first read. The fit also keeps the three rank diagnostics of each quantity,
which are R-hat and the bulk and tail effective sample sizes. They depend only on the draws, so later checks reuse them
with any limits.

## Results

[Run.cs](Run.cs) fits one vector parameter with four chains of 1,000 draws, then times each use on all its quantities.
The table gives medians of five trials in milliseconds.

| Use | 4 before | 4 after | 16 before | 16 after | 64 before | 64 after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Rows | 5.54 | 0.20 | 75.9 | 0.68 | 1,191 | 2.64 |
| Rows of responses | 6.27 | 0.18 | 82.8 | 0.75 | 1,309 | 3.20 |
| Check | 4.91 | 1.33 | 74.2 | 4.82 | 1,196 | 19.5 |
| Check of responses | 6.13 | 3.02 | 79.1 | 12.0 | 1,237 | 66.3 |
| Check, all warn | 4.85 | 1.36 | 94.1 | 4.91 | 1,216 | 19.6 |
| Plot | 5.22 | 1.58 | 94.7 | 7.11 | 1,270 | 22.7 |
| Plot twice | 10.6 | 1.77 | 151 | 8.84 | 2,380 | 27.9 |
| `CheckSampling` once | 1.22 | 1.22 | 4.55 | 4.51 | 18.1 | 18.4 |

- **Rows** reads every row of every trace and never reads `Check`. **Check** reads only `Check`.
- **Responses** are the expected responses, one for each quantity. The fit keeps nothing for them, so each of their traces
  still checks its own response.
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
what each use produced. All 24 digests were the same before and after.

The figures come from one process for each version, in Release JIT with default settings. The machine had four virtual
CPUs of an Intel Xeon at 2.30 GHz, Ubuntu 24.04 x64 and runtime 11.0.1. The longest of five trials took up to 1.5 times
the median. The version before is `631b2eaa`.

```shell
dotnet run --file bayesian/benchmarks/TraceChecks/Run.cs -c Release --
```

The program makes only public calls. To measure an earlier version, copy the file to the same path in a checkout of it.
