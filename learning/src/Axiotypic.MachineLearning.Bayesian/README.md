# Axiotypic.MachineLearning.Bayesian

How much does an input contribute to a prediction, and how sure are we about its direction? In Bayesian regression,
a **posterior draw** is one set of coefficient values sampled after taking account of the data and prior assumptions.
Different draws can give different answers, even for the same person.

Consider a 12-year-old in group B. In [one run][sample], the model predicted a 69.24% chance of success
on average. Group membership made a positive contribution in 71.8% of the draws. The first percentage
describes the outcome. The second tells us how often the contribution pointed upward.

Install the package in a C# or F# project. Version 0.25.0 and earlier do not include it.

```shell
dotnet add package Axiotypic.MachineLearning.Bayesian
```

It brings in the inference library and the explanations of a formula, but no plotting package. Give every
Axiotypic package in a program the same version. For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser].
Sampling is slow there. A test program that samples the example below took about 35 seconds in Node.js, against one
second as an ordinary program.

Choose a method based on how you store the draws. Both require fixed effects, where the same coefficients apply to every
row within a draw.

- Use [`PosteriorShap.Exact`](#fit-and-explain-the-same-model-in-c-and-f) with a named block of coefficients
  from a Bayesian model.
- Use [`PosteriorShap.ExactFromCoefficients`](#check-the-arithmetic-with-two-weighted-draws) if you have
  an array of draws. Start here to check the arithmetic without running a sampler.

## Using the library from F#

Reference the same project from your F# application and `open Axiotypic.MachineLearning.Bayesian`. To try
the fitted model in F# Interactive, run `dotnet fsi learning/samples/PosteriorShap/PosteriorShap.fsx` from the
repository root. The [script][script] builds and loads the local libraries. The [sample guide][paired] shows
how to compare the contributions of age and group within each draw.

## How a prediction is divided among inputs

SHAP stands for Shapley additive explanations. It compares a query (the row you want to explain) with a
reference group you choose. In the [age and group example][example], take one draw and keep its coefficients fixed.

1. Average the predicted probabilities for all nine reference rows. This is the starting value.
2. Replace every reference age with 12, keeping each row's group. The change in the average is the
   contribution of age when it enters first.
3. Try the other order. Set all groups to B first, then change the ages to 12. Measure the change due to
   age in this second step.
4. Average the two changes due to age. This is its **Shapley value**. Do the same for group.

For example, suppose one draw gives the following averages. Both orders start at 30% and end at 70%.

| Order | After the first change | Age adds | Group adds |
| --- | ---: | ---: | ---: |
| Age, then group | 50% | 50 − 30 = 20 points | 70 − 50 = 20 points |
| Group, then age | 40% | 70 − 40 = 30 points | 40 − 30 = 10 points |

Age contributes an average of 25 percentage points and group contributes 15. Together they account for the full
difference of 40 percentage points. Repeat this calculation for each draw to see how the contributions vary.

With more inputs the same idea applies to all possible orders. The code visits every subset of original inputs. It takes
the remaining inputs together from each reference row and rebuilds the formula's derived columns. A group can have
several indicator columns and interactions but still gets one contribution. Replacing inputs can create combinations
absent from the training data. Check that these comparisons make sense for your question. They explain the model and do
not establish causation. For background, see [Lundberg and Lee on SHAP](https://arxiv.org/abs/1705.07874).

## Fit and explain the same model in C# and F#

[Run the PosteriorShap sample][sample] to see the estimates and sampling diagnostics.

Each of the nine rows gives a count of successes in ten trials. We explain the chance of success on **one trial**. For
probability p, the log odds are `ln(p / (1 − p))`. The formula centers age at the training mean (10) and uses group A as
the comparison category. The intercept gives the log odds of success in A at age 10. The age coefficient gives the
change in log odds per year in A. The other four coefficients give the differences in intercept and slope for B and C
relative to A. Each coefficient has an independent normal prior with mean zero and standard deviation two.

`Bind` records how the formula turns the input columns into numbers. Keep that same bound specification for declaring
the coefficient block, fitting and explaining. Here the sampler runs four chains (sequences of draws), each with 500
warmup steps followed by 1,000 retained draws. Each draw keeps its six coefficients together. Mixing the intercept from
one draw with the slope from another can lose a relationship the model learned from the data.

```csharp
using System;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

ReadOnlyDataFrame reference =
[
    ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
    ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
];
var age = Formula.Continuous<double>("age", Center.Mean);
var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference);
var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 2));
model.Observe("hits", spec, beta);
var posterior = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });

ReadOnlyDataFrame query =
[
    ReadOnlySeries.Create(["B"], name: "group"),
    ReadOnlySeries.Create([12d], name: "age"),
];
var result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability);
var baseline = result.SummarizeBaseValue(row: 0);
var prediction = result.SummarizePrediction(row: 0);
Console.WriteLine($"Reference mean {baseline.Mean:P2}");
Console.WriteLine($"Prediction {prediction.Mean:P2} (95% interval {prediction.Lower:P2} to {prediction.Upper:P2})");
for (var i = 0; i < result.InputNames.Length; i++)
{
    var s = result.SummarizeContribution(0, i, 0.95);
    Console.WriteLine($"{result.InputNames[i]} {100 * s.Mean:F2} ({100 * s.Lower:F2} to {100 * s.Upper:F2})");
    Console.WriteLine($"Positive in {s.ProbabilityPositive:P1} of draws");
}
Console.WriteLine(result); // Rank the inputs by magnitude.
```

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

let reference = DataFrame()
reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
let age = Formula.Continuous<float>("age", Center.Mean)
let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
let model = Model()
let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 2.))
model.Observe("hits", spec, beta)
let posterior = model.Sample(NutsOptions(42UL, Chains = 4, Warmup = 500, Draws = 1000))

let query = DataFrame()
query.Add(Series.Create([| "B" |], name = "group"))
query.Add(Series.Create([| 12. |], name = "age"))
let result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability)
let baseline = result.SummarizeBaseValue(0)
let prediction = result.SummarizePrediction(0)
printfn "Reference mean %.2f%%" (100. * baseline.Mean)
printfn "Prediction %.2f%% (95%% interval %.2f%% to %.2f%%)"
    (100. * prediction.Mean) (100. * prediction.Lower) (100. * prediction.Upper)
