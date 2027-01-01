# Validate the causal modeling packages

The causal family uses the [shared package checks](../../eng/packages/README.md), which explain what each check does and
when it runs. From the root of a Git checkout with the release tags, run:

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-packages causal
dotnet run --project eng/src/Axiotypic.Engineering -- check-trimming causal
dotnet run --project eng/src/Axiotypic.Engineering -- check-browser causal
```

To run all three checks on the same package build, use the combined command that CI runs.

```shell
dotnet run --project eng/src/Axiotypic.Engineering -- check-family causal
```

The [package contract](PackageContract.jsonc) lists the packages, their dependencies and the graph of each consumer. The
[consumer applications](../test/PackageConsumers) use only package references and run outside the solution.

| Consumer | References | Checks |
| --- | --- | --- |
| Graph.Tests | Causal | Separation, adjustment sets, three rejected sets, an unmeasured cause and a cycle in C# |
| Graph.FSharp.Tests | Causal | The same tutoring graph, rejected sets and cycle in F# |
| Modeling.Tests | Causal.Modeling | The [five regressions](../samples/Tutoring/README.md) of the tutoring table, a prediction from given coefficients, a formula from the graph check, and data that cannot support a comparison, in C# |
| Modeling.FSharp.Tests | Causal.Modeling | The same five regressions, a rejected formula, a formula from the graph check, and a prediction for the 200 students of the study from given coefficients, in F# |
| Regression.Tests | Causal.Regression | The logistic and Gaussian estimates with their intervals, and a fit that fails, in C# |
| Regression.FSharp.Tests | Causal.Regression | The same estimates, and a model that leaves out prior attainment, in F# |
| Bayesian.Tests | Causal.Bayesian | The posterior of the same comparison, its paired draws, a report on an unverified predictor and a canceled call in C# |
| Bayesian.FSharp.Tests | Causal.Bayesian | The same posterior and report in F# |
| Diagram.FSharp.Tests | Causal.Plot | The [diagram sample](../samples/Diagram/README.md), its summaries and a plot of rows from outside the library |
| Effects.Tests | Causal.Regression, Causal.Bayesian and Causal.Plot | [Both estimates](../samples/Effects/README.md) in one figure, beside the graph that justifies the adjustment |

## What the graphs show

The packages depend on each other in one direction. Causal needs only Content. Modeling adds the formulas, and each of
the three adapters adds one library to Modeling. Causal.Plot also uses the two Drawing packages directly.

- **Graph.Tests** resolves Causal and Content and nothing else. A program can check a graph without a data frame, a
  fitter or a drawing library.
- **Diagram.FSharp.Tests** resolves neither Regression nor Bayesian. A diagram or an estimate from another program needs
  no fitter.
- **The Regression and Bayesian consumers** resolve no drawing library, and neither resolves the other.

## The expected values

Each limit was set before the consumers first ran. They are the limits of the unit tests, which also hold the
independent calculations.

| Values | Source | Largest difference |
| --- | --- | --- |
| Separation and adjustment sets | [DAGitty](../test/Axiotypic.Causal.Tests/ReferenceValues/README.md) | None |
| Probabilities, their difference, its standard error and its interval | [Fractions](../test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md) from the 200 counts, which `glm` in R confirms | 1e-12 |
| Mean scores, their difference, its standard error and its interval | [Group means](../test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md#gaussian-scores) and `lm` in R | 1e-10 |
| Posterior means of the difference and of its square | [Numerical integration](../test/Axiotypic.Causal.Bayesian.Tests/ReferenceValues/README.md) | 3.48 combined standard errors |

The second command publishes every consumer as ordinary, trimmed and Native AOT programs, and all three must print the
same text. The third publishes seven of them for the browser. The regression programs print each value to six decimals.
The Bayesian programs print no draws, because the last bits of a sum can change the path of the sampler. They check the
draws in every form and print only what must be the same.

The sampler uses seed 8128, with four chains of 1,000 draws after a warm-up of 500. There must be no divergence and no
trajectory at the depth limit, and R-hat must be at most 1.01. The two comparisons share a nominal false alarm
probability of at most 0.001. If a check fails, look for the cause. Another seed would hide it.

Every consumer below Modeling.Tests in the table, except Diagram.FSharp.Tests, compiles the
[C#](../samples/TutoringStudy.cs) or [F#](../samples/TutoringStudy.fs) file that the samples use. The package checks
reject project references, but these files are source code.

## What the checks leave out

- **An API comparison.** The baseline release has none of these packages, so the checks print a warning and skip it.
  Advance the baseline after the first release that has them.
- **Sampling in the browser.** The three programs that draw samples are not in `browserConsumers`. They give the same
  output there, but each takes about four minutes in Node.js, against two seconds as an ordinary program. The
  checks stop a program after five minutes. To check one there, add it to `browserConsumers` and run `check-browser`.
- **Most of Statistics.Bayesian.** Its own [checks](../../bayesian/eng/README.md#what-the-checks-leave-out) cover only
  ordinary programs. These consumers sample one logistic model in the other forms, so they say nothing about other
  models there.
- **The images.** The programs check the titles, descriptions and hidden arrows. The unit tests check the geometry.

To change the contract, follow [maintain a contract](../../eng/packages/README.md#maintain-a-contract).
