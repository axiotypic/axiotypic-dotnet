# Choose and check priors

A prior says which values of a parameter you find plausible before you see the data. This guide shows which distributions
you can use and how to set their inputs. The last two sections check what a prior implies and how much it affects a fit.
The examples need `using Axiotypic.Statistics.Bayesian;` and `using Axiotypic.Statistics.Modeling;`.

## Choose a prior

`Parameter` takes any continuous distribution. The sampler moves along the whole real line, so the model chooses a
coordinate from the values that the distribution allows. It adds the change of variables to the density.

| Distribution | Values | Coordinate |
| --- | --- | --- |
| `Normal` | Any real number | The value |
| `StudentT` | Any real number | The value |
| `HalfNormal` | Positive | Logarithm |
| `HalfStudentT` | Positive | Logarithm |
| `Gamma`, `Exponential` | Positive | Logarithm |
| `InverseGamma` | Positive | Logarithm |
| `LogNormal` | Positive | Logarithm |
| `Beta` | Between 0 and 1 | Log odds |
| `Uniform(a, b)` | Between fixed bounds a and b | Log odds of (x − a)/(b − a) |

```csharp
var priors = new Model();
var shift = priors.Parameter("shift", new Normal(mean: 0, standardDeviation: 1));
var width = priors.Parameter("width", new HalfNormal(2));
var share = priors.Parameter("share", new Beta(alpha: 2, beta: 8), new Dimension("clinic", 3));
```

```fsharp
let priors =
    bayes {
        let! shift = parameter "shift" (Normal(mean = 0., standardDeviation = 1.))
        let! width = parameter "width" (HalfNormal 2.)
        let! share = parameterOn "share" (Dimension("clinic", 3)) (Beta(alpha = 2., beta = 8.))
        return shift, width, share
    }
```

`Binomial`, `BetaBinomial`, `Multinomial`, `DirichletMultinomial`, `Poisson`, `NegativeBinomial` and
`CustomCountDistribution` describe counts, so they cannot be priors. To give a coefficient vector a prior, use
`Coefficients`, which takes the same distributions as `Parameter`. A positive prior such as `LogNormal` makes every
coefficient positive, including the intercept.

## Choose a rate or a scale

The second number of a gamma distribution is a rate here and in PyMC. SciPy takes its reciprocal, the scale. If you pass
one for the other, you still get a valid distribution, so no error tells you. Name the arguments when you copy a model
from another library, and check the mean.

| Here | Mean | Variance | PyMC | R | SciPy |
| --- | --- | --- | --- | --- | --- |
| `Normal(mean: m, standardDeviation: s)` | m | s² | `Normal(mu=m, sigma=s)` | `dnorm(x, mean = m, sd = s)` | `norm(loc=m, scale=s)` |
| `Beta(alpha: a, beta: b)` | a/(a + b) | ab/((a + b)²(a + b + 1)) | `Beta(alpha=a, beta=b)` | `dbeta(x, shape1 = a, shape2 = b)` | `beta(a=a, b=b)` |
| `Gamma(shape: a, rate: b)` | a/b | a/b² | `Gamma(alpha=a, beta=b)` | `dgamma(x, shape = a, rate = b)` | `gamma(a=a, scale=1/b)` |
| `Gamma.FromShapeAndScale(shape: a, scale: s)` | a s | a s² | `Gamma(alpha=a, beta=1/s)` | `dgamma(x, shape = a, scale = s)` | `gamma(a=a, scale=s)` |
| `NegativeBinomial(mean: m, precision: r)` | m | m + m²/r | `NegativeBinomial(mu=m, alpha=r)` | `dnbinom(x, mu = m, size = r)` | `nbinom(n=r, p=r/(r + m))` |

- **A normal distribution takes a standard deviation.** PyMC also accepts `tau`, which is 1/s².
  Calculate s first and pass it here. Use `1.0 / Math.Sqrt(tau)` if `tau` is a number. If it is a parameter or another
  expression, use `1.0 / Functions.Sqrt(tau)`.
- **The precision of a negative binomial is not 1/variance.** A larger precision brings the variance closer to the mean.
  Some programs report a dispersion d with variance m + d m². Pass `1 / d` here.
- **The third argument differs too.** In R, `dgamma(x, 2, 4)` sets the rate to 4. In SciPy, `gamma.pdf(x, 2, 4)` moves the
  distribution up by 4 and leaves the scale at 1.

Both lines below give a mean of 0.5 and a variance of 0.125. A rate of 0.25 would give a mean of 8.