for i in 0 .. result.InputNames.Length - 1 do
    let s = result.SummarizeContribution(0, i, 0.95)
    printfn "%s %.2f (%.2f to %.2f)" result.InputNames[i] (100. * s.Mean) (100. * s.Lower) (100. * s.Upper)
    printfn "Positive in %.1f%% of draws" (100. * s.ProbabilityPositive)

printfn "%O" result // Rank the inputs by magnitude.
```

## Interpret the results

The signed contributions in one run are shown in percentage points. The draws can vary across processors.
A contribution of 0.04 on the probability scale adds four percentage points.

| Input | Mean contribution | Central 95% credible interval | Positive draws |
| --- | ---: | ---: | ---: |
| Age | +18.25 | +3.28 to +31.03 | 99.2% |
| Group | +4.13 | −11.50 to +18.13 | 71.8% |

The average starting probability was 46.87%. Adding both mean contributions gives the average predicted probability of
69.24%, up to rounding. The interval for group includes both negative and positive values. The endpoints of the two
intervals can come from different draws, so adding them does not give an interval for the prediction. In this run,
`SummarizePrediction` gave a central 95% interval of 41.90% to 90.05% for the probability of success.
`SummarizeBaseValue` describes the uncertainty in the starting value.

`ProbabilityPositive` depends on what you summarize. For group, it estimates the probability that the contribution is
strictly above zero. An exact zero counts toward the total weight only. For the prediction, it measures how often the
predicted probability exceeds zero. Use `prediction.Mean` for the estimated chance of success.

The reference group defines the comparison. Here the starting value gives equal weight to all nine rows,
including A, B and C. If the reference contains only rows in B, group already matches the query and contributes
zero in every draw. Choosing A as the comparison category in the formula does not set the SHAP reference group.

The printed table answers a different question. For each input, `ToContent` and `ToString` take the **absolute**
contribution at each query, average those magnitudes within each draw, then summarize the draws. This ranking
shows size. Read `SummarizeContribution` for the direction at one query. `ContentOptions.MaxRows` limits the
number of inputs displayed.

The credible intervals describe uncertainty in the chosen model output due to uncertainty in the coefficients.
They exclude random variation in future observations. Exact enumeration removes the need to sample input
orders. A finite set of posterior draws still gives an estimate. Check for divergences and compare chains.
Correlated draws can carry less information than independent ones. The [sample][sample] shows how to check
effective sample sizes, including those in the tails that determine interval endpoints.

## Check the arithmetic with two weighted draws

Suppose a model predicts a mean along a straight line. Use reference inputs 0 and 2 and explain a query at 3.
With one input, the contribution is simply the prediction minus the starting value. These illustrative draws
are supplied directly, so this example needs no sampler.

| Line | Relative weight | Mean at the two reference inputs | Prediction at 3 | Contribution |
| --- | ---: | ---: | ---: | ---: |
| `4 − x` | 1 | (4 + 2) / 2 = 3 | 1 | −2 |
| `1 + 2x` | 3 | (1 + 5) / 2 = 3 | 7 | +4 |

The normalized weights are 1/4 and 3/4. The mean signed contribution is `(−2 + 3 × 4) / 4 = 2.5`, and
`ProbabilityPositive` is 0.75. The mean absolute contribution in the printed ranking is `(2 + 3 × 4) / 4 = 3.5`.
The starting value of 3 plus the signed mean of 2.5 gives the mean prediction of 5.5.

```csharp
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.Statistics.Modeling;

