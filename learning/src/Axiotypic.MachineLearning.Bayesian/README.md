# How uncertain is each contribution?

For a 12-year-old in group B, how much does group contribute to the predicted chance of success? In the
[age and group example][example], the answer depends on the model's coefficients. In one run, the contribution
was positive in 71.8% of posterior draws and zero or negative in the other 28.2%.

A joint draw gives one set of coefficients consistent with the data, model and prior. `PosteriorShap.Exact` uses that
same set for every subset of inputs. It changes original values and calls the fitted schema to rebuild centered age,
group indicators and their products. Each draw gives a starting probability, a prediction and two contributions.

## Fit and explain the same model in C# and F#

[Run the PosteriorShap sample](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/README.md)
to see the estimates and sampling diagnostics.

Reference the draft `Axiotypic.MachineLearning.Bayesian` project. The nine rows record successes out of ten
trials. We fit a separate age slope for each group and explain the probability of success in one trial.
The prior assigns independent normal distributions with mean zero and standard deviation two to the
six coefficients. The prior sets the range of values the model favors before it sees the data.
Changing the prior can change both the mean contribution and its uncertainty.

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.MachineLearning.Modeling;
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
var result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, FormulaShapOutput.Probability);
for (var i = 0; i < result.InputNames.Length; i++)
{
    var s = result.SummarizeContribution(0, i, 0.95);
    Console.WriteLine($"{result.InputNames[i]} {100 * s.Mean:F2} ({100 * s.Lower:F2} to {100 * s.Upper:F2})");
}
```

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.MachineLearning.Modeling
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
let result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, FormulaShapOutput.Probability)
for i in 0 .. result.InputNames.Length - 1 do
    let s = result.SummarizeContribution(0, i, 0.95)
    printfn "%s %.2f (%.2f to %.2f)" result.InputNames[i] (100. * s.Mean) (100. * s.Lower) (100. * s.Upper)
```

## Interpret the results

Both programs gave these results in one run. Values are in percentage points.

| Input | Mean contribution | Central 95% credible interval |
| --- | ---: | ---: |
| Age | +18.25 | +3.28 to +31.03 |
| Group | +4.13 | −11.50 to +18.13 |

The average starting probability was 46.87%. Adding both mean contributions gives the average predicted
probability of 69.24%, up to rounding. Group could increase or decrease the prediction. The endpoints of
the two intervals can come from different draws, so adding them does not give an interval for the prediction.
Use `SummarizePrediction` for that interval and `SummarizeBaseValue` for the starting value.

The reference defines the comparison. Here, the starting value gives equal weight to all nine rows.
With only the three rows in B as the reference, group never changes. Its contribution is then zero
in every draw. For a fixed reference, averaging each contribution across draws gives the explanation
of the average prediction. For a nonlinear model, using the average coefficients can give a different answer.

The intervals describe uncertainty about the expected response due to uncertainty in the coefficients.
They exclude the random variation of future observations. Exact enumeration introduces no error from
sampling input orders. A finite set of posterior draws still gives an estimate. Check the sampler for
divergences and compare chains. Correlated draws can carry less information than the same number of
independent draws. Inspect effective sample sizes, especially in the tails for interval endpoints.

## Draws, weights and intervals

- `Exact` takes the name of a coefficient block declared with the **same schema instance** as the specification.
  Rebuilding the formula creates a different schema. The block must describe the entire fixed-effect predictor
  apart from the known offset.
- `ExactFromCoefficients` accepts a tensor indexed by chain, draw and design column. Supply coefficients in
  the fitted schema's column order. Weights must be finite and nonnegative, with at least one positive weight.
  The method normalizes them across all chains. Without weights, each draw counts equally. Only draws with
  zero weight may have nonfinite coefficients. Such a draw keeps its position with NaN results. Finite draws
  still get predictions even when their weight is zero.
- `Weights` preserves chain and draw order. `BaseValues` and `Predictions` add a query axis.
  `Values[chain, draw, row, input]` gives the contribution named by `InputNames[input]`. For the fraction
  of posterior weight above zero, read `result.SummarizeContribution(row, input).ProbabilityPositive`.
- For a level strictly between 0 and 1, `QuantileMethod.InvertedCdf` takes the first sorted value whose cumulative
  weight reaches each endpoint probability. It allows one unit in the last place for rounded weights. At the default
  level of 0.95, the lower probability rounds slightly above 0.025. With 1,000 equal weights the lower endpoint is
  the 26th value. If the upper probability rounds to one, the interval includes the largest value with positive
  weight. Summaries ignore zero weights.

## Choose the inputs and limits

- Both frames need at least one row. Match the original input names and types. Column order can differ.
  Keep the frames, tensors and measurement arrays unchanged until the call returns. The result owns its data.
- Use the [formula output scales](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain).
  Supply the same kind of offset as in training, with fresh values for each query. The query's offset,
  exposure and trial count apply to all its comparisons. Rates use one unit of exposure, so queries share
  a reference mean within each draw even when their exposures differ.
- Exact enumeration supports at most 30 original inputs. Each extra input doubles the number of subsets.
  `ShapLimits` bounds batch rows and draws, total scores and array storage for results and working buffers.
  The defaults are 256 per batch, ten million scores and 64 MiB. Budget for every draw, including those
  with zero weight. With multiple reference rows and at least one input, each draw in a batch needs 16 bytes per
  subset for the mean and its rounding remainder. A single reference row needs 8 bytes per subset.
- Use the cancellation token to stop the calculation. This adapter ignores `ShapLimits.Progress`.

[example]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#formulas-and-posterior-draws