```csharp
var byRate = new Gamma(shape: 2, rate: 4);
var byScale = Gamma.FromShapeAndScale(shape: 2, scale: 0.25);
```

```fsharp
let byRate = Gamma(shape = 2., rate = 4.)
let byScale = Gamma.FromShapeAndScale(shape = 2., scale = 0.25)
```

`FromShapeAndScale` takes numbers or expressions, like the constructor. In F#, convert a calculation first, as in
`Gamma.FromShapeAndScale(2., DistributionInput.FromExpr(a * b))`. The calculations use the scale itself and not a rounded
reciprocal. A constant shape or scale that is not positive throws `ArgumentOutOfRangeException`. If an expression gives
one, a fit rejects the position, and a prior draw, a prediction or an update throws `ArithmeticException`.

`Exponential(rate)` uses the same calculation and random draws as `Gamma(1, rate)`. At rate 2, the mean waiting time
is 1/2 and the chance of waiting longer than one time unit is exp(−2). `InverseGamma(shape, scale)` takes
[a scale](#use-an-inverse-gamma-prior-for-a-length-scale).

`StudentT(degreesOfFreedom, location, scale)` puts more probability far from its center than a normal distribution
does. A distant observation then has less influence on the fitted location. With ν degrees of freedom and scale s,
the mean is the location for ν > 1 and the variance is s² ν / (ν − 2) for ν > 2. `HalfStudentT` takes the absolute
value of a Student t centered at zero. Use one degree of freedom for a Cauchy or half-Cauchy. Both allow simulation,
but `PredictExpectedResponse` throws `ArithmeticException` if any row has ν ≤ 1.

```csharp
var errors = new Model();
var rate = errors.Parameter("rate", new Exponential(rate: 2));
var scale = errors.Parameter("scale", new Gamma(shape: 2, rate: rate));
var width = errors.Parameter("width", new HalfStudentT(1, 5));
var center = errors.Parameter("center", new Normal(0, width));
errors.Observe("y", new StudentT(4, center, scale), [0.1, 0.4, -0.5, 8.2]);
```

```fsharp
let errors =
    bayes {
        let! rate = parameter "rate" (Exponential(rate = 2.))
        let! scale = parameter "scale" (Gamma(shape = 2., rate = rate))
        let! width = parameter "width" (HalfStudentT(1., 5.))
        let! center = parameter "center" (Normal(0., width))
        do! observeValues "y" (StudentT(4., center, scale)) [| 0.1; 0.4; -0.5; 8.2 |]
    }
    |> build
```

## Use an inverse gamma prior for a length scale

A value has an `InverseGamma(shape, scale)` distribution if its reciprocal has a `Gamma` distribution with the same
shape, and with the scale as its rate. The density at x is proportional to x^(−shape − 1) exp(−scale/x). As x approaches
zero it falls faster than any power of x, so tiny values are very unlikely. The upper tail is longer.

That suits the length scale of [a curve](Curves.md#choose-the-interval-and-the-number-of-functions). When the length
scale is much shorter than the gaps between distinct inputs, the data tell us little about how short it is. Use the
prior to express which short scales are plausible. This one puts about 95% of its probability between 2.5 and 6.5:

```csharp
using Axiotypic.Statistics.Distributions;

var curves = new Model();
var length = curves.Parameter("length", new InverseGamma(shape: 17, scale: 65));

// A length scale is below 2.5 if its reciprocal is above 1 / 2.5.
var reciprocal = new GammaDistribution(shape: 17, rate: 65);
var below = reciprocal.UpperProbability(1 / 2.5); // 0.025
var above = reciprocal.CumulativeProbability(1 / 6.5); // 0.027
```

```fsharp
open Axiotypic.Statistics.Distributions

let curves =
    bayes {
        let! length = parameter "length" (InverseGamma(shape = 17., scale = 65.))
        return length
    }

// A length scale is below 2.5 if its reciprocal is above 1 / 2.5.
let reciprocal = GammaDistribution(shape = 17., rate = 65.)
let below = reciprocal.UpperProbability(1. / 2.5) // 0.025
let above = reciprocal.CumulativeProbability(1. / 6.5) // 0.027
```

To fit your own range, change the two inputs until both probabilities suit you. Doubling the scale doubles every
quantile. A larger shape, with the scale raised in proportion, makes the range narrower.

- **The mean** is scale/(shape − 1), and exists only for a shape above 1. With a smaller shape its integral is infinite.
  `PredictExpectedResponse` then throws `ArithmeticException`, and the message says why. `Simulate` needs no mean.
- **A draw can overflow** if the shape is far below 1, because the upper tail is then so long. With a shape of 0.01 and
  a scale of 1, about one draw in 1,200 is above the largest `double`. `SamplePrior` and `Simulate` then throw
  `ArithmeticException`. They do not draw again, because leaving out the largest values would bias the sample.
- **The variance** is scale²/((shape − 1)² (shape − 2)), and exists only for a shape above 2.
- **An average of draws is always a number**, even where the mean or variance does not exist. Without a mean, it does not
  settle as you add draws. `Summary` reports such averages without a warning, so read its quantiles instead.
- **The mode** is scale/(shape + 1), and exists for every shape.

For example, `InverseGamma(3, 1)` has mean 0.5 and variance 0.25.

## Use a uniform prior

For a height model with a known mean of 160 cm, suppose the standard deviation is between 0 and 50 cm. Give the
scale its own name and bounds.

```csharp
var heights = new Model();
var sigma = heights.Parameter("sigma", new Uniform(0, 50));
heights.Observe("height", new Normal(160, sigma), [151, 165]);
```

```fsharp
let heights =
    bayes {
        let! sigma = parameter "sigma" (Uniform(0., 50.))
        do! observeValues "height" (Normal(160., sigma)) [| 151.; 165. |]
    }
    |> build
```

`Uniform(lower, upper)` takes two finite numbers a < b shared by all elements. The mean is (a + b)/2 and the variance
is (b − a)²/12. A group scale can start at zero. Its lower bound cannot be negative.

This gives the same prior as `a + (b - a) * u` with `u` drawn from `Beta(1, 1)`. The model stores the draws of
`sigma` directly. As in [Stan's bounded transform](https://github.com/stan-dev/docs/blob/5c77548f13f4c97610b6824ffac8ff12a3ffd6c6/src/reference-manual/transforms.qmd#L216-L291),
the sampler uses a coordinate z with u = logistic(z). The Jacobian (b − a)u(1 − u) cancels the width in the density
1/(b − a), leaving log u + log(1 − u). At z = 0 the value is the midpoint and the prior contributes −log(4).

The value can round to either endpoint. The model keeps z, so the prior stays finite in both tails. For bounds 0 and 1
the transform is `Logit`, as for a beta prior. Otherwise it is `ScaledLogit`, and the parameter's `LowerBound` and
`UpperBound` give the interval.

## Use log-normal and beta priors

A `LogNormal` value is positive. A `Beta` value is between 0 and 1. In this example each of three clinics
has its own rate. The clinics share a mean rate and a concentration, which says how close their rates are.

```csharp
var clinics = new Model();
var clinic = new Dimension("clinic", 3);
var mean = clinics.Parameter("mean", new Beta(2, 2));
var concentration = clinics.Parameter("concentration", new LogNormal(logMean: 2, logStandardDeviation: 1));
var rates = clinics.Parameter("rate", Beta.FromMeanAndConcentration(mean, concentration), clinic);
```

| Prior | Inputs | Mean | Variance | Coordinate |
| --- | --- | --- | --- | --- |
| `LogNormal` | μ = `logMean` and σ = `logStandardDeviation`, the mean and standard deviation of the logarithm | exp(μ + σ²/2) | (exp(σ²) − 1) exp(2μ + σ²) | ln x |
| `Beta` | Shapes α = `alpha` and β = `beta` | α/(α + β) | αβ/((α + β)²(α + β + 1)) | Log odds, ln(x/(1 − x)) |

- The median of a log-normal value is exp(μ). `logMean` is not the logarithm of the mean.
- `Beta.FromMeanAndConcentration(m, k)` takes a mean strictly between 0 and 1 and a positive concentration k = α + β.
  It gives shapes m k and (1 − m) k. For example, `Beta.FromMeanAndConcentration(0.25, 8)` gives `new Beta(2, 6)`.
  The constructor `new Beta(0.25, 8)` takes two shapes and gives a mean of 1/33.
- With known counts, a Beta(α, β) prior becomes Beta(α + successes, β + failures).
- Each log density includes every constant and the change of variables to the coordinate in the table.
- Each input can have one value for all elements or one per element, and it can depend on earlier parameters.
- σ, α and β must be positive and finite. A constant that is not throws `ArgumentException` or a subclass before the
  name is reserved. If an expression gives a value that is not positive, the density rejects that position. A prior
  draw or an update throws `ArithmeticException`.
- A beta draw can round to 0 or 1. The model keeps the log odds, so `Functions.Log(p)` and `Functions.Log(1 - p)` stay
  finite for a beta parameter, including one read with `batch.Fitted("rate")`. You can take the logarithm before or
  after a lookup. For example, use `Functions.Log(1 - p[groups])` for the log probability of failure in each row.
- `1 - p` rounds to 0 for log odds above about 36.7. Both `FromMeanAndConcentration` methods use the log odds of a
  beta parameter or a `Functions.Logistic` expression to compute each shape directly. `1 - Functions.Phi(x)` rounds to
  0 for x above about 8.3, so for a mean of `Functions.Phi(x)` both methods use x instead. This also works through a
  complement or a lookup. If a shape itself rounds to zero, constant inputs throw `ArgumentOutOfRangeException`.
  For expressions, the fit rejects the position and a draw or update throws `ArithmeticException`.
- A log-normal value that rounds to 0 or overflows throws `ArithmeticException`.
- `Functions.LogGamma` gives ln Γ(z) for your own densities. Its derivative is the digamma function. A z that is not
  positive makes the density reject the position.

## Estimate proportions that sum to one

Use `Proportions` when the categories divide a whole. Separate beta parameters would let the total differ from one.
Give `Dirichlet` one positive shape per category. Each prior mean is its shape divided by the sum of the shapes.
For example, shapes 2, 3 and 4 give prior means 2/9, 3/9 and 4/9. Doubling every shape keeps those means and puts
more probability near them. A shape can also be a parameter or a calculation from earlier parameters.

[Fit the word counts in C# or F#](Likelihoods.md#divide-a-total-among-categories). The summary lists `p[sign]`,
`p[speech]` and `p[both]` in the order you give to `Dimension`. The sampler needs two numbers. First it takes a
fraction of the total for sign alone. Then it takes a fraction of what remains for speech alone. The last category
gets the rest. These fractions have independent beta priors with shapes (2, 7) and (3, 4). The sampler uses their
log odds. With two categories, the first share has the same prior as a single beta parameter.

Small shapes such as 0.05 can give shares so small that they round to zero. Use `Functions.Log(p)` in C# or
`Functions.Log p` in F# to get their natural logarithms before rounding. The multinomial likelihood uses these
logarithms too. To keep them in the draws, record the expression with `Deterministic`.

Saved posteriors now use version 4. A `stickBreaking` parameter stores all the proportions and the original log odds,
so predictions can still use very small shares. The reader also accepts versions 1 through 3. Older readers cannot
open version 4 files.

## Set the prior through probabilities

It is hard to say what you believe about a slope on the log odds scale. It is easier to say what you believe about a
chance of success. So describe the chance at a few settings of the predictors, called profiles, and let that give the
prior for the coefficients. You need as many profiles as coefficients.

Suppose a course has a final test. You want to know how the chance of passing depends on the hours of practice. The model
has an intercept and a slope, so choose two profiles, such as 10 and 30 hours. For each, state two quantiles:

- After 10 hours the chance is as likely to be above 0.3 as below it, and there is one chance in ten that it is above 0.6.
- After 30 hours the middle value is 0.8, and there is one chance in ten that the chance is above 0.93.

`BetaElicitation.FromQuantiles` finds the beta distribution with those quantiles, here about Beta(1.60, 3.32) and
Beta(7.34, 2.07).

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var after10 = BetaElicitation.FromQuantiles((0.5, 0.3), (0.9, 0.6)).Distribution;
var after30 = BetaElicitation.FromQuantiles((0.5, 0.8), (0.9, 0.93)).Distribution;

double[] hours = [5, 10, 20, 30, 40];
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("hours", hours, Center.At(20)).Build();
ReadOnlyDataFrame profiles = [ReadOnlySeries.Create([10d, 30], name: "hours")];
var anchors = design.Schema.Transform(profiles);
var prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(anchors, after10, after30));

var model = new Model();
var beta = model.Coefficients("beta", prior);
var passed = Response.Binomial([1, 2, 5, 7, 6], [6, 6, 8, 8, 6]);
model.Observe("passed", new RegressionSpec(design, passed, Link.Logit), beta);
var fit = model.Sample(new NutsOptions(1) { Chains = 4, Draws = 1000 });
```

```fsharp
open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling

let after10 = BetaElicitation.FromQuantiles(struct (0.5, 0.3), struct (0.9, 0.6)).Distribution
let after30 = BetaElicitation.FromQuantiles(struct (0.5, 0.8), struct (0.9, 0.93)).Distribution

let hours = [| 5.; 10.; 20.; 30.; 40. |]
let design = DesignMatrixBuilder().Intercept().Continuous<float>("hours", hours, Center.At 20.).Build()
let profiles = DataFrame()
profiles.Add(Series.Create([| 10.; 30. |], name = "hours"))
let anchors = design.Schema.Transform profiles
let prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(anchors, ReadOnlySpan [| after10; after30 |]))

let passed = Response.Binomial(ReadOnlySpan<int> [| 1; 2; 5; 7; 6 |], ReadOnlySpan<int> [| 6; 6; 8; 8; 6 |])
let model =
    bayes {
        let! beta = coefficientsFromProbabilities "beta" prior
        do! observe "passed" (RegressionSpec(design, passed, Link.Logit)) beta
    }
    |> build
let fit = model.Sample(NutsOptions(1UL, Chains = 4, Draws = 1000))
```

The prior acts like earlier data. A Beta(a, b) prior at a profile changes the fit as a successes and b failures there
would, and a and b can be fractions. So a + b shows how much a prior weighs against the observations. The prior above
counts for about 4.9 trials at 10 hours and 9.4 at 30. If that is more than you know, state wider quantiles. The observed
counts must still be whole numbers.

- **Check the fitted distribution.** Two quantiles fix a beta distribution exactly. To check that it describes the belief,
  look at another quantile, such as `after10.Quantile(0.1)`, and ask whether it is reasonable.
- **State three quantiles.** No beta distribution has all three in general, so say what to make small.
  `BetaElicitationLoss.Levels` adds the squared errors of the probabilities below each value.
  `BetaElicitationLoss.Values` adds the squared errors of the values themselves. `Quantiles` puts each statement beside
  its fitted level and value. For the values 0.1, 0.3 and 0.6 at levels 0.1, 0.5 and 0.9, `Levels` fits the values 0.096,
  0.303 and 0.592.
- **Choose profiles you can think about separately.** The prior treats the chances at different profiles as independent.
  If learning one chance would change what you believe about another, the prior leaves that out. Profiles that are close
  together make this worse.
- **Choose different profiles.** Each must say something new about the coefficients. If one repeats what the others say,
  `ProfileProbabilityPrior.Create` throws `ArgumentException` and names it. The number of profiles must equal the number
  of columns.
- **Use the design of the fit.** Make the anchors with `design.Schema.Transform`, so the profiles have the same columns,
  centering and categories as the observations.
- **Center the predictors.** The prior means the same with or without centering, but uncentered predictors usually make
  the intercept and slope strongly correlated, and the sampler then learns less from each draw.
- **Match the link.** Use `InducedPrior.Logit` with `Link.Logit` or `Functions.Logistic`, `InducedPrior.Probit` with
  `Functions.Phi`, and `InducedPrior.Cloglog` with `Functions.InverseCloglog`. The probability of success at each profile
  then has the stated beta distribution. Another link gives different probabilities for the same coefficients.
- **Check the prior for the coefficients.** `prior.Solve([0.3, 0.8])` gives the intercept and slope at which the chances
  are 0.3 and 0.8. `model.SamplePrior` draws from the prior, and `prior.LogDensity` gives its log density.

## Estimate the scale of several positive values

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
  them in order. Any other length is an error. If both have names, the names must be [in the same
  order](#pair-the-inputs-of-a-distribution).
- A constant scale must be positive and finite in every element, or the call throws. If an expression gives a
  scale that is not positive, the density rejects that position and a prior draw throws `ArithmeticException`.
  `Normal` treats its standard deviation in the same way.
- The posterior keeps the dimension. Use `ParameterBy` with a `GroupIndex` to declare one value per fitted group.
- `ModelScope` and `UpdateModel` accept the same arguments. In an update the scale can be a fitted
  value, such as `batch.Fitted("common")`.

## Estimate the scale of several slopes

With many predictors, you may expect most slopes to be small without knowing how small. Give the slopes one shared scale
and let the model estimate it. Each slope is then pulled toward zero, and the data decide how strongly. Put the
predictors in comparable units first, because one scale treats all slopes alike.

```csharp
var design = new DesignMatrixBuilder().Intercept()
    .Continuous<double>("sleep", [-1.2, 0.4, 0.9, -0.3, 1.5, -0.8, 0.1, -0.6])
    .Continuous<double>("practice", [0.3, -1.1, 1.4, 0.2, -0.5, 1.0, -1.6, 0.3])
    .Continuous<double>("noise", [0.7, 1.2, -0.4, -1.5, 0.1, 0.6, -0.9, 0.2]).Build();
var scores = Response.Gaussian([-0.1, -0.4, 2.3, 0.9, 0.8, 1.1, -1.2, 0.2]);
var model = new Model();
var spread = model.Parameter("spread", new HalfNormal(1));
var prior = new Normal(0, Functions.Concat(5, spread, spread, spread));
var beta = model.Coefficients("beta", design.Schema, prior, ParameterCoordinates.Standardized);
model.Observe("score", new RegressionSpec(design, scores, Link.Identity), beta, standardDeviation: 1);
```

```fsharp
let design =
    DesignMatrixBuilder().Intercept()
        .Continuous<float>("sleep", [| -1.2; 0.4; 0.9; -0.3; 1.5; -0.8; 0.1; -0.6 |])
        .Continuous<float>("practice", [| 0.3; -1.1; 1.4; 0.2; -0.5; 1.0; -1.6; 0.3 |])
        .Continuous<float>("noise", [| 0.7; 1.2; -0.4; -1.5; 0.1; 0.6; -0.9; 0.2 |]).Build()
let scores = Response.Gaussian([| -0.1; -0.4; 2.3; 0.9; 0.8; 1.1; -1.2; 0.2 |])
let spec = RegressionSpec(design, scores, Link.Identity)
let model =
    bayes {
        let! spread = parameter "spread" (halfNormal 1.)
        let prior = Normal(0., Functions.Concat(Expr.FromDouble 5., spread, spread, spread))
        let! beta = coefficientsWith "beta" design.Schema prior ParameterCoordinates.Standardized
        do! observeGaussian "score" spec beta (Expr.FromDouble 1.)
    }
```

The prior has one scale for each column, in order. The intercept comes first and keeps a fixed scale of 5, because the
spread of the slopes says nothing about it.

**The last argument of `Coefficients` chooses what the sampler moves.** `ParameterCoordinates.Values` moves the
coefficients, as a call without the argument does. `ParameterCoordinates.Standardized` moves each coefficient divided by
its scale, and saves those values as `beta.z`. The model is the same. `beta` keeps its columns, so summaries,
contrasts and predictions work in the same way.

- **With few rows, start with `Standardized`.** If it gives divergences, set `TargetAcceptance = 0.99`.
- **With many rows, use `Values`.** They also suit a standardized fit that has only R-hat or ESS warnings.

We [fitted both forms][slope-test] to 360 simulated datasets. A row was a reading with a standard deviation of 1, or one
yes or no answer. With more slopes each true slope was smaller, so the signal had the same size. Each cell counts the
fits that passed `CheckSampling` at the default settings, out of 24.

| Rows | 5 slopes, standardized | 5 slopes, values | 12 slopes, standardized | 12 slopes, values | 50 slopes, standardized | 50 slopes, values |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 4 | 23 | 0 | 12 | 0 | 8 | 0 |
| 16 | 19 | 6 | 17 | 7 | 19 | 0 |
| 64 | 18 | 19 | 23 | 17 | 21 | 7 |
| 256 | 17 | 24 | 20 | 23 | 23 | 19 |
| 1,024 | 5 | 24 | 16 | 24 | 22 | 24 |

Of the 97 standardized fits that failed, 65 had divergences. A target of 0.99 repaired 59 of those, and another seed
alone repaired 21. The other 32 had only R-hat or ESS warnings, and the values themselves passed for 29 of them.

The calls that [depend on the form](Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior) are the same as for
other parameters. For example, starting values belong to `beta.z`. The prior must be `Normal` or `StudentT`.

To save a smaller file that the model can still predict from, keep the coefficients as well as the sampled values:
`fit.Keep("spread", "beta.z", "beta")`. The design belongs to `beta`, and a [reloaded fit](Saved-draws.md) needs it.

## Pair the inputs of a distribution

An input with one value for each element pairs with the elements by position. If the input and the new parameter have the
same element names in different orders, `Parameter` throws an `ArgumentException` and the model does not change. To
change the order of an input, look up its elements in the new order, as in `level[order]`. This is the same as
`Functions.Gather(level, order)`.

```csharp
var towns = new Model();
var town = new Dimension("town", ["Leeds", "York", "Hull"]);
var byName = new Dimension("town", ["Hull", "Leeds", "York"]);
var level = towns.Parameter("level", new Normal(0, 1), town);
// towns.Parameter("next", new Normal(level, 0.1), byName) throws, because next[Hull] would use level[Leeds].
int[] order = [2, 0, 1];
var next = towns.Parameter("next", new Normal(level[order], 0.1), byName);
```

```fsharp
let towns =
    bayes {
        let town = Dimension("town", [| "Leeds"; "York"; "Hull" |])
        let byName = Dimension("town", [| "Hull"; "Leeds"; "York" |])
        let! level = parameterOn "level" town (Normal(0., 1.))
        // parameterOn "next" byName (Normal(level, Expr.FromDouble 0.1)) throws when the model is built.
        let sorted = level[[| 2; 0; 1 |]]
        return! parameterOn "next" byName (Normal(sorted, Expr.FromDouble 0.1))
    }
```

- Group keys count as names. An input with group keys can be out of order with a parameter that has names, and the
  other way round.
- Two inputs of one distribution, such as a mean and a standard deviation, also need the same order. This applies to
  `Observe` and `Outcome` too. Observed values have no names, so check yourself that they are in the order of the inputs.
- A calculation keeps the names of the parameters in it. If you give it names of its own with `Deterministic`, the
  expression that `Deterministic` returns has those too. The expression that you passed does not, so use the returned one
  as the input. The result of a lookup has no names.
- Names that differ, or that only overlap, pair by position. So do elements without names.
- Arithmetic such as `level + other` pairs by position and compares no names. If it combines two orders of the same names,
  the result has no order of its own, so it is not compared with another input. `new Normal(sum, sum)` and
  `new Normal(sum, Functions.Exp(sum))` are therefore accepted. A new parameter with those names still needs every
  parameter in the calculation to have its order.

`Coefficients` checks the order of the prior inputs against one another. It pairs them with design columns by position,
without checking column names. Each coefficient can therefore get the prior of another column. Compare the order with
`Schema.Columns` and change it with a lookup.

```csharp
var patients = new DesignMatrixBuilder().Continuous<double>("age", [-1, 0, 1]).Continuous<double>("dose", [2, 1, 4]).Build();
var doses = new Model();
var widths = doses.Parameter("widths", new HalfNormal(1), new Dimension("column", ["dose", "age"]));
// The columns are age and then dose. Without the lookup, the coefficient of age would use widths[dose].
int[] columns = [1, 0];
var slopes = doses.Coefficients("slopes", patients.Schema, new Normal(0, widths[columns]));
```

```fsharp
let doses =
    bayes {
        let! widths = parameterOn "widths" (Dimension("column", [| "dose"; "age" |])) (HalfNormal 1.)
        let sorted = widths[[| 1; 0 |]]
        return! coefficients "slopes" patients.Schema (Normal(Expr.FromDouble 0., sorted))
    }
```

## Check the prior for a new group

Before fitting the [QuickStart model][quickstart-csharp], how often would one new group have zero or ten successes in
ten trials? Draw the average, the spread and a fresh deviation for the group. Then draw its ten trials. The chance of
either extreme is about 18.8% with the example's `HalfNormal(1)` and 21.1% with `Exponential(1)`. The exponential prior
gives more weight to large spreads. The 1 is a normal standard deviation in the first case and a rate in the second.

```csharp
static double ExtremeFraction(RealDistribution prior)
{
    var model = new Model();
    var average = model.Parameter("average", new Normal(0, 1.5));
    var spread = model.Parameter("spread", prior);
    var deviation = model.Parameter("newGroup", new Normal(0, 1));
    var p = Functions.Logistic(average + (spread * deviation));
    model.Outcome("successes", new Binomial(p), [10]);
    var counts = model.Simulate(model.SamplePrior(50_000, 31), 32)["successes"].ToArray();
    return counts.Count(k => k is 0 or 10) / (double)counts.Length;
}

var halfNormal = ExtremeFraction(new HalfNormal(1));
var exponential = ExtremeFraction(new Exponential(rate: 1));
```

```fsharp
let extremeFraction (prior: RealDistribution) =
    let model =
        bayes {
            let! average = parameter "average" (Normal(0., 1.5))
            let! spread = parameter "spread" prior
            let! deviation = parameter "newGroup" (Normal(0., 1.))
            let p = Functions.Logistic(average + spread * deviation)
            do! outcomeSuccesses "successes" (Binomial p) [| 10 |]
        }
        |> build
    let counts = model.Simulate(model.SamplePrior(50_000, 31UL), 32UL).["successes"].ToArray()
    counts |> Array.averageBy (fun k -> if k = 0. || k = 10. then 1. else 0.)

let halfNormal = extremeFraction (HalfNormal 1.)
let exponential = extremeFraction (Exponential(rate = 1.))
```

To give the intercept a normal prior and a slope a log-normal prior, use
[`CoefficientsByColumn`](../docs/statistical-modelling.md#assign-a-prior-to-a-design-column). It pairs scalar priors
with columns from the design schema in any order. Assign each column once or supply a default for the remaining columns.

## How much does the prior matter?

Suppose a measurement is zero and the prior on its mean is standard normal. With a measurement standard deviation
of 10, the prior supplies almost all the precision. With a standard deviation of 0.1, the measurement does. The
posterior mean is zero in both cases. A check of the whole distribution can pick up a change in spread.

```csharp
using Axiotypic.Statistics.Bayesian;

foreach (var sd in new[] { 10.0, 0.1 })
{
    var model = new Model();
    var mu = model.Parameter("mu", new Normal(0, 1));
    model.Observe("y", new Normal(mu, sd), [0.0]);
    var fit = model.Sample(new NutsOptions(435) { Chains = 2, Warmup = 250, Draws = 200 });
    var result = model.Sensitivity(fit, priorNames: ["mu"]);
    Console.WriteLine(result);
}
```

In F#, use the same model and fit.

```fsharp
let result = model.Sensitivity(fit, [| "mu" |])
printf "%O" result
```

After [checking the chains](Convergence.md), check all four sets of weights. If any
fail, the draws may miss important regions of the changed distribution. Refit at the powers of interest before
drawing conclusions. Each result also gives the reweighted draws. For example, compare
`result.StrongerPrior["mu"].Summary().Mean` with `fit["mu"].Summary().Mean` to see the direction of a shift.

Here is one run with the seed above. All four weight checks passed for each fit.

| Measurement standard deviation | Prior sensitivity | Likelihood sensitivity | Largest Pareto k |
| ---: | ---: | ---: | ---: |
| 10 | 0.080 | 0.001 | -0.07 |
| 0.1 | 0.001 | 0.113 | 0.18 |

The scores vary with the seed. Over seeds 1 to 40, the prior score in the first row ranged from 0.061 to 0.149, and the
likelihood score in the second from 0.054 to 0.208.

Use 0.05 as a guide for deciding what to investigate. These scores do not test a hypothesis.

- **High prior, low likelihood.** The prior may be doing most of the work. Check whether it represents what you know.
- **Low prior, high likelihood.** The observations inform this quantity more strongly than the selected priors do.
- **Both high.** Check for tension between the prior and the data. Both can be informative even when they agree.
- **Both low.** These small changes have little effect on the marginal. A different prior family could still matter.

`Sensitivity` uses the [power scaling method of Kallioinen and others](https://doi.org/10.1007/s11222-023-10366-5).
It raises the selected prior factors together, then the likelihood alone, to powers 0.99 and 1.01. It reweights the
original fit each time. The likelihood sums the same terms as `LogLikelihood` over every observed response. The
score averages the cumulative Jensen-Shannon distances per unit change in log base 2 of the power, taking the larger
distance for each quantity and its negative. A constant quantity scores zero. The scores can differ slightly from
ArviZ Stats 1.4.0 because `Reweight` estimates the tail length from the effective sample size of the ratios, while
ArviZ uses the tail effective sample size of the log densities.

Omit `priorNames` to scale every prior. In the [school model](src/Axiotypic.Statistics.Bayesian/README.md#fit-hierarchical-models),
use `["beta", "school.intercept.scale", "school.slope.scale", "school.correlation"]` to leave the standard normal priors
on `school.intercept.z` and `school.slope.z` unchanged. The result lists the factors in `PriorNames` and reports
sensitivities for every retained parameter and calculation, including the school effects.

To examine the inputs, call `var logs = model.LogPrior(fit);`. Both `logs.Total[chain, draw]` and
`logs["mu"][chain, draw]` use the declared scale. Each name in `logs.Names` gives a conditional log density summed
over a parameter's elements. A free parameter contributes zero. An LKJ prior uses the joint density of the
correlation matrix. The sampler's changes of variables stay at power one.

Use the original fit with all parameters retained. Both calls decline a model with `AddLogDensity` because it does
not identify a prior or a likelihood. For a different question, what observations the model can generate before
seeing the data, use [prior predictive simulation](Predictions.md#predict-means-and-simulate-outcomes).

[quickstart-csharp]: samples/QuickStart/QuickStart.cs
[slope-test]: ../docs/bayesian-diagnosis/README.md#do-the-ranges-hold-for-the-slopes-of-a-regression