ReadOnlyDataFrame reference =
[
    ReadOnlySeries.Create([0d, 2], name: "x"),
    ReadOnlySeries.Create([1d, 5], name: "y"),
];
ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], name: "x")];
var x = Formula.Continuous<double>("x");
var spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(reference);

// One chain, two draws, two coefficients per draw (intercept, slope).
var beta = Tensor.Create<double>([4, -1, 1, 2], [1, 2, 2]);
var weights = Tensor.Create<double>([1, 3], [1, 2]);
var result = PosteriorShap.ExactFromCoefficients(
    spec, beta, reference, query, PredictionScale.Mean, weights);
var effect = result.SummarizeContribution(row: 0, input: 0, level: 0.5);
System.Console.WriteLine($"Mean {effect.Mean}, interval [{effect.Lower}, {effect.Upper}]");
System.Console.WriteLine(result.BaseValues[0, 1, 0] + result.Values[0, 1, 0, 0]); // Second draw, 3 + 4 = 7.
System.Console.WriteLine(result); // Mean absolute contribution of x is 3.5.
```

In F#, `[| 1n; 2n; 2n |]` gives the tensor dimensions as native integers. It describes one chain, two draws
and two coefficients per draw. To read a value, pass all its indices in a single `ReadOnlySpan<nativeint>`.
For example, `[| 0n; 1n; 0n; 0n |]` selects the first chain, second draw, first query and first input.

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics.Modeling

let reference = DataFrame()
reference.Add(Series.Create([| 0.; 2. |], name = "x"))
reference.Add(Series.Create([| 1.; 5. |], name = "y"))
let query = DataFrame()
query.Add(Series.Create([| 3. |], name = "x"))
let x = Formula.Continuous<float>("x")
let spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(reference)

let beta = Tensor.Create([| 4.; -1.; 1.; 2. |], ReadOnlySpan<nativeint>([| 1n; 2n; 2n |]))
let weights = Tensor.Create([| 1.; 3. |], ReadOnlySpan<nativeint>([| 1n; 2n |]))
let result = PosteriorShap.ExactFromCoefficients(spec, beta, reference, query, PredictionScale.Mean, weights)
let effect = result.SummarizeContribution(0, 0, level = 0.5)
printfn "Mean %g, interval [%g, %g]" effect.Mean effect.Lower effect.Upper
let start = result.BaseValues[ReadOnlySpan<nativeint>([| 0n; 1n; 0n |])]
let change = result.Values[ReadOnlySpan<nativeint>([| 0n; 1n; 0n; 0n |])]
printfn "%g" (start + change) // Second draw, 3 + 4 = 7.
printfn "%O" result // Mean absolute contribution of x is 3.5.
```

The central 50% interval runs from the 25th to the 75th percentile. The cumulative weight reaches 25%
at −2 and 100% at 4. So `effect.Lower` is −2 and `effect.Upper` is 4. With just two possible values, the
interval contains all the weight even though the requested level is 50%.

