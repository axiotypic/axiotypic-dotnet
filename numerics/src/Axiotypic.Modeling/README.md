# Axiotypic.Modeling

Build an immutable design from spans or typed Numerics series. Keep the resulting schema to encode
prediction data with the original column order, centers, scales and category rules. Gaussian, binomial and
Poisson responses, fixed offsets and contrasts are available.

You can [save a schema](#save-and-load-a-schema) and load it in a later run. Regression can also
[save a fit](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/README.md#save-and-load-a-fit),
which includes its schema and groups.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Build a design

```csharp
using Axiotypic.Modeling;
using Axiotypic.Numerics;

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

Use `schema.Term("age")` for a main effect. Look up an interaction by its two names in either order. A display label
such as `age:group` can also be a literal input name. Use the column's `Components` and its schema-local `TermId` to
recover its meaning. Keep column objects and coefficients with the schema that produced them.

## Specify a Gaussian model with a formula

For named series, import the opt-in operators in the file that declares the model. This example uses
the `age` and `group` series above.

```csharp
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var scores = Series.Create([2d, 3, 4, 3, 5, 7, 4, 6, 8], name: "score");
var direct = Gaussian(scores).On(Intercept + age * group);
var centered = Gaussian(scores).On(Intercept + Continuous(age, Center.Mean) * Effect(group));
```

`age * group` includes age, group and their interaction. Use `age + group` for main effects alone. Even two
numeric series cross under this import. `Cross(age, group)` and `Effect(age) * Effect(group)` work in both
C# and F#. Category metadata takes precedence over numeric storage. For a series without declared categories
use `Categorical(group, levels: ["A", "B", "C"])` to supply the keys. The series are read when `On` returns a
`RegressionSpec`. Pass `offset: Offset.Fixed(shifts)` to include known contributions.

For repeated fits, declare a [formula over names](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Modeling/Formula.cs)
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

See the [formula tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Modeling.Tests/FormulaTests.cs)
and the [F# consumer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/design-graph.fsx)
for examples that also check the compiled graph.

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
[Bayesian simulation](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md#predict-for-previously-unseen-groups),
`GroupIndex<T>.MapIncludingNew` preserves the fitted positions and appends distinct new keys in
first occurrence order. It uses `CategoryLookup<T>.Extend` and leaves the training lookup unchanged.
Missing keys still fail.

`Without` removes a population term. `SelectRows` also selects the local designs and group codes,
preserving the training transforms and group levels. A plain `PredictMean` call and ordinary
fixed-effect GLM fitting reject a specification with varying effects. Pass it to the
[mixed-effects solver](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/README.md#fit-a-mixed-effects-model).

## Predict on new rows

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

Columns match by ordinal name and exact element type. Extra series are ignored. Use
`frame.RequireUniqueSeries<double>("age")` to select a named training column with the same checks.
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
let save (schema: DesignSchema) path =
    use file = File.Create path
    schema.Save file

let load path =
    use file = File.OpenRead path
    DesignSchema.Load file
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
describes the layout. The [saved schema tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Modeling.Tests/SavedSchemaTests.cs)
show the exact text of version 1.

## Gaussian responses and offsets

The nine training rows above can also carry real-valued observations. A fixed offset contributes to
each row with coefficient one. It consumes no design column.

```csharp
double[] y = [2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1];
var baseline = Offset.Fixed([1d, 1, 1, 2, 2, 2, 3, 3, 3]);
var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, baseline);
var beta = schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
var trainingMeans = spec.PredictMean(beta);
var means = spec.PredictMean(prediction, beta, Offset.Fixed([0.5, 3.0])); // [1, 5.5]
```

Both factories copy spans and typed numeric series. Design, response and offset names must be distinct
so missing coordinates are unambiguous. Unnamed responses and offsets use `response` and `offset`.
`spec.Missing` collects source coordinates from design, response and offset. NA and NaN retain their
positions. Infinite observations and offsets fail immediately. Predictions use the predictors and offsets
only, so a missing outcome has no effect on the supplied coefficients. Missing predictors and offsets
propagate as NaN. A non-finite prediction from complete inputs raises `OverflowException`.

The training overload uses the bound offsets. The overload taking a matrix requires explicit new offsets if training
used them, even for the same number of rows. It rejects offsets when training used none. Always use the training
schema to transform new rows and bind a finite coefficient vector. A separately built schema with matching column names
or width cannot establish compatibility.

## Count successes and trials

```csharp
using Axiotypic.Modeling.Formulas;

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

Use `Response.Bernoulli(y)` for zeros and ones or `Response.Binomial(hits, 10)` for a common denominator. Each row
contributes one observation. Count inputs must be integral, fit in an Int32 and satisfy 0 ≤ successes ≤ trials. A named
recipe expects Int32 by default. Use `Formula.Binomial<T, TTrials>` for other numeric series. Missing counts retain their
own masks and row indices. Reductions reuse the original observations.

A row can have 0 successes in 0 trials, but a common denominator must be positive. A Bayesian model accepts such a row,
which adds nothing to its likelihood. `GeneralizedLinearModel` and `GeneralizedLinearMixedModel` refuse it, because it has
no proportion of successes. Leave out such rows first, for example with `SelectRows`.

For a binomial model, `LinearPredictor` returns log odds, including any offset. `InverseLink` converts one
log odds value to a probability per trial. With coefficients bound to the design schema, use either language
to inspect the two quantities.

```csharp
var eta = spec.LinearPredictor(beta);
var probabilities = Array.ConvertAll(eta, spec.InverseLink);
```

```fsharp
let eta = spec.LinearPredictor(beta)
let probabilities = Array.map spec.InverseLink eta
```

Use `spec.PredictMean(beta)` to get all the probabilities in one call. For new rows, both `LinearPredictor`
and `PredictMean` take the rows, coefficients and any fresh offsets. Multiply each probability by the new trial
count for expected successes. For a probability difference, apply the inverse link before subtracting.

## Count several categories per row

`Response.Multinomial([[3, 4, 3], [0, 0, 0]])` copies two observations of three categories each. The resulting
`MultinomialResponse` stores the six `Counts` in row order and gives `Trials` of 10 and 0. Use the same two or more
categories in each row. Each count must be nonnegative and each total must fit in an Int32. Use this table with the
[Bayesian Dirichlet-multinomial likelihood](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md#divide-a-total-among-categories).
A `RegressionSpec` takes one response value per row and cannot take the table.

## Model event counts and exposure

```csharp
var events = Series.Create([0, 2, 4], name: "events");
var hours = Series.Create([1d, 2, 1], name: "hours");
var x = Series.Create([-1d, 0, 1], name: "x");
var counts = SeriesFormula.Poisson(events).On(SeriesFormula.Intercept + x,
    offset: Offset.LogExposure(hours));
var formula = Formula.Poisson("events").On(Formula.Intercept + Formula.Continuous<double>("x"),
    offset: Formula.LogExposure("hours"));
```

The builder equivalent uses `Response.Poisson(events)`, `Link.Log` and the same offset. Counts must be non-negative
integers in the Int32 range. A missing count retains its row. Exposure must be finite and strictly positive, including
at prediction time. The model logs it once. Use fresh `Offset.LogExposure` for new rows of an exposure model and unit
exposure to predict the rate. Use `Offset.Fixed` for contributions already on the log scale.

`LinearPredictor` includes the log exposure once. `InverseLink` exponentiates its argument and can return
positive infinity on overflow. `PredictMean` checks the result and throws `OverflowException` with the row number.

## Contrasts and reduced specifications

```csharp
var bMinusA = Contrast.Difference(prediction, first: 1, second: 0, label: "B minus A at age 12");
var change = bMinusA.Evaluate(beta)[0]; // 2
var slopeDifferences = Contrast.ForTerm(interaction);
var equalSlopes = slopeDifferences.EqualTo(); // Both interaction coefficients equal zero
var joint = Contrast.Stack(bMinusA, Contrast.ForColumn(schema.Columns[1]));
var hypothesis = joint.EqualTo([2, 0.25]);
var additive = spec.Without(interaction);
```

Each row of a contrast describes a linear function of the coefficients. Here the new offsets differ
by 2.5, so the difference of predicted means is 4.5 while the coefficient contrast is 2. Use
`Contrast.Linear(schema, weights)` for a custom row. `EqualTo` snapshots a target vector separately
from the estimate. [Regression](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/README.md)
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
[bootstrap example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/README.md#bootstrap-a-nested-test).

For a [pairs bootstrap](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics.Regression/README.md#pairs-bootstrap-intervals),
`spec.SelectRows([2, 0, 2])` copies the third, first and third rows of a complete specification.
It selects the encoded predictors, response, trials and offsets together. It preserves the
schema and the column indices of reduced models even when a category disappears.

## Ask one question of several studies

An `AnalysisPlan` holds a question and the rules for its data. Bind the same plan to each study. This plan compares
groups B and A at age 12. It allows the effect of age to differ between the groups.

```csharp
var age = Formula.Continuous<double>("age", Center.At(10));
var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var at12 = Profile.Empty.With("age", 12d);
var effect = Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A"));

var plan = AnalysisPlan.Create("task-success-v1",
        Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
    .WithUnit("age", "year")
    .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
    .WithEstimand(effect);

// The protocol of this study sets ten trials for each group at each age.
var grid = BinomialGrid.Create(["A", "B", "C"], [8, 10, 12], trialsPerCell: 10);
var request = RunRequest.Original(seed: 4101).WithExpectedGrid(grid);

DataFrame frame =
[
    Series.Create(["o1", "o2", "o3", "o4", "o5", "o6", "o7", "o8", "o9"], name: "cell"),
    Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
    Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
    Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "successes"),
    Series.Create([10, 10, 10, 10, 10, 10, 10, 10, 10], name: "trials"),
];
var study = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");

foreach (var issue in plan.Check(study, request).Issues)
{
    Console.WriteLine(issue);
}

var analysis = plan.Bind(study, request);
var weights = analysis.Resolve("B-A-at-12").Contrast.RowSpan(0); // [0, 0, 1, 0, 2, 0]
var fit = analysis.Specification; // Pass this and the contrast to a regression or a Bayesian model
```

F# uses the same members.

```fsharp
let age = Formula.Continuous<float>("age", Center.At 10.0)
let group = Formula.Categorical<string>("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
let at12 = Profile.Empty.With("age", 12.0)
let effect = Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A"))

let plan =
    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(effect)

let bind (study: StudyData) (request: RunRequest) = plan.Bind(study, request).Resolve "B-A-at-12"
```

**What a plan supports.** The formula must have fixed effects only, and a binomial response with a column of trials. It
must list the levels of each category, so that a coefficient means the same in every study. `Create` throws
`NotSupportedException` for anything else. The levels must be text, whole numbers, or true and false.

**What a study must have.** `Check` lists the issues and does not fit a model. Some checks need an earlier one to pass,
so check again after you correct a study. `Bind` makes the same checks and throws `InvalidOperationException` if any
issue is blocking. Each numeric predictor needs the same unit in the plan and in the study. Each row needs a text ID of
its own, a value in every column that the plan reads, and at least one trial. A row with no trials would add no
information, but it would make the study seem to cover its age.

**Why the grid is separate.** Two studies can have different ages under one plan, so the request holds the grid. Take it
from the protocol and not from the data. Without it, nothing shows that a row is missing, because the other rows can
still be enough to fit the model.

**Extrapolation.** Each age in the question must lie in the range of ages that its group has in the study. If the
protocol allows a prediction outside that range, use `effect.AllowExtrapolation()` in the plan. `BoundAnalysis.Issues`
then reports both profiles and the ranges. The study must still have rows in both groups, and those rows must be able to
estimate the quantity. If every row has age 10, for example, they cannot show how the groups differ at age 12.

**Learned centers.** With `Center.Mean`, each study learns its own center. The estimate from a regression means the
same, but a prior on the coefficients does not. `BoundEstimand.UnitPriorVariance` shows this. It is the variance of the
quantity before any data if every coefficient has an independent prior with variance one. It is 5 for the fixed center
above. With `Center.Mean`, it would be 5 in this study and 1 in a study with a mean age of 12.

### Save a plan and send it to another study

`Save` writes the whole plan as readable text. Another team can load it, in C# or F#, and bind it to its own data.

```csharp
using (var file = File.Create("study.plan.json"))
{
    plan.Save(file);
}

// Later, or in another program
using var saved = File.OpenRead("study.plan.json");
var loaded = AnalysisPlan.Load(saved);
```

```fsharp
let load () =
    use file = File.OpenRead "study.plan.json"
    AnalysisPlan.Load file
```

**What the file holds.** It has the formula, the units, the rule for the rows, and each quantity with its choice about
extrapolation. It has nothing from a study, because a plan never sees any rows. Read it before you share it. The keys of
a category are in it, and they could be the names of people or places. With `Center.Mean` or
`Scale.SampleStandardDeviation`, the file holds the rule and not a number, so each study still learns its own.

**The same plan gives the same bytes.** The culture and the operating system make no difference. To change a plan, change
the code that builds it and save it again. The file has a checksum, so `Load` rejects an edit made by hand. Only the
spaces and line endings between the parts can change. The checksum does not show who wrote the file.

**Errors.** `Save` throws `NotSupportedException` and writes nothing if a name is not valid Unicode or the text goes over
a limit. `Load` throws `FormatException` for a file that is damaged, from a newer version, or too large. Loading never
runs code from the file and never creates a type that the file names. A plan that is not complete can be saved too.
`Check` then reports what it needs.

[The fields of an analysis plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-an-analysis-plan)
gives the format, and the [saved plan tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Modeling.Tests/SavedPlanTests.cs)
show the exact text of version 1.

## Choose inputs and coding

- `Continuous("age", ages)` accepts numeric spans. Choose `Center.At(10)`, `Center.Mean`, `Scale.By(2)`
  or `Scale.SampleStandardDeviation`. The default transformation preserves units. The divisor must be
  finite and positive. A categorical series needs explicit numeric scores before continuous use.
- `Categorical("group", groups, levels: ["A", "B", "C"])` specifies keys for raw data. A typed series
  supplies its own category set. Preserve declared ordinal order. For unordered strings use ordinal
  sorting, and for integer keys use numeric order. Supply explicit levels for other key types.
  The [category lookup](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Numerics/CategoryLookup.cs)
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
- Do not compare R² from a model with no intercept with R² from a model with one. Without an intercept, R² measures
  variation about zero and not about the mean. For the outcomes 10, 11 (A), 12, 13 (B) and 14, 15 (C), both models
  give the fitted values 10.5, 12.5 and 14.5. R² is 0.998 without an intercept and 0.914 with one, as in R.
- Missing input values retain their row and appear in `design.Missing`. Learning a center or scale requires
  complete training values and a finite result. With fixed transforms, a missing numeric observation
  affects only its own row. A missing category gives
  NaN across its coded columns and interactions. Select complete cases explicitly before training if needed.

See the [design and prediction tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Modeling.Tests/DesignMatrixTests.cs)
and [Gaussian and contrast tests](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Modeling.Tests/RegressionSpecTests.cs).
The [F# consumer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/design-graph.fsx)
and [Bayesian regression example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md)
use the same design in a differentiable model.
