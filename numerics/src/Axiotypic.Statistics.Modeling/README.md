# Axiotypic.Statistics.Modeling

Use this package to describe a model, prepare its inputs and predict outcomes from coefficients you supply.
To estimate coefficients from data, pass a specification to a fitting method such as one in
[Axiotypic.Statistics.Regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md).

- A **design matrix** has one row per observation and one column per coefficient. Multiply the entries in a row by
  their coefficients and add the products to get that row's contribution from the predictors.
- A **schema** remembers how to build those columns. Use the training schema to
  [encode new observations](#predict-on-new-rows) with the same centers, scales and category order.
- A **regression specification** combines the design with a response, a link and any known additions called offsets.
  The row's sum plus its offset is the *linear predictor*. The inverse link turns it into a mean, a probability or an
  expected count, depending on the [response family](#name-the-scale-of-a-prediction).

[Labeled count tables](#labeled-count-tables) retain the cell order, possible combinations and fixed totals of a
discrete experiment.

You can [save a schema](#save-and-load-a-schema) and load it in a later run. Regression can also
[save a fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#save-and-load-a-fit),
which includes its schema and groups. An [analysis plan](#use-one-plan-in-several-studies) states one question for several
studies and checks each of them.

A program that only predicts can [load a small file](#predict-from-a-saved-regression) without the package that fitted the
model.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Build a design

Suppose nine students belong to three groups. We want the relationship between age and score to have a different
slope in each group. First build the columns from age and group. Keep `design`, `schema` and `interaction` for the
prediction and contrast examples below. The C# examples assume the usual .NET implicit imports.

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["C", "A", "B"]));

var design = new DesignMatrixBuilder()
    .Intercept()
    .Continuous(age, center: Center.Mean)
    .Categorical(group)
    .Interaction(age, group)
    .Build();

var schema = design.Schema;
var interaction = schema.Interaction("age", "group"); // Columns 4 and 5
var matrix = design.AsTensorSpan();                   // [9 observations, 6 coefficients]
```

```fsharp
open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let group =
    Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let design =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous(age, Center.Mean)
        .Categorical(group)
        .Interaction(age, group)
        .Build()

let schema = design.Schema
let interaction = schema.Interaction("age", "group")
```

The builder copies values and fixes the transformations when the input is registered. It retains series
identities to resolve interactions. The resulting schema retains only encoding rules. The intercept comes
first even if declared last. A product uses the encoded columns of its two registered operands, with the
right column varying fastest. The example gives the following coefficient order.

| Column | Term | Meaning |
| ---: | --- | --- |
| 0 | Intercept | Constant 1 |
| 1 | age | Age minus 10 |
| 2, 3 | group | Indicators for B and C relative to A |
| 4, 5 | age × group | Columns 2 and 3 multiplied by column 1 |

At age 12 in group B, the row is `[1, 2, 1, 0, 2, 0]`. Subtracting the mean age of 10 gives 2. The group indicators
are 1 for B and 0 for C. Multiplying each by 2 gives the last two entries. The age coefficient is the slope for A,
and the first interaction coefficient is the amount to add to that slope for B. At age 10 both products are zero,
so the B coefficient compares B with A at age 10.

Use `schema.Term("age")` for a main effect. Look up an interaction by its two names in either order. A display label
such as `age:group` can also be a literal input name. Use the column's `Components` and its schema-local `TermId` to
recover its meaning. Keep column objects and coefficients with the schema that produced them.

## Specify a Gaussian model with a formula

For named series, import the opt-in operators in the file that declares the model. A formula has an intercept only if you
write one.

```csharp
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var x = Series.Create([1d, 2, 3], name: "x");
var y = Series.Create([3d, 4, 5], name: "y");

var line = Gaussian(y).On(Intercept + x); // y = a + b x. The fit has a = 2 and b = 1.
var throughZero = Gaussian(y).On(x);      // y = b x. The fit has b = 13/7, about 1.86.
```

```fsharp
open Axiotypic.DataFrames
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let x = Series.Create([| 1.; 2.; 3. |], name = "x")
let y = Series.Create([| 3.; 4.; 5. |], name = "y")
let line = Gaussian(y).On(Intercept + Effect x)
let throughZero = Gaussian(y).On x
```

These formulas describe two possible fits. The first line can pass through all three points. Forcing the line
through zero leaves just a slope. Least squares then divides the sum of the products x × y by the sum of the
squared x values, giving (3 + 8 + 15) / (1 + 4 + 9) = 13/7.

R and Patsy include an intercept by default. When translating a formula, write `Intercept` explicitly to keep it.
`LinearRegression.Fit` in Axiotypic.Statistics also includes an intercept unless you pass `includeIntercept: false`.

| R or Patsy | Here |
| --- | --- |
| `y ~ x` | `Intercept + x` |
| `y ~ 0 + x` or `y ~ x - 1` | `x` |
| `y ~ x + g` | `Intercept + x + g` |
| `y ~ x * g` | `Intercept + x * g` |
| `y ~ 0 + g` | `Categorical(g, Coding.Indicators())` |

In the table, `g` is a category. [Its reference level](#choose-the-reference-level) decides what its coefficients mean.

The next example uses the `age` and `group` series above.

```csharp
var scores = Series.Create([2d, 3, 4, 3, 5, 7, 4, 6, 8], name: "score");
var direct = Gaussian(scores).On(Intercept + age * group);
var centered = Gaussian(scores).On(Intercept + Continuous(age, Center.Mean) * Effect(group));
```

```fsharp
let scores = Series.Create([| 2.; 3.; 4.; 3.; 5.; 7.; 4.; 6.; 8. |], name = "score")
let direct = Gaussian(scores).On(Intercept + Cross(age, group))
let centered = Gaussian(scores).On(Intercept + Continuous(age, Center.Mean) * Effect group)
```

`age * group` includes age, group and their interaction. Use `age + group` for main effects alone. Even two
numeric series cross under this import. `Cross(age, group)` and `Effect(age) * Effect(group)` work in both
C# and F#. Category metadata takes precedence over numeric storage. For a series without declared categories
use `Categorical(group, levels: ["A", "B", "C"])` to supply the keys. The series are read when `On` returns a
`RegressionSpec`. Pass `offset: Offset.Fixed(shifts)` to include known contributions.

For repeated fits, declare a [formula over names](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Modeling/Formula.cs)
once. Each `Bind` resolves exactly one column of the requested type and learns a fresh schema from that training frame.

```csharp
var a = Formula.Continuous<double>("age", Center.Mean);
var g = Formula.Categorical<string>("group");
var recipe = Formula.Gaussian("score").On(Formula.Intercept + a * g);
DataFrame training = [age, group, scores];
var bound = recipe.Bind(training);
```

The response and `Formula.FixedOffset("baseline")` default to double. Specify another element type with
`Formula.Gaussian<int>("score")` or `Formula.FixedOffset<float>("baseline")`. Gaussian formulas use the identity
link. The intercept is explicit and always goes first. Other terms follow their first declaration, even when a product
precedes its main effects. For example, `Formula.Intercept + Formula.Interaction(a, g) + a + g` places the interaction
columns before the columns for `a` and `g`. Use `Formula.Intercept + a * g` to put the main effects first. Check the
schema order before binding positional coefficients or priors.

Identical declarations and reversed interactions occur once. Conflicting declarations, duplicate input roles and
incompatible full-indicator terms fail at `On`. `Formula.Interaction(a, g)` adds only the product, so include both main
effects elsewhere in the same formula. To predict, transform with the bound schema. Calling `Bind` again would learn
different training rules.

See the [formula tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.Tests/FormulaTests.cs)
and the [F# consumer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/design-graph.fsx)
for examples that also check the compiled graph.

### Choose the reference level

A category with three levels and an intercept has two coefficients. The coding decides what they compare. Here the mean
number of points is 3 in team A, 6 in B and 9 in C.

```csharp
var points = Series.Create([2d, 4, 5, 7, 8, 10], name: "points");
var team = Series.Create(["A", "A", "B", "B", "C", "C"], name: "team",
    categories: new CategorySet<string>(["A", "B", "C"]));

var fromA = Gaussian(points).On(Intercept + team);
var fromB = Gaussian(points).On(Intercept + Categorical(team, Coding.Treatment("B")));
var fromMean = Gaussian(points).On(Intercept + Categorical(team, Coding.Sum()));
var each = Gaussian(points).On(Categorical(team, Coding.Indicators()));
```

| Specification | Coefficients | Meaning |
| --- | --- | --- |
| `fromA` | 3, 3, 6 | The mean of A, then B less A and C less A |
| `fromB` | 6, −3, 3 | The mean of B, then A less B and C less B |
| `fromMean` | 6, −3, 0 | The mean of the three team means, then A and B less that mean |
| `each` | 3, 6, 9 | The mean of each team |

All four give the same fitted values. The test of a coefficient against zero asks a different question in each.

**The default reference is the first level.** An unordered `CategorySet` of text or integers uses sorted levels.
This is why A is the reference in the [first design](#build-a-design), even though the list starts with C.
The default ordinal order puts `B` before `a`. Use `Coding.Treatment` to set a reference across programs.

Set the whole order with `new CategorySet<string>(["C", "A", "B"], ordered: true)` or pass `levels:` to
`Categorical`. Keys of other types, such as `NaValue<string>`, need one of these.

## Vary intercepts and slopes by group

A group index retains every declared level, including unused keys. Each code selects one set of
coefficients for a row. With the series formula import, these declarations bind a population line
and group deviations using the same fitted transformations.

```csharp
var age10 = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
    categories: new CategorySet<string>(["C", "A", "B"]));
var line = Intercept + age10;
var counts = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "successes"), 10);
var correlated = counts.On(line + (line | school));
var independent = counts.On(line + Varying(line, school, Covariance.Diagonal));
```

Here `age10` measures years from age 10. A school's intercept deviation shifts its log odds of success at age 10.
Its slope deviation changes how quickly those log odds increase with age. The first specification allows the
two deviations to be correlated across schools. The second sets their covariance to zero.

Use `Varying(Intercept, school)` for intercepts or `Varying(Effect(age10), school)` for slopes alone.
Each specification needs a population term. A block accepts an explicit intercept and continuous
main effects. Separate blocks have no shared covariance. For an unclassified grouping series,
supply `levels:` explicitly. If several blocks use the same grouping name, create one
`GroupIndex` and reuse it in each `WithVarying` call. The blocks must share the fitted lookup and
row codes. Formulas do this automatically. If a grouping also serves as a predictor, use the
same source series for both roles. The builder checks the predictor's encoding against each
group key. [Named formulas and the builder](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/hierarchical-formulas.md#bind-by-name-or-build-at-runtime)
bind the same `VaryingBlock` objects. Use `GroupIndex<T>.Map` to look up reordered prediction rows
using the fitted equality rules. Unseen and missing keys fail. For
[Bayesian simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Groups.md#predict-for-previously-unseen-groups),
`GroupIndex<T>.MapIncludingNew` preserves the fitted positions and appends distinct new keys in
first occurrence order. It uses `CategoryLookup<T>.Extend` and leaves the training lookup unchanged.
Missing keys still fail.

`Without` removes a population term. `SelectRows` also selects the local designs and group codes,
preserving the training transforms and group levels. A plain `PredictMean` call and ordinary
fixed-effect GLM fitting reject a specification with varying effects. Pass it to the
[mixed-effects solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#fit-a-mixed-effects-model).

## Predict on new rows

Use the [training schema](#build-a-design) for two more students, both aged 12. Even though their mean age is 12,
the age column still subtracts 10. The new frame needs only the predictors.

```csharp
ReadOnlyDataFrame frame =
[
    ReadOnlySeries.Create(["A", "B"], name: "group"),
    ReadOnlySeries.Create([12d, 12], name: "age")
];
var prediction = schema.Transform(frame);
var groupB = prediction.RowSpan(1); // [1, 2, 1, 0, 2, 0]

var buffer = new double[16];
var destination = new System.Numerics.Tensors.TensorSpan<double>(buffer, [2, 6], [8, 1]);
schema.TransformInto(frame, destination); // Two unused entries at the end of each row
```

```fsharp
let frame = DataFrame()
frame.Add(Series.Create([| "A"; "B" |], name = "group"))
frame.Add(Series.Create([| 12.; 12. |], name = "age"))
let prediction = schema.Transform frame
let groupB = prediction.RowSpan(1).ToArray()  // [| 1.; 2.; 1.; 0.; 2.; 0. |]
```

Columns match by ordinal name and exact element type. Extra series are ignored. Use
`frame.Column<double>("age")` to select a named training column with the same checks.

Supply a model name explicitly for unnamed series or aliases. A design needs a positive row count.
For an intercept alone use `new DesignMatrixBuilder(9).Intercept().Build()` and `schema.Transform(rowCount: 2)`
on its schema. The tensor and row views borrow immutable storage. A writable destination must have the
exact logical shape and separate storage for each entry.

## Save and load a schema

Save a schema to use the same columns in another program or on another day.

```csharp
using (var file = File.Create("model.schema"))
{
    schema.Save(file);
}

using var saved = File.OpenRead("model.schema");
var loaded = DesignSchema.Load(saved);
var later = loaded.Transform(frame); // The same bits as schema.Transform(frame)
```

F# uses the same methods.

```fsharp
open System.IO

let save (schema: DesignSchema) path =
    use file = File.Create path
    schema.Save file

let load path =
    use file = File.OpenRead path
    DesignSchema.Load file

save schema "model.schema"
let loaded = load "model.schema"
let later = loaded.Transform frame
```

The file holds the input names and types, the centers and divisors, the category keys in order, the codings, the
terms and the column names. The loaded schema is a new object. Bind coefficients to it again, because a coefficient
vector belongs to the schema that made it. Unknown and missing keys behave as they did before.

**Privacy.** The file has no training rows, and `schema.TrainingData` is `None`. That does not make it anonymous. Category
keys can be names or student numbers, and a center can be the mean of the training values.

**Types.** Numeric inputs and category keys can both use signed or unsigned integers of 8, 16, 32 or 64 bits and
their `NaInt<T>` forms. Numeric inputs also accept `decimal`, `Half`, `float`, `double` and the `NaFloat<T>` forms of
the last three. Keys also accept `string`, `bool`, `NaValue<string>` and `NaValue<bool>`. Other types cannot be saved.

**Comparers.** `string` keys can use `StringComparer.Ordinal` or `StringComparer.OrdinalIgnoreCase`. Other keys,
`NaValue<string>` included, use their default equality. A comparer that depends on a culture, or one of your own,
cannot be saved. A `SortedSet<string>` with no stated comparer sorts by culture, so give it `StringComparer.Ordinal`.

**Errors.** `Save` checks everything first. If it cannot save a schema it throws `NotSupportedException` and writes
nothing. `Load` throws `FormatException` for a file that is damaged, cut short, from a newer version or too large.
Each message starts with a fixed word, such as `UnsupportedComparer`, `UnknownVersion` or `Truncated`.

**Limits.** Both methods take a `SavedFileLimits` from `Axiotypic.Numerics.Serialization`. By default a design can have
100,000 columns and the readable part of a file can have 16 MiB. The time to load a regression fit grows with the cube of
its columns, so a program that loads files from other people should lower `MaxColumns` or `MaxFileBytes`. The checksum
finds accidental damage. It does not show who wrote a file.

[Rules for saved files](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md)
describes the layout. The [saved schema tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.Tests/SavedSchemaTests.cs)
show the exact text of version 1.

## Predict from a saved regression

A program that only predicts does not need the package that fitted the model. `RegressionPredictor` loads one small file,
takes a data frame and gives a mean for each row. To make the file, call `ToPredictor` on a
[fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#make-a-small-file-for-predictions).

This file has a Poisson model of visits. Site `a` had two visits in 4 hours, and site `b` had nine in 3 hours.

```csharp
using var file = File.OpenRead("visits.predictor");
var predictor = RegressionPredictor.Load(file);
ReadOnlyDataFrame days =
[
    ReadOnlySeries.Create(["b", "a"], name: "site"),
    ReadOnlySeries.Create([2, 10], name: "hours"),
];
double[] visits = predictor.Predict(days);                        // About 6 and 5, for the hours in each row
double[] perHour = predictor.Predict(days, PredictionScale.Rate); // About 3 and 0.5
```

```fsharp
let predictVisits path =
    use file = File.OpenRead path
    let predictor = RegressionPredictor.Load file

    let days =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "b"; "a" |], name = "site"),
            ReadOnlySeries.Create([| 2; 10 |], name = "hours")
        )

    predictor.Predict days, predictor.Predict(days, PredictionScale.Rate)
