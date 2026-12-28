# Reproduce the R-hat study

Use the .NET SDK in [global.json](../../global.json) from the repository root. The [sample][sample] uses Release JIT.
Keep tiered compilation, dynamic PGO and ReadyToRun at their defaults. No Python is needed to build the solution, run
the tests, generate fits or regenerate the tables.

## Stricter confirmation

The [confirmation plan](Confirmation.md) uses separate seeds and the 0.05 SD, 0.15 SD and 1 percentage point
tolerances. Reproduce the [fresh decision](tables/confirmation/decision.csv) and [rescored original
tables](tables/rescored) without running a sampler.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- compare notes/performance/rhat-warnings docs/bayesian-rhat/limits.csv artifacts/strict-tables
```

To generate the fresh data, use a new output directory. The first command checks the design on development
seeds. The second writes three parts to the [confirmation archive](../../notes/performance/rhat-warnings/confirmation)
layout. It uses 18,432 injected or unchanged fits, 768 control prefixes and 3,072 short or matched runs.
Use the original study's five JSON archives in the parent directory for the descriptive comparison. See below for
the original commands and the optional ArviZ environment.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- confirm-dev artifacts/strict-dev
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- confirm artifacts/rhat/confirmation
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- compare artifacts/rhat docs/bayesian-rhat/limits.csv artifacts/strict-replay
uv run --project bayesian/arviz-export --no-sync python bayesian/arviz-export/sampling_warnings.py artifacts/rhat/confirmation/safety artifacts/rhat/confirmation/benefit artifacts/rhat/confirmation/short > artifacts/strict-arviz.csv
```

In the fresh records, `Size` 3 identifies the fixed fault sizes. The `decision.csv` table tests fewer blocking
warnings on accurate NUTS controls and zero newly missed errors across all fresh fits. The `benefit` and `safe`
columns in the other tables retain the original 20% and 1 percentage point tests for comparison. The
`rescored` tables use the first run's signed errors with the stricter limits. They do not enter the new decision.

## Original evaluation

This short command checks each record against the evaluation plan, then recomputes the six .NET tables from the archived
fits. Compare the CSV files with [the published tables](tables).

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- report notes/performance/rhat-warnings docs/bayesian-rhat/limits.csv artifacts/rhat-tables
```

The [archive][archive] contains five gzip files with one JSON object per fit, in plan order, and the corresponding
SHA-256 digests of the raw draw files. The draw files are generated locally. Each part has its own record stream.

| Part | Groups | Fits | Quantities |
| --- | --- | ---: | ---: |
| `scalar` | Gaussian prefixes | 5,760 | 5,760 |
| `panel` | Shapes and common factors | 432 | 158,544 |
| `safety` | Injected faults, matched controls and supplementary comparisons | 19,152 | 19,152 |
| `benefit` | Balanced NUTS controls and extra chain counts | 816 | 5,304 |
| `short` | Short warm-up and matched 500-step controls | 3,072 | 20,348 |

- `Trial` identifies the group, target, seed, chains, retained length, width, serial correlation and common factor.
  `Size` is 1 for small and 2 for large. `Affected` is the number of altered chains, starting with the first. `Warmup`
  is −1 on simulations. They have no `Nuts` record. Their warning covers quantity checks only.
- `Values` contains every quantity with its reference, estimates, signed and absolute errors and separate flags. Mean
  and quantile errors use target SD units. Probability errors use fractions. `RelativeMcse` is estimated mean Monte
  Carlo error divided by sample SD. A constant series has no usable relative precision. Nonfinite diagnostics use named
  JSON strings. `Failure` records a failed attempt. Unknown accuracy cannot count as accurate.
- `Nuts` contains retained checks, lower-tail fractions where applicable and one `Work` record per chain. This includes
  the start, gradient calls and elapsed milliseconds for initialization, warm-up and retention. Warm-up includes step
  searches. The zero-step case uses only the production initial search and unit mass before retaining real transitions.
  It does not relax the public sampler's positive warm-up requirement.
- `cells.csv` gives fit and quantity counts. Pairwise overlaps include three-way overlaps. The ESS summaries are
  averages over finite quantities. The median R-hat also uses finite quantities. The projection uses the observed
  quantity warning fraction as if quantities were independent. `bands.csv` uses the worst absolute error per measure for
  fit rows. The counts for each band give its denominator. Absent bands have zero observations.
- `policies.csv` applies each policy to every group and length. The paired standard error uses the sample variance of
  changes in the warning indicator divided by the number of accurate fits, then takes the square root. Interpret it only
  for independent cases. Only the balanced benefit group at 1,000 draws decides benefit. `safety.csv` counts primary
  cases only. `cost.csv` uses matched prefixes and `coordinates.csv` groups the NUTS quantities by target and warm-up,
  pooling lengths within each group.

For example, the 256 primary NUTS controls used 1,024 initialization calls, 9,508,349 warm-up calls and 18,996,262
retained gradient calls. The sums of per-chain elapsed times were 0.13, 16.46 and 36.21 seconds respectively. Concurrent
work, compilation and machine load affect these timings. They are not elapsed times for a serial user job.

## Generate the records

Use new paths for each run. The original command prints the six guide rows. The second gives six development fits as
JSON lines. The third exercises every study design on development seeds. Neither development command contributes
observations to the final comparisons.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release --
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- --study
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- dev artifacts/rhat-dev
```

