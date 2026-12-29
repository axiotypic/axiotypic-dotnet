# Compare two estimates of the effect of tutoring

The [regression](../TutoringEffect/README.md) and [Bayesian](../BayesianTutoring/README.md) estimates use
the same 200 students. Both compare giving everyone tutoring with giving nobody tutoring. The
[C#](../TutoringStudy.cs) and [F#](../TutoringStudy.fs) helpers define the data, graph and comparison.

## Run the sample

Run [Effects.cs](Effects.cs) or [Effects.fsx](Effects.fsx) from the repository root with the SDK in
`global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file causal/samples/Effects/Effects.cs -c Release --
dotnet fsi causal/samples/Effects/Effects.fsx
```

Each program checks both fits and the sampling diagnostics before it writes two SVG files to `artifacts/causal`,
replacing files with the same names. It prints a description of each. To choose another directory, pass its path
after `--` in the C# command or after the script name in the F# command.

## Read the figures

In `estimates.svg`, the left panel shows the estimated chance of passing without tutoring (`tutoring = 0`)
and with tutoring (`tutoring = 1`). The right panel shows the difference. The horizontal line at zero
means no change. Multiply a difference by 100 to read it in percentage points.

- The frequentist estimate is a rise of 15 percentage points. Its 95% confidence interval starts just above zero.
  Under the model, this method would cover the true difference in about 95% of repeated studies.
- The Bayesian estimate is a rise of about 13 percentage points. The priors pull the coefficients toward zero.
  The 95% credible interval spans zero and contains the middle 95% of the draws of the difference.

In `tutoring.svg`, the same panels appear beside the [causal graph](../Diagram/README.md). The double outline marks
prior attainment. The arrows show how it can affect both tutoring and passing. Both fits keep each student's prior
attainment fixed when they compare the two choices.
