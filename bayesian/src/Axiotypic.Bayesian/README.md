# Axiotypic.Bayesian

Build a scalar log density from expressions and compile it to evaluate values and reverse-mode gradients.
The project has packaging disabled. See the [design builder](../../../numerics/src/Axiotypic.Modeling/README.md)
for the shared schema, observations and contrasts.

F# callers can use the graph directly or compose models with the optional
[computation expression](../Axiotypic.Bayesian.FSharp/README.md).

## Compile Gaussian regression

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

double[] x = [-1, 0, 1];
double[] y = [2, 3, 6];
var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

var offset = Offset.Fixed([1d, -1, 2]);
var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, offset);
var model = new Model();
var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
model.Observe("y", spec, beta, standardDeviation: 1);
var mean = spec.PredictMean(beta);
var change = Contrast.Difference(design, 2, 0).Evaluate(beta);

var target = model.Compile();
var gradient = new double[target.CoordinateCount];
double joint = target.Evaluate([1, 2], gradient); // -14.094692666023, gradient [5, -3]
```

The effective observations after subtracting offsets are [1, 4, 4]. The symbolic mean includes the
offset. The contrast acts on the encoded rows alone. Use these expressions in additional graph
operations. A prediction matrix requires its own offsets when training used them.

The model checks the schema identity, row count and finite inputs at construction. The gradient is in
declaration order. Inspect `target.Parameters` for each block's offset, length, optional dimension
and whether the position is on the log scale. A compiled model captures the graph as it stands.
Adding another factor later leaves earlier compilations unchanged.

## Pass other number types

Observations, constants, and the inputs and query points of a Gaussian process can have any number type that implements
`INumberBase<T>`, such as `int`, `float` or `decimal`. The library converts each value to `double` once and then
calculates as before. Every result is a `double`.

```csharp
using Axiotypic.Bayesian;

int[] days = [0, 1, 2, 3];
float[] change = [1f, 0.2f, -0.7f, -0.4f];

var model = new Model();
var mean = model.Parameter("mean", new Normal(0, 1));
model.Observe("change", new Normal(mean, 1), change);
model.ObserveGaussianProcess("trend", days, change, lengthScale: 1, variance: 1, noiseVariance: 0.1);
```

The conversion can round. A `double` has 53 bits of precision, so a `long` beyond 2⁵³ or a `decimal` such as `0.1m` can
change slightly. A value that is missing, not finite or out of range for a `double` raises `ArgumentException` with the
name of the argument. The failed call adds nothing to the model.

These calls accept other types:

- `Observe` with a continuous distribution on `Model`, `ModelScope` and `UpdateModel`
- `Expr.Constant` with a vector
- `GaussianProcess`, `ObserveGaussianProcess` and `PredictGaussianProcess` on `Model`
- `GaussianProcess.Condition`, `At` on a latent process, and each prediction method of a `ConditionedGaussianProcess`

In C#, a collection expression that fits `double`, such as `[1, 2]`, still means doubles. In F#, wrap an array of another
type in a span, as in `model.Observe("change", likelihood, ReadOnlySpan change)`. An array of floats needs no span. F#
calls `GaussianProcessExtensions.Condition` for other types, because it cannot see a static extension member from C#.

## Compile logistic regression

```csharp
var counts = new RegressionSpec(design, Response.Binomial([2, 4, 7], 10), Link.Logit);
var logistic = new Model();
var effects = logistic.Coefficients("beta", design.Schema, new Normal(0, 2));
logistic.Observe("hits", counts, effects);
var probabilities = counts.PredictMean(effects);
var binomialTarget = logistic.Compile();
```

Use the same overload with `Response.Bernoulli`. The graph evaluates the two log probabilities
directly from the linear predictor, including any offset. Each row contributes its log binomial
coefficient once. The symbolic mean is a probability per trial.

## Compile Poisson regression

```csharp
var events = new RegressionSpec(design, Response.Poisson([0, 2, 4]), Link.Log,
    Offset.LogExposure([1d, 2, 1]));
var poisson = new Model();
var rates = poisson.Coefficients("beta", design.Schema, new Normal(0, 1));
poisson.Observe("events", events, rates);
var expectedCounts = events.PredictMean(rates);
```

The graph uses the log mean directly in the log mass and includes the log factorial.
The mean is the expected count over the supplied exposure. A non-finite exponential
rejects the position during evaluation.

## Fit exact Gaussian processes

Use one-dimensional finite inputs. The default kernel is squared exponential.
`GaussianProcessKernel.Matern32` and `GaussianProcessKernel.Matern52` live in
`Axiotypic.Numerics.GaussianProcesses`. All three use a positive length scale and
a positive **variance**. The Gaussian observation noise is also a variance.
Square an amplitude or standard deviation once when translating a model.

### Integrate out a Gaussian curve

```csharp
double[] x = [0, 0.5, 1, 1.5];
double[] y = [1, 0.2, -0.7, -0.4];
var model = new Model();
var length = model.Parameter("length", new HalfNormal(1));
var amplitude = model.Parameter("amplitude", new HalfNormal(1));
var intercept = model.Parameter("intercept", new Normal(0, 1));
model.ObserveGaussianProcess("response", x, y, length, amplitude * amplitude,
    noiseVariance: 0.04, mean: intercept);

var draws = model.Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });
var prediction = model.PredictGaussianProcess("response", draws, [0.25, 0.75], seed: 101);
var mean = prediction["mean"].Summary(0);
var future = prediction["observed"].Summary(0);
```

`ObserveGaussianProcess` contributes one normalized joint log density. Its reverse pass
propagates through the triangular solve and Cholesky factorization to the mean, length
scale, variance and noise variance. `LogLikelihood` treats the entire response vector as
one deletion unit. Deleting a single row would require a different conditional calculation.

`Predict` returns the marginal response mean at the training inputs. `Simulate` draws
a fresh joint response for each parameter draw, including the training diagonal
adjustment and observation noise. Use `model.Simulate(model.SamplePrior(100, 41), 42)`
for a prior predictive check. Neither operation conditions the curve on the observed values.

`PredictGaussianProcess` conditions on the training data separately for each parameter
draw. It preserves the source weights and chain and draw order. The default mean is zero.
A scalar training mean carries over to queries. For a vector mean, pass `queryMean`
evaluated on the new rows. The result contains conditional `mean`, `latentVariance`
and `observationVariance` for each query. With a seed it also contains a joint `latent`
sample and `observed` values with additional independent noise. Use the simulated values
to summarize predictive uncertainty. The spread of conditional means alone omits the
conditional variance. Seeded predictions leave NaN for draws with zero normalized weight,
including underflow. Unseeded predictions retain recoverable draws with finite log weights.

### Sample a latent curve

For a non-Gaussian likelihood, declare the joint support up front. The curve uses one
standard normal coordinate per distinct point in first-appearance order. The result
retains the independent coordinates as `trend.z` and curve values as `trend`.

```csharp
var model = new Model();
var length = model.Parameter("length", new HalfNormal(1));
var trend = model.GaussianProcess("trend", [0, 0.5, 1, 1.5], length, variance: 1, jitter: 1e-9);
var eta = trend.At([0, 1, 1, 1.5]);
model.Observe("score", new Normal(eta, 0.2), [1, -0.5, -0.7, -0.4]);
model.Deterministic("midpoint", trend.At([0.5]));
```

`Values` follows declaration order. `At` gathers any subset of the declared points,
including repeats. A repeated point shares one latent value. The graph accumulates all
its derivatives. Include prediction points before sampling a latent curve. For arbitrary
new inputs after fitting a Gaussian likelihood use the marginal model above.

### Condition at fixed parameters

```csharp
var fit = GaussianProcess.Condition([0, 1], [1, -1],
    lengthScale: 1 / Math.Sqrt(2 * Math.Log(2)), variance: 1, noiseVariance: 0.5);
var joint = fit.PredictJointLatent([0, 1]);
var curve = joint.Sample(new Axiotypic.Numerics.Philox(81));
```

This example has mean `[0.5, -0.5]`, latent variances `5/16`, covariance `1/16`
and observation variances `13/16`. `Predict` computes means only. `PredictLatent`
and `PredictObservations` return marginal moments. The joint variants construct
the full query covariance. Sampling a joint prediction uses pivoted Cholesky to
handle repeated inputs and noiseless interpolation.

Exact conditioning requires quadratic training storage and cubic factorization time.
The graph uses caller-owned scratch during density evaluation. No approximation or
jitter is selected automatically. Repeated training inputs in a marginal model require
positive observation noise or explicit jitter. Jitter adjusts the training diagonal
only. A latent curve applies jitter once per distinct support point. Smooth kernels
on dense grids often need explicit jitter, especially with a prior on the length scale.
A failed factorization rejects a proposed position during sampling, and a random starting
point. NUTS stops if it finds no valid start in 100 tries or if a given start fails. A failure
also stops fixed conditioning, `SamplePrior` for a latent curve and
`PredictGaussianProcess` at a prior draw. The error names the process, except in fixed
conditioning. From `PredictGaussianProcess` it also names the chain and draw, whatever
the cause. Choose jitter in variance units relative to the kernel variance.

`ClampedVariances` counts negative prediction variances rounded to zero within the
estimated roundoff bound. This bound accounts for amplification by the interpolation
weights. Larger negative variances fail. Joint sampling uses the predictive covariance
scale to decide when the remaining positive pivots are negligible.

See [the conditioning equations](../../../docs/gaussian-processes.md#exact-conditioning),
[Murray's Cholesky derivatives](https://arxiv.org/abs/1602.07527) and
[the independent checks](../../test/Axiotypic.Bayesian.Tests/GaussianProcessTests.cs).

## Fit hierarchical models

This grouped binomial example fits one population line and a pair of deviations per school.
The six synthetic observations illustrate the API. Estimating a covariance reliably takes more
groups and within-group variation.

```csharp
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

var age10 = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
    categories: new CategorySet<string>(["C", "A", "B"]));
var successes = Series.Create([3, 4, 5, 7, 8, 5], name: "successes");
var line = Intercept + age10;
var spec = Binomial(successes, 10).On(line + (line | school));
var prior = GaussianGroupPrior.Correlated(
    scales: [new HalfNormal(1), new HalfNormal(0.5)],
    correlation: CorrelationPrior.Lkj(eta: 2));

var model = new Model();
var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
var u = model.GroupEffects("school", spec.Varying[0], prior);
model.Observe("successes", spec, beta, varying: [u]);
var probability = spec.PredictMean(beta, varying: [u]);
model.Deterministic("p", probability);

