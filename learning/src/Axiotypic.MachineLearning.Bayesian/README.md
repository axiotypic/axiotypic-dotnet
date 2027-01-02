# Axiotypic.MachineLearning.Bayesian

How much does each input raise or lower a regression prediction compared with a group of reference rows?
How certain is the direction of that change? A Bayesian regression gives us many plausible sets of coefficients.
Each **posterior draw** is one such set, sampled after taking account of the data and our prior assumptions.
This library explains the prediction separately for each draw.

Consider a 12-year-old in group B. In [one run][sample], the model predicted a 69.24% chance of success
on average. Group membership made a positive contribution in 71.8% of the draws. The first percentage
estimates the chance of success on one trial. The second tells us how often the group contribution pointed
upward relative to the chosen reference group.

Install the package in a C# or F# project. Version 0.27.0 and earlier do not include it.

```shell
dotnet add package Axiotypic.MachineLearning.Bayesian
```

It brings in the inference library and the explanations of a formula, but no plotting package. Give every
Axiotypic package in a program the same version. For a .NET 11 browser app, [set `UseMonoRuntime` to `false`][browser].
Sampling is slow there. A test program that samples the example below took about 35 seconds in Node.js, against one
second as an ordinary program.

Choose a method based on how you store the draws. Both methods require fixed effects. Within a draw, the same set of
coefficients applies to every row. You can include categories and interactions, as in the example below. Models with
varying effects are unsupported.

- Use [`PosteriorShap.Exact`](#fit-and-explain-the-same-model-in-c-and-f) with a named block of coefficients
  from a Bayesian model.
- Use [`PosteriorShap.ExactFromCoefficients`](#check-the-arithmetic-with-two-weighted-draws) if you have
  an array of draws. Start here to check the arithmetic without running a sampler.

For [the same draws](#pass-the-same-draws-by-name-or-as-a-tensor), both methods give the same predictions and
contributions at each draw.

## Using the library from F#

For an F# application, install the same package and `open Axiotypic.MachineLearning.Bayesian`. C# and F# use the
same assembly and namespace. Run the F# blocks in the fitted example in order, then start a new program for the
example with supplied draws.

To try the fitted model in F# Interactive, run this command from the repository root.

```shell
dotnet fsi --use:learning/samples/PosteriorShap/PosteriorShap.fsx
```

The [script][script] builds and loads the local libraries, fits the model and leaves `result` at the prompt.
Follow the [sample guide][paired] to compare contributions or predictions using that fit. The examples below
build their own data frames in an application.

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

The two orders give different answers because the change due to age depends on the group. Averaging over orders
lets both inputs share that dependence. With more inputs, the method achieves the same average by evaluating
subsets of inputs. For each subset it takes the remaining inputs together from the same reference row and
rebuilds the formula's derived columns.

The result has one contribution per original input. A group can have several indicator columns and interactions
but still gets one contribution. Replacing inputs can create combinations absent from the training data.
Check that these comparisons make sense for your question. They explain the model and cannot establish causation.
For background, see [Lundberg and Lee on SHAP](https://arxiv.org/abs/1705.07874).

## Fit and explain the same model in C# and F#

[Run the PosteriorShap sample][sample] to see the estimates and sampling diagnostics.

Each of the nine rows gives a count of successes in ten trials. We explain the chance of success on **one trial**. For
probability p, the log odds are `ln(p / (1 − p))`. The formula centers age at the training mean (10) and uses group A as
the comparison category. The intercept gives the log odds of success in A at age 10. The age coefficient gives the
change in log odds per year in A. The other four coefficients give the differences in intercept and slope for B and C
relative to A. Each coefficient has an independent normal prior with mean zero and standard deviation two.

In the formula, `age * group` includes age, group and their interaction. For example, the coefficient for group B
is the difference in log odds between B and A at age 10. To predict for B at age 12 the model also uses the age
slope and the change in slope for B. The SHAP contribution for group measures a change in predicted probability
relative to the reference rows. You cannot read that change directly from the coefficient for B.

`Bind` records how the formula encodes inputs, including the age used for centering. Reuse that specification
when declaring the coefficient block, fitting and explaining. The sampler runs four chains (sequences of draws).
Each takes 500 warmup steps and keeps 1,000 draws. Keep all six coefficients of each draw together. Mixing an
intercept from one draw with a slope from another can lose a relationship the model learned from the data.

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
Console.WriteLine(posterior.CheckSampling());

ReadOnlyDataFrame query =
[
    ReadOnlySeries.Create(["B"], name: "group"),
    ReadOnlySeries.Create([12d], name: "age"),
];
var result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability);
var baseline = result.SummarizeBaseValue(row: 0);
var prediction = result.SummarizePrediction(row: 0);
Console.WriteLine($"Reference mean {baseline.Mean:P2}");
Console.WriteLine($"Prediction {prediction.Mean:P2} (central 95% interval {prediction.Lower:P2} to {prediction.Upper:P2})");
Console.WriteLine("Signed contributions and central 95% intervals in percentage points");
for (var i = 0; i < result.InputNames.Length; i++)
{
    var s = result.SummarizeContribution(0, i, 0.95);
    Console.WriteLine($"{result.InputNames[i]} {100 * s.Mean:F2} ({100 * s.Lower:F2} to {100 * s.Upper:F2})");
    Console.WriteLine($"Positive in {s.ProbabilityPositive:P1} of draws");
}
Console.WriteLine(result); // Rank the inputs by magnitude.
```

```fsharp
open System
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
printfn "%O" (posterior.CheckSampling())

let query = DataFrame()
query.Add(Series.Create([| "B" |], name = "group"))
query.Add(Series.Create([| 12. |], name = "age"))
let result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability)
let baseline = result.SummarizeBaseValue(0)
let prediction = result.SummarizePrediction(0)
printfn "Reference mean %.2f%%" (100. * baseline.Mean)
printfn "Prediction %.2f%% (central 95%% interval %.2f%% to %.2f%%)"
    (100. * prediction.Mean) (100. * prediction.Lower) (100. * prediction.Upper)
printfn "Signed contributions and central 95%% intervals in percentage points"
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
including A, B and C. The formula uses A to code the coefficients. You choose the SHAP reference rows separately.

The printed ranking answers a different question. For each input, `ToContent` and `ToString` take the **absolute**
contribution at each query, average those magnitudes within each draw, then summarize the draws. In the sample
run the signed mean for group was +4.13 percentage points. The mean magnitude was about 6.98 points because
decreases also count toward the size of a change. The ranking reports 0.0697819 on the probability scale.
Use `SummarizeContribution` for the direction at one query. `ContentOptions.MaxRows` limits the inputs displayed.

`SummarizeMeanAbsoluteContribution` returns the same summary for one input before it is rounded, on the scale in
`result.Scale`. The ranking always shows a central 95% interval. Pass another level to this method if you need one.

```csharp
var groupSize = result.SummarizeMeanAbsoluteContribution(result.InputNames.IndexOf("group"), level: 0.90);
Console.WriteLine($"Group changes the prediction by {100 * groupSize.Mean:F2} percentage points on average");
Console.WriteLine($"Central {groupSize.Level:P0} interval {100 * groupSize.Lower:F2} to {100 * groupSize.Upper:F2}");
```

```fsharp
let groupPosition = result.InputNames.ToArray() |> Array.findIndex ((=) "group")
let groupSize = result.SummarizeMeanAbsoluteContribution(groupPosition, level = 0.90)
printfn "Group changes the prediction by %.2f percentage points on average" (100. * groupSize.Mean)
printfn "Central %.0f%% interval %.2f to %.2f" (100. * groupSize.Level) (100. * groupSize.Lower) (100. * groupSize.Upper)
```

The credible intervals describe uncertainty in the chosen model output due to uncertainty in the coefficients.
They exclude random variation in future observations. Exact enumeration removes the need to sample input
orders. A finite set of posterior draws still gives an estimate. Check for divergences and compare chains.
Correlated draws can carry less information than independent ones. The [sample][sample] shows how to check
effective sample sizes, including those in the tails that determine interval endpoints.

### Compare contributions within each draw

Continue the fitted example in your language. How often does group add more than five percentage points?
How often does age add more than group? Use the **same chain, draw and query** for both contributions.
The separate intervals cannot tell you how often one exceeds the other.

```csharp
var ageIndex = result.InputNames.IndexOf("age");
var groupIndex = result.InputNames.IndexOf("group");
double aboveFivePoints = 0;
double ageLarger = 0;
double ageLargerMagnitude = 0;
for (var chain = 0; chain < result.Chains; chain++)
{
    for (var draw = 0; draw < result.Draws; draw++)
    {
        var weight = result.Weights[chain, draw];
        if (weight == 0)
        {
            continue;
        }

        var ageChange = result.Values[chain, draw, 0, ageIndex];
        var groupChange = result.Values[chain, draw, 0, groupIndex];
        if (groupChange > 0.05)
        {
            aboveFivePoints += weight;
        }

        if (ageChange > groupChange)
        {
            ageLarger += weight;
        }

        if (Math.Abs(ageChange) > Math.Abs(groupChange))
        {
            ageLargerMagnitude += weight;
        }
    }
}

Console.WriteLine($"Group adds more than five points in {aboveFivePoints:P1} of draws");
Console.WriteLine($"Age has the larger signed contribution in {ageLarger:P1} of draws");
Console.WriteLine($"Age has the larger magnitude in {ageLargerMagnitude:P1} of draws");
```

In F#, `FlattenTo` copies the tensor into a flat array. The weights are in chain and draw order. Each weight
corresponds to one block of contributions, ordered by query and then input. For two queries and two inputs,
each block has four entries. Here we have one query, so each block has just two entries. Use `InputNames`
to locate age and group even though the query lists group first.

For draw index `i` in the flat array, `start` skips the earlier draws and then the earlier queries in this
draw. The function adds the weights of the draws that pass the test. They sum to the estimated probability
of the event because the weights of all draws sum to one.

```fsharp
let names = result.InputNames.ToArray()
let ageIndex = names |> Array.findIndex ((=) "age")
let groupIndex = names |> Array.findIndex ((=) "group")
let weights = Array.zeroCreate<float> (result.Chains * result.Draws)
let values = Array.zeroCreate<float> (weights.Length * result.QueryCount * names.Length)
result.Weights.FlattenTo(Span weights)
result.Values.FlattenTo(Span values)

let shareWhen row test =
    weights
    |> Array.indexed
    |> Array.sumBy (fun (i, weight) ->
        let start = (i * result.QueryCount + row) * names.Length
        if weight > 0. && test values[start + ageIndex] values[start + groupIndex] then weight
        else 0.)

let aboveFivePoints = shareWhen 0 (fun _ groupChange -> groupChange > 0.05)
let ageLarger = shareWhen 0 (fun a g -> a > g)
let ageLargerMagnitude = shareWhen 0 (fun a g -> abs a > abs g)

printfn "Group adds more than five points in %.1f%% of draws" (100. * aboveFivePoints)
printfn "Age has the larger signed contribution in %.1f%% of draws" (100. * ageLarger)
printfn "Age has the larger magnitude in %.1f%% of draws" (100. * ageLargerMagnitude)
```

In one run, group raised the prediction in 71.8% of draws but added more than five percentage points in only
46.6%. Age had the larger signed contribution in 95.2% of draws and the larger magnitude in 91.5%. For example,
if age adds three points and group subtracts five, +3 exceeds −5 but its magnitude of 3 is smaller than 5.

The draws here have equal weights. With unequal weights the same sums give the share of the total weight
that meets each condition. Skip zero weights before reading contributions because zero times `NaN` is still `NaN`.

### Change the reference group

What changes if we compare the same query with group B alone? Reuse the model and query from the fitted
example. Rows 3 through 5 of the training frame are the three rows in B, counting from zero.

```csharp
var groupB = reference.SliceRows(3, 3);
var withinB = PosteriorShap.Exact(spec, posterior, "beta", groupB, query, PredictionScale.Probability);
Console.WriteLine($"Reference mean in B {withinB.SummarizeBaseValue(0).Mean:P2}");
Console.WriteLine($"Prediction {withinB.SummarizePrediction(0).Mean:P2}");
var groupInB = withinB.SummarizeContribution(0, withinB.InputNames.IndexOf("group"));
Console.WriteLine($"Group contribution {100 * groupInB.Mean:F2} percentage points");
```

```fsharp
let groupB = reference.SliceRows(3, 3)
let withinB = PosteriorShap.Exact(spec, posterior, "beta", groupB, query, PredictionScale.Probability)
let groupInput = withinB.InputNames.ToArray() |> Array.findIndex ((=) "group")
let groupInB = withinB.SummarizeContribution(0, groupInput)
printfn "Reference mean in B %.2f%%" (100. * withinB.SummarizeBaseValue(0).Mean)
printfn "Prediction %.2f%%" (100. * withinB.SummarizePrediction(0).Mean)
printfn "Group contribution %.2f percentage points" (100. * groupInB.Mean)
```

The prediction stays the same in every draw. The starting value now averages predictions over the three ages
in B. In this run, it rose from 46.87% to 49.34%. Replacing the group with B leaves every reference row unchanged.
Group contributes zero and age accounts for the whole difference, about 19.9 percentage points on average.

### Pass the same draws by name or as a tensor

`Exact` takes `coefficientBlockName`, the name you gave the block in the model. It reads the values and their weights
from the source. `ExactFromCoefficients` takes `coefficients`, a tensor that holds the values, and optional `weights`.

Two kinds of numbers can go with a call. Each weight belongs to a **draw** and applies to every query. Each offset,
exposure or trial count belongs to a **query** and applies to every draw.

| Argument | Length or shape | `Exact` | `ExactFromCoefficients` |
| --- | --- | --- | --- |
| `coefficientBlockName` | One name | Required | Not used |
| `coefficients` | `[chains, draws, design columns]` | Read from the source | Required |
| `weights` | `[chains, draws]` | Read from the source | Optional |
| `offsets`, `exposure`, `trials` | One per query | When the model or scale needs them | When the model or scale needs them |

Continue the fitted example. Explain the expected successes for age 12 in group B with 10 trials and for age 8 in
group C with 20 trials. Call each method with the same draws.

```csharp
using System.Numerics.Tensors;

ReadOnlyDataFrame two =
[
    ReadOnlySeries.Create(["B", "C"], name: "group"),
    ReadOnlySeries.Create([12d, 8], name: "age"),
];
int[] trials = [10, 20];
var named = PosteriorShap.Exact(spec, posterior, coefficientBlockName: "beta", reference, two,
    PredictionScale.ExpectedSuccesses, trials: trials);

var block = posterior["beta"];
var draws = Tensor.CreateFromShape<double>([posterior.Chains, posterior.Draws, block.Length]);
block.CopyDrawsTo(draws.AsTensorSpan());
var drawWeights = Tensor.Create(posterior.ToWeightArray(), [posterior.Chains, posterior.Draws]);
var supplied = PosteriorShap.ExactFromCoefficients(spec, coefficients: draws, reference, two,
    PredictionScale.ExpectedSuccesses, weights: drawWeights, trials: trials);

for (var row = 0; row < named.QueryCount; row++)
{
    var fromName = named.SummarizeContribution(row, 0).Mean;
    var fromTensor = supplied.SummarizeContribution(row, 0).Mean;
    Console.WriteLine($"Age adds {fromName:F4} and {fromTensor:F4} successes in {trials[row]} trials");
}
```

```fsharp
open System.Numerics.Tensors

let two = DataFrame()
two.Add(Series.Create([| "B"; "C" |], name = "group"))
two.Add(Series.Create([| 12.; 8. |], name = "age"))
let trials = [| 10; 20 |]
let named =
    PosteriorShap.Exact(spec, posterior, coefficientBlockName = "beta", reference = reference, rows = two,
        scale = PredictionScale.ExpectedSuccesses, trials = trials)

let block = posterior["beta"]
let shape = [| nativeint posterior.Chains; nativeint posterior.Draws; nativeint block.Length |]
let draws = Tensor.CreateFromShape<float>(ReadOnlySpan shape)
block.CopyDrawsTo(draws.AsTensorSpan())
let drawWeights = Tensor.Create(posterior.ToWeightArray(), ReadOnlySpan shape[..1])
let supplied =
    PosteriorShap.ExactFromCoefficients(spec, coefficients = draws, reference = reference, rows = two,
        scale = PredictionScale.ExpectedSuccesses, weights = drawWeights, trials = trials)

for row in 0 .. named.QueryCount - 1 do
    let fromName = named.SummarizeContribution(row, 0).Mean
    let fromTensor = supplied.SummarizeContribution(row, 0).Mean
    printfn "Age adds %.4f and %.4f successes in %d trials" fromName fromTensor trials[row]
```

In one run, both methods gave the same contributions from age: +1.8250 successes for the first query and −3.7039 for
the second. Age 12 is above the average of the reference ages and age 8 is below it. In F#, every argument after the
first named one needs a name too.

Predictions and contributions agree at each draw, but an interval endpoint can occasionally differ. `Exact` uses the
weights of the source as they are. `ExactFromCoefficients` normalizes the copied weights again, which can change their
last digit. Suppose three draws in ascending order have weights of 5%, 15% and 80%. The lower end of a 90% interval is
the first draw where the running total reaches 5%. A tiny change in the first weight can move that endpoint to the
second draw. Use `Exact` when you need the same endpoints as the source's weights give.

## Check the arithmetic with two weighted draws

Suppose a model predicts a mean along a straight line. Use reference inputs 0 and 2 and explain a query at 3.
With one input, the contribution is simply the prediction minus the starting value. These illustrative draws
are supplied directly, so this example needs no sampler. Start a new program for this example.

| Line | Relative weight | Mean at the two reference inputs | Prediction at 3 | Contribution |
| --- | ---: | ---: | ---: | ---: |
| `4 − x` | 1 | (4 + 2) / 2 = 3 | 1 | −2 |
| `1 + 2x` | 3 | (1 + 5) / 2 = 3 | 7 | +4 |

The normalized weights are 1/4 and 3/4. The mean signed contribution is `(−2 + 3 × 4) / 4 = 2.5`, and
`ProbabilityPositive` is 0.75. The mean absolute contribution in the printed ranking is `(2 + 3 × 4) / 4 = 3.5`.
The absolute value comes first. Taking it after the average over draws would give 2.5.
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
System.Console.WriteLine($"Mean {effect.Mean}, {effect.IntervalKind} {effect.Level:P0} interval [{effect.Lower}, {effect.Upper}]");
System.Console.WriteLine($"Probability of a positive contribution {effect.ProbabilityPositive:P0}"); // 75%
System.Console.WriteLine(result.BaseValues[0, 1, 0] + result.Values[0, 1, 0, 0]); // Second draw, 3 + 4 = 7.
System.Console.WriteLine(result.SummarizeMeanAbsoluteContribution(input: 0).Mean); // (2 + 3 * 4) / 4 = 3.5
System.Console.WriteLine(result); // The ranking shows the same 3.5 for x.
```

In F#, `[| 1n; 2n; 2n |]` gives the tensor dimensions as native integers. It describes one chain, two draws
and two coefficients per draw. To read a value, pass all its indices in a single `ReadOnlySpan<nativeint>`.
For example, `[| 0n; 1n; 0n; 0n |]` selects the first chain, second draw, first query and first input.
Use this form to read individual entries without copying the whole tensor. The code below reads the second
draw's weight, starting value and contribution using the same first two indices.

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
printfn "Mean %g, %O %g%% interval [%g, %g]"
    effect.Mean effect.IntervalKind (100. * effect.Level) effect.Lower effect.Upper
let weight = result.Weights[ReadOnlySpan<nativeint>([| 0n; 1n |])]
printfn "Second draw weight %g" weight // 0.75
let start = result.BaseValues[ReadOnlySpan<nativeint>([| 0n; 1n; 0n |])]
let change = result.Values[ReadOnlySpan<nativeint>([| 0n; 1n; 0n; 0n |])]
printfn "%g" (start + change) // Second draw, 3 + 4 = 7.
printfn "%g" (result.SummarizeMeanAbsoluteContribution 0).Mean // (2 + 3 * 4) / 4 = 3.5
printfn "%O" result // The ranking shows the same 3.5 for x.
```

The central 50% interval runs from the 25th to the 75th percentile. The cumulative weight reaches 25%
at −2 and 100% at 4. So `effect.Lower` is −2 and `effect.Upper` is 4. With just two possible values, the
interval contains all the weight even though the requested level is 50%.

## Read individual draws and summaries

- `Exact` requires the same schema instance used to declare the coefficients. Rebinding the formula creates
  a different instance. The named block must contain the full fixed-effect predictor apart from any offset.
- `ExactFromCoefficients` expects a tensor indexed by chain, draw and design column in the bound formula's column order.
  Check `spec.Design.Schema.Columns` before passing the tensor. Each column has an `Index` and a `DisplayName`.
  Swapping two coefficients leaves the shape unchanged but can change every prediction.
- Optional weights have shape `[chains, draws]`. They must be finite and nonnegative, with at least one positive
  weight. The method normalizes them across all chains. By default, draws count equally.
- A nonfinite coefficient is allowed only at an original weight of zero. That draw keeps its position with
  `NaN` results. Finite draws are scored even at zero weight. A tiny positive weight still requires finite
  coefficients, even if it rounds to zero during normalization. Summaries skip all zero normalized weights.
- `Weights[chain, draw]` gives the normalized draw weight. `BaseValues` and `Predictions` add a query index.
  `Values[chain, draw, row, input]` gives the signed contribution of `InputNames[input]`. All indices start
  at zero. Look up the input index in `InputNames`. It follows schema order even if the query columns differ.
- For a fixed reference group, averaging contributions over draws explains the average prediction.
  In a nonlinear model, using average coefficients can give a different answer.

For a level strictly between 0 and 1, summaries use `QuantileMethod.InvertedCdf`. Ignore zero weights, sort the values
and add their weights in order. Take the first value where the total reaches the requested probability. The calculation
allows one step to the next larger floating-point number for rounding. If the upper probability rounds to one,
the upper endpoint is the largest value with positive weight.

Each summary records its `Level`, `IntervalKind` and `QuantileMethod`. The default level is 95%, while a summary of the
draws in `Axiotypic.Statistics.Bayesian` has a default of 90%. To compare the two, pass the same level to both. If the
draws carry weights, even equal ones, both then use the same rule. If they carry none, the other summary interpolates
between draws, and its endpoints can be far from these with few draws or long tails. The ranking printed from the whole
result always uses 95%. See [how the intervals compare][intervals].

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
- Choose the [scale][scales] before averaging predictions. For example, probabilities of 0.5 and 0.9 average
  to 0.7. Their odds are 1 and 9. Averaging the log odds gives `ln(3)`, which converts to a probability of
  3 / (1 + 3) = 0.75. Explain probabilities directly if you want changes in percentage points.

| Response | Scale | Meaning |
| --- | --- | --- |
| Gaussian | `Mean` | Expected response |
| Binomial | `Probability` | Probability of success in one trial |
| Binomial | `ExpectedSuccesses` | Probability times the query's trial count |
| Poisson | `ExpectedCount` | Mean count at the query's offset or exposure, if any |
| Poisson with log exposure | `Rate` | Mean count per unit of exposure |
| All three | `LinearPredictor` | Gaussian mean, binomial log odds or log expected count, including any offset |

- An error names the argument to change. A model with log exposure and no `exposure` reports `exposure`, even for
  `Rate`. A model without an offset reports `offsets` or `exposure` if you supply one. Both methods apply the same rules.

### Cost, progress and cancellation

- Exact enumeration supports at most 30 original inputs. Each extra input doubles the number of subsets.
  `ShapLimits` bounds batch rows and draws, total scores and array storage for results and working buffers.
  The defaults are 256 per batch, ten million scores and 64 MiB. Budget for every draw, including those
  with zero weight. With multiple reference rows and at least one input, each draw in a batch needs 16 bytes per
  subset for the mean and its rounding remainder. A single reference row needs 8 bytes per subset.
- For the age and group example, each draw needs nine predictions for the starting value, nine for age
  alone, nine for group alone and one for the query. That gives `4 × 1,000 × 28 = 112,000` row predictions.
  Read `result.EvaluationCount` for the actual count. A second query in this example needs only another 19
  predictions per draw because it reuses the nine reference predictions. Sharing is possible when the scale
  is `Rate` or you supply no offsets, exposures or trial counts.
- The token lets you request cancellation between batches, draws and subsets. The call throws
  `OperationCanceledException` when it detects cancellation.

A call close to the default limit of ten million predictions took about 0.3 seconds on one machine. Progress helps
when you raise the limits. To follow a call, set `ShapLimits.Progress` to a fresh `ShapProgress` and run the call on
a worker. One batch scores up to `MaxBatchRows` rows with a whole group of draws. A group has at most `MaxBatchRows`
draws, or fewer if `MaxBytes` requires it. In the fitted example, 4,000 draws make 16 groups. Each group needs four
batches, one for each subset of the two inputs, so the total is 64.

```csharp
using System.Threading;
using System.Threading.Tasks;
using Axiotypic.MachineLearning.Explainability;

using var stop = new CancellationTokenSource(); // A cancel button can call stop.Cancel().
var progress = new ShapProgress();
var limits = new ShapLimits { Progress = progress };
var work = Task.Run(() => PosteriorShap.Exact(spec, posterior, "beta", reference, query,
    PredictionScale.Probability, limits: limits, cancellationToken: stop.Token), stop.Token);
while (await Task.WhenAny(work, Task.Delay(100)) != work)
{
    var now = progress.Read();
    Console.WriteLine($"{now.CompletedBatches} of {now.TotalBatches} batches");
}

var observed = await work;
Console.WriteLine($"{progress.Read().CompletedBatches} batches, {observed.EvaluationCount} predictions");
```

```fsharp
open System.Threading
open System.Threading.Tasks
open Axiotypic.MachineLearning.Explainability

let explain () = task {
    use stop = new CancellationTokenSource() // A cancel button can call stop.Cancel().
    let token = stop.Token
    let progress = ShapProgress()
    let limits = ShapLimits(Progress = progress)
    let run () =
        PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability,
            limits = limits, cancellationToken = token)
    let work = Task.Run<PosteriorShapResult>(run, token)
    while not work.IsCompleted do
        let! _ = Task.WhenAny(work, Task.Delay 100)
        let now = progress.Read()
        printfn "%d of %O batches" now.CompletedBatches now.TotalBatches
    return! work
}

let observed = (explain ()).GetAwaiter().GetResult()
printfn "%d predictions" observed.EvaluationCount
```

- The method first checks the row counts, column names and types, query measurements, limits and weights. A call that
  fails or is canceled here leaves the monitor unused, and `TotalBatches` and `TotalPairs` stay null. Once scoring
  starts, `TotalPairs` is zero because this calculation samples no orders.
- The method checks the coefficients and the values in each row as it reaches them. A missing value, an unknown category
  or an invalid coefficient can stop a call after some batches. Use a fresh monitor when you try again.
- A group whose draws are all excluded still counts its batches, so the total never changes during a call.
- A canceled or failed call keeps its last counts. Use the returned result to tell that a call succeeded.
- A monitor belongs to one call. A second call with the same monitor throws `InvalidOperationException`.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[example]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/shap-plan.md#formulas-and-posterior-draws
[script]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/PosteriorShap.fsx
[intervals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Posterior-draws.md#compare-intervals-from-different-operations
[paired]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/README.md#compare-two-contributions-in-f
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/samples/PosteriorShap/README.md
[scales]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain
