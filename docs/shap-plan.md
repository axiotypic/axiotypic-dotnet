# Explaining fitted predictions with SHAP

Why does a model predict a 70% chance of success for one person when it predicts 47% on average? SHAP (Shapley
additive explanations) divides the difference among the inputs to the model. Each input gets a signed contribution,
called its Shapley value. The contributions and the starting value add up to the prediction.

We propose a managed .NET package, `Axiotypic.Learning.Explainability`, for tabular data. The caller supplies a
fitted model, a set of reference rows and one or more rows to explain. No step needs to fit the model again. The
[original paper][paper] and the [SHAP project][shap] describe the method. The
[Learning stream](https://github.com/axiotypic/axiotypic-dotnet/issues/36) tracks the work.

## A prediction we can check by hand

The [logistic regression example][example] fits a separate intercept and age slope for each of three groups. Each
group has one row at each of ages 8, 10 and 12. Use all nine rows as the reference, with equal weight. Explain the
probability of success on one trial at age 12 in group B.

Start with a copy of the nine rows. Replace one or both columns with the values for the person of interest, then
average the nine predicted probabilities. Every combination occurs in the data, so we can calculate all four means
from the [fitted probabilities from R][r-values] under `binomial`.

| Values taken from the person | Predictions to average | Mean probability |
| --- | --- | ---: |
| Neither | All nine rows | 46.6667% |
| Age | The three groups at age 12 | 63.2341% |
| Group | The three ages in B | 50.0000% |
| Both | Age 12 in B | 70.0000% |

If we replace age first, it adds 16.5674 percentage points. If we replace it after group, it adds 20 points. Give the
two orders equal weight. Age gets **18.28 points** and group gets **5.05 points**. With the rounded starting value,
46.67 + 18.28 + 5.05 = 70.00. The order matters because the model lets the age slope depend on group and converts
log odds to a probability.

Replace age and group **before** calling [`fit.Schema.Transform`][transform]. It rebuilds the indicators and
interactions together. Separate replacements could put a person in two groups at once. A change of coding that
preserves all four means must also preserve the contributions.

## What the reference means

For a set of inputs S, let `v(S)` be the mean prediction after we copy those inputs from the row we want to explain
into each reference row. All other values stay together in their original row. The starting value is `v(empty)`.
With every input present, we recover the prediction for the row. For each possible order of the inputs, record the
change as each one enters. Its Shapley value is its average change over the orders.

This rule is often called [interventional SHAP][linear]. It preserves relationships among the remaining values but
can break their relationships with the values we copy. For example, we might combine a child's height with an
adult's weight. Let callers keep related columns together as one input. A group enters in one step and receives one
contribution. Summing separate contributions after the calculation can give a different answer.

Ask the caller to choose the reference population. For a comparison with training data in cross-validation, use only
the training rows of that fold and its fitted pipeline. A comparison with other members of group B would answer a
different question. Group would then contribute zero for this person. Record the choice alongside the analysis.

Conditional SHAP would average over the distribution of the remaining inputs given the ones we know. We would need
to estimate that distribution and check it. Leave this for a separate proposal. Neither calculation by itself
establishes [cause and effect][causality].

## What callers choose and get back

The following calls illustrate the proposed API. Both languages use the same library. Here `model` is a fitted
regressor, `reference` holds the comparison rows and `rows` holds the rows to explain.

```csharp
var exact = Shap.Exact(model, reference, rows);
var sampled = Shap.Permutation(model, reference, rows, pairs: 128, seed: 42);
double first = exact.Values[0, 0];
```

```fsharp
let exact = Shap.Exact(model, reference, rows)
let sampled = Shap.Permutation(model, reference, rows, pairs = 128, seed = 42UL)
let first = exact.Values[0, 0]
```

Start with dense matrices of doubles. Require a nonempty reference of the right width. By default each column is
one input. If callers supply groups, require a partition of the columns with no overlaps, gaps or empty groups.
Respect the model's rules for missing values. In a tree, a missing value can select a branch. Never use a missing
value to stand for an input we left out.

| Fitted model | Output to explain |
| --- | --- |
| [Regressor][regressor], including a pipeline, regression tree or Gaussian process | The number returned by `PredictInto`. For a Gaussian process this is the predictive mean. |
| [Binary classifier][classifier] | Require a choice of probability or log odds. Identify the positive label. A decision threshold plays no part. |
| Regression with a formula | Choose the mean response or the linear predictor. For binomial data distinguish probability per trial from expected successes. For Poisson data state the exposure. |
| Bayesian regression | Explain the expected response for each joint draw of the parameters. |

Average on the chosen scale throughout. The mean of the log odds can differ from the log odds of the mean
probability. To report percentage points, explain probabilities and multiply contributions by 100. Reject a
nonfinite output, including infinite log odds, and identify the failed prediction.

Return the starting value, predictions in row order and a matrix of contributions with one column per input or
group. Keep the input names or indices, output scale, method, reference size and number of evaluations with the
result. For sampling include the seed, number of pairs and standard errors. A fixed offset or exposure can differ
by query. Hold it fixed across that query's comparisons and return a starting value per row when needed. Borrow
the input matrices for the call and retain no reference rows in the result.

## Three ways to calculate the same values

### Exact enumeration

Use [every subset][exact] for small problems. Compute each `v(S)` once. For an input missing from S, subtract
`v(S)` from the value with that input added. Among the sets of a given size, average those differences equally.
Then average over the possible sizes, from zero to one less than the number of inputs. This gives the same weight
to every order without having to list them all.

With p inputs and b reference rows, a direct calculation scores up to `b × 2^p` rows per query. With 100 reference
rows, 10 inputs cost up to 102,400 predictions and 20 cost up to 104,857,600. Check the work and storage limits
before allocating or scoring. Fail with the required size when the request exceeds a limit. Let the caller choose
whether to sample. Batch predictions in bounded buffers and check cancellation between batches.

### Linear models

For an additive linear predictor, input j contributes its slope times the difference between its value and its
reference mean. Compute the means once. Each further explanation takes work proportional to the number of columns.
Sum within groups. An intercept contributes to the starting value. Use the fitted model to compute that value
accurately even when the columns have large means.

Use this shortcut for least squares, ridge and logistic log odds. With a fitted standardizer, transform both sets of
rows with the stored centers and scales before applying the slopes. Use the general method for probabilities,
Poisson mean counts and interactions between inputs. A coefficient on an interaction alone cannot tell us how to
divide its contribution between age and group.

### Sampled orders

Draw a [random order and its reverse][permutation]. Average the two contributions for each input, then repeat with
independent orders. Each completed pair accounts for the whole difference. This property alone cannot tell us how
close an individual contribution is to its exact value.

For each input, divide the sample standard deviation of its pair averages by the square root of the number of
pairs. Report this standard error as unavailable for one pair. It measures error from sampling orders with this
fixed reference. Use the [Learning random streams][streams] so changing worker count leaves the orders unchanged.
With k pairs, the work grows in proportion to `k × b × p`. Never sample reference rows without the caller's consent.

For example, take the product of three inputs. Use (0, 0, 0) as the only reference row and explain (1, 1, 1). The
product stays at zero until the last input enters. Each input comes last in two of the six orders, so its exact
contribution is 1/3. One order and its reverse give 1/2 to each end and zero to the middle input. The sum is right
even though every contribution is wrong.

## Formulas and posterior draws

Keep the subset calculation independent of how a model makes predictions. A dense adapter builds batches for
Learning. A formula adapter builds batches of original rows and applies the fitted schema. Put the latter in the
proposed [Learning integration projects][integration] so that Numerics and Bayesian stay independent of Learning.

Use [expected responses][bayes] with the same parameter draw for every subset. For a binomial probability use one
trial. Preserve the chain, draw index and any posterior weight. Compute the starting value and contributions within
each draw. With a fixed reference, the mean of the exact contributions equals the contribution to the posterior
mean prediction. Interval endpoints need not add up.

A trial used the nine rows above with the default group coding, age centered at 10 and independent normal priors
with mean 0 and standard deviation 2 on all six coefficients. Four chains with seed 42, 500 warmup steps and 1,000
retained draws each gave these results. The intervals run from the 2.5th to the 97.5th percentile of the draws.

| Input | Mean contribution in percentage points | Middle 95% of posterior draws |
| --- | ---: | ---: |
| Age | +18.25 | +3.28 to +31.03 |
| Group | +4.13 | −11.50 to +18.13 |

The group contribution could have either sign. These intervals describe uncertainty about the fitted parameters
under the stated model and priors. They exclude future observation noise. The trial used both orders for every draw,
so there was no error from sampling orders. Use fixed draws with independently calculated answers to test the
implementation. A run of the sampler cannot serve as its own reference.

Start with fixed effects. For a hierarchical fit, first decide whether the comparison holds a fitted group fixed,
averages over groups or predicts a new group. Each choice changes the prediction to explain.

## Implementation and checks

| Part | What to build | Check |
| --- | --- | --- |
| Common calculation | Draft the result and limits with exact enumeration and the dense adapters. | Compare every contribution with a separate test that lists all orders for small examples. |
| Linear shortcut | Reuse the result for additive models and standardized pipelines. | Agree with enumeration on the same scale, including columns with large means and constant columns. |
| Sampling | Add paired orders, repeatable random streams and standard errors. | Check a three-way interaction with known pair averages and repeat with different worker counts. |
| Named inputs | Rebuild formula rows with the fitted schema. | Reproduce the four means above and repeat with sum coding. |
| Posterior draws | Reuse the named inputs for Bayesian regression. | Reconstruct each draw and compare weighted means in both orders of calculation. |
| Package | Measure time and memory, document limits and exercise the [package checks][package]. | Separate C# and F# consumers reproduce the examples after trimming and Native AOT compilation. |

The first SHAP package needs the common calculation, linear shortcut and sampling. Develop the formula and
Bayesian adapters alongside it. Keep `IsPackable` false until each project's own consumer checks pass. Set numerical
tolerances from the [precision of each reference][validation] before comparing results. For an external check, use
a pinned Python SHAP environment with [all the reference rows][masker], the same groups and the same output scale.
Commit the inputs, generator and expected values. The .NET build and tests must run without Python.

### Later work

- **Trees.** The [comparison on single and boosted trees](../learning/benchmarks/TreeShap.md) supports an
  opt-in [TreeSHAP][tree] method for repeated explanations. Keep the same explicit reference and prediction scale.
  Reuse the [saved splits and leaves][nodes]. Training frequencies would answer a different question. Bound the
  traversal and check repeated splits, missing values and loaded models against enumeration. Keep the general
  library independent of Trees.
- **Figures.** Use Plot in a separate adapter. Show how the starting value reaches one prediction in a waterfall
  plot. For a set of rows, show the spread of signed contributions and rank inputs by mean absolute contribution.
  Label the population and scale. A ranking can hide differences in direction between rows.

[paper]: https://proceedings.neurips.cc/paper/2017/hash/8a20a8621978632d76c43dfd28b67767-Abstract.html
[shap]: https://github.com/shap/shap
[example]: ../numerics/src/Axiotypic.Numerics.Regression/README.md#fit-logistic-regression
[r-values]: ../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/linear_models.json
[transform]: ../numerics/src/Axiotypic.Numerics.Regression/README.md#predict-on-new-rows
[linear]: https://shap.readthedocs.io/en/latest/generated/shap.LinearExplainer.html
[causality]: causal-modeling.md
[regressor]: ../learning/src/Axiotypic.Learning/IRegressionModel.cs
[classifier]: ../learning/src/Axiotypic.Learning/IBinaryClassificationModel.cs
[exact]: https://shap.readthedocs.io/en/latest/generated/shap.ExactExplainer.html
[permutation]: https://shap.readthedocs.io/en/latest/generated/shap.PermutationExplainer.html
[streams]: machine-learning-execution.md#random-streams
[integration]: machine-learning-execution.md#dependency-direction
[bayes]: ../bayesian/src/Axiotypic.Bayesian/README.md#predict-at-new-rows
[package]: ../learning/eng/README.md
[validation]: numerical-validation.md#rules-for-every-reference
[masker]: https://shap.readthedocs.io/en/latest/generated/shap.maskers.Independent.html
[tree]: https://shap.readthedocs.io/en/latest/generated/shap.TreeExplainer.html
[nodes]: ../learning/src/Axiotypic.Learning.Trees/BoostedTreesRegressionModel.cs