var fit = model.Sample(new NutsOptions(123) { Chains = 2, Warmup = 500, Draws = 500 });
var rho = fit["school.correlation"].Summary();
```

The local design defines coefficient order. Each block gets one scale prior per column. It can be any
continuous distribution that gives only positive values, such as `HalfNormal` or `LogNormal`.
A single coefficient uses `GaussianGroupPrior.Diagonal(new HalfNormal(1))`. For independent
intercepts and slopes use `Varying(line, school, Covariance.Diagonal)` and
`GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5))`. Give each crossed or
nested block its own name and pass all effects to `Observe` in declaration order. Gaussian
observations also need `standardDeviation:`. The linear predictor includes the offset and all
deviations once, before the inverse link. A grouped binomial mean from `PredictMean` is a
probability. `Predict` returns expected success counts.

For each group the non-centered deviations are `diag(scale) L z`, where the entries of `z` have
independent standard normal priors. The graph gathers the relevant deviations by key and multiplies
by the local columns. `school.intercept.effect` and `school.slope.effect` each contain one value per
declared group in fitted key order. A summary shows the key, such as `school.slope.effect[C]`. With several
slopes the names use `slope1`, `slope2` and so on in local column order. Corresponding `.scale` and `.z` draws are
available.

The [LKJ construction](../../../docs/multiple-varying-slopes.md#implement-the-lkj-prior) uses
one logit per partial correlation. `school.correlation.logits` stores these coordinates.
`school.correlation` stores ordinary correlations in strict lower-triangle row order. With
three coefficients the pairs are (1,0), (2,0), (2,1). The transformed density includes the
Jacobian once. Both prior simulation and NUTS use this parameterization.

### Predict for fitted groups

Transform both designs using their training schemas and map each new key through the fitted lookup.
Rows for school C use the same fitted school deviations within each draw. Simulation generates
separate observation noise for each row.

```csharp
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0d, 1, -1], name: "age10")];
var rows = spec.Design.Schema.Transform(frame);
var local = u.Block.Design.Schema.Transform(frame);
var keys = (GroupIndex<string>)u.Block.Groups;
var future = u.ForRows(local, keys.Map(["C", "A", "C"]));
model.Outcome("next", spec, rows, beta, varying: [future], trials: [10, 12, 10]);
var means = model.Predict(fit)["next"];
var simulated = model.Simulate(fit, seed: 456)["next"];
```

Call `ForRows` explicitly for a new population design even when an intercept-only block
keeps its original local design and membership. A predictor that doubles as a grouping must
match the mapped keys on every row. The mapping rejects missing or unseen keys. Adding
observations for genuinely new groups requires
[an explicit update model](#update-a-posterior-with-new-evidence). A plain prediction without the group terms
is rejected. For reusable components, pass `model.Scope("school")` into an ordinary method.
Nested scopes qualify parameter and output names on the same model.
[The F# example](../../../docs/design-graph.fsx) checks a component against the diagonal formula,
and [the C# tests](../../test/Axiotypic.Bayesian.Tests/HierarchicalTests.cs) compare a correlated
component with the formula and the independent two-slope fixture.

### Predict for previously unseen groups

Use `ForPrediction` to mix existing and new schools in the same outcome. Reuse the
transformed `rows` and `local` designs above. School A is fitted and school D is new.

```csharp
var schools = u.ForPrediction<string>(local, ["D", "A", "D"]);
model.OutcomeWithNewGroups("future", spec, rows, beta, [schools], trials: [10, 12, 10]);
var expected = model.PredictWithNewGroups(fit, seed: 456)["future"];
var counts = model.Simulate(fit, seed: 456)["future"];
```

For each joint prior or posterior draw, school A uses its stored deviations. School D
gets one fresh intercept and slope using that draw's scales and correlation factor.
The first and third rows share this pair even though their ages differ. Other outcomes
registered with the same `GroupEffect` reuse the pair for D. Separate blocks draw
independently, including crossed groupings. Supply one mapping per block in formula order.

`PredictWithNewGroups` returns conditional means given the simulated deviations. Here
they are expected success counts. `Simulate` with the same seed reuses the deviations
and adds independent observation noise. Average over draws with their weights to estimate
the mean across possible new groups. If any outcome needs a new deviation, seedless
`Predict` rejects the request. A declared but unused level already has a fitted coordinate.
Missing keys remain invalid and the fitted comparer determines which keys are equivalent.

Prediction adds no parameters or evidence. To learn from observed counts at D, use
[an update model](#update-a-posterior-with-new-evidence) or refit. The
[F# test](../../test/Axiotypic.Bayesian.FSharp.Tests/BayesTests.fs) registers the same
kind of outcome in a named scope using `Step.ofFunc`.

## Compose a varying intercept

Use the same design with a new model. The first and last observations belong to group 1. The middle
observation belongs to group 0. Both group effects share one positive scale.

```csharp
var varying = new Model();
var population = varying.Coefficients("beta", design.Schema, new Normal(0, 1));
var scale = varying.Parameter("scale", new HalfNormal(1));
var z = varying.Parameter("z", new Normal(0, 1), new Dimension("group", 2));
var byRow = Functions.Gather(scale * z, [1, 0, 1]);
varying.Observe("y", spec, population, standardDeviation: 1, additionalPredictor: byRow);
var compiled = varying.Compile(); // beta[0], beta[1], log(scale), z[0], z[1]
```

Each block in `compiled.Parameters` records its coordinate transform and optional named `Dimension`.
For coefficient blocks, `Schema.Columns` supplies the column labels in parameter order.
`compiled.CoordinateCount` counts all unconstrained coordinates.

A `HalfNormal` prior transforms each unconstrained position u to exp(u). Its log factor includes the
half-normal normalization and the log Jacobian u, once for each value. The reverse pass sums derivatives at repeated group
indices and at a scalar used across a vector.

If the library does not have the distribution that you need, [write your own](#write-your-own-distribution). For a density
that is not a distribution of separate values, declare real coordinates with `model.Parameter(name)` and add a scalar
factor with `model.AddLogDensity(expression)`. Include the Jacobian yourself for any transformation you introduce when
defining a density on another scale. One call to `AddLogDensity` stops `SamplePrior` for the whole model, because the
library cannot draw from a density alone.

### Choose a prior

`Parameter` takes any continuous distribution. The sampler moves along the whole real line, so the model chooses a
coordinate from the values that the distribution allows. It adds the change of variables to the density.

| Distribution | Values | Coordinate |
| --- | --- | --- |
| `Normal` | Any real number | The value |
| `HalfNormal` | Positive | Logarithm |
| `LogNormal` | Positive | Logarithm |
| `Beta` | Between 0 and 1 | Log odds |

```csharp
var priors = new Model();
var shift = priors.Parameter("shift", new Normal(0, 1));
var width = priors.Parameter("width", new HalfNormal(2));
var share = priors.Parameter("share", new Beta(2, 8), new Dimension("clinic", 3));
```

```fsharp
let priors =
    bayes {
        let! shift = parameter "shift" (Normal(0., 1.))
        let! width = parameter "width" (HalfNormal 2.)
        let! share = parameterOn "share" (Dimension("clinic", 3)) (Beta(2., 8.))
        return shift, width, share
    }
```

`CustomDistribution` takes the coordinate from [the support that you give it](#write-your-own-distribution).

`BinomialLikelihood` and `BetaBinomial` describe counts, so they cannot be a prior. That mistake does not compile. To
give a coefficient vector a prior, use `Coefficients`, which takes a `Normal`.

### Estimate the scale of several positive values

Pass an expression as the scale to estimate it. Pass a `Dimension` to declare one value per element.
Here three sites have their own positive spread, and the sites share one estimated scale.

```csharp
var sites = new Model();
var site = new Dimension("site", 3);
var common = sites.Parameter("common", new HalfNormal(1));
var spread = sites.Parameter("spread", new HalfNormal(common), site);
sites.Observe("y", new Normal(0, spread), [0.4, -1.2, 2.5]);
var draws = sites.SamplePrior(draws: 100, seed: 7); // draws common first, then the three spreads
```

- A scale with one value applies to every element. A scale with one value per element pairs with
  them in order. Any other length is an error.
- A constant scale must be positive and finite in every element, or the call throws. If an expression gives a
  scale that is not positive, the density rejects that position and a prior draw throws `ArithmeticException`.
  `Normal` treats its standard deviation in the same way.
- The posterior keeps the dimension. Use `Dimension.ForGroups` to declare one value per fitted group.
- `ModelScope` and `UpdateModel` accept the same arguments. In an update the scale can be a fitted
  value, such as `batch.Fitted("common")`.

### Use log-normal and beta priors

A `LogNormal` value is positive. A `Beta` value is between 0 and 1. In this example each of three clinics
has its own rate. The clinics share a mean rate and a concentration, which says how close their rates are.

```csharp
var clinics = new Model();
var clinic = new Dimension("clinic", 3);
var mean = clinics.Parameter("mean", new Beta(2, 2));
var concentration = clinics.Parameter("concentration", new LogNormal(logMean: 2, logSd: 1));
var rates = clinics.Parameter("rate", new Beta(mean * concentration, (1 - mean) * concentration), clinic);
```

| Prior | Inputs | Mean | Variance | Coordinate |
| --- | --- | --- | --- | --- |
| `LogNormal` | μ = `logMean` and σ = `logSd`, the mean and standard deviation of the logarithm | exp(μ + σ²/2) | (exp(σ²) − 1) exp(2μ + σ²) | ln x |
| `Beta` | Shapes α = `alpha` and β = `beta` | α/(α + β) | αβ/((α + β)²(α + β + 1)) | Log odds, ln(x/(1 − x)) |

- The median of a log-normal value is exp(μ). `logMean` is not the logarithm of the mean.
- To set the mean m and the concentration k = α + β of a beta prior, pass m k and (1 − m) k, as above. With known
  counts, a Beta(α, β) prior becomes Beta(α + successes, β + failures).
- Each log density includes every constant and the change of variables to the coordinate in the table.
- Each input can have one value for all elements or one per element, and it can depend on earlier parameters.
- σ, α and β must be positive and finite. A constant that is not throws `ArgumentException` or a subclass before the
  name is reserved. If an expression gives a value that is not positive, the density rejects that position. A prior
  draw or an update throws `ArithmeticException`.
- A beta value very close to 0 or 1 can round to 0 or 1 in the draws. The model keeps the log odds, so
  `Functions.Log(p)` and `Functions.Log(1 - p)` stay finite if `p` is the beta value itself. An update keeps them too,
  so `p` can be `batch.Fitted("rate")`. To use one value per group, take the logarithm before you look up the rows, as
  in `Functions.ByRow(groups, Functions.Log(1 - p))`. The logarithm of a value that was already looked up can be
  infinite.
- `1 - p` rounds to 0 where the log odds of p are above about 36.7. The density then rejects a shape such as
  `(1 - p) * k`, so the fit leaves out those values of p. If your data or prior favor values that close to 1, write
  `Functions.Exp(Functions.Log(1 - p))` in place of `1 - p`. This works for log odds up to about 745.
- A log-normal value that rounds to 0 or overflows throws `ArithmeticException`.
- `Functions.LogGamma` gives ln Γ(z) for your own densities. Its derivative is the digamma function. A z that is not
  positive makes the density reject the position.

## Fit continuous data

`Observe` takes the same distributions as `Parameter`. Use `Beta` for shares and rates, `LogNormal` for positive amounts
such as costs, and `HalfNormal` for sizes without a sign, such as absolute errors. `Outcome` declares new rows.

```csharp
var clicks = new Model();
var center = clicks.Parameter("center", new Beta(2, 2));
var strength = clicks.Parameter("strength", new LogNormal(2, 1));
var shares = new Beta(center * strength, (1 - center) * strength);
clicks.Observe("share", shares, [0.12, 0.31, 0.22, 0.18]);
clicks.Outcome("next", shares, count: 2);
```

```fsharp
let clicks =
    bayes {
        let! center = parameter "center" (Beta(2., 2.))
        let! strength = parameter "strength" (LogNormal(2., 1.))
        let shares = Beta(center * strength, (Expr.FromDouble 1. - center) * strength)
        do! observeValues "share" shares [| 0.12; 0.31; 0.22; 0.18 |]
    }
    |> build
```

Each value must be one that the distribution can give. Any other value throws `ArgumentException` with its index, and the
model does not change.

| Distribution | Accepts | At the limits |
| --- | --- | --- |
| `Normal` | Any finite value | |
| `HalfNormal` | 0 or more | At 0 the density is √(2/π)/s for a scale s |
| `LogNormal` | More than 0 | At 0 the density is 0, so no parameters could explain the value |
| `Beta` | More than 0 and less than 1 | At 0 the density is 0 if α > 1, β if α = 1, and infinite if α < 1. At 1 the shapes swap |

- **Shares of exactly 0 or 1.** These are often counts, such as 0 clicks from 40 views. Fit the counts with
  [a binomial](#fit-counts-with-any-probability) or [a beta-binomial](#fit-counts-that-vary-more-than-a-binomial). A
  value that was rounded to 0 is a different problem. Moving it to a small number such as 0.001 can change the fit, so
  try more than one number.
- Each log density includes every constant, and is a density of the value itself, not of its logarithm or log odds. You
  can therefore [compare](#compare-predictive-accuracy) different distributions of the same values, such as a `Normal`
  and a `LogNormal`.
- Each input has one value for all rows or one per row. If an expression gives a scale or a shape that is not positive,
  a fit rejects the position. An update, `Predict` and `Simulate` throw `ArithmeticException`.
- `Predict` returns the mean of each row. The mean of a log-normal value is exp(μ + σ²/2), which overflows for a large
  μ or σ and then throws `ArithmeticException`. `Simulate` fails only if a simulated value overflows.
- A simulated beta value can round to exactly 0 or 1, and a simulated log-normal value to 0. `Observe` refuses these.

## Fit counts with any probability

A [regression specification](#compile-logistic-regression) computes the probability of success from a design matrix. If
your probability has another form, pass it as an expression in a `BinomialLikelihood`. Pass its log odds,
ln(p/(1 − p)), if you have them.

In this example a test finds a share of the affected people, called its sensitivity, and gives a false alarm for 5% of
the others. The second likelihood gives the log odds that a treatment works at each of three doses.

```csharp
var screening = new Model();
var prevalence = screening.Parameter("prevalence", new Beta(2, 8));
var sensitivity = screening.Parameter("sensitivity", new Beta(18, 2));
var positive = prevalence * sensitivity + (1 - prevalence) * 0.05;
screening.Observe("positives", BinomialLikelihood.FromProbability(positive), Response.Binomial([12, 9], [80, 60]));
screening.Outcome("next", BinomialLikelihood.FromProbability(positive), trials: [100]);

var middle = screening.Parameter("middle", new Normal(2, 1));
var slope = screening.Parameter("slope", new LogNormal(0, 0.5));
var logit = slope * (Expr.Constant([1, 2, 3]) - middle);
screening.Observe("cured", BinomialLikelihood.FromLogit(logit), Response.Binomial([2, 5, 9], 10));
```

```fsharp
let screening =
    bayes {
        let! prevalence = parameter "prevalence" (Beta(2., 8.))
        let! sensitivity = parameter "sensitivity" (Beta(18., 2.))
        let falseAlarms = (Expr.FromDouble 1. - prevalence) * Expr.FromDouble 0.05
        let positive = prevalence * sensitivity + falseAlarms
        let tests = Response.Binomial(ReadOnlySpan<int>([| 12; 9 |]), ReadOnlySpan<int>([| 80; 60 |]))
        do! observeBinomial "positives" (BinomialLikelihood.FromProbability positive) tests

        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = parameter "slope" (LogNormal(0., 0.5))
        let logit = slope * (Expr.Constant(ReadOnlySpan<float>([| 1.; 2.; 3. |])) - middle)
        let cured = Response.Binomial(ReadOnlySpan<int>([| 2; 5; 9 |]), 10)
        do! observeBinomial "cured" (BinomialLikelihood.FromLogit logit) cured
    }
    |> build
