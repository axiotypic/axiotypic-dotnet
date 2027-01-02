# Check a regression against a causal graph

`Axiotypic.Causal.Modeling` inspects a bound `RegressionSpec` before fitting.

```shell
dotnet add package Axiotypic.Causal.Modeling
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide][browser] shows how.

Suppose prior attainment affects who receives tutoring and who passes. Tutoring can help directly and through
practice. Both tutoring and passing can affect whether a student replies to a survey.

- `CheckOutcome` asks whether the actual predictors support adjustment for the total effect. Prior attainment
  blocks the path `tutoring <- prior -> passed`. Holding practice fixed would block part of the effect.
- `CheckMechanism` asks whether the predictors are exactly the direct causes of passing. Omitting practice
  restricts that model. In `MechanismMode.Review` omissions give advisories. Unexpected inputs still fail.

## C#

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;

var builder = new DagBuilder();
var prior = builder.AddObservedVariable("prior");
var tutoring = builder.AddObservedVariable("tutoring");
var practice = builder.AddObservedVariable("practice");
var passed = builder.AddObservedVariable("passed");
var reply = builder.AddObservedVariable("reply");
builder.AddArrow(prior, tutoring);
builder.AddArrow(prior, passed);
builder.AddArrow(tutoring, practice);
builder.AddArrow(practice, passed);
builder.AddArrow(tutoring, passed);
builder.AddArrow(tutoring, reply);
builder.AddArrow(passed, reply);
var graph = builder.Build();
var question = graph.TotalEffect(tutoring, passed);
DataFrame students = [
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 1], name: "passed")
];
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var spec = Formula.Bernoulli("passed").On(Formula.Intercept + t * s).Bind(students);
var effect = question.CheckOutcome(spec);
var direct = graph.CheckMechanism(passed, spec);
var review = graph.CheckMechanism(passed, spec, mode: MechanismMode.Review);
Console.WriteLine(effect);
Console.WriteLine(direct);
Console.WriteLine(review);
```

## F\#

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames

let builder = DagBuilder()
let prior = builder.AddObservedVariable "prior"
let tutoring = builder.AddObservedVariable "tutoring"
let practice = builder.AddObservedVariable "practice"
let passed = builder.AddObservedVariable "passed"
let reply = builder.AddObservedVariable "reply"

builder.AddArrow(prior, tutoring)
builder.AddArrow(prior, passed)
builder.AddArrow(tutoring, practice)
builder.AddArrow(practice, passed)
builder.AddArrow(tutoring, passed)
builder.AddArrow(tutoring, reply)
builder.AddArrow(passed, reply)
let graph = builder.Build()

