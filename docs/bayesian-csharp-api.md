# Bayesian model components in C#

**Available from source.** Use functional composition in `Axiotypic.Bayesian` with a shared `ModelScope`,
ordinary methods and `Func<ModelScope, T>`. Start with a method when the caller knows which component to
use. Pass a function when the caller chooses the component or wants to build several models from it.
Keep LINQ query syntax as a [design alternative](#would-query-syntax-help).

The example uses the [same six observations](bayesian-fsharp-api.md#bind-the-school-data), priors and
posterior names as the F# model. It needs no additional C# assembly. All data are synthetic.
The [F# companion](bayesian-fsharp-api.md) is available from source. LINQ syntax remains a proposal.

## Fit the school model

A school has its own intercept and age slope. The formula defines the two population terms.
The extra term in the log odds for observation *i* at school *j* is `a[j] + x[i] * b[j]`.
The school deviations share a population scale for intercepts and a separate scale for slopes.
The [hierarchical formula alternative](hierarchical-formulas.md#c-with-numerics-series) expresses
this choice with `Covariance.Diagonal`. To estimate their correlation, see the
[correlated formula](bayesian-correlated-effects.md#c-formula) and the equivalent
[reusable component](bayesian-correlated-effects.md#c-component).

```csharp
using System;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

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

The [builder](statistical-modelling.md#build-once-and-reuse-the-schema) can supply the same `spec`.
The second design column contains age in years relative to ten. Use the encoded column from that
design so the population and school slopes use identical units. Select the column by its schema
identity if the order varies across specifications.

The school index maps the six rows to `[1, 0, 2, 1, 2, 0]` in key order A, B, C. Each row contributes
one binomial count. Schools B and A share the same population intercept but have different deviations.
For the age-ten probability in B, add element 0 of the saved `beta` to element 1 of `intercepts`
within each draw and apply the inverse logit. The core adds any fixed offset and `delta` once, then
evaluates the likelihood using the specification's link.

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
        var z = scope.Parameter("z", new Normal(0, 1), Dimension.ForGroups(groups));
        var effect = scope.Deterministic("effect", scale * z);
        return new(scale, effect, Functions.ByRow(groups, effect));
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

This is the [non-centered version](bayesian-fsharp-api.md#change-the-parameterization).
`School` runs the component twice. The two `z` vectors and the two scales have independent priors.
The hierarchy comes from sharing a scale across schools and applying the same deviation to each
school's rows. The name prefixes only identify the declarations.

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

Keep the result type and the likelihood unchanged. This alternative puts a normal prior directly on
each school deviation, conditional on the scale. It represents the same statistical model in centered
coordinates.

```csharp
static VaryingEffect Centered(ModelScope scope, GroupIndex<string> groups, double priorScale)
{
    var scale = scope.Parameter("scale", new HalfNormal(priorScale));
    var effect = scope.Parameter("effect", new Normal(0, scale), Dimension.ForGroups(groups));
    return new(scale, effect, Functions.ByRow(groups, effect));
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
| `scope.Parameter`, `Coefficients` | Qualify the name and delegate to the core declaration. `Parameter` takes any `RealDistribution`, or no prior for a custom density. |
| `scope.Deterministic`, `Observe`, `Outcome` | Apply the same qualification to saved values, likelihoods and predictions. |
| `scope.GaussianProcess`, `ObserveGaussianProcess` | Declare a latent curve, or observations of a curve that the model integrates out. |
| `scope.CorrelationMatrix`, `GroupEffects`, `OutcomeWithNewGroups` | Declare a joint correlation prior, a complete varying block or a prediction for new groups. |
| `scope.AddLogDensity` | Add a scalar factor to the density. It has no name, so the scope does not change it. |

Keep a single implementation of graph registration and validation. The scope exposes construction
operations only. Compilation, sampling, updating and diagnostics remain on `Model` and the inference types.
A test compares the members of `Model` and `ModelScope`, and fails if a scope lacks one without a stated reason.

- Validate each segment as nonblank, without dots or control characters. Join segments with `.`.
  Check full names across all declarations using ordinal comparison, including names supplied directly
  to `Model`. Category keys are metadata and can contain dots.
- An effect under `model.Scope("school").Scope("slope")` registers `school.slope.scale`, `school.slope.z`
  and `school.slope.effect`. A second registration of that scale fails with the full path. The likelihood
  stays at `successes`. Nested calls need no ambient scope, disposal or automatic numbering.
- Scope creation adds no parameters. All scopes of a model write to the same graph in call order.
  Construct sequentially. If a component throws after adding a declaration, discard the partial model.
  A child scope provides no rollback. Reject foreign symbols before sampling.
- `Effects`, `Line`, `Build` and the record belong in application code. C# needs no equivalent of
  `Step<T>`, custom delegate or second model builder.

### Declare a prediction in a component

A component can declare its own prediction. Used under two scopes, it gives two predictions with different names.

```csharp
static void Sensor(ModelScope scope, double[] readings)
{
    var mean = scope.Parameter("mean", new Normal(0, 1));
    var sd = scope.Parameter("sd", new HalfNormal(1));
    scope.Observe("reading", new Normal(mean, sd), readings);
    scope.Outcome("next", new Normal(mean, sd), count: 1);
}

var sensors = new Model();
Sensor(sensors.Scope("north"), [0.1, -0.2, 0.4]);
Sensor(sensors.Scope("south"), [1.3, 0.9, 1.1]);
var sensorFit = sensors.Sample(new NutsOptions(1));
var north = sensors.Simulate(sensorFit, seed: 2)["north.next"].Summary();
```

The [F# version](../bayesian/src/Axiotypic.Bayesian.FSharp/README.md#predictions-and-custom-densities) uses `scope` and
`outcomeValues`. Pass the full name, such as `north.next`, to every call on the model or its draws.

### Exchange components across languages

A C# library can publish a method that accepts `ModelScope` or returns `Func<ModelScope, T>`.
Use the two adapters in `Axiotypic.Bayesian.FSharp`.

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

Use a shared result type such as `Expr` across this boundary. A component library implemented in F# still
brings its own runtime dependencies. A C# application using only the core can build the entire model
without the F# companion.

## Would query syntax help?

This alternative uses a prototype `Step<T>` with `Select`, `SelectMany` and a `Run` delegate.
`Within` delays an ordinary function and runs it in a named child scope.

```csharp
var query =
    from a in Within("intercept", s => Effects.Varying(s, schools, 1))
    from b in Within("slope", s => Effects.Varying(s, schools, 0.5))
    select a.ByRow + x * b.ByRow;

var alternative = Build(spec, query.Run);
```

The query reads well for two values followed by a projection. It still needs an explicit contract for
an operation such as `Observe` that returns no value. A complete query would need to lift observations
into steps, define a terminal result and specify which query operators have meaningful graph semantics.
With ordinary C# methods a later prior can depend on a previous result, an `if` can inspect known
settings and two calls to `Observe` can share parameters. None of these needs special syntax.

A dedicated `Component<T>` type would make the intent visible in signatures. It would also require
conversions at the boundary with existing delegates. A library `Model.Build(Action<ModelScope>)`
could centralize creation of a fresh model, but the example's factory already does that in a few lines.
Add either convenience only if it takes on a concrete responsibility beyond invoking a function.

**Decision.** Use shared scopes, with delegates as the functional pattern. Revisit a query API if
several real models need the same operations for composing deferred declarations.
Keep formula operators for statistical terms and `Expr` arithmetic for graph operations.

## Acceptance checks

- Use the [six-row known answers](bayesian-fsharp-api.md#acceptance-checks) for direct C#, delegated C#,
  direct F# and `bayes`. Compare full names, key order, parameter order, logits, log density and gradients.
  Check identical seeded draws in a fixed numerical environment for identical parameterizations.
- Check fresh builds, seven coordinates for `Paired`, a duplicate path, a foreign symbol, wrong group
  dimensions of equal size and a nonzero offset. Keep the original graph usable after creating a child scope.
- Exercise both directions of the delegate bridge with the same school model. Require identical names
  and results after nested scopes. Check a pure C# consumer with no F# dependencies separately.