```

- **Prefer the logit.** Every finite logit gives a probability between 0 and 1, so no position is left out. It also stays
  accurate near both limits. A `double` near 1 has a spacing of about 1e-16, so 1 − p loses digits as p approaches 1, and
  p rounds to 1 where the log odds are above about 36.7. A logit of 40 still gives the log probability of a failure.
- `FromProbability` uses the log odds by itself if the expression is a beta value `p`, `Functions.Logistic(x)`,
  `spec.PredictMean(beta)` of a logistic regression, `1 - p` of any of these, or a lookup of their rows. It is then as
  accurate as `FromLogit`, also in `Predict` and `Simulate`.
- If the expression is `Functions.Exp(x)` or a lookup of its rows, `FromProbability` uses x as the log probability of a
  success. A probability too small for a `double` then still has a finite log. Write a product of small probabilities as
  the exponential of a sum of logs to get the same.
- A probability of exactly 0 is possible only without successes, and one of exactly 1 only without failures. The log
  probability is then 0. Otherwise it is minus infinity. A fit rejects such a position, and an update gives the draw a
  weight of zero.
- If the expression gives a value below 0 or above 1, there is no such probability. A fit rejects the position, so the
  posterior is limited to the parameters that give a probability. The rejected steps count as divergences. An update,
  `Predict` and `Simulate` throw `ArithmeticException`. A constant outside the range throws
  `ArgumentOutOfRangeException` before the name is reserved.
- A sum that should be exactly 1 can round to a slightly larger value, which is also rejected. Use the logit, or rewrite
  the expression, if your data favor probabilities that close to 1.
- The logit or probability has one value for all rows or one per row. A missing count is an error.
- The density, simulated counts and [leave-one-out scores](#compare-predictive-accuracy) are those of the binomial
  regression with the same logit.

## Fit counts that vary more than a binomial

A binomial model gives every row with the same predictors the same probability. Real counts often vary more. A
beta-binomial model gives each row its own probability from a beta distribution, and then removes that probability from
the model by integration. No parameter per row is needed.

```csharp
var tests = Response.Binomial([1, 9, 5, 2, 8, 10, 0, 6], 10);
var overdispersed = new Model();
var rate = overdispersed.Parameter("rate", new Beta(2, 2));
var size = overdispersed.Parameter("size", new LogNormal(1, 1));
overdispersed.Observe("passes", new BetaBinomial(rate * size, (1 - rate) * size), tests);
overdispersed.Outcome("next", new BetaBinomial(rate * size, (1 - rate) * size), trials: [20]);
```

For n trials the mean count is nα/(α + β). With p = α/(α + β), the variance is
n p (1 − p)(α + β + n)/(α + β + 1). As α + β grows, the counts approach a binomial distribution. With one trial per
row the two models are the same, so the data cannot tell you α + β.

- α and β have the same meaning and the same checks as in `Beta`. Each has one value for all rows or one per row.
- The log probability includes every constant. It stays accurate for up to 2,147,483,647 trials and for large shapes,
  where a difference of `Functions.LogGamma` values would not.
- `Observe` takes a `BinomialResponse` from Modeling, so a binomial regression can use the same counts. A missing count
  is an error.
- `Predict` returns nα/(α + β). `Simulate` draws a probability for each row and then a count.
- To use a design matrix, pass its probabilities: `spec.PredictMean(beta) * size` and
  `(1 - spec.PredictMean(beta)) * size`. A probability that rounds to 0 or 1 gives a shape of 0, which the density
  rejects.
- If the rate can be very close to 1, replace `1 - rate` with `Functions.Exp(Functions.Log(1 - rate))`, as
  [explained above](#use-log-normal-and-beta-priors). The same form works for `spec.PredictMean(beta)`.
- Use [leave-one-out scores](#compare-predictive-accuracy) to compare this model with a binomial model.

## Add up probabilities stored as logarithms

A model works with the logarithms of probabilities. Sometimes you need the logarithm of a sum of probabilities, for
example when a value can come from one of two sources. `Functions.Log(Functions.Sum(Functions.Exp(x)))` fails for small
probabilities, because exp(−800) rounds to zero in a `double`. A few hundred observations can give a log probability of
that size. Use these functions instead:

| Function | Result |
| --- | --- |
| `Functions.LogSumExp(x)` | ln(exp(x₁) + exp(x₂) + …), one value for the whole vector |
| `Functions.LogAddExp(x, y)` | ln(exp(x) + exp(y)) for each pair of elements. A single value pairs with every element |

Here a measurement comes from a precise instrument with a probability whose log odds are `logit`, and otherwise from a
coarse one:

```csharp
double[] measurements = [0.1, -0.2, 4.0];
var instruments = new Model();
var logit = instruments.Parameter("logit", new Normal(0, 1.5));
var precise = Functions.LogLogistic(logit) + new Normal(0, 1).LogDensity(measurements);
var coarse = Functions.Log1mLogistic(logit) + new Normal(0, 5).LogDensity(measurements);
instruments.AddLogDensity(Functions.Sum(Functions.LogAddExp(precise, coarse)));
```

```fsharp
let measurements = [| 0.1; -0.2; 4.0 |]
let instruments = Model()
let logit = instruments.Parameter("logit", Normal(0., 1.5))
let precise = Functions.LogLogistic logit + Normal(0., 1.).LogDensity measurements
let coarse = Functions.Log1mLogistic logit + Normal(0., 5.).LogDensity measurements
instruments.AddLogDensity(Functions.Sum(Functions.LogAddExp(precise, coarse)))
```

- **More than two sources.** Add the next one to the result, as in `LogAddExp(LogAddExp(x, y), z)`.
- **Derivatives.** The derivative for each term is its share of the total. The shares add up to one, and equal terms
  have equal shares.
- **Impossible terms.** Minus infinity is the logarithm of zero. A fit normally rejects a position with an infinite
  value anywhere. It accepts minus infinity in a term of these two functions, and gives that term a share of zero. The
  term must come from `Functions.Log` of zero or from a binomial likelihood. It can pass through `Functions.Sum`,
  `Functions.Gather`, an addition, or a subtraction of a finite value. If every term is impossible, the fit rejects the
  position.
- Plus infinity and NaN reject the position. `Expr.Constant` still takes finite values only.

## Sum out an unknown with a few possible values

The sampler follows the slope of the density. An unknown that has only a few possible values, such as the year of a change
or the group that a reading came from, has no slope. You can still use one. Add up the probability of the data over all
its possible values, and give the sampler that total. The total depends only on the other unknowns, which have slopes.
After the fit, each draw gives the probability of every possible value.

Three pieces do this:

- **The log probability of each observation.** `distribution.LogDensity(observed)` returns it for `Normal` and the other
  continuous distributions. `BinomialLikelihood` and `BetaBinomial` have `LogProbability(counts)`. The result is an
  expression with every constant, and it has the same terms that `Observe` adds up. Nothing is added to the model.
- **The total.** [`LogSumExp` and `LogAddExp`](#add-up-probabilities-stored-as-logarithms) add up probabilities that are
  stored as logarithms.
- **The probability of each value.** Divide the probability of the data with one value by the total. With logarithms this
  is `Functions.Exp(logOfOne - logOfTotal)`. Declare it with `Deterministic`, and its mean over the draws is the answer.
  Do not calculate `Functions.Exp(logOfOne)` alone, because it can round to zero.

`LogDensity` accepts the values that `Observe` accepts and refuses the rest. An input of the distribution can have one
value for all observations or one for each. A single observed value can also have an input with many values, and the
result then has one log density for each of them.

### Find the year of a change

These are the numbers of accidents with 10 or more deaths in British coal mines, for each year from 1851 to 1961. They
[come from a paper by Jarrett](../../test/Axiotypic.Bayesian.Tests/ReferenceValues/README.md#sums-over-an-unknown). At some
point the accidents became rarer. The model has one rate before the change and another after it, and any of the 111 years
can be the first one with the new rate. Before the data, each year is equally likely.

```csharp
int[] accidents =
[
    4, 5, 4, 1, 0, 4, 3, 4, 0, 6, 3, 3, 4, 0, 2, 6, 3, 3, 5, 4, 5, 3, 1, 4, 4, 1, 5, 5, 3, 4, 2, 5, 2,
    2, 3, 4, 2, 1, 3, 2, 2, 1, 1, 1, 1, 3, 0, 0, 1, 0, 1, 1, 0, 0, 3, 1, 0, 3, 2, 2, 0, 1, 1, 1, 0, 1,
    0, 1, 0, 0, 0, 2, 1, 0, 0, 0, 1, 1, 0, 2, 3, 3, 1, 1, 2, 1, 1, 1, 1, 2, 3, 3, 0, 0, 0, 1, 4, 0, 0,
    0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0
];
var years = accidents.Length;
var model = new Model();
var logBefore = model.Parameter("logBefore");
var logAfter = model.Parameter("logAfter");
// Each rate has an exponential prior with a mean of 1. Its log is the change of variables.
model.AddLogDensity(logBefore - Functions.Exp(logBefore) + logAfter - Functions.Exp(logAfter));

// The Poisson log probability of each year's count, at each of the two rates.
var counts = Expr.Constant([.. accidents.Select(y => (double)y)]);
var response = Response.Poisson(accidents);
var logFactorials = Expr.Constant([.. Enumerable.Range(0, years).Select(response.LogFactorial)]);
var old = counts * logBefore - Functions.Exp(logBefore) - logFactorials;
var changed = counts * logAfter - Functions.Exp(logAfter) - logFactorials;

// Row k says which rate applies in each year if the change comes in year k.
var isOld = new double[years * years];
var isNew = new double[years * years];
for (var k = 0; k < years; k++)
{
    for (var year = 0; year < years; year++)
    {
        (isOld[(k * years) + year], isNew[(k * years) + year]) = year < k ? (1, 0) : (0, 1);
    }
}

nint[] shape = [years, years];
var byYear = Functions.Dot(new ReadOnlyTensorSpan<double>(isOld, shape), old)
    + Functions.Dot(new ReadOnlyTensorSpan<double>(isNew, shape), changed) - Math.Log(years);
var total = Functions.LogSumExp(byYear);
model.AddLogDensity(total);

var names = new Dimension("year", [.. Enumerable.Range(1851, years).Select(year => $"{year}")]);
model.Deterministic("before", Functions.Exp(logBefore));
model.Deterministic("after", Functions.Exp(logAfter));
model.Deterministic("year", Functions.Exp(byYear - total), names);

var fit = model.Sample(new NutsOptions(1851) { Chains = 4, Draws = 1000 });
double[] chances = [.. fit["year"].Summaries().Select(year => year.Mean)]; // one probability for each year
var mean = chances.Select((chance, i) => chance * (1851 + i)).Sum();       // about 1891.1
```

```fsharp
let accidents =
    [|
        4; 5; 4; 1; 0; 4; 3; 4; 0; 6; 3; 3; 4; 0; 2; 6; 3; 3; 5; 4; 5; 3; 1; 4; 4; 1; 5; 5; 3; 4; 2; 5;
        2; 2; 3; 4; 2; 1; 3; 2; 2; 1; 1; 1; 1; 3; 0; 0; 1; 0; 1; 1; 0; 0; 3; 1; 0; 3; 2; 2; 0; 1; 1; 1;
        0; 1; 0; 1; 0; 0; 0; 2; 1; 0; 0; 0; 1; 1; 0; 2; 3; 3; 1; 1; 2; 1; 1; 1; 1; 2; 3; 3; 0; 0; 0; 1;
        4; 0; 0; 0; 1; 0; 0; 0; 0; 0; 1; 0; 0; 1; 0
    |]
let years = accidents.Length
let model = Model()
let logBefore = model.Parameter "logBefore"
let logAfter = model.Parameter "logAfter"
// Each rate has an exponential prior with a mean of 1. Its log is the change of variables.
model.AddLogDensity(logBefore - Functions.Exp logBefore + logAfter - Functions.Exp logAfter)

// The Poisson log probability of each year's count, at each of the two rates.
let counts = Expr.Constant(Array.map float accidents)
let response = Response.Poisson(ReadOnlySpan<int> accidents)
let logFactorials = Expr.Constant(Array.init years response.LogFactorial)
let logProbability logRate = counts * logRate - Functions.Exp logRate - logFactorials

// Row k says whether a rate applies in each year if the change comes in year k.
let perYear applies terms =
    let table = Array2D.init years years (fun k year -> if applies k year then 1. else 0.)
    Functions.Dot(ReadOnlyTensorSpan<float> table, terms)
let byYear =
    perYear (fun k year -> year < k) (logProbability logBefore)
    + perYear (fun k year -> year >= k) (logProbability logAfter)
    - Expr.FromDouble(log (float years))
let total = Functions.LogSumExp byYear
model.AddLogDensity total

let names = Dimension("year", Array.init years (fun i -> string (1851 + i)))
model.Deterministic("before", Functions.Exp logBefore) |> ignore
model.Deterministic("after", Functions.Exp logAfter) |> ignore
model.Deterministic("year", Functions.Exp(byYear - total), names) |> ignore

let fit = model.Sample(NutsOptions(1851UL, Chains = 4, Draws = 1000))
let chances = fit["year"].Summaries() |> Seq.map _.Mean |> Seq.toArray
let mean = chances |> Array.mapi (fun i chance -> chance * float (1851 + i)) |> Array.sum // about 1891.1
```

The most likely first year with the new rate is 1892, with a probability of about 0.25. With these priors the exact
answer is known, because each rate has a gamma distribution for a given year. The
[tests](../../test/Axiotypic.Bayesian.Tests/SumOutTests.cs) compare the fit with it: a mean year of 1891.08, 3.06 accidents
a year before the change and 0.92 after it.

### Separate two groups

These 20 invented readings come from two groups, and nobody recorded which one. Each reading belongs to the lower group
with probability `share`. The density of a reading is therefore `share` times its density in the lower group, plus
`1 - share` times its density in the upper group.

```csharp
double[] readings =
    [1.2, 1.9, 2.3, 2.1, 1.6, 2.8, 2.0, 1.4, 4.6, 5.2, 5.9, 4.9, 5.4, 3.5, 5.0, 4.3, 5.7, 5.1, 2.5, 4.8];