```

The numbers have the same bits as those of `PredictMean` on the fit, on the same kind of processor. `Predict` without a
scale uses the scale of `PredictMean`, and `predictor.DefaultScale` [names it](#name-the-scale-of-a-prediction).

**Columns.** `predictor.Inputs` gives the name, the type and the roles of each column that a frame needs. Names and types
must match exactly. Extra columns are ignored. To report every problem with the columns at once, call
`frame.Check(FrameSchema.Create([.. predictor.Inputs]))`.

| Problem | Result |
| --- | --- |
| A number or a category is missing, also in the column of the offset, exposure or trials | NaN for that row |
| A category is unknown | `ArgumentException` that names the column and the row |
| A group is unknown or missing | The same |
| An exposure is not positive, or a number is infinite | The same |
| A column is missing, appears twice or has another type | `ArgumentException` that names the column |
| The fit has groups and a [very large offset](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#very-large-offsets), so the mean would have too few digits | `InvalidOperationException` that names the row |

**Expected successes.** A binomial model gives the probability of one success. To multiply it by the trials of each row,
use `PredictionScale.ExpectedSuccesses`. The predictor must know the column with the number of trials. It takes the name
from the fit, or from `PredictorOptions.TrialsColumn`.

**One interface for several models.** `IFramePredictor` has `Inputs`, `Predict` and `PredictInto`. The
[ridge regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#save-a-fitted-predictor)
of MachineLearning has the same interface, so one service can hold both kinds of model.

```csharp
static double[] Score(IFramePredictor model, IReadOnlyDataFrame frame) => model.Predict(frame);
```

```fsharp
let score (model: IFramePredictor) (frame: IReadOnlyDataFrame) = model.Predict frame
```

**Privacy.** The file has no training rows, and `predictor.TrainingData` is `None`. That does not make it anonymous.
Category and group keys can be names. If a group had one training row, its effect describes that row. The file of a
Gaussian fit can hold one training response and one value of each predictor exactly.

**Errors, types and limits** are those of a [saved schema](#save-and-load-a-schema).
[Rules for saved files](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-regression-predictor)
lists the fields.

## Use one plan in several studies

An `AnalysisPlan` states a question before anyone looks at the data. It holds a formula, the unit of each number, the rows
that a study must supply, and the quantities to estimate. Save it once. Each study then loads the same file and binds its
own rows, in C# or F#. The types for plans and for the records of their runs are in the namespace
`Axiotypic.Statistics.Modeling.Plans`.

This plan compares the log odds of success in B with those in A at age 12. That comparison is the *estimand*,
the quantity we want to estimate. If the probability of success is p, the odds are p / (1 − p).
For example, probabilities of 0.75 in B and 0.5 in A give odds of 3 and 1. The log odds ratio is ln(3 / 1),
about 1.10. Swapping the groups reverses its sign. Equal probabilities give a log odds ratio of zero.

```csharp
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

