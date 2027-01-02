# Choose a likelihood

A likelihood says how probable the data are for given values of the parameters. Choose a distribution that can give the
values you observed. The examples need `using Axiotypic.Statistics.Bayesian;` and
`using Axiotypic.Statistics.Modeling;`. If none of these distributions fits, [write your own](Custom-models.md).

| Data | Section |
| --- | --- |
| Measurements, shares and other real numbers | [Fit continuous data](#fit-continuous-data) |
| Several related measurements in each row | [Fit several measurements together](#fit-several-measurements-together) |
| Successes in a known number of trials | [Logistic regression](#compile-logistic-regression), [any probability](#fit-counts-with-any-probability), or [a beta-binomial](#fit-counts-that-vary-more-than-a-binomial) if the counts vary more |
| Counts without a known limit | [Poisson regression](#compile-poisson-regression), [any rate](#fit-counts-with-any-rate), or [a negative binomial](#fit-counts-that-vary-more-than-a-poisson) if the counts vary more. [Define your own](Custom-models.md#define-a-distribution-of-counts) if, for example, some zeros have a separate cause |
| Counts in several categories | [Divide a total among categories](#divide-a-total-among-categories) or [group answers with the same predictors](#group-answers-with-the-same-predictors) |
| Answers with no order, such as home, school and clinic | [Fit answers with no order](#fit-answers-with-no-order) |
| Answers in order, such as never, sometimes and often | [Fit ordered answers](#fit-ordered-answers) |
| Measurements subject to limits | [Fit censored and truncated values](#fit-censored-and-truncated-values) |
| Counts reported as ranges | [Fit counts reported as ranges](#fit-counts-reported-as-ranges) |

## Fit continuous data

`Observe` takes the same distributions as `Parameter`. Use `Beta` for shares and rates, `LogNormal` for positive amounts
such as costs, and `HalfNormal` for sizes without a sign, such as absolute errors. `Outcome` declares new rows.

A **sampling distribution** assigns probability mass or density to possible observations for fixed parameters.
Fix the observations and the same formula gives the **likelihood** as a function of the parameters. At each posterior
draw, `LogLikelihood` evaluates the log likelihood of one named response by observation unit, including constants.

In the [globe example](src/Axiotypic.Statistics.Bayesian/README.md#predict-the-next-nine-tosses), the likelihood at p =
1/2 is 84/512. The sampler works with log odds. A compiled model's `Evaluate` returns the log target in those
coordinates, including priors, observation terms, any custom factors and the log Jacobians of parameter transformations.
For a proper posterior this is its log density up to an additive constant. At log odds zero the uniform prior has
density 1 and the Jacobian p(1 − p) is 1/4, so `Evaluate` returns log(84/2048).

```csharp
var clicks = new Model();
var center = clicks.Parameter("center", new Beta(2, 2));
var strength = clicks.Parameter("strength", new LogNormal(2, 1));
var shares = Beta.FromMeanAndConcentration(center, strength);
clicks.Observe("share", shares, [0.12, 0.31, 0.22, 0.18]);
clicks.Outcome("next", shares, count: 2);
```

```fsharp
let clicks =
    bayes {
        let! center = parameter "center" (Beta(2., 2.))
        let! strength = parameter "strength" (LogNormal(2., 1.))
        let shares = Beta.FromMeanAndConcentration(center, strength)
        do! observeValues "share" shares [| 0.12; 0.31; 0.22; 0.18 |]
    }
    |> build
```

Each value must be one that the distribution can give. Any other value throws `ArgumentException`, and the model does not
change. The message gives the index of a finite value.

| Distribution | Accepts | At the limits |
| --- | --- | --- |
| `Normal` | Any finite value | |
| `StudentT` | Any finite value | |
| `HalfStudentT` | 0 or more | At 0 the density is twice that of the centered Student t |
| `Gamma` | More than 0 | The density at 0 depends on the shape |
| `InverseGamma` | More than 0 | At 0 the density is 0, so no parameters could explain the value |
| `Exponential` | 0 or more | At 0 the density equals the rate |
| `Weibull` | More than 0 | The shape determines whether the event rate rises, falls or stays constant |
| `HalfNormal` | 0 or more | At 0 the density is √(2/π)/s for a scale s |
| `LogNormal` | More than 0 | At 0 the density is 0, so no parameters could explain the value |
| `Beta` | More than 0 and less than 1 | At 0 the density is 0 if α > 1, β if α = 1, and infinite if α < 1. At 1 the shapes swap |
| `Uniform(a, b)` | From a to b, inclusive | Each observation contributes −log(b − a), including either endpoint |

- **Shares of exactly 0 or 1.** These are often counts, such as 0 clicks from 40 views. Fit the counts with
  [a binomial](#fit-counts-with-any-probability) or [a beta-binomial](#fit-counts-that-vary-more-than-a-binomial). A
  value that was rounded to 0 is a different problem. Moving it to a small number such as 0.001 can change the fit, so
  try more than one number.
- Each log density includes every constant, and is a density of the value itself, not of its logarithm or log odds. You
  can therefore [compare](Model-comparison.md#compare-predictive-accuracy) different distributions of the same values,
  such as a `Normal` and a `LogNormal`.
- Each input has one value for all rows or one per row. If an expression gives a scale or a shape that is not positive,
  a fit rejects the position. An update, `PredictExpectedResponse` and `Simulate` throw `ArithmeticException` even if
  only one draw has such a value. For a beta value p, `1 - p` [can round to 0](Priors.md#use-log-normal-and-beta-priors).
- `PredictExpectedResponse` returns the mean of each row. The log-normal mean exp(μ + σ²/2) can overflow for large
  μ or σ, such as a σ above 37.7 with a μ of 0. One such draw stops the whole call with `ArithmeticException`. A wide
  prior on σ, such as `LogNormal(0, 1)`, often gives one among a few thousand prior draws. Use a narrower prior, or
  `Simulate`, which fails only if a simulated value overflows.
- A simulated beta value can round to exactly 0 or 1, and a simulated log-normal value to 0. `Observe` refuses these.

## Fit several measurements together

Each row below holds two measurements of one person. People are independent given the parameters. The two
measurements can vary together. Give each column a mean and a standard deviation, and estimate the correlation with
an LKJ prior. A shape of 2 gives more weight to correlations near zero than to those near 1 or −1.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;

var model = new Model();
var columns = new Dimension("measurement", 2);
var mean = model.Parameter("mean", new Normal(0, 2), columns);
var sd = model.Parameter("sd", new HalfNormal(1), columns);
var r = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2));
var pair = new MultivariateNormal(mean, r, sd);
var data = new ReadOnlyTensorSpan<double>([0.2, 1.1, -0.4, double.NaN, 0.7, 0.3], [3, 2]);
model.Observe("pair", pair, data);
model.Outcome("next", pair, count: 1);
var fit = model.Sample(new NutsOptions(12));
var loo = model.LogLikelihood(fit, "pair").Loo();
var simulated = model.Simulate(fit, 13)["pair"].ChainValues(0);
```

The mean can also be a single value or a vector with one entry per cell in row order. A single standard deviation
applies to every column. The model copies the matrix. Use `double.NaN` for a missing value. The second person here
contributes the density of the first measurement alone. A row with no measurements contributes zero on the log scale.
`Loo` leaves out one person at a time. To leave out several people together, pass one key per row to `ByGroup`.

`Simulate` draws a fresh pair for each person, including the second. It does not fill gaps conditional on the observed
values. Both `Simulate` and `PredictExpectedResponse` list the measurements in row order. For example,
`simulated[0, 3]` is the second measurement of the second person at the first draw. The prediction summary labels
that measurement `pair[1, 1]`. The first index gives the row and the second gives the column. Both start at zero.

For a factor model, give one row of loadings per measurement and a separate residual variance for each. Here the
first and third measurements each depend on one factor. The middle measurement depends on both.

```csharp
var factors = new Model();
var phi = factors.CorrelationMatrix("phi", 2, CorrelationPrior.Lkj(2));
var a = factors.Parameter("a", new Normal(0, 1));
var b = factors.Parameter("b", new Normal(0, 1));
var v = factors.Parameter("v", new HalfNormal(1), new Dimension("measurement", 3));
var response = MultivariateNormal.FromFactors(0, [[1, 0], [a, b], [0, 1]], v, phi);
factors.Observe("scores", response, new ReadOnlyTensorSpan<double>([0.5, 1.1, 0.3, -1, 0.2, 0.7], [2, 3]));
```

For loadings B and factor correlations R, the covariance is B R Bᵀ plus the residual variances on the diagonal. Omit
the last argument for independent factors. A fit rejects a position if the full covariance or a measured part fails
the Cholesky factorization. This can happen through rounding when two columns are nearly perfectly correlated.

## Compile logistic regression

This example and the next use `design` from the [Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression).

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

The graph uses the log mean directly in the log mass and includes the log factorial. The mean is the expected count over
the supplied exposure. A non-finite exponential rejects the position during evaluation. For a rate of another form, such
as a background plus a slope times x, see [Fit counts with any rate](#fit-counts-with-any-rate).

## Choose the inputs of a regression

`Observe` and `Outcome` take the optional inputs of a regression as named arguments. The specification decides which ones
you need. It is an error to leave out a required input, or to pass one that the specification does not use.

| Input | In `Observe` | In `Outcome` |
| --- | --- | --- |
| `offset` | Not an argument. The specification has the offsets of the training rows. | Required if training used an offset, and then of the same kind |
| `trials` | Not an argument. The response has the trials of the training rows. | Required for a binomial response only |
| `standardDeviation` | Required for a Gaussian response only | Required for a Gaussian response only |
| `additionalPredictor` | Optional for any response | Optional for any response |
| `varying` | Required if the specification has varying blocks | Required if it has them. Map each effect to the new rows with `ForRows`. |

Name the arguments, and leave out the rest. That is the shortest call when you write the values in place.

To build the values elsewhere, pass them through a method or use them again, put them in an object.
`ObserveWithOptions` takes a `RegressionObservationOptions`, and `OutcomeWithOptions` takes a `RegressionOutcomeOptions`.
The settings have the names of the arguments, and the likelihood and predictions are the same. This example predicts
two clinics with different numbers of trials, and uses `design` from above.

```csharp
var visits = new RegressionSpec(design, Response.Binomial([3, 5, 6], 10), Link.Logit);
var clinics = new Model();
var slopes = clinics.Coefficients("beta", design.Schema, new Normal(0, 2));
var clinicShift = clinics.Parameter("shift", new Normal(0, 0.5));
clinics.ObserveWithOptions("visits", visits, slopes, new() { AdditionalPredictor = clinicShift });

var small = new RegressionOutcomeOptions { Trials = [5, 5, 5], AdditionalPredictor = clinicShift };
clinics.OutcomeWithOptions("small", visits, design, slopes, small);
clinics.OutcomeWithOptions("large", visits, design, slopes, small with { Trials = [50, 50, 50] });
```

```fsharp
let visits = RegressionSpec(design, Response.Binomial(ReadOnlySpan [| 3; 5; 6 |], 10), Link.Logit)
let clinics = Model()
let slopes = clinics.Coefficients("beta", design.Schema, Normal(0., 2.))
let clinicShift = clinics.Parameter("shift", Normal(0., 0.5))
clinics.ObserveWithOptions("visits", visits, slopes, RegressionObservationOptions(AdditionalPredictor = clinicShift))

let options trials = RegressionOutcomeOptions(Trials = trials, AdditionalPredictor = clinicShift)
clinics.OutcomeWithOptions("small", visits, design, slopes, options [| 5; 5; 5 |])
clinics.OutcomeWithOptions("large", visits, design, slopes, options [| 50; 50; 50 |])
```

- **Copies.** The options copy `Trials` and `Varying` when you set them, so a later change to your array has no effect.
  Write `[.. span]` to set `Trials` from a span. The expressions, the offset and the group effects cannot change.
- **Errors.** Each call checks every input before it changes the model. An error names the argument, such as `trials`, or
  the setting, such as `options.Trials`.
- **Separate names.** The methods with options are not overloads of `Observe` and `Outcome`. An overload would take over
  calls that pass `null` or `default` for the first optional argument, such as `model.Observe("y", spec, beta, null)`.
- **Updates.** [`BeginUpdate`](Updates.md#add-a-new-group) has all four methods, but none of them takes group effects,
  because a group effect belongs to the model that declared it. Its methods with options take a
  `RegressionUpdateObservationOptions` or a `RegressionUpdateOutcomeOptions`. These types have no `Varying`, so the
  compiler refuses a group effect.
- **Group effects in an update.** Use a specification without varying blocks, and pass the group effects as the
  additional predictor. Read the fitted deviations of each varying column with `Fitted`, and look up the group of each
  row with `Functions.ByRow(groups, deviations)`. That is the whole effect of a varying intercept. Multiply a varying
  slope by its column of the design of the varying block for the new rows, with `Functions.DesignColumn`. Then add the
  results. The [prediction from saved draws](Saved-draws.md) does this for an intercept and a slope.
- **New groups.** [`OutcomeWithNewGroups`](Groups.md#predict-for-previously-unseen-groups) takes one mapping per varying
  block in place of `varying`, and no additional predictor. It has no version with options.
- **F# steps.** In a `bayes` expression, `observeWith` and `outcome` take F# records with the same fields. They call the
  methods with options.

## Fit counts with any probability

A [regression specification](#compile-logistic-regression) computes the probability of success from a design matrix. If
your probability has another form, pass it to `Binomial` as an expression. If you have its log odds, ln(p/(1 − p)), pass
`Functions.Logistic` of them.

In this example a test finds a share of the affected people, called its sensitivity, and gives a false alarm for 5% of
the others. The second set of counts has the log odds that a treatment works at each of three doses.

```csharp
var screening = new Model();
var prevalence = screening.Parameter("prevalence", new Beta(2, 8));
var sensitivity = screening.Parameter("sensitivity", new Beta(18, 2));
var positive = prevalence * sensitivity + (1 - prevalence) * 0.05;
screening.Observe("positives", new Binomial(positive), Response.Binomial([12, 9], [80, 60]));
screening.Outcome("next", new Binomial(positive), trials: [100]);

var middle = screening.Parameter("middle", new Normal(2, 1));
var slope = screening.Parameter("slope", new LogNormal(0, 0.5));
var logit = slope * ([1, 2, 3] - middle);
screening.Observe("cured", new Binomial(Functions.Logistic(logit)), Response.Binomial([2, 5, 9], 10));
```

```fsharp
let screening =
    bayes {
        let! prevalence = parameter "prevalence" (Beta(2., 8.))
        let! sensitivity = parameter "sensitivity" (Beta(18., 2.))
        let falseAlarms = (1. - prevalence) * 0.05
        let positive = prevalence * sensitivity + falseAlarms
        let tests = Response.Binomial(ReadOnlySpan<int>([| 12; 9 |]), ReadOnlySpan<int>([| 80; 60 |]))
        do! observeSuccesses "positives" (Binomial positive) tests

        let! middle = parameter "middle" (Normal(2., 1.))
        let! slope = parameter "slope" (LogNormal(0., 0.5))
        let logit = slope * ([| 1.; 2.; 3. |] - middle)
        let cured = Response.Binomial(ReadOnlySpan<int>([| 2; 5; 9 |]), 10)
        do! observeSuccesses "cured" (Binomial(Functions.Logistic logit)) cured
    }
    |> build
```

- **Prefer the log odds.** Every finite value gives a probability between 0 and 1, so no position is left out. It also
  stays accurate near both limits. A `double` near 1 has a spacing of about 1e-16, so 1 − p loses digits as p approaches
  1, and p rounds to 1 where the log odds are above about 36.7. Log odds of 40 still give the log probability of a
  failure.
- `Binomial` calculates with the log odds if the expression is a beta value `p`, `Functions.Logistic(x)`,
  `spec.PredictMean(beta)` of a logistic regression, `1 - p` of any of these, or a lookup of their rows.
  `PredictExpectedResponse` and `Simulate` then use them too.
- `Binomial` calculates with x if the expression is a [normal probability](Custom-models.md#use-a-normal-probability)
  `Functions.Phi(x)`, `1 - Functions.Phi(x)` or a lookup of their rows. The log probability then stays finite where the
  probability rounds to 0 or 1.
- For the complementary log-log link, pass `Functions.InverseCloglog(x)`. The likelihood uses x even through a
  complement or a lookup. The log probability of failure is −exp(x), which overflows above about 710.
- Further arithmetic can lose this precision. For example, `new Binomial(0.9 * Functions.Logistic(x))` uses
  the rounded probability.
- If the expression is `Functions.Exp(x)` or a lookup of its rows, `Binomial` uses x as the log probability of a
  success. A probability too small for a `double` then still has a finite log. Write a product of small probabilities as
  the exponential of a sum of logs to get the same.
- A probability of exactly 0 is possible only without successes, and one of exactly 1 only without failures. The log
  probability is then 0. Otherwise it is minus infinity. A fit rejects such a position, and an update gives the draw a
  weight of zero.
- If the expression gives a value below 0 or above 1, there is no such probability. A fit rejects the position, so the
  posterior is limited to the parameters that give a probability. The rejected steps count as divergences. An update,
  `PredictExpectedResponse` and `Simulate` throw `ArithmeticException`. A constant outside the range throws
  `ArgumentOutOfRangeException` before the name is reserved.
- A sum that should be exactly 1 can round to a slightly larger value, which is also rejected. Use the log odds, or
  rewrite the expression, if your data favor probabilities that close to 1.
- The probability has one value for all rows or one per row. A missing count is an error.
- **Rows without trials.** A row can have 0 successes in 0 trials, such as a clinic that nobody visited in a week. Its
  log probability is exactly 0, so it changes neither the density nor the gradient. Its probability must still be
  between 0 and 1. This also holds for `BetaBinomial`, a logistic regression and the `trials` of `Outcome`, where the
  simulated count is 0.
- The density, simulated counts and [leave-one-out scores](Model-comparison.md#compare-predictive-accuracy) are those of
  the binomial regression with the same log odds.

## Fit counts with any rate

Some counts have no known upper limit, such as the calls in an hour. A
[regression specification](#compile-poisson-regression) computes the logarithm of their expected number from a design
matrix. If your expected number has another form, pass it to `Poisson` as an expression. If you have its logarithm, pass
`Functions.Exp` of it.

In this example a detector counts a constant background and a signal that grows with the strength of a source. The second
set of counts has the logarithm of the expected number of faults in each of three weeks. The first week had two machines
and the others had four.

```csharp
var detector = new Model();
var background = detector.Parameter("background", new HalfNormal(5));
var gain = detector.Parameter("gain", new HalfNormal(5));
var expectedEvents = background + gain * [0, 1, 2, 4];
detector.Observe("events", new Poisson(expectedEvents), Response.Poisson([2, 5, 7, 14]));
detector.Outcome("next", new Poisson(background + gain * 3), count: 1);

var start = detector.Parameter("start", new Normal(0, 1));
var decline = detector.Parameter("decline", new HalfNormal(1));
double[] machines = [Math.Log(2), Math.Log(4), Math.Log(4)];
var logFaults = start - decline * [0, 1, 2] + machines;
detector.Observe("faults", new Poisson(Functions.Exp(logFaults)), Response.Poisson([4, 5, 2]));
```

```fsharp
let detector =
    bayes {
        let! background = parameter "background" (HalfNormal 5.)
        let! gain = parameter "gain" (HalfNormal 5.)
        let expectedEvents = background + gain * [| 0.; 1.; 2.; 4. |]
        let events = Response.Poisson(ReadOnlySpan<int>([| 2; 5; 7; 14 |]))
        do! observeCounts "events" (Poisson expectedEvents) events

        let! start = parameter "start" (Normal(0., 1.))
        let! decline = parameter "decline" (HalfNormal 1.)
        let machines = [| log 2.; log 4.; log 4. |]
        let logFaults = start - decline * [| 0.; 1.; 2. |] + machines
        let faults = Response.Poisson(ReadOnlySpan<int>([| 4; 5; 2 |]))
        do! observeCounts "faults" (Poisson(Functions.Exp logFaults)) faults
    }
    |> build
```

- The rate is the expected count of a row. If the rows cover different times, areas or numbers of machines, multiply the
  rate by that exposure, or add the logarithm of the exposure to the logarithm of the rate.
- **Prefer the logarithm.** The likelihood tells rates apart even when they round to zero. If the log rate exceeds
  about 709.78, the exponential overflows. A fit then rejects the position, and an update gives the draw a weight of zero.
- `Poisson` calculates with the logarithm for a half-normal, log-normal or beta value, `Functions.Exp(x)` or
  `spec.PredictMean(beta)` of a Poisson regression. It also does so for `Functions.Logistic(x)`, `Functions.Phi(x)`,
  `Functions.InverseCloglog(x)` and their complements. All these forms work through a lookup of their rows.
- This works only if nothing else happens to the rate. `new Poisson(2 * Functions.Exp(x))` calculates with the rounded
  rate. The gradient then needs the count divided by the rate. If that overflows, a fit rejects the position even though
  the rate fits in a `double`. For a very small exposure, such as 1e-300, add its logarithm inside `Functions.Exp`.
- A rate of exactly 0 is possible only if the count is 0, as in a row without exposure. The log probability is then 0.
  Otherwise it is minus infinity. A fit rejects such a position, and an update gives the draw a weight of zero.
- If the expression gives a value below 0, there is no such rate. A fit rejects the position, so the posterior is limited
  to the parameters that give a rate. The rejected steps count as divergences. To avoid them, give each part of a sum a
  prior on positive values, as the background and the gain have here. An update, `PredictExpectedResponse` and
  `Simulate` throw `ArithmeticException`. A negative constant throws `ArgumentOutOfRangeException` before the name
  is reserved.
- The rate or its logarithm has one value for all rows or one per row. A missing count is an error.
- The variance of a count is its rate. Real counts often vary more, so compare
  [simulated counts](Predictions.md#predict-means-and-simulate-outcomes) with yours.
- `PredictExpectedResponse` returns the rate. `Simulate` throws `OverflowException` for a rate above 2,147,483,647.
- The density, simulated counts and [leave-one-out scores](Model-comparison.md#compare-predictive-accuracy) are those of
  the Poisson regression with the same logarithm.

`Poisson`, `NegativeBinomial` and [`CustomCountDistribution`](Custom-models.md#define-a-distribution-of-counts) derive
from `CountDistribution` and take a `PoissonResponse` for exact counts. The first two also accept [counts
reported as ranges](#fit-counts-reported-as-ranges). `Binomial` and `BetaBinomial` derive from `SuccessDistribution` and
take a `BinomialResponse`, which holds the number of trials of each row. A distribution with the other kind of data does
not compile.

## Fit counts that vary more than a binomial

A binomial model gives every row with the same predictors the same probability. Real counts often vary more. A
beta-binomial model gives each row its own probability from a beta distribution, and then removes that probability from
the model by integration. No parameter per row is needed.

```csharp
var tests = Response.Binomial([1, 9, 5, 2, 8, 10, 0, 6], 10);
var overdispersed = new Model();
var rate = overdispersed.Parameter("rate", Beta.FromMeanAndConcentration(0.25, 8));
var size = overdispersed.Parameter("size", new LogNormal(1, 1));
var passes = BetaBinomial.FromMeanAndConcentration(rate, size);
overdispersed.Observe("passes", passes, tests);
overdispersed.Outcome("next", passes, trials: [20]);
```

For n trials the mean count is nα/(α + β). With p = α/(α + β), the variance is
n p (1 − p)(α + β + n)/(α + β + 1). As α + β grows, the counts approach a binomial distribution. With one trial per
row the two models are the same, so the data cannot tell you α + β.

- α and β have the same meaning and the same checks as in `Beta`. Each has one value for all rows or one per row.
- The log probability includes every constant. It stays accurate for up to 2,147,483,647 trials and for large shapes,
  where a difference of `Functions.LogGamma` values would not.
- `Observe` takes a `BinomialResponse` from Modeling, so a binomial regression can use the same counts. A missing count
  is an error.
- `PredictExpectedResponse` returns nα/(α + β). `Simulate` draws a probability for each row and then a count.
- `BetaBinomial.FromMeanAndConcentration(0.25, 8)` gives `new BetaBinomial(2, 6)`. In 10 trials the mean count is 2.5
  and the variance is 3.75. Each input can be common to all rows or have one value per row.
- To use a design matrix, pass `BetaBinomial.FromMeanAndConcentration(spec.PredictMean(beta), size)`. With a logit
  link this keeps the [log odds](Priors.md#use-log-normal-and-beta-priors) even where the probability rounds to 0 or 1.
- Use [leave-one-out scores](Model-comparison.md#compare-predictive-accuracy) to compare this model with a binomial model.

## Fit counts that vary more than a Poisson

For a Poisson count, the variance equals the mean. `NegativeBinomial(mean, precision)` lets the variance exceed it.
With mean μ and positive precision r, the variance is **μ + μ² / r**. For example, a mean of 3 and a precision of 2
give a variance of 7.5. Larger precisions bring the variance closer to 3. PyMC calls the precision `alpha` and R calls
it `size`. See [the table of names](Priors.md#choose-a-rate-or-a-scale).

```csharp
var counts = Response.Poisson([3, 0, 10, 0, 5, 1, 2, 6]);
var visits = new Model();
var mean = visits.Parameter("mean", new Gamma(shape: 2, rate: 1));
var precision = visits.Parameter("precision", new Exponential(rate: 0.5));
visits.Observe("events", new NegativeBinomial(mean: mean, precision: precision), counts);
```

```fsharp
let counts = Response.Poisson(ReadOnlySpan<int>([| 3; 0; 10; 0; 5; 1; 2; 6 |]))
let visits =
    bayes {
        let! mean = parameter "mean" (Gamma(shape = 2., rate = 1.))
        let! precision = parameter "precision" (Exponential(rate = 0.5))
        do! observeCounts "events" (NegativeBinomial(mean = mean, precision = precision)) counts
    }
    |> build
```

`Response.Poisson` holds the counts. Use the same rows with `Poisson(mean)` in a second model to
[compare their leave-one-out scores](Model-comparison.md#compare-predictive-accuracy). A mean of zero allows only zero
events. If you have the log mean, pass `Functions.Exp` of it. The likelihood keeps the logarithm even if the mean rounds
to zero. As with `Poisson`, the likelihood and predictions use the log odds in `1 - Functions.Logistic(x)`, even
through a lookup. For example, at `x = 40` the predicted mean is about 4.25e-18, where direct subtraction gives zero.

Simulation first draws a gamma rate, then a Poisson count. If the mean, sampled rate or count exceeds `int.MaxValue`,
simulation throws `OverflowException`.

A normal effect on the log mean of each row also lets the variance exceed the mean. It gives each row an estimate of its
own. The [CatchRates sample](samples/CatchRates/README.md#three-laws-for-the-counts) fits both laws and shows where they
differ.

## Divide a total among categories

When all rows share one set of probabilities, use `Multinomial`. For example, suppose a child knows 10 words in sign
alone, 20 in speech alone and 30 in both. Count each word once. A [Dirichlet prior](Priors.md#estimate-proportions-that-sum-to-one)
lets us estimate the three shares and predict counts for another 20 words.

```csharp
var model = new Model();
var mode = new Dimension("mode", ["sign", "speech", "both"]);
var p = model.Proportions("p", new Dirichlet(2, 3, 4), mode);
var counts = Response.Multinomial([[10, 20, 30]]);
model.Observe("words", new Multinomial(p), counts);
model.Outcome("next", new Multinomial(p), [20]);
```

```fsharp
let mode = Dimension("mode", [| "sign"; "speech"; "both" |])
let counts = Response.Multinomial(ReadOnlySpan<int array>([| [| 10; 20; 30 |] |]))
let model =
    bayes {
        let prior = dirichlet (Array.map Expr.FromDouble [| 2.; 3.; 4. |])
        let! p = proportions "p" mode prior
        do! observeMultinomial "words" (Multinomial p) counts
        do! outcomeMultinomial "next" (Multinomial p) [| 20 |]
    }
    |> build
```

The posterior adds the counts to the shapes. Its means are 12/69, 23/69 and 34/69. At each draw, the expected count
for sign alone is 20 times the first share. A simulation draws whole counts that add up to 20. Each observed row has
one joint log probability, including the number of ways to arrange the counts. A row with no trials adds zero.

Use `DirichletMultinomial` if each child draws a fresh set of proportions and you only need the counts. It averages
over those proportions. The rows below give one child's counts each, in the same category order.

```csharp
var words = new Model();
var counts = Response.Multinomial([[3, 4, 3], [7, 0, 0], [0, 0, 0], [1, 7, 2]]);
var size = words.Parameter("size", new LogNormal(1, 0.5));
var law = new DirichletMultinomial(0.3 * size, 0.4 * size, 0.3 * size);
words.Observe("words", law, counts);
words.Outcome("next", law, trials: [20]);
```

```fsharp
let rows = [| [| 3; 4; 3 |]; [| 7; 0; 0 |]; [| 0; 0; 0 |]; [| 1; 7; 2 |] |]
let counts = Response.Multinomial(ReadOnlySpan<int array>(rows))
let words =
    bayes {
        let! size = parameter "size" (LogNormal(1., 0.5))
        let law = dirichletMultinomial [| 0.3 * size; 0.4 * size; 0.3 * size |]
        do! observeCategories "words" law counts
        do! outcomeCategories "next" law [| 20 |]
    }
    |> build
```

Give each category a positive shape. The shapes sum to the concentration, here `size`. To set the mean proportions,
choose positive values that sum to one and multiply each by the concentration. With 20 words the expected counts are
6, 8 and 6. A smaller concentration lets the proportions vary more. Each shape can be common to all rows or have one
value per row. The sum must be finite. With two categories, the first count follows a `BetaBinomial` with those shapes.

- `LogLikelihood` gives one log probability per row.
  [Leave-one-out scoring](Model-comparison.md#compare-predictive-accuracy) holds out all the counts of one child
  together. A row with no trials has log probability and score 0. It still needs valid shapes.
- `PredictExpectedResponse` and `Simulate` return the cells in row order. For example,
  `words.Simulate(fit, 4)["words"].ToArray(5)` gives draws of the second child's count in both languages. A summary labels
  that cell `words[1, 2]`, with the row and then the category. Both start at 0. The dimension of the result is `cell`,
  because each observation has several.
- After each simulated category, the next one uses the trials left by that draw. The counts always add up to the row
  total, even if all the observed words fell in one category.

### Estimate a set of proportions for each child

If a child has several visits, use `ProportionsBy` to share the child's proportions across visits. Give the grouping
one key per row. Here B has two visits, A has one and C has none. The prior supplies C's shares. Use `Map` to put
known children in a different order for prediction.

```csharp
var model = new Model();
var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["A", "B", "C"]);
var mode = new Dimension("mode", ["sign", "speech", "both"]);
var p = model.ProportionsBy("p", new Dirichlet(2, 3, 4), groups, mode);
var counts = Response.Multinomial([[1, 0, 2], [2, 2, 1], [3, 1, 0]]);
model.Observe("words", new Multinomial(p, groups), counts);
model.Outcome("next", new Multinomial(p, groups.Map(["C", "B"])), [0, 5]);
```

```fsharp
let groups = GroupIndex.Create(Series.Create([| "B"; "A"; "B" |], name = "child"), [| "A"; "B"; "C" |])
let mode = Dimension("mode", [| "sign"; "speech"; "both" |])
let rows = [| [| 1; 0; 2 |]; [| 2; 2; 1 |]; [| 3; 1; 0 |] |]
let counts = Response.Multinomial(ReadOnlySpan<int array>(rows))
let model =
    bayes {
        let prior = dirichlet (Array.map Expr.FromDouble [| 2.; 3.; 4. |])
        let! p = proportionsBy "p" groups mode prior
        do! observeMultinomial "words" (Multinomial(p, groups)) counts
        let future = groups.Map(ReadOnlySpan<string>([| "C"; "B" |]))
        do! outcomeMultinomial "next" (Multinomial(p, future)) [| 0; 5 |]
    }
    |> build
```

`Series` comes from `Axiotypic.DataFrames`. Each shape can be a single value or one per child. The summary lists
all three shares for A, starting with `p[A, sign]`, then the shares for B and C. In a calculation, `p[0]` gives
the first share of each child in that order. Use `p[0][groups]` for the share at each visit. For its logarithm,
`Functions.Log(p[0])[groups]` and `Functions.Log(p[0][groups])` give the same values.

If a group or category name contains a comma or a double quote, the summary puts that name in double quotes and
doubles each quote inside it. This keeps `p["A, B", C]` distinct from `p[A, "B, C"]`.

## Fit answers with no order

Suppose each person chooses where to meet. The choices are home, school and clinic. None ranks above another.
We want to know how the distance from town, measured in miles above or below the average, affects that choice.

Put the reference answer first. Here it is home. Give `Categorical` one predictor per remaining label, in the same
order. The first predictor is the log of the probability of school divided by the probability of home. The second
compares clinic with home. Each can be a single value or a value per row. Here both are zero at the average distance,
so all three places are equally likely there. Add a separate intercept to each predictor to relax that assumption.

```csharp
string[] labels = ["home", "school", "clinic"];
string[] answers = ["home", "school", "clinic", "school", "home", "school", "home", "school"];
double[] distance = [-2, -1, 0, 1, 2, -1, 0, 1];
var model = new Model();
var school = model.Parameter("school", new Normal(0, 1));
var clinic = model.Parameter("clinic", new Normal(0, 1));
model.Observe("place", new Categorical(school * distance, clinic * distance), new UnorderedAnswers(labels, answers));
model.Outcome("next", new Categorical(school, clinic), labels, count: 1);
var fit = model.Sample(new NutsOptions(1691));
var chance = model.PredictExpectedResponse(fit)["next"];
var simulated = model.Simulate(fit, 1692)["next"];
var loo = model.LogLikelihood(fit, "place").Loo();
```

```fsharp
open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let labels = [| "home"; "school"; "clinic" |]
let rows = [| "home"; "school"; "clinic"; "school"; "home"; "school"; "home"; "school" |]
let answers = UnorderedAnswers(labels, ReadOnlySpan<string> rows)
let distance = [| -2.; -1.; 0.; 1.; 2.; -1.; 0.; 1. |]
let model =
    bayes {
        let! school = parameter "school" (Normal(0., 1.))
        let! clinic = parameter "clinic" (Normal(0., 1.))
        let law = categorical [| school * distance; clinic * distance |]
        do! observeAnswers "place" law answers
        do! outcomeAnswers "next" (categorical [| school; clinic |]) labels 1
    }
    |> build

let fit = model.Sample(NutsOptions 1691UL)
let chance = model.PredictExpectedResponse(fit)["next"]
let simulated = model.Simulate(fit, 1692UL)["next"]
let loo = model.LogLikelihood(fit, "place").Loo()
```

The next person lives one mile farther from town than average. At each draw, `chance` gives the three probabilities.
Its summary names them `next[0, home]`, `next[0, school]` and `next[0, clinic]`. The simulated value is a position.
For example, 1 means school. List every possible answer, even if nobody chose it. An unknown label is an error.

For predictors a and b, the weights are 1, exp(a) and exp(b). Divide each by their sum to get the probabilities.
The fit works with log probabilities, so it can score a very unlikely answer even if its probability rounds to zero.
With labels "no" and "yes" the one predictor gives the log odds of "yes", as in logistic regression.

**Changing the reference.** Put school first and use predictors −a for home and b − a for clinic. Each probability
stays the same. The priors need the same change. For example, if the two original slopes are independent with
variance 1, the slope for clinic against school has variance 2 and shares a term with the slope for home against
school. Fitting independent priors of variance 1 again changes the model. This API uses reference coding. A symmetric
model would instead give every answer a coefficient and constrain the coefficients to sum to zero.

`loo` scores one held-out answer at a time. To rebuild a fit with row predictors, pass the training and held-out
`Categorical` distributions to `Prepare`. Keep their predictors in the original label order. The split uses the
original labels, even if a training fold omits one answer. Keep that order yourself when you rebuild a model from
saved parameter draws. The coefficients alone cannot tell you which label each predictor describes.

### Group answers with the same predictors

Suppose everyone in a row has the same predictors and chooses independently. You can record how many people chose
each place. Keep the columns in label order. Here the two rows give the counts for people one mile nearer and one
mile farther from town than average.

```csharp
var counts = Response.Multinomial([[3, 2, 1], [1, 4, 0]]);
var grouped = new Model();
var a = grouped.Parameter("school", new Normal(0, 1));
var b = grouped.Parameter("clinic", new Normal(0, 1));
double[] miles = [-1, 1];
grouped.Observe("place", new Categorical(a * miles, b * miles), labels, counts);
grouped.Outcome("next", new Categorical(a, b), labels, trials: [10]);
var draws = grouped.Sample(new NutsOptions(1691));
var expected = grouped.PredictExpectedResponse(draws)["next"];
var totals = grouped.Simulate(draws, 1692)["next"];
```

```fsharp
open Axiotypic.Statistics.Modeling

let rows = [| [| 3; 2; 1 |]; [| 1; 4; 0 |] |]
let counts = Response.Multinomial(ReadOnlySpan<int array> rows)
let miles = [| -1.; 1. |]
let grouped =
    bayes {
        let! a = parameter "school" (Normal(0., 1.))
        let! b = parameter "clinic" (Normal(0., 1.))
        do! observeAnswerCounts "place" (categorical [| a * miles; b * miles |]) labels counts
        do! outcomeAnswerCounts "next" (categorical [| a; b |]) labels [| 10 |]
    }
    |> build

let draws = grouped.Sample(NutsOptions 1691UL)
let expected = grouped.PredictExpectedResponse(draws)["next"]
let totals = grouped.Simulate(draws, 1692UL)["next"]
```

The expected counts are ten times the probabilities. Each simulated row contains whole counts that sum to ten.
For probabilities, declare a separate outcome with `count: 1` in C# or `outcomeAnswers` in F#. A row with zero
trials contributes zero to the log likelihood.

The first row can arise in 6! / (3! 2! 1!) = 60 orders. Its log probability includes log(60). This constant leaves
the fitted probabilities and slopes unchanged. The unit of prediction does change. Leave-one-out scoring omits all
six people together. Use individual answers for a score per person, for refits or for cross-validation.

## Fit ordered answers

Ten shift workers say how often they felt tired: never, sometimes or often. Five of them work a new rota. The answers
have an order, but they are not counts. Nothing says that the step from never to sometimes is as large as the step from
sometimes to often.

`OrderedLogistic` keeps the order and makes no claim about the steps. It cuts the number line at increasing
**thresholds**, one between each pair of neighboring answers. Each row has a **predictor**, a number that says where on
the line the row lies. The probability of an answer at or below a level is

```text
Logistic(threshold - predictor)
```

A larger predictor therefore makes a higher answer more likely.

```csharp
string[] labels = ["never", "sometimes", "often"];
var tired = new OrderedAnswers(labels,
    ["often", "sometimes", "often", "often", "sometimes", "sometimes", "never", "sometimes", "often", "never"]);
double[] newRota = [0, 0, 0, 0, 0, 1, 1, 1, 1, 1];

var rota = new Model();
var change = rota.Parameter("change", new Normal(0, 1));
var cuts = rota.Thresholds("cuts", labels, first: new Normal(-1, 1.5), gaps: new HalfNormal(2));
rota.Observe("tired", new OrderedLogistic(change * newRota, cuts), tired);
rota.Outcome("next", new OrderedLogistic(change * [0, 1], cuts), count: 2);

var fit = rota.Sample(new NutsOptions(42));
var often = rota.PredictExpectedResponse(fit)["next"].Summary(5).Mean;
var answer = labels[(int)rota.Simulate(fit, 43)["next"].ToArray(1)[0]];
```

```fsharp
let labels = [| "never"; "sometimes"; "often" |]
let onOldRota = [| "often"; "sometimes"; "often"; "often"; "sometimes" |]
let onNewRota = [| "sometimes"; "never"; "sometimes"; "often"; "never" |]
let tired = OrderedAnswers(labels, ReadOnlySpan<string>(Array.append onOldRota onNewRota))
let newRota = [| 0.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1.; 1. |]

let rota = Model()
let change = rota.Parameter("change", Normal(0., 1.))
let cuts = rota.Thresholds("cuts", labels, first = Normal(-1., 1.5), gaps = HalfNormal(2.))
let predictor = change * newRota
rota.Observe("tired", OrderedLogistic(predictor, cuts), tired)
let nextPredictor = change * [| 0.; 1. |]
rota.Outcome("next", OrderedLogistic(nextPredictor, cuts), 2)

let fit = rota.Sample(NutsOptions 42UL)
let often = rota.PredictExpectedResponse(fit).["next"].Summary(5).Mean
let answer = labels[int (rota.Simulate(fit, 43UL).["next"].ToArray(1)[0])]
```

By numerical integration, the posterior mean of `change` is -0.73. The probability of often is 0.47 on the old rota and
0.32 on the new one. With only ten people, the posterior standard deviation of `change` is 0.75, so these data do not
settle whether the new rota helps. In a `bayes` program, declare the thresholds and the outcome with `Step.ofFunc`.

- **What a slope means.** Adding x to the predictor multiplies the odds of an answer above a threshold by exp(x). The
  factor is the same at every threshold. This is an assumption. If the new rota moves people from never to sometimes but
  leaves the share of often as it was, the model cannot describe that.
- **Leave out the intercept.** Adding the same number to the predictor and to every threshold changes no probability.
  The thresholds already do the work of an intercept.
- **Priors.** `first` is the prior of the first threshold and `gaps` is the prior of each distance to the next one.
  Each gap must be positive. Use [`Truncated.ByRow`](#fit-censored-and-truncated-values) for different limits.
  A wide gap makes the corresponding middle answer more likely. Draw from the prior with `SamplePrior` and look
  at the probabilities of the answers before you fit.
- **Names in the results.** The draws hold `cuts`, with the names `never|sometimes` and `sometimes|often`, and the
  parameters `cuts.first` and `cuts.gaps`.
- **Labels.** List every possible answer from the lowest to the highest, even one that nobody gave. An answer that is
  not in the list, or is missing, throws `ArgumentException` with its row. The thresholds and the answers must have the
  same labels in the same order. For ratings such as 1 to 5, use the numbers as text. Comparisons of scores, refits,
  mixtures of simulated answers and saved draws also need the same labels in the same order.
- **Predictions.** `PredictExpectedResponse` gives one probability for each answer, row by row. Element 5 above is
  `next[1, often]`. `Simulate` gives one number per row, the position of the answer in `labels`, where 0 is the lowest.
  The mean of these positions treats the steps as equal, so prefer the probabilities.
- **Scores.** `LogLikelihood` gives the log probability of each answer. Use it for
  [leave-one-out scores](Model-comparison.md#compare-predictive-accuracy) and to compare other models of the same
  answers. To refit without some rows, pass two `OrderedLogistic` distributions to `Prepare`, or
  [keep the inputs](Held-out-data.md#keep-the-inputs-of-a-regression) if that is fair.
- **Two answers** give the same model as `new Binomial(Functions.Logistic(predictor - threshold))`, where the higher
  answer is a success.

In a questionnaire, each question can have its own thresholds. Pass the grouping of the rows to `Thresholds`, then look
up the question of each row. All the questions must have the same possible answers. Each person here also has an effect,
because answers from one person are related. The effect is the spread times a standard normal value, which is easier to
sample than the effect itself when each person gives few answers.

```csharp
var people = GroupIndex.Create(Series.Create(["Ann", "Ann", "Ben", "Ben"], name: "person"), ["Ann", "Ben"]);
var questions = GroupIndex.Create(Series.Create(["sleep", "mood", "sleep", "mood"], name: "question"), ["sleep", "mood"]);
var survey = new Model();
var spread = survey.Parameter("spread", new HalfNormal(1));
var z = survey.ParameterBy("z", new Normal(0, 1), people);
var own = survey.Thresholds("cuts", labels, new Normal(-1, 1.5), new HalfNormal(2), questions);
survey.Observe("answer", new OrderedLogistic(spread * z[people], own[questions]),
    new OrderedAnswers(labels, ["never", "often", "sometimes", "never"]));
```

```fsharp
let people = GroupIndex.Create(Series.Create([| "Ann"; "Ann"; "Ben"; "Ben" |], name = "person"), [| "Ann"; "Ben" |])
let asked = Series.Create([| "sleep"; "mood"; "sleep"; "mood" |], name = "question")
let questions = GroupIndex.Create(asked, [| "sleep"; "mood" |])
let survey = Model()
let spread = survey.Parameter("spread", HalfNormal(1.))
let z = survey.ParameterBy("z", Normal(0., 1.), people)
let own = survey.Thresholds("cuts", labels, Normal(-1., 1.5), HalfNormal(2.), questions)
let answers = OrderedAnswers(labels, ReadOnlySpan<string>([| "never"; "often"; "sometimes"; "never" |]))
let effect = spread * z[people]
survey.Observe("answer", OrderedLogistic(effect, own[questions]), answers)
```

This example also needs `using Axiotypic.DataFrames;`. Each question has two thresholds. Four answers say almost nothing
about four thresholds and two people, so use it only to see the shape of the code.

## Fit censored and truncated values

Consider two studies of time to recovery. Both measure time from the start of illness. They share a recovery rate
in this example, but they record different information.

- **Censoring.** The first study follows everyone for two weeks. A participant who is still ill at the end contributes
  the probability of taking at least two weeks to recover. Counting a recovery at week two would invent an event.
  A participant who recovered between visits at weeks 0.5 and 1 contributes the probability of that interval.
- **Truncation.** The second study enrolls only people still ill after one week. People who recovered earlier have
  no row. For each recorded time, divide its density by the probability of taking at least a week. For an exponential
  waiting time this amounts to counting only the time after enrollment.

```csharp
var study = new Model();
var rate = study.Parameter("rate", new Gamma(shape: 2, rate: 1));
ValueRange[] recovery = [ValueRange.Exactly(1.3), ValueRange.Above(2), new ValueRange(0.5, 1)];
study.Observe("recovery", new Exponential(rate), recovery);
study.Observe("enrolled", new Truncated(new Exponential(rate), lower: 1), [1.2, 1.7, 3.1]);

var prior = study.SamplePrior(100, 41);
var simulated = study.Simulate(prior, 42);
var fit = study.Sample(new NutsOptions(43) { Chains = 2, Warmup = 100, Draws = 200 });
var scores = study.LogLikelihood(fit, "recovery").Loo();
```

```fsharp
let recovery = [| ValueRange.Exactly 1.3; ValueRange.Above 2.; ValueRange(0.5, 1.) |]
let study =
    bayes {
        let! rate = parameter "rate" (Gamma(shape = 2., rate = 1.))
        do! observeValueRanges "recovery" (Exponential rate) recovery
        do! observeValues "enrolled" (Truncated(Exponential rate, lower = 1.)) [| 1.2; 1.7; 3.1 |]
    }
    |> build

let priorDraws = study.SamplePrior(100, 41UL)
let simulated = study.Simulate(priorDraws, 42UL)
let fit = study.Sample(NutsOptions(43UL, Chains = 2, Warmup = 100, Draws = 200))
let scores = study.LogLikelihood(fit, "recovery").Loo()
```

`Simulate` draws the underlying recovery time for the first study. Use `recovery[1].Contains(value)` to check
whether a simulated recovery would have gone unobserved by week two. Every simulated time for the second study
is at least one week. To simulate after fitting, pass the posterior draws in place of the prior draws. The example
uses short chains. [Check the fit](Convergence.md) before interpreting the scores.

Use `ValueRange.Below(limit)` for a reading at or below a detection limit. Both limits are inclusive. Equal limits
mean an exact value, whose contribution is a density. A wider range contributes a probability. The model uses
logarithms so that even a range from 10 to 11 standard deviations above a normal mean has a finite log probability.

A `Truncated` distribution accepts `lower`, `upper` or both. Omit both to keep the original distribution.
Use `Truncated.ByRow` for varying limits. Each side takes one number per row, a single shared number or an empty
span for an open end. The model copies the limits. You can also use a truncated prior. Above a single lower limit
the sampler uses the log distance above it. Below a single upper limit it uses minus the log distance below it.

Both features support `Normal`, `LogNormal`, `HalfNormal`, `Uniform`, `Exponential` and `Weibull`. For a Weibull lifetime
with shape *k* and scale *s*, the probability of remaining ill after time *t* is exp(−(*t* / *s*)ᵏ). Among people still
ill, the recovery rate rises if *k* exceeds one and falls if *k* is below one. At one, the rate is constant at 1 / *s*.
For regression, let the scale depend on predictors, as in `new Weibull(2, Functions.Exp(slope * age))` in C# or
`weibull 2. (Functions.Exp(slope * age))` in F#. A truncated Weibull supports simulation. If you request a mean with
`PredictExpectedResponse`, it throws `InvalidOperationException` and names the outcome.

For [leave-one-out scoring](Model-comparison.md#compare-predictive-accuracy), the model keeps one term per report.
`LikelihoodKind.Censored` marks a response with at least one censored row. Comparisons require the same reports and
truncation limits in the same order. If any measurement in a cross-validation unit is censored,
`ValidationUnit.ValueRanges` gives all its reports. Checks that need a single measured value cannot use censored reports.
To check times until an event, [compare survival curves](Predictions.md#compare-survival-curves).

Version 5 of the [posterior format](Saved-draws.md) records one-sided prior bounds, separate bounds for each parameter
element and the censored score type. The file omits the observations, so keep the reporting and selection limits with
your data when you rebuild the model for prediction.
The [ArviZ exporter](arviz-export/README.md#leave-one-out-and-compare-fits) keeps the score type with the log likelihoods.

These calculations assume that once you account for the predictors and limits, the reporting process tells you
nothing further about recovery. If participants leave because they feel better, the date of their last visit may
itself give information about recovery. A fixed limit alone cannot account for that.

## Fit counts reported as ranges

Suppose a table gives the number of cases in each of three districts with the same population. It reports zero in the
first district and 12 in the third. To protect privacy, the publisher replaces any count from 1 through 9 with the same
label. The second district has that label. The model adds the probabilities of all nine possible counts and takes the
logarithm of the sum.

```csharp
var hidden = new CountRange(1, 9);
var districts = new Model();
var rate = districts.Parameter("rate", new LogNormal(1, 1));
districts.Observe("cases", new Poisson(rate), [new CountRange(0), hidden, new CountRange(12)]);

var prior = districts.SamplePrior(500, 41);
var simulated = districts.Simulate(prior, 42)["cases"].ToArray(1);
var wouldHide = simulated.Count(hidden.Contains);
```

```fsharp
let hidden = CountRange(1, 9)
let districts =
    bayes {
        let! rate = parameter "rate" (LogNormal(1., 1.))
        do! observeCountRanges "cases" (Poisson rate) [| CountRange 0; hidden; CountRange 12 |]
    }
    |> build

let prior = districts.SamplePrior(500, 41UL)
let simulated = districts.Simulate(prior, 42UL).["cases"].ToArray(1)
let wouldHide = simulated |> Seq.filter hidden.Contains |> Seq.length
```

Both limits are inclusive. `CountRange(12, 12)` means the same as `CountRange(12)`. Every range needs a finite upper
limit. The model treats the rows as independent given the parameters. It does not enforce a published total across
districts.

If counts vary more than a Poisson model allows, use a [negative binomial](#fit-counts-that-vary-more-than-a-poisson)
with the same observations. For example, to set the precision to 2, replace `new Poisson(rate)` with
`new NegativeBinomial(rate, 2)` in C# or `Poisson rate` with `NegativeBinomial(rate, 2.)` in F#.

`Simulate` draws a new count for each district, which can fall outside the published range. The examples count how
often the publisher would hide the second district's simulated count. Apply the same rule to any row, even if the
table gave its exact count. To check the fitted model, pass posterior draws to `Simulate` in place of the prior draws.

For [leave-one-out scoring](Model-comparison.md#compare-predictive-accuracy), each district contributes one log likelihood.
`ModelComparison.Compare` checks both limits. An exact count of 5 and a report of 1 through 9 describe different
observations, even if the underlying count was 5.

## Pass other number types

Observations, constants, and the inputs and query points of a Gaussian process can have any number type that implements
`INumberBase<T>`, such as `int`, `float` or `decimal`. The library converts each value to `double` once and then
calculates as before. Every result is a `double`.

```csharp
using Axiotypic.Statistics.Bayesian;

int[] days = [0, 1, 2, 3];
float[] change = [1f, 0.2f, -0.7f, -0.4f];

var model = new Model();
var mean = model.Parameter("mean", new Normal(0, 1));
model.Observe("change", new Normal(mean, 1), change);
// An alternative model for the same measurements.
var trend = new Model();
var length = trend.Parameter("length", new HalfNormal(1));
trend.ObserveGaussianProcess("trend", days, change, length, variance: 1, noiseVariance: 0.1);
```

The conversion can round. A `double` has 53 bits of precision, so a `long` beyond 2⁵³ or a `decimal` such as `0.1m` can
change slightly. A value that is missing, not finite or out of range for a `double` raises `ArgumentException` with the
name of the argument. The failed call adds nothing to the model.

These calls accept other types:

- `Observe` with a continuous distribution on `Model`, `ModelScope` and `UpdateModel`
- `Expr.Constant` with a vector
- `GaussianProcess` and `ObserveGaussianProcess` on `Model` and `ModelScope`, and `PredictGaussianProcess` on `Model`
- `ApproximateGaussianProcess` on `Model` and `ModelScope`, and `At` on the curve that it returns
- `PredictCurve` on any draws, and `FittedCurve` on `UpdateModel`
- `GaussianProcess.Condition`, `At` on a latent process, and each prediction method of a `ConditionedGaussianProcess`

In C#, a collection expression that fits `double`, such as `[1, 2]`, still means doubles. In F#, wrap an array of another
type in a span, as in `model.Observe("change", distribution, ReadOnlySpan change)`. An array of floats needs no span. F#
calls `GaussianProcessExtensions.Condition` for other types, because it cannot see a static extension member from C#.