var mixture = new Model();
var share = mixture.Parameter("share", new Beta(2, 2));
var low = mixture.Parameter("low", new Normal(3, 3));
var gap = mixture.Parameter("gap", new HalfNormal(3));
var sd = mixture.Parameter("sd", new HalfNormal(1));
var first = Functions.Log(share) + new Normal(low, sd).LogDensity(readings);
var second = Functions.Log(1 - share) + new Normal(low + gap, sd).LogDensity(readings);
var either = Functions.LogAddExp(first, second);
mixture.AddLogDensity(Functions.Sum(either));
mixture.Deterministic("fromFirst", Functions.Exp(first - either));

var groups = mixture.Sample(new NutsOptions(7) { Chains = 4, Draws = 1000 });
var chance = groups["fromFirst"].Summary(13).Mean; // the chance that the reading of 3.5 is from the lower group
```

```fsharp
let readings =
    [| 1.2; 1.9; 2.3; 2.1; 1.6; 2.8; 2.0; 1.4; 4.6; 5.2; 5.9; 4.9; 5.4; 3.5; 5.0; 4.3; 5.7; 5.1; 2.5; 4.8 |]
let mixture = Model()
let share = mixture.Parameter("share", Beta(2., 2.))
let low = mixture.Parameter("low", Normal(3., 3.))
let gap = mixture.Parameter("gap", HalfNormal 3.)
let sd = mixture.Parameter("sd", HalfNormal 1.)
let first = Functions.Log share + Normal(low, sd).LogDensity readings
let second = Functions.Log(Expr.FromDouble 1. - share) + Normal(low + gap, sd).LogDensity readings
let either = Functions.LogAddExp(first, second)
mixture.AddLogDensity(Functions.Sum either)
mixture.Deterministic("fromFirst", Functions.Exp(first - either)) |> ignore

let groups = mixture.Sample(NutsOptions(7UL, Chains = 4, Draws = 1000))
let chance = groups["fromFirst"].Summary(13).Mean // the chance that the reading of 3.5 is from the lower group
```

#### Groups that swap names

Why does the model use a gap, and not two means with the same prior? Suppose that it had `mean1` and `mean2`. The data say
that one group is near 2 and the other near 5. They cannot say which of the two is called group 1. The parameters
(`mean1` = 2, `mean2` = 5) and (`mean1` = 5, `mean2` = 2), with the share swapped too, have the same density. This is
called label switching.

One chain can settle on the first answer and another chain on the second, or a chain can jump between them. The average
of `mean1` is then somewhere between 2 and 5, where neither group is. `RHat` is far above 1 if the chains settle on
different answers. If every chain happens to settle on the same one, `RHat` looks fine, and only luck chose the names.

Give the groups something that tells them apart:

- **An order.** The example declares the lower mean and a positive `gap`. The upper mean is `low + gap`, so it is always
  the larger. This works well if the groups differ clearly in that quantity. If they barely differ, `gap` is close to
  zero and the names mean little.
- **A known group.** In the [example with two instruments](#add-up-probabilities-stored-as-logarithms), each group has a
  known spread, so they cannot swap. A group that you know from earlier data, with its own narrow prior, does the same.

A result that treats all groups alike, such as the density of a new reading, does not depend on the names.

#### More to know

- For three or more groups, combine the first two and then add the next, as in
  `LogAddExp(LogAddExp(first, second), third)`. The weights must add up to one.
- A distribution with a limited range refuses a value outside it, also in a mixture. For example, `HalfNormal` refuses a
  negative reading. If a group cannot give some of the readings, leave its term out for them.
- A count can be impossible in one of the groups, as with a probability of exactly zero. Its log probability there is minus
  infinity, and the other group then explains the count alone.
- `LogLikelihood`, `Simulate` and `SamplePrior` do not know about densities from `AddLogDensity`. A model like these has
  no leave-one-out score. To get one for continuous data, [write the mixture as a distribution](#mix-two-distributions).
  For counts, [give the log likelihoods](#give-a-log-likelihood-for-each-observation).

## Write your own distribution

Use `CustomDistribution` for a distribution that the library does not have. It works as a prior, for data and in
simulated outcomes, updates and leave-one-out scores, as a built-in one does. You write the log density as an expression,
say which values are possible and, if you can, how to draw a value.

The Gumbel distribution describes the largest value of many, such as the highest level of a river in each year. It is
skewed, because a very high level is more likely than a very low one:

```csharp
static CustomDistribution Gumbel(Expr location, Expr scale) => new("Gumbel", Support.Real,
    inputs: [location, scale],
    logDensity: x =>
    {
        var z = (x - location) / scale;
        return -z - Functions.Exp(-z) - Functions.Log(scale);
    },
    draw: (inputs, rng) => inputs[0] - inputs[1] * Math.Log(-Math.Log(rng.NextDouble())),
    mean: location + 0.5772156649 * scale);

double[] levels = [3.1, 2.8, 3.9, 3.3, 2.9, 4.6, 3.2, 3.0, 3.6, 2.7]; // invented, in meters
var river = new Model();
var typical = river.Parameter("typical", new Normal(3, 2));
var spread = river.Parameter("spread", new HalfNormal(1));
river.Observe("level", Gumbel(typical, spread), levels);
river.Outcome("next", Gumbel(typical, spread), count: 1);

var before = river.SamplePrior(draws: 1000, seed: 1);
var fit = river.Sample(new NutsOptions(2));
var next = river.Simulate(fit, seed: 3)["next"];
var score = river.LogLikelihood(fit, "level").Loo();
```

```fsharp
let gumbel (location: Expr) (scale: Expr) =
    CustomDistribution("Gumbel", Support.Real, [| location; scale |],
        (fun x ->
            let z = (x - location) / scale
            -z - Functions.Exp(-z) - Functions.Log scale),
        (fun inputs rng -> inputs[0] - inputs[1] * log (-(log (rng.NextDouble())))),
        location + Expr.FromDouble 0.5772156649 * scale)

let river =
    bayes {
        let! typical = parameter "typical" (Normal(3., 2.))
        let! spread = parameter "spread" (HalfNormal 1.)
        do! observeValues "level" (gumbel typical spread) [| 3.1; 2.8; 3.9; 3.3; 2.9; 4.6; 3.2; 3.0; 3.6; 2.7 |]
    }
    |> build
```

`rng.NextDouble()` needs `using Axiotypic.Numerics;`, or `open Axiotypic.Numerics` in F#.

| Part | What to give |
| --- | --- |
| `support` | `Support.Real`, `Support.Positive`, `Support.NonNegative` or `Support.Unit` for 0 to 1. `NonNegative` also accepts an observed 0 |
| `inputs` | Every expression that the density uses. The draw function gets their values in the same order |
| `logDensity` | The natural logarithm of the density of each value, with every constant. Return one result for each value, and do not add them up |
| `draw` | Optional. One value on the scale of the data, from the random numbers that the function receives |
| `mean` | Optional. `Predict` uses it |

**You never write a change of variables.** Give the density of the value itself. The support tells the model which
coordinate to use, and the model adds the change of variables. Compare the two ways to give a river scale a half-Cauchy
prior. The first one also stops every prior draw of the model:

```csharp
// By hand: the first term is the change of variables, and a constant is missing.
var byHand = new Model();
var logScale = byHand.Parameter("logScale");
byHand.AddLogDensity(logScale - Functions.Log(1 + Functions.Exp(2 * logScale)));

// As a distribution: prior draws and leave-one-out scores work.
var width = river.Parameter("width", new CustomDistribution("HalfCauchy", Support.NonNegative, inputs: [],
    logDensity: x => Math.Log(2 / Math.PI) - Functions.Log(1 + x * x),
    draw: (inputs, rng) => Math.Tan(Math.PI / 2 * rng.NextDouble())));
```

### Check a density

A wrong density gives a wrong answer without an error. Put both of these checks in a test, with ordinary fixed numbers as
inputs:

```csharp
Gumbel(3, 0.5).CheckDensity();       // the density adds up to one
Gumbel(3, 0.5).CheckDraws(seed: 1);  // the same, and 100,000 draws match the density
```

**Include every constant.** If you leave out a fixed number, such as ln(2 / π), the fit is the same, because the sampler
uses only differences. But each log likelihood is wrong by that number, so a comparison with another model is wrong. If
you leave out a part that depends on an input, such as the logarithm of the scale, the fit is wrong too. `CheckDensity`
finds both mistakes. It accepts a total between 0.999999 and 1.000001.

- **Tails and limits.** The check adds up the density on the coordinate that the sampler uses. A half-Cauchy density
  has a heavy tail, and a beta density can be infinite at 0. Both are smooth on that coordinate.
- **Narrow peaks.** The check looks in many short intervals. `CheckDensity` can miss a narrow peak far from zero. The
  total is then too small, so the check fails. It does not pass by mistake. `CheckDraws` also looks where the draws are.
- **Draws.** `CheckDraws` compares the share of draws below many limits with the density. It finds a difference of more
  than about 0.01 in such a share. It fails for a correct distribution with fewer than one seed in a million. Without a
  draw function it throws, and does not pass.
- **What the checks do not cover.** They use only the inputs that you give, so try a few. They do not check the mean.

### Mix two distributions

Inside the density, `LogDensity` of another distribution gives its log density for each value. This is the
[mixture of two groups](#separate-two-groups) as a distribution, so each reading has its own log likelihood:

```csharp
static CustomDistribution TwoGroups(Expr share, Expr low, Expr high, Expr sd) =>
    new("TwoGroups", Support.Real, inputs: [share, low, high, sd],
        logDensity: x => Functions.LogAddExp(
            Functions.Log(share) + new Normal(low, sd).LogDensity(x),
            Functions.Log(1 - share) + new Normal(high, sd).LogDensity(x)),
        draw: (inputs, rng) =>
        {
            var center = rng.NextDouble() < inputs[0] ? inputs[1] : inputs[2];
            return new NormalDistribution(center, inputs[3]).Sample(rng);
        });
```

```fsharp
let twoGroups (share: Expr) (low: Expr) (high: Expr) (sd: Expr) =
    CustomDistribution("TwoGroups", Support.Real, [| share; low; high; sd |],
        (fun x ->
            Functions.LogAddExp(
                Functions.Log share + Normal(low, sd).LogDensity x,
                Functions.Log(Expr.FromDouble 1. - share) + Normal(high, sd).LogDensity x)),
        (fun inputs rng ->
            let center = if rng.NextDouble() < inputs[0] then inputs[1] else inputs[2]
            NormalDistribution(center, inputs[3]).Sample rng))
```

Mix only distributions that can give every value that the mixture allows. The value is not known when you declare the
model, so `LogDensity` of an expression cannot refuse it. If a value is outside the range of one part, such as a negative
value for `HalfNormal`, the whole result is not a number, and a fit rejects the position. That is not the density of the
mixture. `CheckDensity` finds this mistake.

### Rules and errors

- **Without a draw function**, a fit and its scores work. `SamplePrior`, `Simulate` and an update that adds such a
  parameter throw `InvalidOperationException` with the name of the distribution.
- **Without a mean**, `Predict` leaves out the responses with that distribution. Asking its result for one of them throws
  `InvalidOperationException`.
- **A draw that is not possible**, such as NaN, infinity or a value outside the support, throws `ArithmeticException` with
  the name of the distribution, the chain, the draw and the row. A draw for `Support.Unit` that rounds to exactly 0 or 1
  counts as outside.
- **An exception in your function** reaches your code unchanged. A failed declaration leaves the model as it was.
- **Errors in the density.** A declaration throws `ArgumentException` if the function:
  - returns the wrong number of values, such as one total
  - lets the density of one element depend on another, as in `x - mean` with the mean of x. The log likelihood of each
    observation would then be wrong
  - uses a parameter that is not among the inputs, or one from another model
  - returns different expressions for the same values
  - changes the model.
- **When the functions run.** The model calls the density function a few times for each declaration, and never while it
  samples. It calls the draw function once for each value. Threads that use one model at the same time can call it at the
  same time. Use only the arguments, and never `System.Random` or a variable that changes. The same seed then gives the
  same draws for any number of threads.
- **Speed.** A fit costs about as much as one with a built-in distribution whose density has the same operations.
- **A copy of a built-in distribution** gives the same results up to rounding. The built-in ones often combine the density
  and the change of variables, which keeps more digits. For example, a copy of `Beta` loses digits for shapes in the
  millions.
- **Saved files.** A file holds the draws, the transform of each parameter and, with log likelihoods, the name of the
  distribution. It does not hold your functions. To simulate from reloaded draws, declare the model again with the same
  code. The library can tell that a parameter has another transform, but not that your formula changed.
- **Counts.** A `CustomDistribution` describes continuous values. For counts, [give their log
  likelihoods](#give-a-log-likelihood-for-each-observation).

### Give a log likelihood for each observation

`ObserveLogLikelihoods` takes the finished terms, one for each observation. Use it for counts with a formula that the
library does not have. Compared with `AddLogDensity`, it keeps prior draws and gives leave-one-out scores. Say whether the
terms are probabilities, as for counts, or densities.

These are invented numbers of fish that 20 groups of visitors caught. Some groups did not fish at all, so there are more
zeros than a Poisson distribution allows. This is called a zero-inflated Poisson model:

```csharp
int[] caught = [0, 3, 0, 2, 5, 0, 0, 1, 4, 0, 2, 0, 3, 0, 6, 0, 1, 0, 2, 0];
var lake = new Model();
var idle = lake.Parameter("idle", new Beta(2, 2));          // the share of groups that did not fish
var logRate = lake.Parameter("logRate", new Normal(0, 1));