let question = graph.TotalEffect(tutoring, passed)
let students = DataFrame()
students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
students.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
students.Add(Series.Create([| 0; 1; 1; 1 |], name = "passed"))
let t = Formula.Continuous<int>("tutoring")
let s = Formula.Continuous<int>("prior")
let spec = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(t, s)).Bind(students)
let effect = question.CheckOutcome(spec)
let direct = graph.CheckMechanism(passed, spec)
let review = graph.CheckMechanism(passed, spec, mode = MechanismMode.Review)
printfn "%O" effect
printfn "%O" direct
printfn "%O" review
```

## Read the results

`effect.Result` is `Pass`. The treatment interacts with prior attainment, so its coefficient is a conditional
log odds ratio at prior attainment zero. The `TreatmentInteraction` advisory names the reference for the other
predictor. The `ConditionalOddsRatio` advisory gives the fitted references for the treatment and the other
population predictors, even without an interaction. To compare probabilities, average predictions at each treatment level.

For a centered predictor the reference is its fitted center. Treatment coding uses the reference level. The report
keeps the original key in `CoefficientReference.Value` and shows calendar dates as `yyyy-MM-dd` for both `DateOnly` and
`NaValue<DateOnly>` columns. If the checker cannot read a required reference for a custom input type, it reports
`UnsupportedTerm` and leaves the check unverified.

Sum coding uses an average over levels on the link scale. For a binary treatment coded +1 and −1, the log odds ratio
for +1 versus −1 is twice the coefficient at the other predictors' reference values.

`direct.Result` is `Fail` with `OmittedParent` for practice. The review reports the same omission and passes.
Only a passing outcome check returns a graph adjustment `Formula`. It does not establish data support, fit a
model or estimate an effect.

[Run the tutoring sample][sample] to compare five sets of predictors in either language.

## Match sources

The report's `Mapping` lists the response, the original typed design inputs and their terms, grouping variables,
local predictors, offsets and named denominators. An interaction uses its two recorded inputs. A literal column
named `a:b` remains a single source. Centering, scaling and categorical coding stay with the input.

Names match graph IDs exactly, including case. For a frame with different column names, declare aliases and
optionally require a specific adjustment set.

```csharp
var names = VariableMap.Create().Map(prior, "baseline_band").Map(passed, "exam_pass");
var check = question.AdjustFor(prior).CheckOutcome(existingSpec, names);
```

```fsharp
let names = VariableMap.Create().Map(prior, "baseline_band").Map(passed, "exam_pass")
let check = question.AdjustFor([| prior |]).CheckOutcome(existingSpec, names)
```

An alias replaces the default ID for that variable. Each name must identify only one variable. A response named
`response` or `successes` needs an explicit map even when that is also its graph ID. The specification cannot
tell whether the author chose the name.

The mechanism response must be observed. A column or alias cannot make a latent variable observable.
An explicit adjustment set must also contain only observed variables. A latent member gives `LatentInput`
even when it is absent from the regression, in which case the check also reports `SetMismatch`.

Inspect `Diagnostics` for the source, row, term and graph evidence. An unknown predictor fails the check. An
offset, varying effects or a trial count other than one leaves the check `Unverified`. A failure takes precedence
over an unverified finding. Outcome checks report missing observations by zero-based row number. Mechanism checks
compare inputs with parents regardless of missing values.

Reports and intervention labels can contain names and category keys from the data. Check for sensitive values
before sharing them and escape untrusted text before logging it.

## Compare two treatment levels

Use `BindOutcome` with a formula and its training frame. An existing `RegressionSpec` alone lacks the raw columns.
The binding checks both the graph and the data before it offers a plan. It keeps the training rows fixed, giving
each row equal weight. After the call you can change the frame without changing the plan.

These examples use the graph and students above. The four coefficients are supplied for illustration. No fit
is needed to check the comparison.

```csharp
var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + t * s);
var binding = question.AdjustFor(prior).BindOutcome(recipe, students);
if (binding.TryGetPlan(out var plan))
{
    var comparison = plan.Compare(treated: 1, control: 0);
    var beta = plan.Specification.Design.Schema.BindCoefficients([-1, 0.5, 1, 0.25]);
    var rows = comparison.Predict(beta);
    var difference = rows.Single(row => row.Measure == EffectMeasure.ProbabilityDifference);
    Console.WriteLine($"{difference.Target}  {difference.Value}");
}
```

```fsharp
let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(t, s))
let binding = question.AdjustFor([| prior |]).BindOutcome(recipe, students)

match binding.TryGetPlan() with
| true, NonNull plan ->
    let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
    let beta = plan.Specification.Design.Schema.BindCoefficients(System.ReadOnlySpan [| -1.; 0.5; 1.; 0.25 |])
    let rows = comparison.Predict(beta)
    let difference = rows |> Seq.find (fun row -> row.Measure = EffectMeasure.ProbabilityDifference)
    printfn "%s  %g" difference.Target difference.Value
