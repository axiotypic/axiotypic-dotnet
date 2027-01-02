# Bayesian model components in C#

Use functional composition in `Axiotypic.Statistics.Bayesian` with a shared `ModelScope`, ordinary methods and
`Func<ModelScope, T>`. Start with a method when the caller knows which component to
use. Pass a function when the caller chooses the component or wants to build several models from it.

The example uses the [same six observations](bayesian-fsharp-api.md#bind-the-school-data), priors and
posterior names as the F# model. It needs no additional C# assembly. All data are synthetic.

## Fit the school model

A school has its own intercept and age slope. The formula defines the two population terms.
The extra term in the log odds for observation *i* at school *j* is `a[j] + x[i] * b[j]`.
The school deviations share a population scale for intercepts and a separate scale for slopes.
The [hierarchical formula alternative](hierarchical-formulas.md#c-with-series) expresses
this choice with `Covariance.Diagonal`. To estimate their correlation, see the
[correlated formula](bayesian-correlated-effects.md#c-formula) and the equivalent
[reusable component](bayesian-correlated-effects.md#c-component).

```csharp
using System;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var age10 = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
var levels = new CategorySet<string>(["C", "A", "B"]);
var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school", categories: levels);
var successes = Series.Create([3, 4, 5, 7, 8, 5], name: "successes");
var trials = Series.Create([10, 10, 10, 10, 10, 10], name: "trials");

var spec = Binomial(successes, trials).On(Intercept + Effect(age10), Link.Logit);
var schools = GroupIndex.Create(school);
var x = Functions.DesignColumn(spec.Design, spec.Design.Schema.Columns[1]);

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var delta = Effects.School(model.Scope("school"), schools, x);
model.Observe("successes", spec, beta, additionalPredictor: delta);

var posterior = model.Sample(new NutsOptions(1));
var intercepts = posterior["school.intercept.effect"];
```

The [builder](statistical-modelling.md#build-once-and-reuse-the-schema) can supply the same `spec`. The second design
column contains age in years relative to ten. Use the encoded column from that design so the population and school
slopes use identical units. Select the column by its schema identity if the order varies across specifications.

The school index maps the six rows to `[1, 0, 2, 1, 2, 0]` in key order A, B, C. Each row contributes one binomial
count. Schools B and A share the same population intercept but have different deviations. For the age-ten probability in
B, add element 0 of the saved `beta` to element 1 of `intercepts` within each draw and apply the inverse logit. The core
adds any fixed offset and `delta` once, then evaluates the likelihood using the specification's link.

## Supply a number or an expression

Each distribution has one constructor. Each `DistributionInput` is a number or an expression. You can mix them in either
order. A number becomes a constant in the graph. An expression keeps its model and element names.

```csharp
var priorModel = new Model();
var scale = priorModel.Parameter("scale", new HalfNormal(1));
var mu = priorModel.Parameter("mu", new Normal(0, scale));
var shape = priorModel.Parameter("shape", new LogNormal(mu, 0.5));
var rate = priorModel.Parameter("rate", new Beta(shape, 8));
```

The distribution checks the arguments. For example, `new Beta(shape, double.NaN)` throws
`ArgumentOutOfRangeException` naming `beta`. A null expression or a default input gives `ArgumentNullException`.

## Pass a number as an expression

Other methods, such as `Functions.Clip` and `ObserveGaussianProcess`, take an `Expr`. A finite number converts to one, so
you can write the number itself.

| You write | What happens to NaN or an infinity |
| --- | --- |
| `Functions.Clip(x, 0, upper)`, `Expr total = start;` | The conversion throws `ArgumentOutOfRangeException` naming `value`. |
| `Expr.Constant(upper)`, `Expr.FromDouble(upper)` | The same exception, at a call that you can see. |
| `x + offset`, `offset + x` and the other operators | The operator throws `ArgumentOutOfRangeException` naming `left` or `right`. |
| `new Normal(mean, 1)`, where `mean` is a number | The constructor throws `ArgumentOutOfRangeException` naming `mean`. |

None of these adds anything to a model. In the first row, the conversion runs before `Clip`, so the error cannot say that
`upper` was wrong. A finite literal needs no check. C# refuses to compile a literal that is too large, such as `1e999`,
but F# reads it as infinity. Check a number that you calculate under its own name:

```csharp
static Expr Limit(Expr x, double[] limits)
{
    var upper = limits.Max();
    if (!double.IsFinite(upper))
    {
        throw new ArgumentException("The largest limit must be finite.", nameof(limits));
    }

    return Functions.Clip(x, 0, upper);
}
```

### Why the conversion stays

The [.NET guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/operator-overloads#conversion-operators)
say not to throw from an implicit conversion, because callers may not know that it takes place. This one is a deliberate
exception. We considered four other designs.

- **Remove it.** Arithmetic would still work, because each operator also takes a `double` on either side. Every number
  passed to an `Expr` argument would need an explicit call, as in `Functions.Clip(x, Expr.Constant(0), Expr.Constant(1))`.
  A trial found at least 578 such places in this repository. Of those, 539 pass a finite literal, which cannot fail. The
  explicit call throws the same exception and also names `value`.
- **Accept any number and check it later.** One check where the graph is built could keep NaN out of a model, but it could
  not name the argument either. For that, every method that takes an `Expr` would need its own check.
- **Add overloads that take a `double`.** With `Max(Expr, double)` and `Max(double, Expr)`, C# reports `Max(0, 1)` as
  ambiguous. F# can no longer infer the types in `fun a b -> Functions.Max(a, b)`.
- **Change the arguments to `DistributionInput`.** F# does not convert a calculation to one, so
  `Functions.Max(x + 1., 2. * x)` would not compile. In C#, `parts.Aggregate(Functions.Max)` would not compile.

A new method should name its own argument in the error. If it takes a number or an expression, prefer a
`DistributionInput`, which the method checks under its own name. If it takes only a number, use `double`.

## Look up elements and use arrays

An expression has three indexers, and each operator takes a `double[]` on either side. The short forms build the same
graph as the methods.

| Short form | Same as |
| --- | --- |
| `model.ParameterBy("a", prior, schools)` | `model.Parameter("a", prior, Dimension.ForGroups(schools))` |
| `a[schools]` | `Functions.ByRow(schools, a)` |
| `a[2]`, `a[^1]` | `Functions.Gather(a, [2])`, `Functions.Gather(a, [a.Length - 1])` |
| `a[codes]` | `Functions.Gather(a, codes)` |
| `b * dose` | `b * Expr.Constant(dose)` |

- **Three indexers.** `a[schools]` checks that `schools` is the grouping of `a`. Integers cannot show which grouping they
  belong to, so `a[codes]` checks only their range.
- **The name `ParameterBy`.** With an overload of `Parameter` that takes a `GroupIndex`, F# cannot compile a call whose
  last argument has no type annotation. The step `parameterOn` makes such a call.
- **Operators for arrays.** An implicit conversion from `double[]` to `Expr` would not be enough, because F# does not
  convert the operand of an operator. A distribution still needs `Expr.Constant(errors)` for a vector of numbers. So does
  arithmetic between an array and a number, as in `slope * (Expr.Constant(months) - 24)`.
- **Errors.** An index out of range names `index` or `indices`. A null array, an empty one or one with a value that is
  not finite names the operand, `left` or `right`.

## Declare a component with a method

Put the following application code in a separate file with the same namespace imports.
The numeric argument of `Varying` sets the half-normal prior scale. `AtScale` accepts an existing
symbolic scale, which can be shared with other components.

```csharp
public sealed record VaryingEffect(Expr Scale, Expr ByGroup, Expr ByRow);

public static class Effects
{
    public static VaryingEffect AtScale<T>(ModelScope scope, GroupIndex<T> groups, Expr scale)
        where T : notnull, IEquatable<T>
    {
        var z = scope.ParameterBy("z", new Normal(0, 1), groups);
        var effect = scope.Deterministic("effect", scale * z);
        return new(scale, effect, effect[groups]);
    }

    public static VaryingEffect Varying<T>(ModelScope scope, GroupIndex<T> groups, double priorScale)
        where T : notnull, IEquatable<T>
    {
        var scale = scope.Parameter("scale", new HalfNormal(priorScale));
        return AtScale(scope, groups, scale);
    }

    public static Expr School(ModelScope scope, GroupIndex<string> schools, Expr age)
    {
        var a = Varying(scope.Scope("intercept"), schools, 1);
        var b = Varying(scope.Scope("slope"), schools, 0.5);
        return a.ByRow + age * b.ByRow;
    }
}
```

The result record makes each dimension explicit. `ByGroup` has three values, recorded as `effect`.
`ByRow` gathers those values into six positions. Rows 0 and 3 both depend on the same school B
deviation. Their derivatives accumulate at the same coordinate. Recording the group vector avoids
saving a second copy of the effect for every row belonging to the same school.

This is the [non-centered version](bayesian-fsharp-api.md#change-the-parameterization). `School` runs the component
twice. The two `z` vectors and the two scales have independent priors. The hierarchy comes from sharing a scale across
schools and applying the same deviation to each school's rows. The name prefixes only identify the declarations.

## Compose a model with functions

Suppose an analysis will compare alternative priors or parameterizations. Let the caller choose
how to construct each effect. The remaining C# examples are local functions and statements in
the same program as the [school data](#fit-the-school-model).

```csharp
static Func<ModelScope, Expr> Line(
    Expr x,
    Func<ModelScope, VaryingEffect> intercept,
    Func<ModelScope, VaryingEffect> slope) =>
    scope =>
    {
        var a = intercept(scope.Scope("intercept"));
        var b = slope(scope.Scope("slope"));
        return a.ByRow + x * b.ByRow;
    };

var line = Line(x,
    s => Effects.Varying(s, schools, 1),
    s => Effects.Varying(s, schools, 0.5));
```

Creating `line` captures the bound group index and the constant age column. Calling it declares both
effects in the supplied graph. It runs once during model construction. The sampler evaluates the
resulting graph on each density evaluation.

```csharp
static Model Build(RegressionSpec spec, Func<ModelScope, Expr> schoolEffects)
{
    var model = new Model();
    var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
    var delta = schoolEffects(model.Scope("school"));
    model.Observe("successes", spec, beta, additionalPredictor: delta);
    return model;
}

var first = Build(spec, line);
var second = Build(spec, line);
```

`Build` is an application function. Both calls use the same immutable inputs and create fresh parameters.
Recreate the group index and age expression for new rows. Equal lengths cannot detect independent row
permutations. A component that captures a parameter from a particular graph can only run in that graph.

### Change the parameterization

Keep the result type and the likelihood unchanged. This alternative puts a normal prior directly on each school
deviation, conditional on the scale. It represents the same statistical model in centered coordinates.

```csharp
static VaryingEffect Centered(ModelScope scope, GroupIndex<string> groups, double priorScale)
{
    var scale = scope.Parameter("scale", new HalfNormal(priorScale));
    var effect = scope.ParameterBy("effect", new Normal(0, scale), groups);
    return new(scale, effect, effect[groups]);
}

var centered = Line(x, s => Centered(s, schools, 1), s => Centered(s, schools, 0.5));
var centeredModel = Build(spec, centered);
```

Each `effect` is now a parameter. Its posterior name and school dimension are unchanged. The `z` variables
are absent. The caller can also choose a different implementation for each coefficient. Compare the
two parameterizations on the scale of the school effects and predictions.

### Share one scale across two components

```csharp
static (VaryingEffect First, VaryingEffect Second) Paired(
    ModelScope scope, GroupIndex<string> groups)
{
    var scale = scope.Parameter("scale", new HalfNormal(1));
    VaryingEffect Part(ModelScope child) => Effects.AtScale(child, groups, scale);
    return (Part(scope.Scope("first")), Part(scope.Scope("second")));
}
```

For two outcomes on comparable scales this shares one scale while estimating separate deviations.
The local function captures a graph-owned value and is used during that build only.

| Intent for three schools | What to reuse | Free scalar coordinates in the effects |
| --- | --- | --- |
| Same deviations in both likelihoods | Call `Varying` once and pass its `ByRow` to both | 4 |
| Shared scale, separate deviations | Call `AtScale` twice with the same `scale` | 7 |
| Separate scales and deviations | Call `Varying` under two scopes | 8 |

Reusing a delegate repeats construction. Reusing the returned record shares its symbols. Two declarations
with the same full name are an error, even if the same delegate made both.

### Crossed and nested groups

```csharp
static Expr TwoFactors(ModelScope scope, GroupIndex<string> first, GroupIndex<string> second)
{
    var a = Effects.Varying(scope.Scope("first"), first, 1);
    var b = Effects.Varying(scope.Scope("second"), second, 1);
    return a.ByRow + b.ByRow;
}
```

For crossed schools and examiners, use an index for each factor with consistent examiner keys across
schools. For classes nested in schools, give each distinct school and class pair its own key in the
second index. In both cases align the index rows with the response. A scope cannot fix ambiguous keys.

## A shared scope for C# and F#

`ModelScope` passes a graph with an immutable name prefix. Without it, every component would accept a
model and a prefix, concatenate paths and have to qualify each name. The
[F# expression](bayesian-fsharp-api.md#construction-and-naming) uses the same operations.

| Core API | Contract |
| --- | --- |
| `model.Root` | Obtain a `ModelScope` over this model with an empty prefix. |
| `model.Scope(segment)` | Shorthand for `model.Root.Scope(segment)`. |
| `scope.Scope(segment)` | Return a child over the same graph. The parent remains usable. |
| `scope.Parameter`, `Coefficients` | Declare parameters or design coefficients with any `RealDistribution`. |
| `scope.Coefficients(name, inducedPrior)` | Declare coefficients whose prior follows from [priors for probabilities](../bayesian/Priors.md#set-the-prior-through-probabilities). |
| `scope.CoefficientsByColumn` | Assign a scalar prior to each design column, with an optional default for omitted columns. |
| `scope.Deterministic` | Record an expression under a qualified name. |
| `scope.Observe` | Add a likelihood for continuous values, multivariate normal rows, successes, category totals, exact or ranged counts, or regression rows. |
| `scope.ObserveLogLikelihoods` | Supply a complete log probability or log density per row for fitting and scoring. |
| `scope.IdentifyObservations` | Attach row keys and the prediction question to an observed response in this scope. |
| `scope.CorrelationMatrix`, `GroupEffects` | Declare a joint correlation prior or a complete varying block. |
| `scope.FreeParameter`, `AddLogDensity` | Declare real values without a prior and add a scalar log factor to the model. |
| `scope.GaussianProcess`, `ObserveGaussianProcess` | Declare an exact latent curve or integrate it out in a joint likelihood. |
| `scope.ApproximateGaussianProcess` | Declare a curve on a finite basis. |
| `scope.Outcome` | Register future continuous values, multivariate normal rows, successes, counts, divided totals or regression rows without adding evidence. |
| `scope.ObserveWithOptions`, `OutcomeWithOptions` | Add a regression likelihood or prediction with its [optional inputs in one object](../bayesian/Likelihoods.md#choose-the-inputs-of-a-regression). |
| `scope.OutcomeWithNewGroups` | Declare a prediction for rows that can have unseen groups. |

A scope only declares parts of a model. Compile, sample, evaluate predictions and inspect log likelihoods on the
complete `Model`.

- A segment cannot be blank or contain a dot or a control character. The scope joins segments with `.`. The model
  compares full names with ordinal comparison across all declarations, including names passed directly to `Model`.
  Category keys can contain dots.
- An effect under `model.Scope("school").Scope("slope")` registers `school.slope.scale`, `school.slope.z`
  and `school.slope.effect`. A second registration of that scale fails with the full path. The likelihood
  stays at `successes`. Nested calls need no ambient scope, disposal or automatic numbering.
- A new scope adds no parameters. All scopes of a model write to the same graph in call order, so build a model on one
  thread. If a component throws after it has added a declaration, discard the model. A child scope does not undo
  anything. An expression from another model is an error.
- `Effects`, `Line`, `Build` and the record belong in application code. C# needs no equivalent of
  `Step<T>`, custom delegate or second model builder.

### Predict from a reusable component

Each station estimates its own mean and predicts one more reading. The future row contributes no evidence. The custom
factor gives the free parameter a standard normal prior up to a constant. In an ordinary model use `Parameter` with a
`Normal` prior so the model can also draw from that prior.

```csharp
static void Station(ModelScope station)
{
    var mu = station.FreeParameter("mu");
    station.AddLogDensity(-0.5 * mu * mu);
    var reading = new Normal(mu, 1);
    station.Observe("y", reading, [1d]);
    station.Outcome("next", reading, 1);
}

var sensors = new Model();
Station(sensors.Scope("left"));
Station(sensors.Scope("right"));
var fit = sensors.Sample(new NutsOptions(11));
var means = sensors.PredictExpectedResponse(fit);
var readings = sensors.Simulate(fit, 12);
```

At each draw, `means["left.next"]` uses `left.mu` and `means["right.next"]` uses `right.mu`. `Simulate` adds observation
noise. See the [F# component](bayesian-fsharp-api.md#predict-from-a-reusable-component) for the same declarations inside
`bayes`.

### Exchange components across languages

A C# library can publish a method that accepts `ModelScope` or returns `Func<ModelScope, T>`.
Use the two adapters in `Axiotypic.Statistics.Bayesian.FSharp`.

```text
Step.ofFunc : System.Func<ModelScope, 'T> -> Step<'T>
Step.toFunc : Step<'T> -> System.Func<ModelScope, 'T>
```

Using the [F# definitions](bayesian-fsharp-api.md#fit-a-hierarchical-model) and the C# `Effects` class,
an F# application could import a component and export another.

```fsharp
let fromCSharp =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let componentFn = System.Func<ModelScope, Expr>(fun s -> Effects.School(s, schools, x))
        let! delta = scope "school" (Step.ofFunc componentFn)
        do! observeWithEffects "successes" spec beta delta
    }

let forCSharp = schoolEffects schools x |> Step.toFunc
```

`Step.ofFunc` invokes the delegate in the current scope when the step runs. `Step.toFunc` returns a
delegate that runs the step in the caller's scope. A C# caller can pass `forCSharp` to `Build`.
Each side adds the `school` prefix exactly once. Neither adapter constructs a model or starts inference.

Use a shared result type such as `Expr` across this boundary. A component library implemented in F# still brings its own
runtime dependencies. A C# application using only the core can build the entire model without the F# companion.

## Why there is no query syntax

LINQ query syntax over a `Step<T>` type would read well for two values followed by a projection. It would still need rules
for an operation such as `Observe`, which returns no value, and for each query operator. With ordinary methods, a later
prior can depend on an earlier result, an `if` can use known settings, and two calls to `Observe` can share parameters.
The library therefore has scopes and delegates only.