var response = Response.Poisson(caught);
var logFactorials = Expr.Constant([.. Enumerable.Range(0, caught.Length).Select(response.LogFactorial)]);
var isZero = Expr.Constant([.. caught.Select(count => count == 0 ? 1.0 : 0)]);
var fished = Functions.Log(1 - idle) + Expr.Constant(caught) * logRate - Functions.Exp(logRate) - logFactorials;
var terms = Functions.LogAddExp(Functions.Log(idle * isZero), fished);
lake.ObserveLogLikelihoods("fish", terms, LikelihoodKind.Probability, caught);

var catches = lake.Sample(new NutsOptions(12));
var fishScore = lake.LogLikelihood(catches, "fish").Loo();
```

```fsharp
let caught = [| 0; 3; 0; 2; 5; 0; 0; 1; 4; 0; 2; 0; 3; 0; 6; 0; 1; 0; 2; 0 |]
let response = Response.Poisson(ReadOnlySpan<int> caught)
let logFactorials = Expr.Constant(Array.init caught.Length response.LogFactorial)
let isZero = Expr.Constant(caught |> Array.map (fun count -> if count = 0 then 1. else 0.))

let lake =
    bayes {
        let! idle = parameter "idle" (Beta(2., 2.))
        let! logRate = parameter "logRate" (Normal(0., 1.))
        let fished =
            Functions.Log(Expr.FromDouble 1. - idle) + Expr.Constant(Array.map float caught) * logRate
            - Functions.Exp logRate - logFactorials
        let terms = Functions.LogAddExp(Functions.Log(idle * isZero), fished)
        do! observeLogLikelihoods "fish" terms LikelihoodKind.Probability caught
    }
    |> build
```

- A group that caught something cannot be idle. `idle * isZero` is then 0, and `LogAddExp` accepts
  [the logarithm of zero](#add-up-probabilities-stored-as-logarithms).
- Include every constant, such as the logarithm of the factorial. Give each observation its own term. The library cannot
  check either, and a mistake gives a wrong score without an error.
- The last argument holds the observations themselves. The density does not use them. `ModelComparison` checks that both
  models have the same ones, so you can compare this model with a Poisson regression of the same counts.
- The library cannot draw a response from these terms. `Simulate` throws `InvalidOperationException` with the name of the
  response, and `Predict` leaves the response out. `Distribution` on the log likelihood is `Custom`.
- `ModelScope` and `UpdateModel` have the same method.

## Take a leapfrog step

[LeapfrogIntegrator](LeapfrogIntegrator.cs) advances a position and momentum for any
[ILogDensity](ILogDensity.cs). It uses the two half momentum updates and full position update in
[Neal, MCMC Using Hamiltonian Dynamics, equations 2.28–2.30](https://arxiv.org/abs/1206.1901).
The example uses the compiled regression above with a diagonal inverse mass. Omitting the second
constructor argument gives unit mass.

```csharp
var integrator = new LeapfrogIntegrator(target, [0.25, 1.0 / 3]);
var start = integrator.CreateState([1, 2], [0.5, -1]);
var endpoint = start.Copy();
bool advanced = integrator.TryStep(endpoint, stepSize: 0.05);
double energyChange = endpoint.Hamiltonian - start.Hamiltonian;
```

For position q, momentum p and inverse mass W, the Hamiltonian is ½ pᵀ W p − log π(q).
The gradient is that of the log density. The momentum updates therefore add half the signed step
times this gradient. Position advances by the full step times W p using the intermediate momentum.

- `CreateState` copies the coordinates and evaluates the initial density and gradient once.
  Inverse masses must be finite and positive. Position, momentum and inverse mass have the target's
  unconstrained dimension.
- `TryStep` accepts either direction. Each completed step uses one new target evaluation. A non-finite
  proposal returns false and leaves the previous state intact. Invalid arguments and target exceptions
  propagate. During a sampling trajectory, treat `false` as a divergence and stop. Choosing a smaller
  step in response to a failure can break reversibility. Retry only outside the sampling trajectory,
  for example when searching for an initial step size during warmup.
- State views are borrowed until the next step. Use `Copy()` to retain or branch from an endpoint.
  Start a new trajectory with `endpoint.Copy(newMomentum)` to reuse the position, gradient and log
  density. Only the kinetic energy and Hamiltonian need recalculation.
  Keep each mutable state on one trajectory. Independent states can share the integrator if the target
  supports concurrent evaluation.

Each leapfrog step is deterministic. The [integrator tests](../../test/Axiotypic.Bayesian.Tests/LeapfrogTests.cs)
check exact steps, second-order convergence, reversal and recovery after a failed proposal.

## Build a No-U-Turn trajectory

Use the same integrator for successive [NUTS transitions](NutsTrajectory.cs). The starting state
owns a cached evaluation of the Gaussian target above. Each `Transition` samples fresh Gaussian
momentum with covariance equal to the mass, then reuses that evaluation.

```csharp
var nuts = new NutsTrajectory(integrator, stepSize: 0.4, maxDepth: 8);
var rng = new Axiotypic.Numerics.Philox(17);
var draw = nuts.Transition(start, rng);
var next = nuts.Transition(draw.State, rng);
var position = next.State.Position.ToArray();
```

For a caller that has already drawn the initial momentum, `nuts.Build(start, rng)` uses it directly.
Both methods preserve their input, including on divergence. Keep one generator per independent chain
and advance it across transitions. Use the selected position, log density and gradient together.
The state owns its buffers. Copy a span if its contents must survive later in-place leapfrog steps.

Each doubling chooses a direction and attempts 1, 2, 4, … new steps. Inside each proposed half the
algorithm selects a state in proportion to exp(H₀ − H). When appending a complete half, it replaces
the current selection with probability min(1, new weight / old weight). The computation uses log
weights relative to the initial energy. See [Betancourt, Appendix A.3](https://arxiv.org/abs/1701.02434)
and [Hoffman and Gelman, Algorithm 3](https://jmlr.org/papers/v15/hoffman14a.html).

| Termination | What happens to the selection |
| --- | --- |
| `Turning` | Stop when the displacement from left to right has a nonpositive dot product with either endpoint momentum. Each join is checked end to end, then from each end to the nearest state of the other half. A turn inside the new half discards that half. A turn of the full joined tree retains the completed doubling. |
| `Divergence` | Discard the proposed half on a failed step, non-finite energy change or increase above `maxEnergyIncrease` (default 1000). Stop immediately. |
| `MaximumDepth` | Keep the selection after `maxDepth` complete doublings, at most 2^maxDepth − 1 steps. The default depth is 10. |

Keep the default energy limit. It detects numerical failure and is measured from the start of each
trajectory, so where a trajectory stops depends on where it starts. At 1000 the effect is negligible.
A limit near one biases the draws, even for a standard normal target.

`Depth` counts incorporated doublings. `LeapfrogSteps` and `MeanAcceptance` include attempts in discarded
subtrees. A failed step contributes zero acceptance and an infinite `MaximumEnergyIncrease`.
Warm-up uses this mean to adjust the next step size. There is no additional accept/reject draw.

The [trajectory tests](../../test/Axiotypic.Bayesian.Tests/NutsTrajectoryTests.cs) check weighted
selection, forward and backward expansion, turns, divergence, cached evaluations and seeded replay.
They also advance independent exact draws from the Gaussian posterior, a logit-transformed
Beta(2, 3) distribution and a standard normal in 100 dimensions, then check the resulting moments.
The last case bounds every trajectory at 15 steps, where the end-to-end check alone can miss the turn.

## Adapt the step size during warm-up

For a new chain, start from a finite state and use a fresh generator. Continue that same stream
for sampling. The returned trajectory already uses the **smoothed** step size.

```csharp
var stream = new Axiotypic.Numerics.Philox(412);
var warm = NutsWarmup.Run(start, stream, iterations: 500, targetAcceptance: 0.8);
double stepSize = warm.Trajectory.StepSize;
var first = warm.Trajectory.Transition(warm.State, stream);
var second = warm.Trajectory.Transition(first.State, stream);
```

[Warm-up](NutsWarmup.cs) leaves the caller's state and diagonal mass unchanged. It retains only
the last endpoint and aggregate diagnostics. Exclude that endpoint and all adaptation transitions
from posterior summaries. To skip adaptation entirely, construct a fixed-step trajectory directly.

- Unless you pass `initialStepSize`, draw momentum once and try one leapfrog step of size 1.
  Double or halve the step until acceptance crosses 0.5. Every trial reuses the initial position
  and momentum. A non-finite proposal triggers a smaller step. The search fails if the step
  leaves the representable range before finding a crossing.
- During warm-up each transition gets fresh momentum. One update uses its `MeanAcceptance`,
  giving each trajectory equal weight regardless of the number of leapfrog steps attempted.
  Dual averaging uses γ = 0.05, t₀ = 10, κ = 0.75 and center log(10 ε₀).
  See [Hoffman and Gelman, Algorithms 4 and 6](https://jmlr.org/papers/v15/hoffman14a.html).
  The default target is 0.8. Raising it generally reduces the step size.
- `InitialStepSize` records the first step size. `Divergences`, `MaximumDepthHits`,
  `LeapfrogSteps` and `MeanAcceptance` cover only the requested warm-up iterations.
  Inspect these diagnostics and monitor sampling transitions separately. A completed warm-up
  alone cannot establish convergence. Check scaling and the starting point when divergences persist.
  Cancellation takes effect before the next leapfrog step.

The [warm-up tests](../../test/Axiotypic.Bayesian.Tests/NutsWarmupTests.cs) check both search
directions, failed trials, exact log-step updates, seeded replay and the first fixed transition.
Independent chains check moments of the shared Gaussian posterior, its prediction at x = 2 and a
logit-transformed beta variable. The [F# consumer](../../../docs/design-graph.fsx) also exercises warm-up.

## Adapt the diagonal mass and run independent chains

```csharp
var settings = new NutsOptions(Seed: 412)
{
    Chains = 4, Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 2
};
var sample = NutsSampler.Sample(target, settings);
var chain = sample.Chains[0];
double firstCoordinate = chain.Positions[0, 0];
var firstTransition = chain.Diagnostics[0];
var buffer = new double[settings.Chains * settings.Draws * sample.CoordinateCount];
sample.CopyDrawsTo(new System.Numerics.Tensors.TensorSpan<double>(
    buffer, [settings.Chains, settings.Draws, sample.CoordinateCount]));
