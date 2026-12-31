# Reference values

[ScoreReferenceTests.cs](../ScoreReferenceTests.cs) compares the scores with two files in this directory. The .NET build
and tests only read the files, so they need neither Python nor R. All items and answers are invented.

| Script | Writes | Contents |
| --- | --- | --- |
| `scores.py` | `scores.json` | The four scores and their errors for 14 people, which [mpmath](https://mpmath.org/) works out from their definitions to 30 digits. Also the average errors of a 15-item test at an ability of 2, which [NumPy](https://numpy.org/) adds up over all 32,768 patterns of answers |
| `catr.R` | `catr.json` | The same scores for the first six people, from [catR](https://doi.org/10.18637/jss.v048.i08) |

The scripts share no code with the library and use other methods. The library adds up equal steps that go outward from the
peak of the posterior, and `scores.py` uses Gauss-Legendre integration between fixed points. catR reports a likelihood
estimate to about four decimals, so `catr.R` solves the package's own estimating equation more closely and checks that the
result agrees with what the package reports.

catR uses the GPL, version 3 or later. The script runs it, and this directory holds none of its code or data.

## Tolerances

They were set before the first comparison.

| Compared with | Largest difference allowed |
| --- | --- |
| `scores.json` | 1e-9 |
| `catr.json` | 1e-8 |
| The [table in the plan](../../../../docs/item-response-plan.md#reference-values), which has eight decimals | 1e-7 |

## Make the values again

Run both scripts from this directory. The first uses the Python environment of the Numerics reference values and takes about
a minute:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked scores.py
```

For the second, [install R and renv](../../Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#check-the-values).
Then restore the packages in `renv.lock`, and compare the file with new results:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

```shell
Rscript catr.R --check
```

The check allows a difference of 1e-9. Without `--check` the script writes the file again.
