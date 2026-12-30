# How much might tutoring change the chance of passing?

Would more students pass if everyone received tutoring than if nobody did? Use the same
[200 students](../TutoringEffect/README.md) for both predictions. The graph assumes that prior attainment
accounts for the common causes of tutoring and passing. The model lets the effect vary with prior attainment.

## Run the sample

Run [BayesianTutoring.cs](BayesianTutoring.cs) or [BayesianTutoring.fsx](BayesianTutoring.fsx) from the
repository root with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file causal/samples/BayesianTutoring/BayesianTutoring.cs -c Release --
dotnet fsi causal/samples/BayesianTutoring/BayesianTutoring.fsx
```

## Read the estimates

The model gives each logistic regression coefficient an independent normal prior with mean 0 and standard
deviation 2. For each draw of the coefficients, the program predicts each student's chance of passing with
and without tutoring. It averages each set of predictions over the class. For the difference it averages
the changes in each student's probability, with tutoring minus without. Read the difference from its own
row. Subtracting the rounded probabilities in the table can give a different last digit.

For just the estimates and the interval of the difference, write `page.Write(result)` in C# or `page.Write result`
in F#. If sampling did not run, the same call explains why. The sample prints a posterior summary for each of the
three quantities, then checks sampling across the whole fit, including the coefficients.

Expect pass rates near 47% without tutoring and 60% with tutoring. The
[independent calculation](../../test/Axiotypic.Causal.Bayesian.Tests/ReferenceValues/README.md) gives a mean increase
of 12.8 percentage points. The sample uses random draws, so its estimate can vary. The central 95% credible interval
includes zero. Under this model and prior, the data leave room for a small decrease as well as an increase.

The posterior standard deviation (`sd`) measures how much the difference varies across draws. The Monte Carlo
standard error (`mcse`) measures how precisely the draws estimate its mean. More draws can reduce that error even
when the uncertainty about the effect stays the same.

## Check the draws

Each of four chains takes 500 warmup steps and keeps 1,000 draws. The seed is 8128. Rounding can change
the draws across processors. Check the following before you interpret the estimates.

- Rank R-hat compares variation within and between chains. Look for a value close to 1 and at most 1.01.
- Effective sample size (ESS) accounts for dependence between draws. The sampling checks require at least 400
  effective draws for the center of the distribution (`ess bulk`) and 400 for the tails (`ess tail`).
- A divergence or a hit on the depth limit can signal problems with sampling. Look for zero of each.

The program reports R-hat and ESS for both averages and the difference. It also reports whether the whole fit passed the
[sampling checks](../../../bayesian/src/Axiotypic.Statistics.Bayesian/SamplingCheckOptions.cs).
The [Effects sample](../Effects/README.md) plots this estimate alongside the regression estimate.