```

A [chain](NutsSample.cs) owns the retained unconstrained positions. Its read-only tensor view
has axes `[draw, coordinate]`. Use the compiled model's parameter blocks to interpret coordinates,
including any transformations. `CopyDrawsTo` writes a caller-owned `[chain, draw, coordinate]`
tensor, including the final axis for a scalar. Every retained transition has a log density,
termination reason, depth, leapfrog count, mean acceptance and maximum energy increase.
Inspect divergences and depth limits separately during warm-up and sampling. These diagnostics
alone cannot establish convergence.

[NutsSampler](NutsSampler.cs) starts each chain at its own random point, so that R-hat can show when chains
disagree. It draws every unconstrained coordinate uniformly between −2 and 2. If the log density or its gradient is
not finite there, the chain tries another point. After 100 tries, sampling stops with an error that names the chain
and says which of the two was not finite. To choose the starting points yourself, pass one finite vector per chain as
`initialPositions`. They are used exactly as given. Do so when the posterior lies far outside this range on the
unconstrained scale. A compiled model supports concurrent evaluation. Use a worker limit of one
for a custom target that requires serial evaluation. The seed and chain index determine each
Philox stream. One stream per chain supplies its random start, its warm-up and its draws, in that order.
Each chain takes one worker. If the limit is higher than the number of running chains, a compiled model with many rows
shares the other workers between the chains and uses them inside each evaluation. By default the scheduler decides how
many chains run at once, which can be more than the number of processors. The number of processors then sets how many
workers the rows can use. Set a positive limit to cap both.
Changing the worker limit preserves chain ordering and results for a deterministic target on the same runtime and hardware.
Pass a cancellation token to stop between leapfrog steps. A canceled run returns no partial sample.
An exception thrown while a chain runs stops the other chains and arrives inside an `AggregateException`.

`NutsWarmup.RunAdaptive` exposes the same warm-up on one starting state. It estimates the diagonal
**inverse mass** from the marginal variances of unconstrained positions. A wider coordinate gets a
larger entry. The schedule follows the [Stan warm-up description](https://mc-stan.org/docs/reference-manual/mcmc.html).

- At 150 or more iterations, reserve 75 initial and 50 final transitions for step-size adaptation
  alone. Start with a 25-transition window, double its length and combine the remainder into the
  last window when another doubling would overrun the final buffer. From 151 to 199 iterations this
  gives one window. Stan ends the first after 25 transitions and uses the few that remain as a second.
- From 20 to 149 transitions, reserve 15% initially and 10% at the end, rounding down. Use one
  window in between. Shorter runs keep the initial mass. Use `AdaptMass = false` for fixed unit
  mass throughout the chain driver, or `NutsWarmup.Run` to keep a supplied diagonal mass.
- Within each window, update the mean and sum of squared deviations online. For a window of n
  positions, shrink each sample variance v to `(n v + 0.005) / (n + 5)` as in
  [Stan's variance adaptation](https://github.com/stan-dev/stan/blob/develop/src/stan/mcmc/var_adaptation.hpp).
  Reset the moments, bracket a new step size and restart dual averaging at the same position.
  The terminal buffer adapts the step size to the final mass. Both stay fixed during sampling.

The [sampler tests](../../test/Axiotypic.Bayesian.Tests/NutsSamplerTests.cs) check window boundaries,
random and given starting points, independent streams, serial replay, covariance recovery, cancellation
and strided tensor output.

## Inspect named posterior draws

```csharp
model.Deterministic("mu", spec.PredictMean(beta));
model.Deterministic("change", Contrast.Difference(design, 2, 0).Evaluate(beta));
var posterior = model.Sample(new NutsOptions(Seed: 412) { Chains = 4, Draws = 1000 });
var coefficients = posterior["beta"];
var firstChain = coefficients.ChainValues(0);
double slope = firstChain[100, 1];
var summary = coefficients.Summary(1, level: 0.9);
var probability = posterior.Probability(row => row["beta", 1] > 0 && row["mu", 2] > 4);
```

The example uses the Gaussian model above. `Model.Sample` compiles a snapshot. You can also
call `Sample` on a compiled graph. If you already have the raw result from
`NutsSampler.Sample(compiled, settings)`, call `ToPosterior()` on it to project those same
draws without running the sampler again. Custom log densities lack the names and transforms
needed for this projection. Use their raw positions.

[Posterior](Posterior.cs) restores log-scale parameters to the declared positive scale.
`Deterministic` records an expression for evaluation once per retained draw. Its nodes
are outside the density and gradient unless separately used in a likelihood or prior.
An invalid output stops projection with the variable, chain, draw and element indices.
The raw sampler still permits inspection of the underlying positions.

Use `GetDraw(chain, draw)` or `Probability` for joint events. `Keep("beta", "mu")`
shares the selected immutable buffers and preserves their alignment. Coefficient blocks
retain their training schema and column labels. Vector variables retain their declared
dimension. Sampling diagnostics in `Statistics(chain)`, `Divergences` and `MaximumDepthHits`
exclude warm-up.

| Operation | Axes | Ownership |
| --- | --- | --- |
| `v.ChainValues(c)` | draw, element | Borrowed read-only view |
| `v.CopyDrawsTo(destination)` | chain, draw, element | Caller buffer |
| `v.CopyDrawsTo(element, destination)` | chain, draw | Caller buffer |
| `v.ByChain(element)` | One array per chain | Independent copies |
| `v.Draws(element)` | All draws in chain order | Independent copy |
| `posterior.CopyWeightsTo(destination)` | chain, draw | Caller buffer |

Keep the element axis even for scalars. The NUTS posterior has uniform weights summing to one.
`Weights()` exports an independent flat array in the same order as `Draws()`.

### Name the elements in a summary

A summary shows one line for each element of a parameter or a calculation. Give a `Dimension` a name for each element
to show those names. A dimension of groups shows the group keys.

```csharp
var region = new Dimension("region", ["North", "South"]);
var schoolGroups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "school"), ["A", "B"]);
var labeled = new Model();
labeled.Parameter("rate", new Normal(0, 1), region);
labeled.Parameter("effect", new Normal(0, 1), Dimension.ForGroups(schoolGroups));
labeled.Parameter("other", new Normal(0, 1), new Dimension("item", 2));
var lines = labeled.SamplePrior(draws: 100, seed: 7).Summary();
// rate[North], rate[South], effect[A], effect[B], other[0], other[1]
```

- A name cannot be null, blank or repeated. `North` and `north` are two names.
- Methods such as `Summary(1)` and `Draws(1)` still find an element by its position.
- Numbers and dates in group keys have the same text in every culture. If you use a key type of your own and two keys
  give the same text, the summary shows positions for all of them.
- A saved file keeps the names and the keys.
- If a calculation has the same names as a parameter in it, or the same group keys, they must be in the same order.
  Another order gives an error. To change the order of the values, use `Functions.Gather`.

## Check convergence and sampling precision

```csharp
var values = new double[posterior.Chains * posterior.Draws];
var chains = new System.Numerics.Tensors.TensorSpan<double>(
    values, [posterior.Chains, posterior.Draws]);
coefficients.CopyDrawsTo(1, chains);
var (rHat, ess) = ChainDiagnostics.Evaluate(chains);
var (rankRHat, bulkEss, tailEss) = ChainDiagnostics.EvaluateRanks(chains);
```

[ChainDiagnostics](ChainDiagnostics.cs) takes one scalar quantity across chains.
A single chain's `[draw, element]` view has a different meaning. The methods accept
strided `[chain, draw]` views. `SplitRHat` and `EffectiveSampleSize` also accept
equal-length arrays. Summaries use sample standard deviation, linearly interpolated
equal-tailed bounds (90% by default) and Monte Carlo standard error of the mean.

These are the original-scale split diagnostics used for migration. The algorithm splits
each chain in two, omitting the central draw for odd lengths. Split R-hat compares pooled
and within-chain variation. The [ESS calculation](https://mc-stan.org/docs/2_31/reference-manual/effective-sample-size.html)
uses paired autocorrelations with Geyer's initial monotone sequence. Anticorrelation can
give ESS above the draw count. The cap is N log₁₀ N for N draws after splitting.
The weighted overload estimates precision for a self-normalized weighted mean using
[Owen's importance sampling analysis](https://artowen.su.domains/mc/), section 9.2.

Fewer than four draws per chain, non-finite draws or no variation give undefined
unweighted diagnostics. Chains stuck at different constants have infinite R-hat.
A single split chain can show drift but cannot demonstrate agreement between independent
starts. Check divergences, depth limits and several parameters together.

[Rank diagnostics](RankDiagnostics.cs) follow [Vehtari et al. (2021)](https://doi.org/10.1214/20-BA1221).
Use `EvaluateRanks` for all three together, or request each by name. They also appear
on each unweighted chain summary. Weighted draws and resampled particles report `NaN`
for all three. The Monte Carlo standard error of the mean continues to use mean ESS.

- `RankNormalizedRHat` takes the larger split R-hat from normal scores of the draws
  and of absolute deviations from the pooled median. Folding helps detect differences
  in scale even when chain means agree.
- `BulkEffectiveSampleSize` uses the normal scores of the split draws.
- `TailEffectiveSampleSize` takes the smaller ESS for draws at or below the pooled
  5th percentile and at or above the 95th percentile.

The median and quantiles use every draw. Ranks use the retained halves, with ties
assigned their average rank. Both ESS estimates require at least six draws per chain
and use the finite-sample autocorrelation truncation of R's
[posterior](https://mc-stan.org/posterior/reference/ess_bulk.html) package.
When all folded scores coincide, `RankNormalizedRHat` uses the unfolded scores alone.
This differs from R's `posterior` 1.8.1, which returns `NA` in this case. It preserves
evidence of disagreement for balanced binary outcomes, including infinite R-hat for
chains stuck at different constants. If all retained draws are identical, R-hat is
`NaN`. Check that R-hat is finite before using any convergence threshold.

The [diagnostic tests](../../test/Axiotypic.Bayesian.Tests/ChainDiagnosticsTests.cs)
use independent autocovariances from R. The [rank tests](../../test/Axiotypic.Bayesian.Tests/RankDiagnosticsTests.cs)
compare ties, odd chains and scale differences with R's posterior package. The [posterior tests](../../test/Axiotypic.Bayesian.Tests/PosteriorTests.cs)
exercise transformed parameters, strided exports and paired predictions.

## Execution and validation

[Expressions](Expr.cs) support arithmetic, negation, scalar broadcasting, constants and the
[functions](Functions.cs) for logarithms, exponentials, logistic probabilities, sums, sums of logarithms, gathers,
design columns and fixed matrix products. Match vector lengths exactly except for single values. Keep all
parameters in the same model and connect each to the target.

Use `LogLogistic(x)` and `Log1mLogistic(x)` for success and failure log probabilities. The graph also
recognizes `Log(Logistic(x))`, `Log(1 - Logistic(x))` and `Log(Exp(x))` directly. This keeps log values
and gradients finite even when a separately computed probability would round to zero or one.

[Compilation](CompiledModel.cs) walks the graph iteratively and gives each distinct node one slice of
storage. It evaluates nodes in dependency order and propagates derivatives in reverse order, as described
by [Baydin et al.](https://jmlr.org/papers/v18/17-468.html). Each operation runs over its whole slice
with `TensorPrimitives`. Exponentials and logarithms use its vector approximations, which are within a few
units in the last place of `Math.Exp` and `Math.Log` and can vary with the processor's vector support.

A sum of 4,096 or more rows that is added straight into the density, such as the likelihood of an `Observe` call, runs
in [blocks](CompiledModel.RowBlocks.cs) of 1,024 rows instead. Each block runs forward and then backward while its values
are still in the processor's cache. The model alone decides the blocks and the order in which their results are added, so
the number of threads does not change the result. A Gaussian process always runs as a whole. So does a vector of rows
that two sums use, before the blocks of each sum read it. The
[measurements](../../benchmarks/Row-blocks-performance.md) compare blocks with whole vectors.

The two-span call rents private workspace. It and the call below run on the calling thread.
For repeated calls, allocate `new double[target.WorkspaceLength]` once and pass it as a third argument.
Each simultaneous evaluation needs its own gradient and scratch space. A non-finite graph value or final gradient
rejects the position with negative infinity and a NaN gradient. The one exception is
[the logarithm of zero](#add-up-probabilities-stored-as-logarithms). Check for rejection before using the derivative.

The [graph tests](../../test/Axiotypic.Bayesian.Tests/GraphTests.cs) compare the compiled density and
gradient to the independent target below and check a non-centered hierarchy by central differences.
The [row block tests](../../test/Axiotypic.Bayesian.Tests/RowBlockTests.cs) compare blocks with whole vectors.
The [F# consumer](../../../docs/design-graph.fsx) builds the same Gaussian model and a custom target.

## Independent Gaussian check

The tests check the graph and sampler against a [handwritten density](../../test/Axiotypic.Bayesian.Tests/GaussianLinearDensity.cs).
Each coefficient has an independent standard normal prior, including an explicit intercept if present.
Observation errors are independent standard normals. For residuals r = y − Xβ the joint log
density and its gradient are

```text
log p(y, β) = −(n + p) log(2π)/2 − (rᵀr + βᵀβ)/2
∇β log p(y, β) = Xᵀr − β
```

The [density interface](ILogDensity.cs) expects a position and a separate writable gradient of equal
length. [Tests of the handwritten density](../../test/Axiotypic.Bayesian.Tests/GaussianLinearDensityTests.cs)
check the completed square, prediction variance, central differences on a non-orthogonal matrix and
input ownership.
The [same Gaussian data](../../../numerics/test/ModelingReference/GaussianExample.cs) also exercise
the [scalar least-squares fit](../../../numerics/test/Axiotypic.Modeling.Tests/DesignReferenceTests.cs).

## Predict means and simulate outcomes

Continue the Gaussian example. `Model` and its immutable `CompiledModel` snapshot both expose the
following operations. Use the compiled snapshot for repeated calls on a fixed graph.

```csharp
var prior = target.SamplePrior(draws: 1000, seed: 91);
var before = target.Simulate(prior, seed: 92);
var fit = target.Sample(new NutsOptions(93));
var means = target.Predict(fit);
var after = target.Simulate(fit, seed: 94);
double predictedMean = means["y"].ChainValues(0)[20, 2];
double replicatedValue = after["y"].ChainValues(0)[20, 2];
```

- `SamplePrior` samples built-in priors, [your own](#write-your-own-distribution) and correlation priors in
  declaration order, then evaluates the named calculations. A conditional prior sees the preceding draws, including
  shared scales and group effects. It ignores observations. A free parameter or custom log factor prevents direct
  prior sampling because the sampler cannot infer a generative law from a density.
- `Predict` returns deterministic calculations and the conditional mean of each response on its
  observed scale. For binomial and beta-binomial data this is trials times mean probability. Use `spec.PredictMean(beta)`
  in a named deterministic calculation for the probability per trial. A half-normal, log-normal or beta response has the
  mean of [its distribution](#fit-continuous-data).
- `Simulate` draws each response once per joint draw. Gaussian process responses preserve the
  joint covariance. Other continuous outcomes are independent between rows, given the parameters.
  Binomial and beta-binomial outcomes use their own trial counts and Poisson outcomes use their
  exposure-adjusted means. Count generation uses Numerics' `NextBinomial` and `NextPoisson`.
  An invalid scale, non-finite predictor or unrepresentable count stops simulation.
  Observations and ordinary `Outcome` declarations share a stream per chain, so adding one can
  change later draws. `OutcomeWithNewGroups` uses a separate stream per joint draw, even when
  every key is fitted. Appending one preserves earlier simulations with the same source and seed.

`PriorDraws` has one chain of independent draws. `Predictions.Source` retains the original prior
or posterior and the outputs keep its weights and joint indices. Use `ChainValues` for
[draw, observation] and `CopyDrawsTo` for [chain, draw, observation]. Retain all parameter blocks
when using `Keep`. A parameter from another model is rejected even if the names match.
A prediction cannot be supplied as new parameter draws. Simulation never updates the fit.

### Predict at new rows

Declare `Outcome` on the same model to add future responses without dummy observations.
This example uses the earlier logistic regression. Supply the actual number of new trials.

```csharp
var fitted = logistic.Sample(new NutsOptions(123));
var frame = new Axiotypic.Numerics.DataFrame();
frame.Add(Axiotypic.Numerics.Series.Create([2d], name: "x"));
var rows = design.Schema.Transform(frame);
logistic.Outcome("future", counts, rows, effects, trials: [20]);
var futureMeans = logistic.Predict(fitted)["future"];
var simulatedCounts = logistic.Simulate(fitted, seed: 124)["future"];
```

The new outcome appears alongside the training responses. Earlier compiled snapshots remain unchanged.
Supply fresh offsets or log exposures if training used them. For Gaussian regression supply the scale
and use `Outcome(name, new Normal(mean, sd), count)` for a custom mean with group effects. `Outcome` takes any other
continuous distribution in the same way.
The [F# example](../../../docs/design-graph.fsx) and
[reference tests](../../test/Axiotypic.Bayesian.Tests/PredictiveTests.cs) exercise both operations.
With a Beta(12, 12) posterior on a rate, the expected number in 20 trials has variance 4.
The simulated count has variance 8.8 because it also includes the conditional variance, averaging 4.8.

## Update a posterior with new evidence

Start from the Gaussian `fit` above. Suppose another observation arrives at x = 2 with a
known zero offset and the same observation standard deviation. Encode it with the training schema.

```csharp
var batch = new Axiotypic.Numerics.DataFrame();
batch.Add(Axiotypic.Numerics.Series.Create([2d], name: "x"));
var extraRows = design.Schema.Transform(batch);
var extra = new RegressionSpec(extraRows, Response.Gaussian([5d]), Link.Identity, Offset.Fixed([0d]));
var next = fit.BeginUpdate();
next.RetainAll();
next.Observe("extra", extra, next.FittedCoefficients("beta"), standardDeviation: 1);
var updated = next.Update();
var slope = updated["beta"].Summary(1);
var diagnostics = updated.UpdateDiagnostics;
if (diagnostics.RefitRecommended)
    Console.WriteLine($"Refit with all observations. Pareto k = {diagnostics.WeightCheck.ParetoK:F2}");