var years = Formula.Continuous<double>("age", Center.At(10));
var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var at12 = Profile.Empty.With("age", 12d);

var plan = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + years * arm))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")));

using (var file = File.Create("study.plan.json"))
{
    plan.Save(file);
}
```

An F# program can load this file and supply the rows for one study. The grid comes from the study protocol.
It calls for three groups at each of three ages, with 20 trials in each of the nine rows. Here we check this
study on its own. [A replication](#replicate-a-study) also compares it with a previous run.

```fsharp
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling.Plans

let frame = DataFrame()
frame.Add(Series.Create([| 1 .. 9 |], name = "cell"))
frame.Add(Series.Create([| 10.; 12.; 14.; 10.; 12.; 14.; 10.; 12.; 14. |], name = "age"))
frame.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
frame.Add(Series.Create([| 5; 8; 11; 7; 10; 13; 9; 12; 15 |], name = "successes"))
frame.Add(Series.Create(Array.create 9 20, name = "trials"))

let plan =
    use file = File.OpenRead "study.plan.json"
    AnalysisPlan.Load file

let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.0; 12.0; 14.0 |], 20)
let request = RunRequest.Original(9203UL).WithExpectedGrid grid
let data = StudyData.FromFrame("replication", "v1", frame).WithUnit("age", "year")

for issue in plan.Check(data, request).Issues do
    printfn $"{issue}"

let bound = plan.Bind(data, request)
let effect = bound.Resolve "B-A-at-12"
```

The contrast takes the B coefficient plus twice the age-by-B coefficient. The multiplier is 12 − 10 = 2.
Fit `bound.Specification` with a binomial method, then evaluate `effect.Contrast` with its coefficients.
`Check` and `Bind` perform the same checks. Neither fits a model. `Bind` throws if an issue blocks the study.
To save the answer as well, [record what each method did](#record-what-each-method-did).

**What the check finds.** Each issue has a code, a message and, where it applies, a column, a row, an estimand or a
method. Messages can shorten long names. Use the issue's properties for the full names.

| Question | Codes that block the study |
| --- | --- |
| Is the plan complete, and does the request suit it? | `PlanIncomplete`, `ExpectedGridRequired`, `ExpectedGridUnused` |
| Can each column be used? | `ColumnUnavailable`, `UnitMismatch`, `MissingValue`, `InvalidValue`, `UnexpectedLevel`, `DuplicateRowKey` |
| Does the study have the rows that it planned? | `MissingCell`, `DuplicateCell`, `UnexpectedCell`, `TrialCountMismatch` |
| Can the model and each estimand be calculated? | `DesignUnavailable`, `RequiredGroupMissing`, `EstimandUnsupported`, `OutsideObservedRange` |

The check stops before the last group if an earlier one has an issue. Correct those rows first, then check again.

- **A grid finds a row that is absent.** Eight complete rows can fit the model above even though the ninth was lost. Write
  the grid from the protocol. A grid made from the data cannot show that a row is missing.
  The check names about the first 2,000 missing cells. One more issue then says how many it leaves out.
- **A unit is a statement about the data.** The check compares the text exactly, so `year` and `years` differ. It does not
  convert values. Use `1` for a number with no unit.
- **An estimand can be impossible to calculate.** If every row has age 10, the rows say nothing about a change with age.
  The code is then `EstimandUnsupported`, and permission to extrapolate does not change it.
- **Extrapolation needs permission.** Rows at ages 8 and 10 give a value at age 12 only if the line continues. The check
  compares each profile with the ages observed in its own group. Use `estimand.AllowExtrapolation()` in the plan to allow
  it. The issue then no longer blocks the study, and it stays in `bound.Notes`.
- **A learned center changes with the study.** `Center.Mean` gives another center for other ages. The coefficient of B then
  means something else, and so does a prior on it. The estimand keeps its meaning. The check adds the note
  `TransformLearned`. Use `Center.At` to keep the reference age the same.
- **The same prior on the coefficients can be another prior on the estimand.** `effect.UnitPriorVariance` is the variance
  of the estimand before any data, if each coefficient has an independent prior with variance 1. With `Center.At(10)` it
  is 5 in every study. With `Center.Mean` it is 5 in a study with a mean age of 10, and 1 in a study with a mean age of
  12.

**What a plan can hold.** The formula must be `Formula.Binomial` over two named columns, with a logit link and a list of
levels for each category. It can have numeric inputs, categories and interactions of two. `AnalysisPlan.Create` throws
`NotSupportedException` for an offset, for effects that vary by group, for one common number of trials and for another
family. It throws `ArgumentException` for a category with no levels.

**Predict for a reference population.** Add a [population target](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/statistical-replication.md#predict-for-one-reference-population)
with `WithPopulation` to predict for the same mix of trials in each study. A plan needs at least one estimand or a
population to bind. Use `bound.Population` for the population and `bound.Resolve` for a log odds ratio. The check
requires the study to determine each cell's logit. A cell outside the observed ranges needs
`target.AllowExtrapolation()` and leaves a note with the target's ID.

For example, if the reference population has 30 trials at one age and 70 at another, predicted probabilities
of 0.2 and 0.6 give 30 × 0.2 + 70 × 0.6 = 48 expected successes. Divide by 100 for a probability of 0.48 per
trial. Averaging the two probabilities equally would give 0.4 and would describe a different population.

**What a check cannot show.** It cannot show that two studies are independent, that a unit is true, or that someone wrote
the plan before they saw the data. It compares one number at a time with its range. With two numeric inputs, each can lie
in its range even if no row has both values together. A method can also refuse a study that passes. For example, a study
with no rows in group C can still compare A with B, but `FitBinomial` needs every coefficient.

**Large numbers.** Give a number a center if it is very large next to its steps, such as a time in Unix seconds. Without
one, rounding can hide whether the rows determine an estimand, and the check can then give the wrong answer. A center
does not help if one number is a fixed multiple of another in every row, and a profile departs from that by very little,
such as by 1 where the numbers reach 2e13. The check can then accept an estimand that the rows do not determine.

**Privacy.** A plan holds no rows, and its levels can still be names. A message gives the row of a repeated key or of an
unknown category, and not the key or the category. It can still quote a group that the plan or the grid names, or a number
from the study, such as an age or a count. Keep it as private as the data.

The file is plain JSON that people can read and compare. [Rules for saved files](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-an-analysis-plan)
lists its fields. The [plan tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.Tests/PlanCheckTests.cs)
break one thing at a time, and the [F# tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.FSharp.Tests/AnalysisPlanTests.fs)
exchange a plan and a record with a C# program.

### Record what each method did

A plan can also name its methods. A `MethodSpec` holds the settings and names one or more log odds ratios to report.
Population predictions are separate. A method that draws random numbers also states how many streams it needs. The
seed in each request then gives those streams.

```csharp
using Axiotypic.Numerics.RandomNumbers;