## Read individual draws and summaries

- `Exact` requires the same schema instance used to declare the coefficients. Rebinding the formula creates
  a different instance. The named block must contain the full fixed-effect predictor apart from any offset.
- `ExactFromCoefficients` expects a tensor indexed by chain, draw and design column in the bound formula's column order.
  Check that order before passing the tensor. Swapping two coefficients leaves the shape unchanged but can change every
  prediction. Optional weights have shape `[chains, draws]`. They must be finite and nonnegative, with at least one
  positive weight. The method normalizes them across all chains. By default, draws count equally.
- A draw supplied with weight zero may contain a nonfinite coefficient. It then keeps its position with
  `NaN` results. Draws with finite coefficients still get predictions, even with zero weight.
- `Weights[chain, draw]` gives the normalized draw weight. `BaseValues` and `Predictions` add a query index.
  `Values[chain, draw, row, input]` gives the signed contribution of `InputNames[input]`. All indices start
  at zero. Look up the input index in `InputNames`. It follows schema order even if the query columns differ.
- For a fixed reference group, averaging contributions over draws explains the average prediction.
  In a nonlinear model, using average coefficients can give a different answer.

For a level strictly between 0 and 1, summaries use `QuantileMethod.InvertedCdf`. Ignore zero weights, sort the values
and add their weights in order. Take the first value where the total reaches the requested probability. The calculation
allows one step to the next larger floating-point number for rounding. If the upper probability rounds to one,
the upper endpoint is the largest value with positive weight.

Rounding matters at a boundary. At the default level of 0.95, `(1 − level) / 2` is slightly above 0.025 in
double precision. With 1,000 equally weighted draws the lower endpoint is the 26th sorted value.

## Choose the inputs and limits

- Both frames need at least one row. Supply each original input once with its training name and type,
  no missing values and only categories the formula recognizes. Neither frame needs the response.
  Keep the frames, tensors and measurement arrays unchanged until the call returns. The result owns its data.
- A fixed offset adds a known amount to the linear predictor. Supply one finite value per query for a model
  with a fixed offset. A model with log exposure instead needs a positive, finite exposure per query, even
  for rates. Leave both arguments out for a model without an offset.
- For expected successes, supply one nonnegative trial count per query. Omit `trials` for all other scales.
  Each comparison uses the query's measurements. For example, at 20 trials a contribution of 0.04 on
  the probability scale becomes 0.8 expected successes. Rates always use one unit of exposure.
- Choose the [scale][scales] before averaging predictions. For example, the average of several
  probabilities can differ from the probability calculated from the average log odds.

| Response | Scale | Meaning |
| --- | --- | --- |
| Gaussian | `Mean` | Expected response |
| Binomial | `Probability` | Probability of success in one trial |
| Binomial | `ExpectedSuccesses` | Probability times the query's trial count |
| Poisson | `ExpectedCount` | Mean count at the query's offset or exposure, if any |
| Poisson with log exposure | `Rate` | Mean count per unit of exposure |
| All three | `LinearPredictor` | Gaussian mean, binomial log odds or log expected count, including any offset |

### Cost and cancellation

- Exact enumeration supports at most 30 original inputs. Each extra input doubles the number of subsets.
  `ShapLimits` bounds batch rows and draws, total scores and array storage for results and working buffers.
  The defaults are 256 per batch, ten million scores and 64 MiB. Budget for every draw, including those
  with zero weight. With multiple reference rows and at least one input, each draw in a batch needs 16 bytes per
  subset for the mean and its rounding remainder. A single reference row needs 8 bytes per subset.
- For the age and group example, each draw needs nine predictions for the starting value, nine for age
  alone, nine for group alone and one for the query. That gives `4 × 1,000 × 28 = 112,000` row predictions.
  Read `result.EvaluationCount` for the actual count. Several queries can share the starting value when
  there are no query measurements or the scale is `Rate`.
- The token lets you request cancellation between batches, draws and subsets. The call throws
  `OperationCanceledException` when it detects cancellation. Both methods ignore `ShapLimits.Progress`.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[example]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#formulas-and-posterior-draws
[script]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/PosteriorShap.fsx
[paired]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/README.md#compare-two-contributions-in-f
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/README.md
[scales]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain
