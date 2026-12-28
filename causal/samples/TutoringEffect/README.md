# How much does tutoring change the chance of passing?

In this invented class, 48 of the 100 students who received tutoring passed. Of the 100 students who received
no tutoring, 60 passed. Yet within each level of prior attainment, the pass rate was higher with tutoring.

| Prior attainment | Without tutoring | With tutoring |
| --- | ---: | ---: |
| Lower | 4 of 20 (20%) | 32 of 80 (40%) |
| Higher | 56 of 80 (70%) | 16 of 20 (80%) |

Most students who received tutoring started with lower attainment. To compare like with like, estimate the
pass rate for the same 200 students twice, once if none received tutoring and once if everyone did.

## Run the sample

Run [TutoringEffect.cs](TutoringEffect.cs) or [TutoringEffect.fsx](TutoringEffect.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file causal/samples/TutoringEffect/TutoringEffect.cs -c Release --
dotnet fsi causal/samples/TutoringEffect/TutoringEffect.fsx
```

The [C#](../TutoringStudy.cs) and [F#](../TutoringStudy.fs) helpers define the study. The
[BayesianTutoring](../BayesianTutoring/README.md) and [Effects](../Effects/README.md) samples use the
same data, graph and comparison.

## Check the result

```text
ControlProbability 0.45
TreatedProbability 0.60
ProbabilityDifference 0.15
Standard error 0.0735272
95% confidence interval [0.0058893, 0.2941107]
```

The logistic regression lets the effect of tutoring vary with prior attainment. Each attainment group has
100 students, so each contributes half of the average. Without tutoring the average is (20% + 70%) / 2 = 45%.
With tutoring it is (40% + 80%) / 2 = 60%. The estimated increase is **15 percentage points**.

The [graph](../Diagram/README.md) assumes that prior attainment accounts for the common causes of tutoring
and passing. That assumption matters for interpreting the difference as an effect of tutoring. The confidence
interval assumes independent students and fixed group weights. It describes uncertainty in the difference.
See the [independent calculations](../../test/Axiotypic.Causal.Regression.Tests/ReferenceValues/README.md)
for the standard error and the [Tutoring sample](../Tutoring/README.md) for checks on the choice of predictors.