The [versioned plan][freeze] and [lookup table](limits.csv) precede the evaluation. Compare the freshly calibrated table
to the frozen one. Use the frozen values for the comparisons. Allow about 8 GB for the raw matrices and records.
Changing the order, policies or design needs a separate evaluation with fresh seeds.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- calibrate artifacts/rhat-limits.csv
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- evaluate artifacts/rhat
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- report artifacts/rhat docs/bayesian-rhat/limits.csv artifacts/rhat-replay
```

The run used .NET SDK 11.0.101 on Windows x64. Check the raw digests on the same platform. Numerical libraries can
differ across platforms. Compare numerical results and diagnostics, ignoring machine-specific timings.

## ArviZ comparison

Use the [locked project][python]. Only ArviZ Stats and its numerical dependencies are needed. These commands omit the
optional plotting stack, including the source build of Pillow. The run used Python 3.14.11, ArviZ Stats 1.4.0, NumPy
2.5.5 and SciPy 1.18.1.

```shell
uv sync --project bayesian/arviz-export --locked --no-install-package pillow --no-install-package matplotlib --no-install-package arviz-plots
uv run --project bayesian/arviz-export --no-sync python bayesian/arviz-export/sampling_warnings.py artifacts/rhat/scalar artifacts/rhat/panel artifacts/rhat/safety artifacts/rhat/benefit artifacts/rhat/short > artifacts/rhat-arviz.csv
```

The adapter reads little-endian binary64 values in chain-major order, with a pair of 32-bit dimensions before each
matrix. It verifies the digest, dimensions, quantity means, identical prefixes and the original classification before
substituting ArviZ estimates. It retains the NUTS trajectory checks. Compare the [results](tables/arviz.csv) using
relative tolerances of 1e−10 for rank R-hat and 1e−9 for ESS. `different` counts finite differences beyond tolerance.
`flips` counts changes in individual quantity checks. The combined `fitFlipsAllMeasures` count repeats on all three
measure rows of a group. Count it once.

Across 209,108 arrays, 13,413 finite R-hats, 85 bulk ESS estimates and 29,601 tail ESS estimates differed beyond
tolerance. R-hat was nonfinite 401 times in .NET and 382 times in ArviZ. Neither R-hat nor bulk ESS changed a warning.
Tail ESS changed 48 individual decisions on stuck chains and 23 on short warm-up runs. **No fit changed its combined
pass or warning decision.** Of the 39,636 discrete arrays, 28,166 differed on tail ESS and none changed a warning.

For the stationary scalar paths the differences were 248 R-hats, 55 bulk ESS values and 13 tail ESS values. Rechecking
every difference using the [parity test calculations][parity] with the same conventions brought all 316 within
tolerance. The ESS differences were confined to 250 draws per chain, with odd half-length 125. The finite lag truncation
differs at the final pair. For R-hat the .NET calculation ranks exact distances from the median. Subtraction in binary64
can separate tied distances or introduce ties.

Tail ESS depends on ties at the upper cutoff. ArviZ uses indicators at or below both interpolated quantiles. The .NET
upper indicator includes draws equal to the upper order statistic. Complementing a non-strict indicator excludes those
ties. Chains frozen at different constants can produce infinite R-hat or very large finite values when roundoff leaves
tiny within-chain variance. Runtime warnings on degenerate arrays are expected. These diagnostic indicators are separate
from the strictly greater event used to score probability error.

[sample]: ../../bayesian/samples/SamplingWarnings.cs
[archive]: ../../notes/performance/rhat-warnings
[freeze]: https://github.com/axiotypic/axiotypic-dotnet/commit/272aa89051a03c62f2453a4eaf0cc267201d3b06aea800fbe80a5495aab82c27
[python]: ../../bayesian/arviz-export/pyproject.toml
[parity]: ../../bayesian/arviz-export/tests/test_diagnostics.py