| _ -> ()
```

To bind a set that the graph check found, [use its formula](#use-a-checked-adjustment-set).

The graph decision stays in `binding.Report`. Inspect `binding.DataReport` for the [comparison
requirements](#see-which-data-checks-ran). `RequirePlan()` throws `OutcomeBindingException` if either check fails or is
unverified. Its message explains each failure and unverified finding, up to five for each code. Its `Binding` retains
both reports. An invalid variable map or a formula that cannot bind the frame throws at binding.

- Use one Bernoulli or Gaussian observation per independent row and exactly two observed treatment levels. Pass those
  values to `Compare` in the column's original type. Reversing them reverses the sign of the difference.
- For categorical inputs, the training category set decides which values belong to the same level. For example,
  a case-insensitive set groups `yes` and `YES` together. `Compare` accepts either spelling if it occurs in the
  data. Results label each treatment level with its first observed value as a `SeriesValue`. This keeps the ticks of a
  `DateTime` and the instant of a `DateTimeOffset`, both shown in UTC. If the category comparer distinguishes two
  levels that differ only in date kind or offset, `Compare` cannot tell them apart. The binding reports `UnsupportedTerm`.
- Use discrete baseline inputs. Declare categories explicitly or supply integer codes. Continuous measurements,
  offsets, varying terms and grouped counts are outside this comparison. `PostTreatmentInput` rules out holding a
  descendant of treatment fixed even when it passes the graph check.
- `MissingValues` identifies missing inputs. No row is dropped. `NonBinaryTreatment` means the number of observed
  levels differs from two. `EmptyStratum` identifies the first row whose combination of baseline values lacks
  one treatment level.

The plan applies the training schema to both interventions, preserving centering, category coding and
interactions. `Predict` takes coefficients from that schema and returns the control mean, the treated mean and
the average paired difference in that order. Each row names both interventions and the target. Fixed coefficients
supply no uncertainty interval.

For a Bernoulli outcome the means are probabilities after applying the inverse link. A small difference can survive
even if both means round to one. For a [Gaussian outcome][scores] the means stay in the original units. With the
identity link, `MeanDifferenceContrast` averages the treated design rows minus the corresponding control rows. Its
weights include any treatment interactions. If a nonzero weight overflows or rounds to zero, the binding reports
`UnsupportedTerm`. Rescale the inputs before binding again. For a Bernoulli response this property is null because the
probability difference depends on the coefficients.

### Use a checked adjustment set

`AdjustFor` takes a set that you declare. If `FindAdjustmentSet` or `CheckAdjustment` has already given you a formula,
call `BindOutcome` on it. You do not need to repeat the question or the variables.

```csharp
if (question.FindAdjustmentSet().Formula is { } adjustment)
{
    var adjusted = adjustment.BindOutcome(recipe, students);
    Console.WriteLine(adjusted.TryGetPlan(out _)); // True
}
```

```fsharp
match question.FindAdjustmentSet().Formula with
| null -> printfn "No observed adjustment set identifies this effect."
| adjustment ->
    let adjusted = adjustment.BindOutcome(recipe, students)
    printfn "%b" (fst (adjusted.TryGetPlan())) // true