```

Supply only the new evidence. Each call to `next.Update()` starts from `fit`.
Use `updated.BeginUpdate()` for the following batch. The original draws and estimates remain
unchanged. You can also start with `SamplePrior` for importance sampling from the prior.

- `Fitted(name)` reads a scalar or vector on its declared scale. `Retain(name)` also keeps it in
  the result, including any dimension and coefficient labels. `RetainAll()` carries all variables forward.
  `FittedCoefficients` checks the design schema when used in a regression. Only expressions from
  the new graph can be combined. Declare a fresh name for each new variable.
- `Observe` supports any continuous distribution, and grouped binomial, beta-binomial and Poisson counts. Use
  `AddLogLikelihood` for a custom scalar increment. New parameters and deterministic expressions
  appear in the result automatically. Keep at least one variable.
- `UpdatedPosterior` supports `Keep`, summaries, joint events, prediction and further updates.
  For prediction on the original graph, retain all its parameters. `OriginalFit` holds the original
  NUTS fit when available, and `Sampler` its settings and transitions. Pointwise LOO and WAIC still require the
  original NUTS fit.

### Add a new group

For a fitted population mean and scale, draw a new group effect conditionally on each paired
population draw. Reweight the population parameters and the new effect together.

```csharp
var population = new Model();
var center = population.Parameter("center", new Normal(0, 2));
var spread = population.Parameter("spread", new HalfNormal(1));
population.Observe("previous", new Normal(center, spread), [0.1, -0.4, 0.8, 0.2]);
var original = population.Sample(new NutsOptions(91));

var group = original.BeginUpdate();
var effect = group.Parameter("effect", new Normal(group.Retain("center"), group.Retain("spread")));
group.Observe("visits", new Normal(effect, 1), [0.6, 0.8]);
group.Outcome("nextVisit", new Normal(effect, 1), count: 1);
var expanded = group.Update(drawsEach: 8, seed: 129);

var expected = group.Predict(expanded)["nextVisit"].Summary();
var future = group.Simulate(expanded, seed: 130)["nextVisit"].Summary();
```

New normal, half-normal, log-normal and beta parameters are drawn from their conditional priors in
declaration order. The proposal density cancels the new prior in the importance ratio. Each parent gets
`drawsEach` consecutive proposals within its chain. Without new parameters each parent appears
once. The update stream uses the seed (the original seed by default), cumulative update number
and chain. More proposals improve coverage of new parameters only. They cannot recover regions
of the original posterior absent from the source draws.

Use the graph that declared the outcome. `group.Predict` evaluates the new batch's named
calculations and conditional means. `group.Simulate` draws fresh observations for both
`visits` and `nextVisit`, including observation noise. Both preserve joint row order and weights.
`Simulate` leaves NaN in rows with zero normalized weight, including weights that underflowed.
`Predict` still evaluates finite-log-weight rows. Neither operation changes the raw log weights,
so a later update can restore mass to these rows.
`Outcome` adds no evidence and can also be called after the update. Retain each fitted input
needed in a prediction. A parent used only to generate a new effect can be omitted when the
effect alone determines the outcome. Use `population.Simulate` for the original model.

For regression, supply the training specification, new rows, matching coefficients and
any required offset, trial counts or Gaussian scale. Pass `additionalPredictor: effect` to
`group.Observe` and `group.Outcome` for a common group effect, or supply one deviation per
row. Group effects enter before the inverse link. Binomial predictions give expected success
counts for the new trial counts. Poisson predictions include the new exposure.

### Resample and move

Inspect `expanded.UpdateDiagnostics` first. If the new effect has poor coverage, the same
batch can resample and run conditional MCMC. For example, the following uses a fixed step
size of 0.1 on the unconstrained scale and 10 sweeps for every selected particle.

```csharp
var moved = group.ResampleAndMove(expanded, moves: 10, stepSize: 0.1, seed: 131);
var selection = moved.ResamplingDiagnostics;
var transitions = moved.MoveDiagnostics!;
var afterMoves = group.Simulate(moved, seed: 132)["nextVisit"].Summary();
var followingBatch = moved.BeginUpdate();
```

For selection alone call `expanded.Resample(seed: 131)`. This also works with direct
`Reweight` results and batches without new parameters. Both paths use one global
[systematic resample](https://arxiv.org/abs/cs/0507025) of the **raw** cumulative weights.
Each output row starts from a complete joint draw. `Ancestors` gives the pre-move indices
in the weighted sample, flattened in chain-major order. The result has the original number
of draws per chain, even after proposal expansion. All particles have equal mass. The next
update begins with log weights of zero and increments the existing update number.

The [resample-and-move algorithm](https://doi.org/10.1093/biomet/89.3.539) targets a discrete
fitted row together with continuous new parameters. Use the batch that produced the weighted
draws, keep every new parameter and leave its priors and evidence unchanged.

Before selecting rows for moves, the batch checks the conditional density and gradient at
each finite-weight proposal. A finite likelihood can hide overflow in an intermediate
calculation. Such proposals receive zero selection mass for moves alone. Check
`MoveDiagnostics.RejectedStarts` and `RejectedMass` (the fraction of raw mass removed).
If mass was lost, the target has been restricted numerically. Stabilize the expression,
for example with `Functions.Logistic`, and rerun the update. When no valid start remains
the exception identifies the first rejected chain and draw. Ordinary `Resample` and the
original weighted draws are unchanged.

Each sweep

1. holds the fitted row fixed and runs one unit-mass NUTS transition on the new parameters,
   including their priors, transformation Jacobians and new evidence, then
2. proposes a fitted row from the source's raw mass. This proposal cancels the source mass
   in the Metropolis ratio. The conditional priors and new likelihood still enter the ratio.

The final fitted row and new parameters determine all retained values and derived outputs.
No original observations or gradients are needed. The fitted row can only come from the
source. When those draws miss a population region, refit jointly with all the data.

- `Sampler` retains the original sampler diagnostics. `UpdateDiagnostics` keeps the
  pre-resampling weight check, including any refit warning.
- `ResamplingDiagnostics` reports how many distinct proposals survived. `MoveDiagnostics`
  reports the distinct final fitted rows, acceptance for each kernel, divergences and depth
  limits. Copies of the same row count once, even across successive resampling steps.
  Move diagnostics are null after selection alone. `MoveCount` accumulates sweeps per particle.
- The step size is fixed without warm-up. Check divergences and compare results across seeds
  and sweep counts. A high parent acceptance rate can include rediscovering the same row.
  Resampling alone can duplicate a single row many times.
- Particles share ancestors. Storage order does not define a Markov chain, so R-hat, chain
  ESS and Monte Carlo standard error are NaN for these rows, their predictions and later
  reweightings. The weight ESS measures concentration of mass only.

See the [executable F# example](../../../docs/design-graph.fsx) and
[Gaussian reference checks](../../test/Axiotypic.Bayesian.Tests/ResampleMoveTests.cs).

### Supply log importance ratios directly

```csharp
var alternative = fit.Reweight(draw =>
{
    var error = 5 - (draw["beta", 0] + 2 * draw["beta", 1]);
    return -0.5 * error * error;
});
```

This gives the same normalized weights as the extra Gaussian observation above, up to rounding.
A constant shared by all log ratios cancels. `Reweight` also accepts a read-only tensor of
**incremental log ratios** in `[chain, draw]` order, including strided views. Negative infinity
permanently excludes a draw. Later batches skip its callback, tensor entry and graph.
Retained values keep their original indices. New parameters, outputs and predictions for
these skipped rows contain NaN with weight zero. Weighted summaries and event predicates
skip zero-weight rows. An all-zero update or a NaN or positive infinity on a live draw
raises an exception.

`RawLogWeights()` exposes the accumulated unsmoothed log ratios as a read-only tensor.
Subsequent updates add their contribution to these values even when a normalized weight
underflowed to zero. `Weights()` and `CopyWeightsTo` export normalized weights for estimation
across all chains. By default [Pareto smoothing](https://jmlr.org/papers/v25/19-556.html)
stabilizes the largest ratios when the tail can be fitted. Use `smooth: false` for ordinary
self-normalized importance sampling. The tail diagnostic is still computed.

Inspect `UpdateDiagnostics.WeightCheck` after each batch. `OriginalDraws` counts the original
draws per chain, even after several expansions. For each original draw we average its
descendants' accumulated importance ratios, fit the Pareto tail across those averages and
use the number of distinct fitted sources for the threshold. After resampling, we restore
each source's multiplicity before splitting its mass among descendants in proportion to
their raw ratios. Copying an unrelated proposal cannot improve the diagnostic.
`MaximumWeight` is the largest total mass on one fitted source. Weight ESS is the inverse
sum of the squared source masses, before accounting for serial dependence.

A later batch retains the source identities through selection, moves and `Keep`. When
selection alone follows a failed weight check, `EarlierWeightFailure` keeps
`RefitRecommended` true in later batches. Equal weights on replicated rows cannot
restore lost support.

Constant ratios need no smoothing. When a nonconstant sample has the same maximum through
the nominal tail and its cutoff (at least five tail observations), `HasTiedMaximum` is true.
There are no excesses to fit. The check passes with `ParetoK` set to NaN. An unresolved
or undersized tail uses the original ratios and recommends a refit. Poor overlap calls for
a joint refit with all observations. No automatic resampling or MCMC moves are performed.

Weighted summaries use the normalized mean, population standard deviation and inverse empirical
CDF. With just one positive weight the standard deviation and Monte Carlo standard error
are NaN. The ESS of each mean also accounts for serial correlation. R-hat is unavailable (NaN).
Predictions and simulations preserve the updated weights and row order. Array exports of the
draws alone omit those weights, so export the matching weights for external calculations.

## Save and reload draws

Save any draws to a stream, and load them later in C# or F#. The type argument says which kind of draws to expect.

```csharp
using (var file = File.Create("schools.axiotypic"))
{
    fit.Save(file);
}

using var saved = File.OpenRead("schools.axiotypic");
var loaded = ParameterDraws.Load<Posterior>(saved);
```

Use `UpdatedPosterior`, `ResampledPosterior` or `PriorDraws` for the other kinds, or `ParameterDraws` for any of them.
With the same seed, a reloaded posterior gives the same summaries, updates and simulated outcomes as the original,
bit for bit. This holds for the same version of the library on the same platform.

**Predict without the model.** Start from the fitted values. The file holds the design schema and the group keys, so new
rows get the same columns and each school keeps its own effect:

```csharp
var design = loaded["beta"].Schema!.Transform(newRows);
var slope = loaded["school.slope.effect"];
var varying = slope.EffectSchema!.Transform(newRows);
var schools = ((GroupIndex<string>)slope.Dimension!.Groups!).Map(["B", "C", "B"]);

var next = loaded.BeginUpdate();
var eta = Functions.Dot(design, next.FittedCoefficients("beta"))
    + Functions.ByRow(schools, next.Fitted("school.intercept.effect"))
    + Functions.ByRow(schools, next.Fitted("school.slope.effect")) * Functions.DesignColumn(varying, slope.EffectColumn!);
next.Deterministic("eta", eta);
var predictions = next.Predict(loaded);
```

`EffectSchema` is the design of the varying block, and `EffectColumn` is the column that the effect multiplies. They
give new rows the training center and scale even if a predictor is only in the varying block.
`Map` accepts the keys in any order. It throws for a missing key and for a key that the fit did not have.

**Predict with the model.** Declare the model again in the same way, and use it with the reloaded draws. This is the
only way to use `PredictGaussianProcess`, because that needs the training data:

```csharp
var model = new Model();
model.ObserveGaussianProcess("y", x, y, model.Parameter("length", new HalfNormal(1)),
    model.Parameter("variance", new HalfNormal(1)), model.Parameter("noise", new HalfNormal(0.5)));
var curve = model.PredictGaussianProcess("y", loaded, [0.25, 3], seed: 5);
```

If you call `Keep` before you save, keep every parameter, every group effect such as `school.slope.effect` and every
latent curve. Draws in memory need only the parameters. After a reload the model also needs the effects and curves, to
check that it matches the file.

`Predict`, `Simulate`, `PredictWithNewGroups` and `PredictGaussianProcess` compare the model with the file. They throw
`ArgumentException` if one of these differs:

- the order, names, lengths, transforms or dimensions of the parameters
- the columns, centers or scales of a design, including the design of a varying block
- the keys of a group, or their order
- the element names of a parameter, or their order, if both the model and the file have names
- the values of a latent curve, which the model calculates again for every draw

These methods do not compare the element names of a calculation, because the model calculates its values again. If a
calculation has the same elements as a parameter, use one named dimension for both. Another order then gives an error.

If the file holds updated draws, a model that lacks the last parameters gives no error. The file does not say which
parameters the update added.

`PredictGaussianProcess` also calculates the log density again for every draw of the original run. Another value
means that the priors, the likelihood or the training data are not the same. This check needs draws from `Sample` or
`Update`. It is not possible for prior or resampled draws. The log density is one total for the whole model. If two
processes share all their parameters, the check cannot show that their names were swapped.

Both calculations allow for rounding on another processor. The allowance is one part in a million, and more if the
covariance of a process is nearly singular. A small change to such a model can pass the check. So can a small change to
a process in a model with thousands of other rows, because the allowance follows the total log density.
These methods throw `ArithmeticException` if rounding makes the covariance impossible to factor, or if it can explain a
difference that is too large to accept. The second error does not show whether the model is the same. Fit such a model
again with a larger `jitter`.

**Check the training data yourself.** The log density can be the same for other data. It does not change if you add 100
to every training input, because the kernel uses only the distances between inputs. With a mean of zero it also does not
change if you reverse the sign of every response. Both changes pass the check and give wrong predictions.

The other methods do not compare priors, data or formulas, so a changed formula gives other predictions without an error.
Keep the code that declares the model with the file.

**What a file does not hold:**

- **The model and its data.** `Model.LogLikelihood` throws an exception that starts with `TrainingDataRequired`. To use
  LOO or WAIC after a reload, [save the log likelihoods](#save-log-likelihoods-for-loo-and-waic).
- **The original draws of an update.** `OriginalFit` is null after a reload. `Sampler` still gives the settings and
  transitions of the original run.
- **An open update.** `ResampleAndMove` needs the `UpdateModel` that made the draws. Finish that step before you save,
  or repeat the update from reloaded draws.

**Privacy.** `TrainingData` says whether a file holds values computed from the training rows. `None` does not mean
anonymous, because group keys and element names can be names of people. The library cannot check your own
calculations. If one has a value for each training row, leave it out with `Keep` before you save. `PriorDraws` has no
`Keep`, so leave the calculation out of the model that you use for `SamplePrior`.

`Keep` does not remove the group keys or the element names of a parameter. The file lists every parameter of the model
with its dimension, even one that you did not keep. If the names must stay private, use codes in the model.

### Save log likelihoods for LOO and WAIC

[LOO and WAIC](#compare-predictive-accuracy) need the log likelihood of each observation, which needs the training data.
Add the values to the draws before you save them:

```csharp
var scored = fit.WithLogLikelihoods(model.LogLikelihood(fit, "y"));
using (var file = File.Create("scored.axiotypic"))
{
    scored.Save(file);
}

using var saved = File.OpenRead("scored.axiotypic");
var score = ParameterDraws.Load<Posterior>(saved).LogLikelihood("y").Loo();
```

The scores are the same as before the save. Add one log likelihood for each response that you need. `ByGroup` also works
after a reload. The draws need no other change, so you can leave variables out with `Keep` first. `Keep` leaves the log
likelihoods out too, so call it before `WithLogLikelihoods`. Updates also leave them out.

**The file does not hold the responses, but it can reveal them.** A reader who knows the model can often work out each
response from its log likelihoods and the parameters. `TrainingData` is therefore `Derived`. If you call `ByGroup` first,
the file holds one total for each group, and the group keys.

**A reloaded score cannot be compared.** `ModelComparison.Compare` checks that both models have the same responses. The
file does not hold them, so it throws an exception that starts with `TrainingDataRequired`. Compare the models before you
save. If you know that both files have the same rows in the same order, `Pointwise` gives the values to compare yourself.

`Save` and `Load` take optional `SavedFileLimits`. Saving copies the draws, so it needs about twice their memory. A
damaged or unknown file throws `FormatException` with a word for the reason. The
[file layout](../../../docs/saved-files.md#the-fields-of-a-posterior) describes every field. It can still change before
the first stable release.

## Compare predictive accuracy

Use the fitted Gaussian model above as a reference and vary the coefficient prior.

```csharp
var observed = target.LogLikelihood(fit, "y");
double firstTerm = observed.AsTensorSpan()[0, 0, 0];
var reference = observed.Loo();

var other = new Model();
var otherBeta = other.Coefficients("beta", design.Schema, new Normal(0, 2));
other.Observe("y", spec, otherBeta, standardDeviation: 1);
var otherFit = other.Sample(new NutsOptions(95));
var candidate = other.LogLikelihood(otherFit, "y").Loo();
var comparison = ModelComparison.Compare(reference, candidate);
Console.WriteLine($"ELPD difference {comparison.ElpdDifference:F2}, paired SE {comparison.StandardError:F2}");
if (comparison.HasWarnings)
    Console.WriteLine($"Check Pareto k for {reference.WarningCount} reference and {candidate.WarningCount} candidate units.");
```

`LogLikelihood` evaluates a single named `Observe` factor, including normalizing constants, at
each retained NUTS draw. Use the fitted density and keep every parameter block. You can add
predictions after sampling. The tensor excludes priors, Jacobians, custom log factors, other
observations and prediction-only outcomes. Other factors remain in the conditioning data when
one unit of this response is held out. Check that they do not leak that unit's outcome.

`AsTensorSpan()` borrows the stored values in **[chain, draw, observation]** order.
`CopyTo(destination)` accepts a writable view of that shape, including strided storage.
The tensor needs eight bytes per value. The posterior's equal weights remain separate in
`Source`. One continuous value, one Poisson count or one entire binomial or beta-binomial count is one observation.
To leave out a participant with several visits, score `observed.ByGroup(participantIds).Loo()`.
This sums the log likelihoods within each draw before scoring. Group keys follow first appearance.

- [PSIS-LOO](https://jmlr.org/papers/v25/19-556.html) estimates predictive density with one unit
  held out. It uses the [relative efficiency](https://mc-stan.org/loo/reference/psis.html) of each
  unit's likelihood and a [generalized Pareto fit](https://doi.org/10.1198/tech.2009.08017).
  Inspect `Pointwise[i].ParetoK` and `HasWarning`. A warning means k is at least
  min(0.7, 1 − 1/log10(S)) for S retained draws across chains. An unestimable tail gives
  positive infinity and an unsmoothed estimate. A constant likelihood gives negative infinity.
  Check sampler diagnostics and refit without influential units when estimates are unreliable.
- [WAIC](https://mc-stan.org/loo/reference/waic.html) uses the log posterior mean likelihood
  minus the sample variance of the log likelihood for each unit. Call `observed.Waic()`
  on each model. Variances above 0.4 trigger a warning.
- Larger expected log predictive density (`Elpd`) is better. `InformationCriterion` is −2 × ELPD.
  A positive difference favors the candidate. The [paired standard error](https://mc-stan.org/loo/reference/loo_compare.html)
  is the sample standard deviation of the unit differences times the square root of the unit count.
  It is undefined for one unit and can be imprecise in very small examples like this one.

Compare the same criterion, response name, observations, trial counts and grouping. The distributions can
differ. For example, you can compare a binomial and a beta-binomial model of the same counts. Both models must
give probabilities, or both must give densities. `Kind` on the log likelihood says which. A comparison of a
probability with a density is refused, because a density depends on the unit of measurement. `Distribution` names
the distribution for display.
Labels may differ if they group the same rows together. For example, `[0, 0, 1, 1]` and
`[5, 5, 7, 7]` give the same two units. Each model retains its own keys for display.
Keep both data sets in identical unit order. The comparison checks values, so it cannot
detect swapped units with identical responses and denominators.

## Random streams

[InferenceStreams](InferenceStreams.cs) constructs a fresh Numerics Philox generator for each logical
stream. Record the scheme `philox4x64-10-v1` and the four fields below. Bits are numbered from the
least significant bit. Pack the fields numerically, independent of machine byte order.

| Field | Location | Meaning |
| --- | --- | --- |
| Seed | Bits 0–63 | Unsigned 64-bit user seed |
| Update | Bits 64–95 | Zero for the original fit, then the cumulative update number |
| Operation | Bits 96–127 | Fit 1, update 2, move 3, prior 4, prediction 5, resample 6, update prediction 7, new groups 8, new group observations 9, Gaussian process prediction 10 |
| Stream | Philox child index | Unsigned 32-bit zero-based chain or joint draw index |

A chain's fit stream, operation 1, supplies its random starting point before its warm-up. Each try takes one
64-bit word u per unconstrained coordinate, in position order, and gives 4(u >> 11)/2⁵³ − 2. A rejected point uses up
its words. Chains with given `initialPositions` take no words for a start, so warm-up begins at the first word.
Record the library version, or the commit if you build from source, with the scheme and the seed. The scheme does not
identify the rule for starting points, and a change to that rule changes the draws.

Prior draws and the new parameters of an update take their words in declaration order, then element order. A normal,
half-normal or log-normal element takes one normal value. A beta element takes one gamma value for α and then one for β.
Each gamma value uses [Marsaglia and Tsang's method](https://doi.org/10.1145/358407.358414). Every try takes a normal
value and then a uniform one. A shape below 1 takes one more uniform value after the accepted try. A uniform value of 0
is drawn again. A row of a continuous outcome takes the same values as an element of that prior. A beta-binomial outcome
takes a beta draw and then a binomial count for each row.

The draw function of [your own distribution](#write-your-own-distribution) reads from the same stream, and can take as many
values as it needs. If you change how many it takes, every later value in that stream changes: later elements, later
parameters or responses, and later draws of the chain. Earlier values, other chains and the draws of a fit stay the same.

Global resampling uses child zero. Update prediction uses the declaring batch's update number.
For `OutcomeWithNewGroups`, operations 8 and 9 use a separate stream per
joint draw, with child index `chain * drawsPerChain + draw`. Allocate deviations in outcome
declaration order, then block order, first occurrence of the new key and local column order.
Matching keys in the same block reuse the original slots. Operation 8 supplies only new
deviations. Operation 9 supplies observation noise for all rows of these outcomes, including
fitted keys.

For `PredictGaussianProcess`, operation 10 uses the same joint draw index. Advance the
Philox counter by the zero-based observation declaration index times 2¹²⁸ blocks
before drawing the curve and its observation noise. This separates processes under a
common seed and makes predictions independent of call order.

Generate once per stream and pass the generator through successive samples. Creating it again with the
same tuple replays the words from the start. Reject unknown operations and indices outside the unsigned
32-bit range. [Reference tests](../../test/Axiotypic.Bayesian.Tests/InferenceStreamsTests.cs) check the
first two words of several streams against Philox with manually assembled hexadecimal seeds. They also
replay chains under different schedules. For exact replay of runs made with NetMC's xoshiro256++ generator, use
[NetMC and its saved-fit examples](https://github.com/frankbuckley/netmc/tree/main/test/NetMC.Tests/Migration).

## Run the checks

From the repository root use the pinned SDK.

```sh
dotnet build bayesian/bayesian.slnf -c Release
dotnet test --solution bayesian/bayesian.slnf -c Release --no-build
dotnet fsi --warnaserror+ --exec docs/design-graph.fsx
dotnet build numerics/numerics.slnf -c Release
dotnet test --solution numerics/numerics.slnf -c Release --no-build
```

[CalibrationTests](../../test/Axiotypic.Bayesian.Tests/CalibrationTests.cs) simulates Gaussian, binomial and Poisson
data from the prior, fits a hierarchical model and checks that the true values rank uniformly among the posterior
draws. The commands above run a small version and list the long checks as skipped. A
[weekly workflow](../../../.github/workflows/calibration.yml) runs the long checks. To run them yourself, which takes
several minutes, use:

```sh
dotnet test --project bayesian/test/Axiotypic.Bayesian.Tests -c Release --explicit only --output Detailed \
  --show-stdout All
```

To repeat a failed weekly run, set the environment variable `CALIBRATION_SEED` to the seed in its report. The
[validation page](../../../docs/numerical-validation.md#what-the-committed-check-does) explains the design.

NetMC import remains planned work.