plan = plan
    .WithMethod(MethodSpec.Create("wald", "wald-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9)))
    .WithMethod(MethodSpec.Create("nuts", "nuts-logit", 1, "B-A-at-12")
        .WithSettings(MethodValues.Empty.With("chains", 4).With("warmup", 1000).With("draws", 2000)
            .With("priorStandardDeviation", 1))
        .WithStreams(RandomStreamOperation.BayesianFit, 4));
```

**State the streams of every method that draws random numbers.** A method with neither `WithStreams` nor
`WithUnknownStreams` counts as one that draws none. Nothing can check that. If you leave the streams out of a sampler, two
studies can use the same seed, and the check gives no warning. Use `WithUnknownStreams` for a sampler with its own
generator or its own seed. A replication of a run with random methods then blocks that sampler. The methods that draw no
random numbers can run.

Modeling runs no method. Run each one yourself with the settings of the plan, then record its outcome. `Finish` makes a
`RunRecord`, which holds the plan, the request and the answers, and no rows. This example fits the first method with
[Axiotypic.Statistics.Regression](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/src/Axiotypic.Statistics.Regression).

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;

DataFrame frame =
[
    Series.Create(["o1", "o2", "o3", "o4", "o5", "o6", "o7", "o8", "o9"], name: "cell"),
    Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
    Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "successes"),
    Series.Create([10, 10, 10, 10, 10, 10, 10, 10, 10], name: "trials")
];
var data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");
var request = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], 10));

var bound = plan.Bind(data, request);
var fit = GeneralizedLinearModel.FitBinomial(bound.Specification, maxIterations: 50, tolerance: 1e-9).GetFitOrThrow();
var estimate = fit.Estimate(bound.Resolve("B-A-at-12").Contrast)[0];
var (lower, upper) = estimate.GetConfidenceInterval(0.95);

var run = bound.StartRun();
run.Record(MethodOutcome.Succeeded(bound, "wald",
[
    ReportedEffect.Create("B-A-at-12", EstimateKind.MaximumLikelihood, estimate.Estimate, 0.95, lower, upper,
        MethodValues.Empty.With("standardError", estimate.StandardError)),
]));
// We have not run the sampler, so Finish will mark it NotAttempted.

using (var file = File.Create("original.run"))
{
    run.Finish().Save(file);
}
```

The estimate is on the log odds scale. Its 95% confidence interval uses the estimated standard error. Under the
model assumptions, this procedure aims to cover the true log odds ratio in about 95% of repeated samples.
A Bayesian 95% credible interval instead contains 95% of the posterior probability given the data, model and prior.

`WaldLogit` in that package [does the same in one call](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#run-logistic-regression-from-an-analysis-plan).
It reads the settings from the plan, and it also records a study that has no fit. `BayesianLogit` in Axiotypic.Statistics.Bayesian
[samples the second method](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Analysis-plans.md).
Add that method with `BayesianLogit.Plan`, because `BayesianLogit.Run` refuses a plan that leaves out a setting. The one
above leaves out several to keep the example short.

Another program can read the answers without the data. Printing a record leaves out both fingerprints. Keep the
report private because a reason or a note can quote numbers from the study.

```csharp
using var file = File.OpenRead("original.run");
var original = RunRecord.Load(file);
Console.WriteLine(original);
```

```fsharp
let original =
    use file = File.OpenRead "original.run"
    RunRecord.Load file

printfn "%O" original
```

- **A record shows every method of the plan.** A method with no outcome gets the status `NotAttempted`. The status of the
  record is `Succeeded` only if every method succeeded, and `Partial` if some did.
- **A method that did not succeed has no estimate.** `Effect` then throws. Use `MethodSucceeded` to ask first.
- **Two fingerprints describe the rows.** `RowFingerprint` covers the keys, the values in the columns the plan uses
  and the order of the rows. With a grid, `ObservedCellFingerprint` covers the group, grid value, trials and successes
  regardless of row order. If two studies have the same one, look for a copy. Counts can also agree by chance.
- **`Environment` says what made the record.** It has the version of the library, the version of .NET, the operating
  system, the kind of processor and the width of its vectors. The same calculation can give other last digits if one of
  these differs. If your own numbers differ from a record, compare its `Environment` with `RunEnvironment.Current` first.
- **Keep a record as private as the data.** It has no rows. With a small study, someone can still try each possible count
  until a fingerprint matches.
- **A record from someone else can have control characters in its names.** A reason and the text of a set of values show
  them as escapes. A name such as `MethodId` keeps them, so check it before you print it to a terminal.

A record says what the caller reported. It does not check that the estimate came from these rows or from these settings.
[Rules for saved files](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-a-run-record)
lists its fields.

### Replicate a study

A replication asks the same question of new, independent data. `RunRequest.Replicate` takes the record of the first study.
The check then also looks for signs that the two studies are not independent. Say in your own words why they are. In the
next examples, `data` is the new study with ages 10, 12 and 14 from the [F# example](#use-one-plan-in-several-studies).
Use the plan in `original.run`, which includes the methods added after saving `study.plan.json`.

```csharp
RunRecord original;
using (var file = File.OpenRead("original.run"))
{
    original = RunRecord.Load(file);
}

var request = RunRequest.Replicate(original, 9203, "Other schools, and no pupil took part in both")
    .WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
var bound = original.Plan.Bind(data, request);
var run = bound.StartRun();
if (!bound.IsBlocked("wald"))
{
    run.Record(WaldLogit.Run(bound, "wald").Outcome);
}
```

```fsharp
open Axiotypic.Statistics.Regression

let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.0; 12.0; 14.0 |], 20)

let request =
    RunRequest.Replicate(original, 9203UL, "Other schools, and no pupil took part in both").WithExpectedGrid grid

let bound = original.Plan.Bind(data, request)

let run = bound.StartRun()

if not (bound.IsBlocked "wald") then
    run.Record(WaldLogit.Run(bound, "wald").Outcome)
```

For a blocked method, record `MethodOutcome.Blocked` with its reason from `bound.Notes`. The `Scope` of each issue
tells you what it stops.

| Code | Scope | What it means |
| --- | --- | --- |
| `SameStudy` | `Plan` | The new study has the name of the first one. `Bind` throws. |
| `PlanChangeUnexplained` | `Plan` | The first study had another plan, and the request does not say why. `Bind` throws. |
| `PlanUnchanged` | `Plan` | The request says why the plan was changed, and it was not. `Bind` throws. |
| `StreamOverlap` | `Method` | The method would draw some of the random numbers of the first run again. Use another seed. The other methods can run. |
| `StreamIdentityUnknown` | `Method` | The check cannot tell whether the method would draw some of the random numbers of the first run again. Another seed does not help. The other methods can run. |
| `PlanChanged` | `Comparison` | The two studies have different plans, and the request says why. This blocks no method. |
| `SuspectedReuse` | `Comparison` | The two studies have the same counts. This blocks no method. Find out why before you compare the studies as independent. |
| `ReuseNotChecked` | `Comparison` | The plan has no grid, or the first plan did not describe the same one. The check can miss a copy, such as one with other keys or another order. This is a note and blocks nothing. |

- **Equal counts do not prove a copy, and other counts do not prove independence.** Two small studies can have equal
  counts by chance. The check does not find a copy with one count changed, or a person who took part in both studies.
- **Two studies need different random numbers.** With the same seed, the random errors of a sampler can be alike in
  both. A comparison that treats them as independent then states the wrong uncertainty.
- **Another seed does not help if the streams are unknown.** The check then blocks each random method that it cannot
  compare. If only the earlier sampler had unknown streams, that is every random method of the new study. The check also
  blocks a method that draws random numbers in only one of the two plans, if its name and kind are the same.
- **The check looks at one earlier run.** If that run was itself a replication, compare with the first study separately.
- **The new record says what it replicates.** `record.Request.Parent` has the name, the fingerprints and the streams of
  the first study, its plan, and your statement. It has none of the estimates. Nothing checks the statement.

### Change the plan of a replication

A replication normally has the plan of the first study. If you have to change the plan, for example to use a wider prior,
say why with `WithPlanChange`. Without a reason, `Bind` throws. Here we reload the plan saved before adding
methods and add them again, changing only the prior standard deviation of the sampler from 1 to 2.

```csharp
using var planFile = File.OpenRead("study.plan.json");
var sampler = original.Plan.Methods[1];
var plan = AnalysisPlan.Load(planFile)
    .WithMethod(original.Plan.Methods[0])
    .WithMethod(sampler.WithSettings(sampler.Settings.With("priorStandardDeviation", 2)));
var request = RunRequest.Replicate(original, 9203, "Other schools, and no pupil took part in both")
    .WithPlanChange(PlanChangeKind.PlannedAmendment, "The first prior was too narrow")
    .WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [10, 12, 14], 20));
var bound = plan.Bind(data, request);
foreach (var difference in PlanDifference.Find(original.Plan, plan))
{
    Console.WriteLine(difference); // method 'nuts', settings.priorStandardDeviation: changed from 1 to 2
}
```

```fsharp
let sampler = original.Plan.Methods[1]
let plan =
    use file = File.OpenRead "study.plan.json"
    AnalysisPlan.Load(file)
        .WithMethod(original.Plan.Methods[0])
        .WithMethod(sampler.WithSettings(sampler.Settings.With("priorStandardDeviation", 2.0)))

let request =
    RunRequest
        .Replicate(original, 9203UL, "Other schools, and no pupil took part in both")
        .WithPlanChange(PlanChangeKind.PlannedAmendment, "The first prior was too narrow")
        .WithExpectedGrid grid

let bound = plan.Bind(data, request)

for difference in PlanDifference.Find(original.Plan, plan) do
    printfn $"{difference}"
```

- **A changed plan holds back the comparison, and blocks no method.** The issue `PlanChanged` lists the first five
  differences. Two estimates from different plans can differ because the plans do. Find out whether both still answer
  the same question before you compare them. `FrequentistComparison` in Axiotypic.Statistics.Regression and
  `BayesianComparison` in Axiotypic.Statistics.Bayesian still compare two estimates if the plans differ only in their
  name, in another method or in another estimand.
- **`PlanDifference.Find` lists everything that differs.** Each difference has the `Part` of the plan, the `Name` of
  the input, estimand or method, the `Field`, and both values as JSON. A new name for the plan is also a difference,
  and so is another order. The list does not say which differences matter.
- **Say when the plan was changed.** Use `PlannedAmendment` only if nobody had seen an outcome of the new study.
  Otherwise use `ExploratoryAnalysis`. Nothing checks this choice.
- **The new record holds both plans.** `record.Request.Parent.Plan` is the first one.
  `record.Request.Parent.PlanChange` has your reason.

### Replay a run

A replay checks whether repeating the calculation on the original rows gives the recorded numbers.
`RunRequest.Replay` takes the seed and grid from the record. Here `data` must be the
[original study](#record-what-each-method-did) with ages 8, 10 and 12, including its original row keys.

```csharp
var bound = original.Plan.Bind(data, RunRequest.Replay(original));
var fit = GeneralizedLinearModel.FitBinomial(bound.Specification, maxIterations: 50, tolerance: 1e-9).GetFitOrThrow();
var estimate = fit.Estimate(bound.Resolve("B-A-at-12").Contrast)[0];
var (lower, upper) = estimate.GetConfidenceInterval(0.95);

var run = bound.StartRun();
run.Record(MethodOutcome.Succeeded(bound, "wald",
    [ReportedEffect.Create("B-A-at-12", EstimateKind.MaximumLikelihood, estimate.Estimate, 0.95, lower, upper)]));

var comparison = ReplayComparison.Compare(original, run.Finish(), tolerance: 1e-9);
Console.WriteLine(comparison);
```

```fsharp
let bound = original.Plan.Bind(data, RunRequest.Replay original)
let run = bound.StartRun()
run.Record(WaldLogit.Run(bound, "wald").Outcome)
let comparison = ReplayComparison.Compare(original, run.Finish(), 1e-9)

printfn "%O" comparison
```

In these examples the Wald estimates should match in the same environment. Neither run has a sampler estimate,
so the sampler comparison and the overall result are `Inconclusive`. The report shows the largest absolute
difference across the estimate and interval endpoints. Both environments appear unless everything matches.

Call `original.Plan.Check(data, request)` before binding to inspect any issues. Here `request` is the replay request.
`Bind` throws if the study differs from the one in the record.

| Code | What it means |
| --- | --- |
| `ReplayPlanChanged` | The plan is not the one in the record. The message lists the first five differences. |
| `ReplayStudyChanged` | The study has another name, or it is another version of the data. |
| `ReplayRowsChanged` | The row count or a fingerprint differs. Even if grid counts match, check the keys, row order and other inputs. |

The comparison has a `Result` for each estimate, for each method and for the whole run.

| Result | What it means |
| --- | --- |
| `Match` | The numbers are equal, or they differ by no more than your tolerance. |
| `Mismatch` | The numbers differ by more than that. An estimate of another kind, or an interval with another level, is also a mismatch. |
| `Inconclusive` | A method gave no estimate in one of the runs. Or the numbers differ, the environments differ too, and you gave no tolerance. |

- **The tolerance applies only between two environments.** In the same environment, any difference is a mismatch. In
  another one, the last digits can differ for no important reason. Only you can say how large a difference matters.
- **One tolerance applies to every method.** It is on the scale of the estimand, such as log odds. A sampler can turn a
  difference in the last digit into other draws, so its estimates can differ by much more than those of a direct fit. Compare
  a second time with a larger tolerance for it, and read `Methods` for that method only.
- **`Details` are not compared.** They can have values that change in every run, such as a time.
- **The printed text has both environments unless everything matches.** They can suggest a cause, and they do not prove
  one. The number of threads is not in them.
- **A match does not show that the plan is right.** It also does not show that a new study would find the same effect.
  Nothing checks that you ran the methods again and did not copy the numbers.

### Share a report of a run

A record stays private. `PublicReport` takes from it what others can read. The report has the whole plan, the names and
size of the study, the seed, the status of every method, the rounded estimates and a general description of each issue.
It leaves out the rest unless you release it. It also lists what it leaves out, and what a reader cannot check without
that.

A `Disclosure` has what only you can say: whether you planned the analysis, where the code is, and how to get the rows.
It also names each private part that you decide to release.

```csharp
RunRecord original;
using (var file = File.OpenRead("original.run"))
{
    original = RunRecord.Load(file);
}

var disclosure = Disclosure.Create(AnalysisKind.Planned,
        code: "https://example.org/task-success, commit 4f2a9c1",
        dataAccess: "Write to data@example.org. A committee decides within a month.")
    .WithRemark("No pupil had used the material before.")
    .ReleaseDetails("wald", "standardError");
var report = PublicReport.Create(original, disclosure);
Console.WriteLine(report); // Read all of it before you go on.

using (var file = File.Create("original.report.json"))
{
    report.Save(file);
}
```

```fsharp
let original =
    use file = File.OpenRead "original.run"
    RunRecord.Load file

let disclosure =
    Disclosure
        .Create(
            AnalysisKind.Planned,
            code = "https://example.org/task-success, commit 4f2a9c1",
            dataAccess = "Write to data@example.org. A committee decides within a month."
        )
        .WithRemark("No pupil had used the material before.")
        .ReleaseDetails("wald", "standardError")

let report = PublicReport.Create(original, disclosure)
printfn $"{report}" // Read all of it before you go on.

do
    use file = File.Create "original.report.json"
    report.Save file
```

The printed report has sections for the results, the plan, what the report leaves out and how to check it. This is a part
of it:

```text
Method  Estimand   Status        Estimate   Lower  Upper  Level  Meaning            Reason
------  ---------  ------------  --------  ------  -----  -----  -----------------  ------
wald    B-A-at-12  Succeeded         1.24  -0.452   2.93   0.95  MaximumLikelihood
nuts    B-A-at-12  NotAttempted
```

`MarkdownContentWriter` and `HtmlContentWriter` in Axiotypic.Content write the same report for a paper or a web page. The
saved file is JSON that people can read. `PublicReport.Load` reads it in either language.

| A report leaves out | To release it |
| --- | --- |
| The rows and their keys | You cannot. The record does not have them. |
| The fingerprints of the rows, for this study and an earlier one | You cannot. |
| The later digits of each number from a method | `WithSignificantDigits`. The default is 3, and 17 gives every number exactly. |
| The planned grid, with the number of trials in each cell | `ReleaseExpectedGrid` |
| Why a method failed or was blocked | `ReleaseReason`, for one method |
| Other values from a method, such as diagnostics | `ReleaseDetails`, for one method and by name. Without that, the report gives only their number. |
| Why a replication is independent, and why its plan was changed | `ReleaseEvidence` and `ReleasePlanChangeReason` |
| The words of each note in the record | You cannot. The report has a general description of each. Use `WithRemark` to say more. |

- **A report is not anonymous, and rounding does not make it so.** Someone who knows the number of trials in each cell can
  try every possible set of counts. In the example above, about 1.6 million sets of counts for groups A and B have an
  estimate. Only 40 of them give the estimate and the limits in the report, and all the digits would leave the same 40.
  With a small study, ask who could be recognized before you share even the estimates.
- **Read the whole report before you save it.** `ToString` shows everything that the file has. The names of the study, of
  the version of its data and of the levels in the plan are in every report. A name can identify a person or a school.
- **Making a report publishes nothing.** Only `Save` writes a file, and nothing sends it anywhere.
- **A hash is refused in a text from the study or its results.** A method can keep a SHA-256 hash of its draws, and a
  version can be named after one of a data file. Someone could test guesses about the rows against it. If anyone can get
  the rows, call `AllowHashes`. Nothing checks the plan for a hash, because a plan should have nothing from a study.
- **`Planned` is your statement.** Use it only if the plan was fixed before anyone saw an outcome. `Create` refuses it if
  the record says that the plan was changed after that. Nothing else checks it. If you registered the plan, name the
  place with `WithRegistration`.
- **You can check a report against its record.** Make it again with `PublicReport.Create(original, loaded.Disclosure)`,
  where `loaded` is the report from the file, and save it. The two files are equal if nothing from the record changed. What
  you said yourself is only in the report, so read that again. Keep the new file private until you have. A changed report
  can ask for more digits or for a private part, and `loaded.Disclosure` then releases it.
- **A reader without the record cannot check that.** The file has no checksum and no signature.

## Gaussian responses and offsets

Use the [nine-row design](#build-a-design) and [two prediction rows](#predict-on-new-rows).
For a Gaussian model with the identity link, the linear predictor is the predicted mean. A fixed offset
adds a known amount to each row without needing a coefficient column. Here we supply the coefficients
to illustrate prediction. They have not been estimated from the scores.

```csharp
double[] y = [2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1];
var baseline = Offset.Fixed([1d, 1, 1, 2, 2, 2, 3, 3, 3]);
var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, baseline);
var beta = schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
var trainingMeans = spec.PredictMean(beta);
var means = spec.PredictMean(prediction, beta, Offset.Fixed([0.5, 3.0])); // [1, 5.5]
```

```fsharp
let y = [| 2.1; 2.8; 3.0; 2.3; 3.1; 3.9; 2.4; 3.6; 4.1 |]
let baseline = Offset.Fixed([| 1.; 1.; 1.; 2.; 2.; 2.; 3.; 3.; 3. |])
let spec = RegressionSpec(design, Response.Gaussian(y), Link.Identity, baseline)
let beta = schema.BindCoefficients(ReadOnlySpan [| 0.; 0.25; 1.; -0.5; 0.5; -0.25 |])
let trainingMeans = spec.PredictMean beta
let means = spec.PredictMean(prediction, beta, Offset.Fixed([| 0.5; 3. |]))  // [| 1.; 5.5 |]
```

For B at age 12, the nonzero products are 2 × 0.25 for age, 1 × 1 for B and 2 × 0.5 for the interaction.
They add to 2.5. The new offset of 3 brings the mean to 5.5.

`Response.Gaussian` and `Offset.Fixed` copy spans and typed numeric series. Give each input a distinct name to
identify missing values. Unnamed responses and offsets use `response` and `offset`.

`spec.Missing` collects source coordinates from design, response and offset. NA and NaN retain their
positions. Infinite observations and offsets fail immediately. Predictions use the predictors and offsets
only, so a missing outcome has no effect on the supplied coefficients. Missing predictors and offsets
propagate as NaN. A non-finite prediction from complete inputs raises `OverflowException`.

The training overload uses the bound offsets. The overload taking a matrix requires explicit new offsets if training
used them, even for the same number of rows. It rejects offsets when training used none. Always use the training
schema to transform new rows and bind a finite coefficient vector. A separately built schema with matching column names
or width cannot establish compatibility.

## Count successes and trials

Use the [same design](#build-a-design) to model the number of successes in ten trials per row. The C# example
shows three ways to specify this model. The F# example uses the builder's design directly.

```csharp
using Axiotypic.Statistics.Modeling.Formulas;

var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var trials = Series.Create(Enumerable.Repeat(10, 9).ToArray(), name: "trials");
var spec = new RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit);
var direct = SeriesFormula.Binomial(hits, trials).On(SeriesFormula.Intercept +
    SeriesFormula.Continuous(age, Center.Mean) * SeriesFormula.Categorical(group));
var recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept +
    Formula.Continuous<double>("age", Center.Mean) * Formula.Categorical<string>("group"));
DataFrame frame = [hits, trials, age, group];
var bound = recipe.Bind(frame);
```

```fsharp
let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let trials = Series.Create(Array.create 9 10, name = "trials")
let spec = RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit)
```

Use `Response.Bernoulli(y)` for zeros and ones or `Response.Binomial(hits, 10)` for a common denominator. Each row
contributes one observation. Count inputs must be integral, fit in an Int32 and satisfy 0 ≤ successes ≤ trials. A named
recipe expects Int32 by default. Use `Formula.Binomial<T, TTrials>` for other numeric series. Missing counts retain their
own masks and row indices. Reductions reuse the original observations.

A row can have 0 successes in 0 trials, but a common denominator must be positive. A Bayesian model accepts such a row,
which adds nothing to its likelihood. `GeneralizedLinearModel` and `GeneralizedLinearMixedModel` refuse it, because it has
no proportion of successes. Leave out such rows first, for example with `SelectRows`.

For a binomial model, `LinearPredictor` returns log odds, including any offset. `InverseLink` converts one
log odds value to a probability per trial. Reuse the example numbers in
[`beta`](#gaussian-responses-and-offsets) to see how the link affects the answer. Here the numbers are on
the log odds scale. In the second row (A at age 10), only the intercept contributes. Its value is zero, so
the odds are exp(0) = 1, the probability is 1 / (1 + 1) = 0.5 and the expected count is 5.

```csharp
var eta = spec.LinearPredictor(beta);
var probabilities = Array.ConvertAll(eta, spec.InverseLink);
double expected = 10 * probabilities[1]; // 5
```

```fsharp
let eta = spec.LinearPredictor(beta)
let probabilities = Array.map spec.InverseLink eta
let expected = 10. * probabilities[1]  // 5
```

Use `spec.PredictMean(beta)` to get all the probabilities in one call. For new rows, both `LinearPredictor`
and `PredictMean` take the rows, coefficients and any fresh offsets. Multiply each probability by the new trial
count for expected successes. For a probability difference, apply the inverse link before subtracting.

## Count several categories per row

`Response.Multinomial([[3, 4, 3], [0, 0, 0]])` copies two observations of three categories each. The resulting
`MultinomialResponse` stores the six `Counts` in row order and gives `Trials` of 10 and 0. Use the same two or more
categories in each row. Each count must be nonnegative and each total must fit in an Int32. Use this table with the
[Bayesian Dirichlet-multinomial likelihood](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Likelihoods.md#divide-a-total-among-categories).
A `RegressionSpec` takes one response value per row and cannot take the table. To name the categories and add predictors,
[join the counts to a design](#join-class-counts-to-predictors).

## Labeled count tables

Use `Axiotypic.Statistics.Modeling.Tables` to declare the levels, including those absent from the observations. The last
axis varies fastest. For each site below, the first count is a failure and the second is a success.

```csharp
var site = TableAxis.Create("site", new[] { "west", "east", "north" });
var outcome = TableAxis.Create("outcome", new[] { 0, 1 });
var table = CountTable.Create(new[] { site, outcome }, new long[] { 3, 7, 0, 5, 0, 0 });
var totals = table.Margin(site);                    // 10, 5, 0
var sample = SamplingPlan.FixedBy(site).Apply(table);
bool empty = sample.IsEmptyStratum(2);              // true
```

```fsharp
let site = TableAxis.Create("site", [| "west"; "east"; "north" |])
let outcome = TableAxis.Create("outcome", [| 0; 1 |])
let table = CountTable.Create([| site; outcome |], [| 3L; 7L; 0L; 5L; 0L; 0L |])
let totals = table.Margin(site)
let sample = SamplingPlan.FixedBy(site).Apply(table)
let empty = sample.IsEmptyStratum(2)
```

East has five successes and zero failures. A failure was possible, so the zero stays in the design.
North has no trials. Its total remains visible, but its cells have no active rows under this sampling plan.

Use `SamplingPlan.Poisson` for independent counts or `SamplingPlan.FixedTotal` for one positive fixed total.
Use `CellMask.Create(allowed)` to exclude impossible cells. Every excluded count must be zero.
A fixed profile with no possible cells lies outside `StratumSupport`.

For individual observations use `CountTable.FromFrame(frame, axes)`. For counts already grouped by key, use
`CountTable.FromCells(frame, axes, "n")` with a noncategorical Int32 or Int64 column. Both read typed columns by
ordinal name. The first counts repeated keys and the second rejects them. Missing or unknown keys fail with the row
number. Omitted combinations have zero count. Level equality follows the key type's default rules, including ordinal
string comparison. A categorical column must have compatible equality rules, and every key must still belong to its
declared categories. A label is only for display.

`Project` keeps the named axes in the requested order. A projected cell is possible whenever any contributing cell
is possible. `Reorder` requires every axis. Both keep the table's labels even if the selector has a different label.
After either operation, `OriginalCellMap[i]` gives the new position of original cell `i`, and `SourceRowMap[r]` gives
the current cell of input row `r`. Both maps include cells with count zero. Dense input has no source rows.

The default limit is 1,048,576 cells before exclusions. Set `maxCells` on a factory to change it for that operation.
Products and totals must fit in Int64. A frame also needs one Int32 per input row for the row map. Individual
observations can outnumber cells. Grouped counts allow at most one row per cell. Tables carry no offsets.

## Join class counts to predictors

Suppose that each person chooses the bus, the car or walking. The *classes* are the three choices. A *profile* is one
combination of predictor values, with a fixed number of people. A `CategoricalResponseSpec` holds the class labels, one
row of counts per profile and one design row per profile. Every class uses the same design columns. The specification
only describes the data. No package here fits it yet.

Use `Create` for counts already in rows. This suits a continuous predictor, such as a distance.

```csharp
var choice = TableAxis.Create("choice", new[] { "bus", "car", "walk" });
var response = Response.Multinomial([[4, 1, 5], [3, 6, 0]]);
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("distance", [0.5, 4.0]).Build();
var spec = CategoricalResponseSpec.Create(choice, response, design);
```

```fsharp
let choice = TableAxis.Create("choice", [| "bus"; "car"; "walk" |])
let response = Response.Multinomial(ReadOnlySpan [| [| 4; 1; 5 |]; [| 3; 6; 0 |] |])
let design =
    DesignMatrixBuilder().Intercept().Continuous("distance", ReadOnlySpan [| 0.5; 4.0 |]).Build()
let spec = CategoricalResponseSpec.Create(choice, response, design)
```

The rows have no labels, so keep the counts and the predictors in the same order. Use `FromTable` when a `CountTable`
holds the counts. The classes can be any axis, and the other axes label the profiles.

```csharp
var region = TableAxis.Create("region", new[] { "north", "south" });
var table = CountTable.Create(new[] { region, choice }, new long[] { 4, 1, 5, 3, 6, 0 });
var byRegion = new DesignMatrixBuilder().Intercept()
    .Categorical<string>("region", ["north", "south"], ["north", "south"]).Build();
var labeled = CategoricalResponseSpec.FromTable(table, choice, byRegion);
```

```fsharp
let region = TableAxis.Create("region", [| "north"; "south" |])
let table = CountTable.Create([| region; choice |], [| 4L; 1L; 5L; 3L; 6L; 0L |])
let keys = [| "north"; "south" |]
let byRegion =
    DesignMatrixBuilder().Intercept().Categorical("region", ReadOnlySpan keys, ReadOnlySpan keys).Build()
let labeled = CategoricalResponseSpec.FromTable(table, choice, byRegion)
```

The profiles follow the order of the other axes, and the last of those varies fastest. If a predictor has the name of
an axis, `FromTable` checks that each design row holds the right key in the same type. The predictor must also have a
different value for each key. For example, `FromTable` refuses a factor that ignores case when the axis has the keys `A`
and `a`. It does not compare a predictor with any other name.

A profile with no trials keeps its row, and a class that no one chose keeps its column. A table stores Int64 counts, but
the count of each class and the total of each profile must fit in an Int32. `FromTable` refuses a larger number, and it
refuses a table with excluded cells.

## Compile a hierarchical count model

Use `Axiotypic.Statistics.Modeling.Tables` with `Axiotypic.Statistics.Modeling`. Suppose that each site has a fixed
number of observations for each group. A log-linear model adds effects on the scale of the log of
the expected cell count. This works even when the observed count is zero. The site-by-outcome and group-by-outcome
terms let the odds of success depend on site and group. Without a three-way term, the group odds ratio is the same
at both sites. The sampling plan adds the site-by-group term for the fixed totals. The design therefore has an
intercept, three main effects and three two-way interactions.

```csharp
var site = TableAxis.Create("site", new[] { "west", "east" });
var group = TableAxis.Create("group", new[] { 0, 1 });
var outcome = TableAxis.Create("outcome", new[] { "no", "yes" });
var table = CountTable.Create(new[] { site, group, outcome }, new long[] { 46, 9, 34, 29, 32, 19, 28, 37 });
var terms = GeneratorSet.Maximal(Generator.Of(site, outcome), Generator.Of(group, outcome));
var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(site, group));
var coding = CodingOptions.Sum.With(outcome, Coding.Treatment("no"));
var design = spec.Compile(coding);
var intercept = design.GetColumn(0);
var reduced = spec.Reduce(Generator.Of(group, outcome));
```

```fsharp
let site = TableAxis.Create("site", [| "west"; "east" |])
let group = TableAxis.Create("group", [| 0; 1 |])
let outcome = TableAxis.Create("outcome", [| "no"; "yes" |])
let counts = [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |]
let table = CountTable.Create([| site; group; outcome |], counts)
let terms = GeneratorSet.Maximal(Generator.Of(site, outcome), Generator.Of(group, outcome))
let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(site, group))
let coding = CodingOptions.Sum.With(outcome, Coding.Treatment("no"))
let design = spec.Compile(coding)
let intercept = design.GetColumn(0)
let reduced = spec.Reduce(Generator.Of(group, outcome))
```

Each generator includes all of its lower-order effects. Reordering or repeating an axis does not change the set.
An axis must match the table by ordinal name, key type and ordered keys. The table supplies the display labels.
Terms follow increasing interaction order, then table position. The required intercept and every subset of the
conditioning margin have `IsProtected` set. `Reduce` removes one unprotected maximal term and retains its proper
subsets. Remove higher interactions first. The original specification remains available for comparison.

`Compile()` uses the first level as the treatment reference. `CodingOptions.With` looks up the reference key
immediately and keeps its position in the level order. Use `CodingOptions.Sum` to give the last level
a value of −1 in each contrast. A column recipe lists one positive level per axis of its term. Multiply those
contrasts in term order, with the last contrast varying fastest across columns. `EvaluateCell` uses the full
cell order. `GetColumn` returns one vector in active row order for use with `DesignMatrixBuilder.Continuous`.
A singleton axis contributes no contrast. Compilation keeps all candidate columns, including aliases.

If you supply an `Offset` to `LogLinearSpec.Create`, give one finite value for every cell of the input table,
including excluded cells. The design selects counts and offsets with `RowToCell`. For an input frame row `r`,
use `design.CellToRow[table.SourceRowMap[r]]` to find its active row.
A result of −1 means an excluded cell or an empty fixed profile. Inspect the support and sample to tell them apart.

The default budgets of 4,096 distinct terms and 1,024 columns include the intercept and protected terms.
`maxTerms` and `maxColumns` apply to one specification. The checks precede column generation, so a mask or a
numerical alias cannot make an oversized request fit. The compiler stores recipes and row maps and evaluates
columns on demand. A numerical consumer decides rank and fits the model.

## Model event counts and exposure

If two observations have the same event rate but one lasts twice as long, it has twice the expected count.
Adding log(hours) to the log rate multiplies the rate by hours when we exponentiate. For example, with
a rate of three events per hour and a zero slope, the expected counts below are 3, 6 and 3.

```csharp
var events = Series.Create([0, 2, 4], name: "events");
var hours = Series.Create([1d, 2, 1], name: "hours");
var x = Series.Create([-1d, 0, 1], name: "x");
var counts = SeriesFormula.Poisson(events).On(SeriesFormula.Intercept + x,
    offset: Offset.LogExposure(hours));
var formula = Formula.Poisson("events").On(Formula.Intercept + Formula.Continuous<double>("x"),
    offset: Formula.LogExposure("hours"));
var coefficients = counts.Design.Schema.BindCoefficients([Math.Log(3), 0]);
var expected = counts.PredictMean(coefficients); // Approximately [3, 6, 3]
```

```fsharp
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let events = Series.Create([| 0; 2; 4 |], name = "events")
let hours = Series.Create([| 1.; 2.; 1. |], name = "hours")
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let counts = Poisson(events).On(Intercept + Effect x, offset = Offset.LogExposure hours)
let coefficients = counts.Design.Schema.BindCoefficients(ReadOnlySpan [| log 3.; 0. |])
let expected = counts.PredictMean coefficients  // Approximately [| 3.; 6.; 3. |]
```

The builder equivalent uses `Response.Poisson(events)`, `Link.Log` and the same offset. Counts must be non-negative
integers in the Int32 range. A missing count retains its row. Exposure must be finite and strictly positive, including
at prediction time. The model logs it once. Use fresh `Offset.LogExposure` for new rows of an exposure model and unit
exposure to predict the rate. Use `Offset.Fixed` for contributions already on the log scale.

`LinearPredictor` includes the log exposure once. `InverseLink` exponentiates its argument and can return
positive infinity on overflow. `PredictMean` checks the result and throws `OverflowException` with the row number.

## Record how often and how precisely each row was observed

`ObservationWeights` holds a frequency, a precision or both for each row. It copies the numbers.

```csharp
int[] people = [30, 10, 20, 20];
double[] measurements = [1, 4, 2, 2];
var frequency = ObservationWeights.Frequency(people);
var precision = ObservationWeights.Precision(measurements);
var both = ObservationWeights.Combine(frequency, precision);
```

```fsharp
let frequency = ObservationWeights.Frequency(ReadOnlySpan [| 30; 10; 20; 20 |])
let precision = ObservationWeights.Precision(ReadOnlySpan [| 1.; 4.; 2.; 2. |])
let both = ObservationWeights.Combine(frequency, precision)
```

A frequency is the number of observations that had exactly the values of the row. It is a whole number of zero or more.
A precision divides the variance of the row. It must be finite and positive. For example, the mean of four measurements
has a precision of 4 beside a single measurement. Neither is the number of trials of a binomial row, which belongs to the
response, or an exposure, which is an offset.

A `RegressionSpec` holds no weights. Pass them to `GlmSpec` in
[Axiotypic.Statistics.Regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#give-the-rows-weights),
which also shows how the two change a fit.

## Name the scale of a prediction

The same coefficients can give a probability, a number of successes or log odds. `PredictionScale` names each one, so
that a method can take the scale as an argument and its result can state it.

| Family | Scale of `PredictMean` | Other scales |
| --- | --- | --- |
| Gaussian | `Mean` | `LinearPredictor`, which equals the mean |
| Binomial | `Probability`, for one trial | `LinearPredictor`, the log odds, and `ExpectedSuccesses`, the probability times the trials |
| Poisson | `ExpectedCount`, with the exposure of the row | `LinearPredictor`, the log of the expected count, and `Rate`, for an exposure of one |

`PredictMean` has no scale argument. A [saved predictor](#predict-from-a-saved-regression) and the [Shapley explanations
of a formula][formula-shap] take one.

[formula-shap]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Modeling/README.md#choose-what-to-explain

## Contrasts and reduced specifications

Return to the [Gaussian specification and coefficients](#gaussian-responses-and-offsets).
A contrast is a weighted sum of coefficients. To compare two profiles, subtract their design rows to get
the weights. At age 12, B minus A gives `[0, 0, 1, 0, 2, 0]`. The intercept and shared age effect cancel.

```csharp
var bMinusA = Contrast.Difference(prediction, first: 1, second: 0, label: "B minus A at age 12");
var change = bMinusA.Evaluate(beta)[0]; // 2
var slopeDifferences = Contrast.ForTerm(interaction);
var equalSlopes = slopeDifferences.EqualTo(); // Both interaction coefficients equal zero
var joint = Contrast.Stack(bMinusA, Contrast.ForColumn(schema.Columns[1]));
var hypothesis = joint.EqualTo([2, 0.25]);
var additive = spec.Without(interaction);
```

```fsharp
let bMinusA = Contrast.Difference(prediction, 1, 0, "B minus A at age 12")
let change = bMinusA.Evaluate(beta)[0]  // 2
let equalSlopes = Contrast.ForTerm(interaction).EqualTo()
let additive = spec.Without interaction
```

The contrast is 1 + 2 × 0.5 = 2. The new offsets differ
by 2.5, so the predicted means differ by 4.5. A joint test of equal slopes asks whether both interaction
coefficients are zero. Use `Contrast.Linear(schema, weights)` for a custom row. `EqualTo` snapshots a target vector separately
from the estimate. [Regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md)
tests the hypothesis against a fit and rejects linearly dependent rows.

`contrast.AsTensorSpan()` has shape [restriction, coefficient]. Given a coefficient covariance matrix
V in schema order, `contrast.TransformCovariance(V, destination)` writes L V Lᵀ in restriction order.
The destination is square with one row and column per restriction. Strided views are supported.

`Without` projects existing columns without learning new transforms. The response and offset are shared. The reduced
specification retains the full model's `Missing` list for comparisons on the same sample. Its projected `Design.Missing`
describes only the retained predictors. `FullColumnIndices` maps each retained column to the original design across
successive reductions. Select each term from the current schema and remove dependent interactions first.

For fixed-design refits, `spec.WithResponse(response)` replaces the response of a complete specification
with a new one of the same family and row count. It preserves the original column indices through
successive reductions and reuses the schema, design, link and offset. See the
[bootstrap example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#bootstrap-a-nested-test).

For a [pairs bootstrap](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics.Regression/README.md#pairs-bootstrap-intervals),
`spec.SelectRows([2, 0, 2])` copies the third, first and third rows of a complete specification.
It selects the encoded predictors, response, trials and offsets together. It preserves the
schema and the column indices of reduced models even when a category disappears.

## Choose inputs and coding

- `Continuous("age", ages)` accepts numeric spans. Choose `Center.At(10)`, `Center.Mean`, `Scale.By(2)`
  or `Scale.SampleStandardDeviation`. The default transformation preserves units. The divisor must be
  finite and positive. A categorical series needs explicit numeric scores before continuous use.
- `Categorical("group", groups, levels: ["A", "B", "C"])` specifies keys for raw data. A typed series
  supplies its own category set. [Its order](#choose-the-reference-level) decides the reference level.
  The [category lookup](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/CategoryLookup.cs)
  preserves membership and retains unused levels. Unknown keys and equivalent duplicates are errors.
- Treatment coding uses the first level unless specified, for example `Coding.Treatment("B")`.
  `Coding.Sum()` encodes the last level as minus one in each column. `Coding.Indicators()` includes
  all levels. Use it for at most one factor, without an intercept or interactions involving that factor.
  Two full sets each sum to one, and interacting a full set with another main effect reproduces that
  effect when summed. A fit still needs to check rank for dependencies in the observed data.
- A model with no intercept needs a chosen coding for each category. `Gaussian(y).On(group)` is an error, and so is a
  builder with a category and no `Intercept()`. The message names each category and lists the changes that work.
  Add `Intercept` or use `Coding.Indicators()` to estimate every level. If one category uses `Coding.Indicators()`,
  the others need no choice. `Coding.Treatment("A")` holds level A at zero, and `Coding.Sum()` makes the level effects
  add to zero. R has no such error. It gives the first factor all its levels. The rule applies when you build a model.
  It does not apply to `spec.Without(intercept)` or to a schema that you load.
- Do not compare R² from a model with no intercept with R² from a model with one. With an intercept, R² uses
  the mean as its baseline. Without an intercept it uses zero. For the outcomes 10, 11 (A), 12, 13 (B) and 14, 15 (C),
  both models give the fitted values 10.5, 12.5 and 14.5. R² is 0.998 without an intercept and 0.914 with one.
- Missing input values retain their row and appear in `design.Missing`. Learning a center or scale requires
  complete training values and a finite result. With fixed transforms, a missing numeric observation
  affects only its own row. A missing category gives
  NaN across its coded columns and interactions. Select complete cases explicitly before training if needed.

See the [design and prediction tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.Tests/DesignMatrixTests.cs)
and [Gaussian and contrast tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.Modeling.Tests/RegressionSpecTests.cs).
The [Bayesian regression example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Statistics.Bayesian/README.md)
uses the same design in a differentiable model.