```

The result is the same as from `question.AdjustFor(adjustment.Variables).BindOutcome(recipe, students)`. The predictors
other than the treatment must match `adjustment.Variables` exactly. Omitting a checked variable or adding another
adjustment variable from the graph gives `SetMismatch`, even if the resulting set is valid. A predictor that matches no
graph variable gives `UnknownInput`. With an empty set, the treatment must be the only predictor.

The formula shows only that the set is valid under the graph. The binding still checks the predictors in the
regression, the treatment levels, missing values and the support in the data. It can therefore refuse a plan for a set
that passed the graph check. To use an alias, pass a `VariableMap` as the third argument.

### See which data checks ran

Use `TryGetPlan` to decide whether you can compare. To find out why you cannot, read `binding.Report.Result` for the graph
and `binding.DataReport.Status` for the data. Each is decided separately, so one can pass when the other fails.

| `DataReport.Status` | Meaning |
| --- | --- |
| `Passed` | Every data check ran and found no problem. |
| `Failed` | The data or an input rules out the comparison. The codes are `MissingValues`, `NonBinaryTreatment`, `EmptyStratum` and `PostTreatmentInput`. |
| `Unverified` | The comparison does not support part of the specification, so the checks cannot decide. The code is `UnsupportedTerm`. |
| `NotEvaluated` | There are no findings, but treatment support was not checked. No predictor holds the treatment, or an endpoint is latent. `binding.Report` gives the reason. |

`DataReport.TreatmentSupport` is the result of one of these checks: whether the data has exactly two treatment levels and
both occur for every combination of baseline inputs. A missing value, an unsupported input or an input that follows
treatment stops this check. `TreatmentSupport` is then `NotEvaluated`, while `Status` is `Failed` or `Unverified`. So
`TreatmentSupport` is `Failed` only if the check measured a lack of support.

`DataReport.Passed` is true only if the status is `Passed`. When it is false, read `Status`, because the data may not have
failed. Up to version 0.27.0, `Passed` was also true when no predictor held the treatment or an endpoint was latent.

```csharp
string next = binding.DataReport.Status switch
{
    BindingStatus.Passed => "The data supports the comparison.",
    BindingStatus.Failed => "Change the data or the inputs.",
    BindingStatus.Unverified => "Change the formula, or the encoding or scale of an input.",
    _ => "Correct the problem in the graph report first.",
};
```

```fsharp
let next =
    match binding.DataReport.Status with
    | BindingStatus.Passed -> "The data supports the comparison."
    | BindingStatus.Failed -> "Change the data or the inputs."
    | BindingStatus.Unverified -> "Change the formula, or the encoding or scale of an input."
    | _ -> "Correct the problem in the graph report first."
```

## Show a report

`ModelCheck` and `BindingReport` describe themselves, so one call lists every finding. Use the text in a log or an error
message. The writers in [`Axiotypic.Content`][content] also give Markdown and HTML.

These examples use the graph, students and formula above. Here no student with high prior attainment has tutoring, so the
data cannot support the comparison.

```csharp
students["tutoring"] = Series.Create([0, 1, 0, 0]);
var sparse = question.AdjustFor(prior).BindOutcome(recipe, students);
if (!sparse.TryGetPlan(out _))
{
    Console.WriteLine(sparse.Report);
    Console.WriteLine(sparse.DataReport);
}

var markdown = Axiotypic.Content.MarkdownContentWriter.Render(direct);
```

```fsharp
students["tutoring"] <- Series.Create([| 0; 1; 0; 0 |])
let sparse = question.AdjustFor([| prior |]).BindOutcome(recipe, students)

match sparse.TryGetPlan() with
| true, _ -> ()
| _ ->
    System.Console.WriteLine sparse.Report
    System.Console.WriteLine sparse.DataReport

let markdown = Axiotypic.Content.MarkdownContentWriter.Render direct
```

`sparse.Report` passes with the two advisories above. `sparse.DataReport` gives this text:

```text
The data failed the checks.

Warning: Failure (EmptyStratum). Both treatment levels must occur for this combination of baseline inputs. Affected variable prior. Source 'tutoring'. Row 2 (zero-based).
```

- **The first line** gives the verdict. A model check can pass, fail or be unverified. The data checks can also be
  incomplete. The line says so if treatment support was not checked.
- **Each finding** has its severity, code, message and variables, and its path through the graph if it has one. An
  advisory is a note. A failure or an unverified finding is a warning.
- **A long path shows both ends.** By default, a path of more than 20 variables gives a count in place of the middle.
  Set `MaxRows` in the options to null to show every path in full.
- **A source** appears if none of the variables has its name. An `UnknownInput` has no variable, so its source is the
  only name.
- **The rest is on the finding.** The text leaves out `Term`, `Scale` and `References`.

## Get advice on precision

Two sets of inputs can both support adjustment, and one can still give a more precise estimate. For a model that passes,
`CheckOutcome` names single changes that are likely to help. The advice never changes whether the check passes.

Suppose a lottery decides who is offered tutoring, and prior attainment affects only the score.

```csharp
var design = new DagBuilder();
var offered = design.AddObservedVariable("offered");
var before = design.AddObservedVariable("before");
var tutored = design.AddObservedVariable("tutored");
var score = design.AddObservedVariable("score");
design.AddArrow(offered, tutored);
design.AddArrow(before, score);
design.AddArrow(tutored, score);
var trial = design.Build().TotalEffect(tutored, score);
DataFrame scores = [
    Series.Create([0, 0, 1, 1], name: "offered"),
    Series.Create([0, 0, 0, 1], name: "tutored"),
    Series.Create([52d, 61, 58, 70], name: "score")
];
var additive = Formula.Intercept + Formula.Continuous<int>("tutored") + Formula.Continuous<int>("offered");
var advice = trial.CheckOutcome(Formula.Gaussian("score").On(additive).Bind(scores));
foreach (var finding in advice.Diagnostics)
{
    Console.WriteLine($"{finding.Code} {finding.Variables[0].Id}");
}
```

```fsharp
let design = DagBuilder()
let offered = design.AddObservedVariable "offered"
let before = design.AddObservedVariable "before"
let tutored = design.AddObservedVariable "tutored"
let score = design.AddObservedVariable "score"

design.AddArrow(offered, tutored)
design.AddArrow(before, score)
design.AddArrow(tutored, score)
let trial = design.Build().TotalEffect(tutored, score)

let scores = DataFrame()
scores.Add(Series.Create([| 0; 0; 1; 1 |], name = "offered"))
scores.Add(Series.Create([| 0; 0; 0; 1 |], name = "tutored"))
scores.Add(Series.Create([| 52.; 61.; 58.; 70. |], name = "score"))
let additive = Formula.Intercept + Formula.Continuous<int>("tutored") + Formula.Continuous<int>("offered")
let advice = trial.CheckOutcome(Formula.Gaussian("score").On(additive).Bind(scores))

for finding in advice.Diagnostics do
    printfn "%O %s" finding.Code finding.Variables[0].Id
```

Both give this advice:

```text
PrecisionCost offered
PrecisionGain before
```

- **`PrecisionCost` names an input to consider removing.** The offer changes who gets tutoring. Given tutoring, it says
  nothing more about the score. Holding it fixed leaves less variation in tutoring to learn from.
- **`PrecisionGain` names an observed variable to consider adding.** Prior attainment explains part of the score and
  has no link to tutoring. Holding it fixed leaves less unexplained variation in the score. Your frame needs a column for
  it. Add it as one linear term, such as `Formula.Continuous`. A factor of several levels can make the estimate less
  precise.

The advice follows from the graph, not from the data. If the graph is right, neither change raises the large-sample
variance of the treatment coefficient in [least squares for a linear model with independent errors][precision]. The size
of the change depends on the data, and a small sample can behave differently.

- **Doubt about the graph** can be a reason to keep an input that costs precision. If the offer also affected the score
  directly, the model would need it.
- **Change one variable at a time**, then check again. Two changes that are each right can fail together. Take
  `X -> Z -> W <- U -> Y` with `X -> Y`, where U is latent. A model of Y on X and Z gets the advice to remove Z and the
  advice to add W. A model of Y on X and W fails.
- **No advice does not mean that no other set is better.** The rules look at one change at a time. In the same graph, a
  model of Y on X gets no advice, but adding both Z and W can make it more precise. `question.OptimalAdjustmentSet()`
  gives the best set, but only if the treatment can affect the outcome and the variables that the set needs are
  observed. Otherwise its `Formula` is null, so check that first. `CheckOutcome` can still give advice in both cases.
- **Advice is limited to passing Gaussian models** with an intercept and one linear term per input. A factor with two
  levels can supply a single column. Without an intercept, or with an interaction or a factor of three or more levels,
  the same change can make the estimate less precise.

[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[content]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md
[precision]: https://doi.org/10.1111/rssb.12451
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/Tutoring/README.md
[scores]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Regression/README.md#estimate-a-difference-in-exam-scores
