# Write your own distributions and expressions

Use this guide if the library has no [distribution](Likelihoods.md) for your data or prior, or if you want to add terms
to the density yourself. The examples need `using Axiotypic.Statistics.Bayesian;` and `using Axiotypic.Statistics.Modeling;`.

## Define a distribution

The [sensor sample][custom-sample] defines a normal distribution for measurement errors and an exponential prior
for their standard deviation. Run [CustomDistribution.cs][custom-csharp] or [CustomDistribution.fsx][custom-fsharp]
from the repository root. Compare the spread of expected errors with the spread of simulated errors, then check
the leave-one-out log score for each of the twelve readings.

```shell
dotnet run --file bayesian/samples/CustomDistribution/CustomDistribution.cs -c Release --
dotnet fsi bayesian/samples/CustomDistribution/CustomDistribution.fsx
```

`CustomDistribution` takes a name, a support, an array of inputs and a formula for the log density of **one value**.
You can also give it a function to draw that value and an expression for its mean. These shorter examples use the
sample's normal distribution with a known standard deviation of 1. The draw function uses `NormalDistribution`
from `Axiotypic.Statistics.Distributions`.

```csharp
static CustomDistribution Gaussian(Expr mu, Expr sd) =>
    new("My normal", DistributionSupport.Real, [mu, sd], (x, p) =>
    {
        var z = (x - p[0]) / p[1];
        return -0.5 * z * z - Functions.Log(p[1]) - (0.5 * Math.Log(2 * Math.PI));
    }, draw: (p, rng) => Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0]),
        mean: mu);

var model = new Model();
var center = model.Parameter("center", Gaussian(0, 2));
model.Observe("y", Gaussian(center, 1), [0.2, -0.3, 0.9]);
```

```fsharp
let gaussian (mu: Expr) (sd: Expr) =
    CustomDistribution(
        "My normal",
        DistributionSupport.Real,
        [| mu; sd |],
        (fun x p ->
            let z = (x - p[0]) / p[1]
            -0.5 * z * z - Functions.Log(p[1]) - (0.5 * log (2. * Math.PI))),
        draw = (fun p rng -> Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0])),
        mean = mu
    )

let model =
    bayes {
        let! center = parameter "center" (gaussian (Expr.FromDouble 0.) (Expr.FromDouble 2.))
        do! observeValues "y" (gaussian center (Expr.FromDouble 1.)) [| 0.2; -0.3; 0.9 |]
    }
    |> build
```

The constructor calls the formula once with symbolic scalars. Use the entries of `p` for all model inputs in
the formula. Each input can be one value or a vector with one value per row. The model applies the same arithmetic
to every row and differentiates it. Include all constants so that `model.LogLikelihood(fit, "y").Loo()` scores
the normalized density. You are responsible for checking the formula, its input domain and the matching generator.
For example, supply a positive standard deviation above.

**A wrong formula can give a false answer without an error.** The [Diffusion sample][diffusion] fits a model of response
times with two versions of the density. One version is accurate only for short times. It holds two of the four chains at
a boundary distance of 0.035, where the true value is 1.3, and reports no divergences. Compare the density with known
values before you trust a fit. The sample shows [how][diffusion-checks].

Write both the formula and the draw on the original scale. The model chooses the sampler coordinate and adds its
log Jacobian once per parameter element. `LogPrior` and `LogLikelihood` report densities on the original scale.

| Support | Observations | Sampler coordinate |
| --- | --- | --- |
| `DistributionSupport.Real` | Any finite value | The value |
| `DistributionSupport.Positive` | Greater than zero | Natural logarithm |
| `DistributionSupport.Unit` | Strictly between zero and one | Log odds |
| `DistributionSupport.Above(a)` | Greater than a | ln(x − a) |
| `DistributionSupport.Below(b)` | Less than b | −ln(b − x) |
| `DistributionSupport.Between(a, b)` | From a to b, inclusive | Log odds of the fraction along the interval |

The generator receives one number per input, in the same order, and the model's random stream. Use the stream only
during the call. Return a finite value strictly inside the support. A draw at a bound has no finite coordinate.
For fixed bounds, allow observed endpoints only if your log density is finite there.

- Fitting, prior scoring and pointwise scoring need only the density.
- `SamplePrior` needs a generator for each prior, as does `Update` for each new parameter. An observation without a
  generator leaves prior sampling available.
- For observed and future outcomes, `Simulate` needs a generator and `PredictExpectedResponse` needs a mean.
  Each operation reports the distribution and declaration if the required part is missing.

### Define a distribution of counts

Use `CustomCountDistribution` for counts without a known limit if neither `Poisson` nor `NegativeBinomial` fits. Suppose
a workshop records how many orders it finishes each day. On some days nobody works, so the count is zero. On other days
the count has a Poisson distribution. A zero can come from either kind of day, so its probability is the sum of two.
This is a **zero-inflated Poisson** distribution. Methods that take a `CountDistribution`, such as `Observe` and `Outcome`,
accept it.

The C# example also needs `using Axiotypic.Numerics.RandomNumbers;`, `using Axiotypic.Statistics.Distributions;` and
`using static Axiotypic.Statistics.Bayesian.Functions;`. In F#, open the same namespaces and write
`open type Axiotypic.Statistics.Bayesian.Functions`.

```csharp
static CustomCountDistribution ZeroInflatedPoisson(Expr idle, Expr rate) =>
    new("Zero-inflated Poisson", [idle, rate], (counts, p) =>
    {
        double[] isZero = [.. counts.Counts.ToArray().Select(count => count == 0 ? 1.0 : 0.0)];
        var noWork = Log(p[0]) + Log(Expr.Constant(isZero)); // The log of zero rules out a positive count.
        var work = Log(1 - p[0]) + new Poisson(p[1]).LogProbabilities(counts);
        return LogAddExp(noWork, work);
    }, draw: (p, rng) => rng.NextDouble() < p[0] ? 0 : new PoissonDistribution(p[1]).Sample(rng),
        mean: (1 - idle) * rate);

var workshop = new Model();
var idle = workshop.Parameter("idle", new Beta(2, 6));
var rate = workshop.Parameter("rate", new Exponential(1));
workshop.Observe("finished", ZeroInflatedPoisson(idle, rate), Response.Poisson([0, 0, 1, 0, 2, 0, 3, 0, 1, 0]));
```

```fsharp
let zeroInflatedPoisson (idle: Expr) (rate: Expr) =
    CustomCountDistribution(
        "Zero-inflated Poisson",
        [| idle; rate |],
        (fun counts p ->
            let isZero = counts.Counts.ToArray() |> Array.map (fun count -> if count = 0 then 1. else 0.)
            let noWork = Log p[0] + Log(Expr.Constant isZero) // The log of zero rules out a positive count.
            let work = Log(1. - p[0]) + Poisson(p[1]).LogProbabilities(counts)
            LogAddExp(noWork, work)),
        draw = (fun p rng -> if rng.NextDouble() < p[0] then 0 else PoissonDistribution(p[1]).Sample rng),
        mean = (1. - idle) * rate
    )

let workshop =
    bayes {
        let! idle = parameter "idle" (Beta(2., 6.))
        let! rate = parameter "rate" (Exponential 1.)
        do! observeCounts "finished" (zeroInflatedPoisson idle rate) (Response.Poisson [| 0; 0; 1; 0; 2; 0; 3; 0; 1; 0 |])
    }
    |> build
```

To check the formula, work out a case by hand. If nobody works on a quarter of days and the rate is 2, the probability of
a zero is 1/4 + 3/4 × exp(−2), or about 0.35. A Poisson distribution with the same rate gives about 0.14.

**The formula** differs from the one for a single value. It receives all the observed counts, and returns one log
probability per count. The counts are data, so the formula can treat a zero separately. It can also call
`LogProbabilities` on another distribution, as here. The type of `counts` is `PoissonResponse`, which holds any counts
without a known limit. It does not mean that they have a Poisson distribution. The library calls the formula once for
each call to `Observe` or `LogProbabilities`, not once per draw.

**Read the parameters from `p`.** The draw function sees only the inputs. If the formula used a parameter that
the draw function does not see, you would fit one model and simulate another. The library therefore refuses a formula or
a mean that uses a parameter on which no input depends. If an input is `Logistic(x)`, then `Log(p[0])` reads `x` itself,
so it stays finite where the probability rounds to zero. The library accepts this, because the input depends on `x`.

**The check cannot find every mismatch.** For example, it accepts a formula that reads another element of a vector that
an input uses. It also cannot tell whether the formula and the draw function describe the same distribution. Compare the
shares of simulated counts with the probabilities from the formula.

The draw function returns an `int`. A negative count throws an `ArithmeticException`. You can leave out the draw function
or the mean:

| Missing part | Still works | Fails and names the distribution |
| --- | --- | --- |
| Draw function | Fitting, leave-one-out scores, `PredictExpectedResponse` | `Simulate` |
| Mean | Fitting, leave-one-out scores, `Simulate` | `PredictExpectedResponse` |

- Each row needs an exact count. A [range](Likelihoods.md#fit-counts-reported-as-ranges) is refused, because its
  probability needs the formula at every count in the range.
- To [refit without some rows](Held-out-data.md), pass the distribution to `split.Prepare`. By default, the automatic
  refits, such as `model.LeaveOut`, refuse it. Its inputs can hold information about the held-out responses, and the
  library cannot see it. If they do not, you can [keep them](Held-out-data.md#keep-the-inputs-of-a-regression).

### Supply log likelihoods directly

If you already have an expression for each row, for example after summing over mixture components, give the model
those terms and the responses they describe. For two tosses, a success and a failure, use the following calls.

```csharp
var terms = Functions.Concat(Functions.Log(p), Functions.Log(1 - p));
model.ObserveLogLikelihoods("toss", terms, LikelihoodKind.Probability, [1, 0]);
```

```fsharp
let terms = Functions.Concat(Functions.Log p, Functions.Log(1. - p))
do! observeLogLikelihoods "toss" terms LikelihoodKind.Probability [| 1.; 0. |]
```

Use `LikelihoodKind.Density` for continuous measurements. The expression includes the data and every constant. The model
sums the terms for fitting, keeps one per row for scoring and copies the responses for comparison. You can still draw
priors. Simulation and expected responses fail by name because the expression supplies neither a generator nor a mean.

**To compare with a binomial model,** also pass the number of trials in each row. `ModelComparison.Compare` refuses two
scores whose trial counts differ. Suppose that the first row has 6 successes in 9 trials and the second has 3 in 5.
There are 84 ways to arrange the first row and 10 ways to arrange the second. The terms need the logarithms of these
numbers, because the scores of a binomial model include them.

```csharp
var ways = Expr.Constant([Math.Log(84), Math.Log(10)]);
var terms = ways + Expr.Constant([6, 3]) * Functions.Log(p) + Expr.Constant([3, 2]) * Functions.Log(1 - p);
model.ObserveLogLikelihoods("hits", terms, LikelihoodKind.Probability, [6, 3], [9, 5]);
```

```fsharp
let ways = Expr.Constant [| log 84.; log 10. |]
let terms = ways + Expr.Constant [| 6.; 3. |] * Functions.Log p + Expr.Constant [| 3.; 2. |] * Functions.Log(1. - p)
do! observeLogLikelihoodsWithTrials "hits" terms LikelihoodKind.Probability [| 6.; 3. |] [| 9; 5 |]
```

**A log probability cannot be above zero,** because a probability is at most one. If you pass `p` instead of
`Functions.Log(p)`, the fit would multiply the density by exp(p). The model therefore checks every row of
`LikelihoodKind.Probability`, and every row of a `CustomCountDistribution`:

- **Constants.** If the terms depend on no parameter, the declaration throws an `ArgumentException`. The model stays as
  it was, so you can declare the response again under the same name.
- **Expressions.** A fit, an update or a score throws an `ArithmeticException` at the first position with a positive
  term. The message gives the response, the row, the value and the limit. During a fit, the exception can arrive inside
  an `AggregateException`. A total cannot hide the term. For example, the rows 0.5 and −2 add up to −1.5, but the first
  row still stops the fit.
- **Mixtures.** The terms from `LogProbabilities` of a `CustomCountDistribution` carry the same check, so you can combine
  them with other terms. The message then gives the name of the distribution, because there is no response yet.
- **Rounding.** The model accepts a term of at most 10⁻⁶ and does not change it. That term multiplies the likelihood by
  no more than 1.000001. If you subtract large numbers, such as values of `Functions.LogGamma` above about 10⁹, rounding
  can exceed this limit. Rewrite the formula, or use a built-in distribution. A group of rows adds these small excesses,
  so `Loo`, `Waic` and refits set a score above zero to zero.
- **Values that are not finite.** An infinite value or NaN is not a wrong formula in itself, so the fit still rejects
  that position and goes on.

A log density can be positive, so `LikelihoodKind.Density` has no such check. The model cannot tell whether a negative
term is right. You still have to check the formula and its constants.

## Calculate with model expressions

The first nine functions below work element by element. Each argument can be a single value or a vector. A single
value pairs with every element of a vector. Vectors must have the same length.

| Function | Result |
| --- | --- |
| `Functions.Max(x, y)` | The larger value |
| `Functions.Min(x, y)` | The smaller value |
| `Functions.Clip(x, lower, upper)` | The nearer limit if x is outside the range, otherwise x |
| `Functions.Sqrt(x)` | The nonnegative square root. A negative value rejects the position |
| `Functions.Softplus(x)` | ln(1 + exp(x)), even when exp(x) would overflow |
| `Functions.Log1mExp(x)` | ln(1 − exp(x)) for x ≤ 0. A positive value rejects the position |
| `Functions.Expm1(x)` | exp(x) − 1, even when exp(x) would round to 1 |
| `Functions.Phi(x)` | The probability that a standard normal value is below x |
| `Functions.LogPhi(x)` | The logarithm of that probability, even when the probability would round to 0 |
| `Functions.Concat(x, y, …)` | One vector with all the elements in order. The lengths can differ |
| `Functions.CumulativeSum(x)` | One total per element, from the first through that element |

For example, start a trend at zero and add one change per year. If the changes in a draw are 2, −1 and 3,
the four levels are 0, 2, 1 and 4.

```csharp
var trend = new Model();
var changes = trend.Parameter("changes", new Normal(0, 1), new Dimension("year", 3));
var levels = Functions.CumulativeSum(Functions.Concat(0, changes));
trend.Deterministic("levels", levels);
```

```fsharp
let trend = Model()
let changes = trend.Parameter("changes", Normal(0., 1.), Dimension("year", 3))
let levels = Functions.CumulativeSum(Functions.Concat(Expr.Zero, changes))
trend.Deterministic("levels", levels) |> ignore
```

`Max` and `Min` split the gradient equally at a tie. `Clip` computes `Min(Max(x, lower), upper)`, so the upper limit
wins if the limits cross. At a single limit the value and that limit get half each. If all three are equal, x and
the lower limit each get a quarter and the upper limit gets half. **Outside the limits the slope with respect to x
is zero.** The No-U-Turn Sampler (NUTS) can get stuck there. At zero the slope of the square root from the right is
infinite. The model uses zero for the gradient there.

If x is the logarithm of a probability, `-Functions.Expm1(x)` gives the probability of the opposite outcome.
`Functions.Log1mExp(x)` gives its logarithm. For example, at x = −40 the probability of the opposite outcome
rounds to 1, but its logarithm is about −4.25 × 10⁻¹⁸. At x = 0 the logarithm is minus infinity.

### Use a normal probability

`Functions.Phi(x)` turns any number into a probability. It is the cumulative distribution function of the standard
normal distribution, which has mean 0 and standard deviation 1. For example, x = 0 gives 0.5 and x = 1.96 gives about
0.975.

A signal detection model uses it. On each trial a person says whether a signal was there. The sensitivity d measures how
well the person tells the two kinds of trial apart. A larger bias b means fewer answers of "yes" to both kinds. This
person said yes in 60 of 100 trials with a signal and in 11 of 100 trials without one.

```csharp
var detection = new Model();
var d = detection.Parameter("d", new Normal(1, 1));
var b = detection.Parameter("b", new Normal(0, 1));
detection.Observe("hits", new Binomial(Functions.Phi(d / 2 - b)), Response.Binomial([60], 100));
detection.Observe("falseAlarms", new Binomial(Functions.Phi(-d / 2 - b)), Response.Binomial([11], 100));
```

```fsharp
let detection =
    bayes {
        let! d = parameter "d" (Normal(1., 1.))
        let! b = parameter "b" (Normal(0., 1.))
        do! observeSuccesses "hits" (Binomial(Functions.Phi(d / 2. - b))) (Response.Binomial([| 60 |], 100))
        do! observeSuccesses "falseAlarms" (Binomial(Functions.Phi(-d / 2. - b))) (Response.Binomial([| 11 |], 100))
    }
    |> build
```

The posterior means are about 1.47 for d and 0.48 for b.

Use `LogPhi` to add the logarithm of a normal probability to the density. For example, a sensor gives normal readings
with an unknown mean and a standard deviation of 2. It cannot report more than 10, and shows that limit instead. Two
readings are at the limit, so all we know is that each is 10 or more.

```csharp
var sensor = new Model();
var mean = sensor.Parameter("mean", new Normal(8, 5));
sensor.Observe("readings", new Normal(mean, 2), [7.9, 9.2, 8.4]);
sensor.AddLogDensity(2 * Functions.LogPhi((mean - 10) / 2));
```

```fsharp
let sensor = Model()
let mean = sensor.Parameter("mean", Normal(8., 5.))
sensor.Observe("readings", Normal(mean, 2.), [| 7.9; 9.2; 8.4 |])
sensor.AddLogDensity(2. * Functions.LogPhi((mean - 10.) / 2.))
```

**For the probability of a value above x, use `Phi(-x)`.** `1 - Phi(x)` is equal to it, but the subtraction loses digits
as `Phi(x)` approaches 1, and gives zero for x above about 8.3. For the logarithm, use `LogPhi(-x)`. The sensor example
does so with x = (10 − mean) / 2.

## Call a function that supplies its own derivative

The functions above cannot describe every calculation. The solution of an equation is one that they cannot, because
finding it needs a loop. `Functions.Custom` lets a model call code of yours instead. You supply two functions. One
calculates the values, and the other gives their derivatives. A derivative says how much a result changes for a small
change in an input. The sampler needs it to choose where to move.

For example, a national figure gives the overall rate t of early births, and we want the rate in each of four groups of
mothers. The log odds of group i are c + oᵢ. The offset oᵢ says how far the group is from the others. Group i has a
share wᵢ of all births, and the shares add up to 1. The intercept c must give the overall rate, so it solves
Σ wᵢ logistic(c + oᵢ) = t. If every offset is the same o, then c = ln(t / (1 − t)) − o. Otherwise a loop has to find c.

The derivatives need no loop once c is known. Write pᵢ for logistic(c + oᵢ). If c increases by a small amount, the left
side changes by S = Σ wᵢ pᵢ(1 − pᵢ) times as much. If only oⱼ increases, it changes by wⱼ pⱼ(1 − pⱼ) times as much. The
two sides must stay equal, which gives both derivatives:

- a small change in t changes c by 1 / S times as much
- a small change in oⱼ changes c by −wⱼ pⱼ(1 − pⱼ) / S times as much

The first function finds c. It starts between the values that c would have if every offset were the largest or the
smallest, and improves c with Newton's method until it no longer changes. It keeps each wᵢ pᵢ(1 − pᵢ) in the workspace,
where the second function reads them. The second function multiplies each derivative of c by `slopes[0]`, the derivative
of the log density with respect to c, and adds the product to the derivative of the input.

```csharp
double[] shares = [0.1, 0.4, 0.3, 0.2];

void Solve(FunctionInputs inputs, Span<double> result, Span<double> terms)
{
    var rate = inputs[0][0];
    var offsets = inputs[1];
    var logOdds = Math.Log(rate / (1 - rate));
    var (low, high) = (logOdds - TensorPrimitives.Max(offsets), logOdds - TensorPrimitives.Min(offsets));
    var c = (low + high) / 2;
    for (var step = 0; step < 100; step++)
    {
        var excess = -rate;
        for (var i = 0; i < offsets.Length; i++)
        {
            var p = 1 / (1 + Math.Exp(-(c + offsets[i])));
            excess += shares[i] * p;
            terms[i] = shares[i] * p * (1 - p);
        }

        // The solution is below c if the sum is too large. Stay between the limits.
        (low, high) = excess > 0 ? (low, c) : (c, high);
        var next = c - (excess / TensorPrimitives.Sum<double>(terms));
        next = next >= low && next <= high ? next : (low + high) / 2;
        if (Math.Abs(next - c) <= 1e-14 * Math.Max(1, Math.Abs(next)))
        {
            result[0] = next;
            return;
        }

        c = next;
    }

    result[0] = double.NaN; // Not found, so reject the position.
}

void AddDerivatives(FunctionInputs inputs, ReadOnlySpan<double> result, ReadOnlySpan<double> slopes,
    InputDerivatives derivatives, Span<double> terms)
{
    var slope = slopes[0] / TensorPrimitives.Sum<double>(terms);
    derivatives[0][0] += slope;
    for (var i = 0; i < terms.Length; i++)
    {
        derivatives[1][i] -= slope * terms[i];
    }
}

var births = new Model();
var rate = births.Parameter("rate", new Beta(80, 920));
var offsets = births.Parameter("offsets", new Normal(0, 0.5), new Dimension("group", 4));
var intercept = births.Deterministic("intercept",
    Functions.Custom("intercept", [rate, offsets], 1, Solve, AddDerivatives, workspaceLength: 4));
births.Observe("early", new Binomial(Functions.Logistic(intercept + offsets)),
    Response.Binomial([12, 25, 21, 20], [90, 400, 310, 180]));

Console.WriteLine(births.CheckDerivatives(positions: 20, seed: 1).Passed); // True
var fit = births.Sample(new NutsOptions(2));
```

```fsharp
let shares = [| 0.1; 0.4; 0.3; 0.2 |]

let sum (values: Span<float>) =
    TensorPrimitives.Sum(Span.op_Implicit values: ReadOnlySpan<float>)

let solve (inputs: FunctionInputs) (result: Span<float>) (terms: Span<float>) =
    let rate = inputs[0][0]
    let offsets = inputs[1]
    let logOdds = Math.Log(rate / (1. - rate))
    let mutable low = logOdds - TensorPrimitives.Max offsets
    let mutable high = logOdds - TensorPrimitives.Min offsets
    let mutable c = (low + high) / 2.
    let mutable remaining = 100
    result[0] <- nan // Rejects the position if the loop finds no solution.

    while remaining > 0 do
        let mutable excess = -rate

        for i in 0 .. offsets.Length - 1 do
            let p = 1. / (1. + Math.Exp(-(c + offsets[i])))
            excess <- excess + shares[i] * p
            terms[i] <- shares[i] * p * (1. - p)

        // The solution is below c if the sum is too large. Stay between the limits.
        if excess > 0. then high <- c else low <- c
        let newton = c - excess / sum terms
        let next = if newton >= low && newton <= high then newton else (low + high) / 2.

        if abs (next - c) <= 1e-14 * max 1. (abs next) then
            result[0] <- next
            remaining <- 0

        c <- next
        remaining <- remaining - 1

let births = Model()
let rate = births.Parameter("rate", Beta(80., 920.))
let offsets = births.Parameter("offsets", Normal(0., 0.5), Dimension("group", 4))

let intercept =
    Functions.Custom(
        "intercept", [| rate; offsets |], 1,
        (fun inputs result terms -> solve inputs result terms),
        (fun _ _ slopes derivatives terms ->
            let slope = slopes[0] / sum terms
            let forRate = derivatives[0]
            let forOffsets = derivatives[1]
            forRate[0] <- forRate[0] + slope

            for i in 0 .. terms.Length - 1 do
                forOffsets[i] <- forOffsets[i] - slope * terms[i]),
        workspaceLength = 4)

births.Deterministic("intercept", intercept) |> ignore
births.Observe("early", Binomial(Functions.Logistic(intercept + offsets)),
    Response.Binomial([| 12; 25; 21; 20 |], [| 90; 400; 310; 180 |]))

printfn "%b" (births.CheckDerivatives(20, 1UL).Passed) // true
let fit = births.Sample(NutsOptions(2UL))
```

The C# code also needs `using System.Numerics.Tensors;` and the F# code needs `open System` and
`open System.Numerics.Tensors`.

**Rules for the two functions:**

- Chains run at the same time and share the functions. Never write to a variable outside the call. Use the workspace,
  which each chain has for itself. It starts at zero for the first function, and the second one gets it as the first left
  it.
- Give the same result for the same inputs. Otherwise the draws do not follow the model.
- A result that is not finite rejects the position, and so does a derivative that is not finite, for an input that
  depends on a parameter. This holds even if another expression would drop that derivative, as `Functions.Max` can. The
  model does not call the functions if an input is not finite, so a loop never starts from such a value.
- Add every term to the derivative of an input. If you set it instead, a second term replaces the first.
- Use fixed data directly, like the shares above. Only expressions that depend on a parameter need to be inputs.
- Let a solver run until its result is as accurate as rounding allows. The result of a solver that stops early jumps a
  little at the inputs where it starts to need one more step, and no derivative describes a jump.
- For one gradient the model calls each function once. A prediction calls only the first.

The library supplies no solver for a model, because the best one depends on the equation. `RootFinding.Brent` in
`Axiotypic.Numerics.Optimization` solves an equation with one unknown and needs no derivative of it. It allocates a little
memory in each call, and the loop above allocates none.

### Check the derivative

**Run `CheckDerivatives` before you fit.** The model cannot tell that a derivative is wrong. The check draws positions
from the prior, changes each value of each input a little and compares the change in the result with the derivative that
you supply. It finds a wrong sign, an input that you left out and a missing factor of `slopes`. If the result has several
values, it also finds a term that is lost when several of them affect the density.

Suppose that the example adds the terms for the offsets instead of subtracting them. Print the check to see the input and
the largest difference:

```text
intercept, input 0: agrees. Largest difference 3.18E-12 at input[0] = 0.0740403, for result[0]: 14.7716 supplied, 14.7716 estimated.
intercept, input 1: differs. Largest difference 1.3 at input[1] = 1.03465, for result[0]: 0.651628 supplied, -0.651628 estimated.
```

A wrong derivative does not change the distribution that the sampler aims for, because each step also compares the
density itself. It sends the sampler in poor directions, so a fit can need far more draws or never cover the
distribution. We fitted a model with the cube root of one parameter six times, with a derivative twice as large as it
should be. The effective sample size fell from about 1,400 to between 10 and 720.
[`CheckSampling`](Convergence.md) found a problem in five of the six fits. It found none in a fit with a derivative 1.3
times as large, so it does not replace `CheckDerivatives`.

The check needs a prior for every parameter. If a model has a `FreeParameter`, put the function in a small model of its
own.

### Reload draws of a model with a function

A saved file holds no code. **Record the result of the function with `Deterministic`**, as the example does. If you then
use [reloaded draws](Saved-draws.md) with a model that has another function, the model calculates the recorded values
again, finds that they differ and throws an `ArgumentException`. Without a recorded result it cannot notice the change.

## Add up probabilities stored as logarithms

A model works with the logarithms of probabilities. Sometimes you need the logarithm of a sum of probabilities, for
example when a value can come from one of two sources. `Functions.Log(Functions.Sum(Functions.Exp(x)))` fails for small
probabilities, because exp(−800) rounds to zero in a `double`. A few hundred observations can give a log probability of
that size. Use these functions instead:

| Function | Result |
| --- | --- |
| `Functions.LogSumExp(x)` | ln(exp(x₁) + exp(x₂) + …), one value for the whole vector |
| `Functions.LogAddExp(x, y)` | ln(exp(x) + exp(y)) for each pair of elements. A single value pairs with every element |

A distribution can return an expression with one term per observation. `LogDensities` gives log densities for real
values and `LogProbabilities` gives log probabilities for counts, including successes, ranges and category counts.
For multivariate normal data or category counts, one row gives one joint term. The methods copy the data and include
the same constants and checks as `Observe`. They add no evidence. Combine the terms, then call `AddLogDensity` once.
Calling `Observe` as well would count the data twice.

**Which sum comes first?** If all rows share one unknown, add the row log probabilities for each possible value, add
its log prior probability once, then use `LogSumExp`. If each row makes its own choice, use `LogAddExp` within each row
before summing the rows. NUTS samples only the continuous parameters in both cases.

### When did the rate change?

The [ChangeYear sample][change-year] fits two accident rates with one change year shared by all observations.
The [C# model][change-csharp] and [F# script][change-fsharp] use `Poisson.LogProbabilities` twice to score each
observed year at both rates. A running total gives the log likelihood for each possible split. Add the log prior
probability of each year to get `joint`, then combine years.

```csharp
var total = Functions.LogSumExp(joint);
model.AddLogDensity(total);
model.Deterministic("year", Functions.Exp(joint - total));
```

```fsharp
let total = Functions.LogSumExp joint
do! addLogDensity total
let! _ = deterministic "year" (Functions.Exp(joint - total))
```

At each draw, subtracting `total` and exponentiating gives the conditional probabilities of all 111 years.
They sum to one. After fitting, `fit["year"].Summaries()` averages each probability with the draw weights, which
are equal for NUTS and can differ after reweighting. Normalize within each draw before averaging.

### Which instrument gave each reading?

In [NormalMixture][normal-mixture], a precise instrument and a coarse one both measure a known zero. Each reading
independently comes from the precise instrument with probability p. The [C# model][mixture-csharp] and
[F# script][mixture-fsharp] give p a uniform prior. With the functions from `Axiotypic.Statistics.Bayesian.Functions` in
scope, combine the two sources within each row.

```csharp
var precise = Log(p) + new Normal(0, 1).LogDensities(readings);
var coarse = Log(1 - p) + new Normal(0, 5).LogDensities(readings);
var rows = LogAddExp(precise, coarse);
model.AddLogDensity(Sum(rows));
model.Deterministic("precise", Exp(precise - rows));
```

```fsharp
let precise = Log p + Normal(0., 1.).LogDensities(readings)
let coarse = Log(1. - p) + Normal(0., 5.).LogDensities(readings)
let rows = LogAddExp(precise, coarse)
do! addLogDensity (Sum rows)
let! _ = deterministic "precise" (Exp(precise - rows))
```

Here `fit["precise"].Summary(i).Mean` is the chance that the precise instrument gave reading `i`. The chance for
the coarse instrument is one minus that value. Each row has its own denominator. The probabilities across rows need
not sum to one. [Check convergence](Convergence.md) before using either fit.

`AddLogDensity` supplies a custom factor. It prevents prior sampling and does not register a named observation for
prediction, simulation or leave-one-out scoring.

### Limits of sums on the log scale

- **More than two sources.** Add the next one to the result, as in `LogAddExp(LogAddExp(x, y), z)`.
- **Derivatives.** The derivative for each term is its share of the total. The shares add up to one, and equal terms
  have equal shares.
- **Impossible terms.** Minus infinity is the logarithm of zero. A fit normally rejects a position with an infinite
  value anywhere. It accepts minus infinity in a term of these two functions, and gives that term a share of zero. The
  term must come from `Functions.Log` or `Functions.Log1mExp` of zero or from a count likelihood. It can pass through
  `Functions.Sum`, `Functions.Concat`, a lookup such as `x[rows]`, an addition, or a subtraction of a finite value.
  If every term is impossible, the fit rejects the position. `PredictExpectedResponse` and `Simulate` follow the same
  rules and throw an `ArithmeticException` where a fit would reject.
- **Overflow.** A sum of finite values below about −1.8e308 also gives minus infinity. That is not a probability of
  zero, so the fit rejects the position. An output of `Deterministic`, a call to `Calculate` and the likelihood of an
  update check every step on the way to the total. If a step overflows or divides by zero, you get an
  `ArithmeticException`, even where the total would have been right. For example, at x = 800 you cannot calculate
  `LogAddExp(-Exp(x), y)`. To avoid this, limit `x` before the exponential, as in `Exp(Min(x, 700))`.
- **Derivatives at zero.** The derivative through an impossible term is zero. If a probability is exactly zero but still
  changes with a parameter, the gradient leaves out that change. For example, `LogAddExp(Log(x), 0)` is ln(x + 1), with
  a derivative of 1 at x = 0, but the gradient there is 0.
- **Outputs.** `Deterministic` cannot store minus infinity. If a term is impossible at a draw, `Sample` throws an
  `ArithmeticException`. Record the probability, `Functions.Exp(term)`, instead of its logarithm. On the way to a total,
  an output can also scale, divide or negate the logarithm of zero, as in `LogAddExp(2 * Log(p), y)`.
- Plus infinity and NaN reject the position. `Expr.Constant` still takes finite values only.

A probability that rounds to zero counts as impossible too, even if its true logarithm is the largest term. The total then
leaves it out without a warning. Never leave the logarithms on the way to a term:

| | Code | Result for x = −800 and y = −900 |
| --- | --- | --- |
| Wrong | `LogAddExp(Log(0.5 * Exp(x)), y)` | −900, because `0.5 * Exp(x)` rounds to zero |
| Right | `LogAddExp(Math.Log(0.5) + x, y)` | −800.69 |

## Find the best-fit estimates

The **best-fit estimates** are the parameter values that make the observed data most probable. Their other name is
maximum likelihood estimates. You need them, for example, to repeat a published analysis. For a linear, logistic or
Poisson regression, use the [regression library][regression] instead. It also gives tests.

Suppose 60 people try to recall a fact on each of five days. These counts are invented. In the model, a share `start` of
people recall it at once, and the share then falls at a constant `rate` per day.

`FitMaximumLikelihood` looks for the highest **log likelihood**, the logarithm of the probability of the data. It climbs
from 32 starting points drawn from the priors. A prior also sets the range of its parameter, so `start` stays between
0 and 1. The prior densities do not enter the likelihood. To let them count, [find the peak of the
posterior](#find-the-peak-of-the-posterior) or sample the model.

The C# examples also need `using static Axiotypic.Statistics.Bayesian.Functions;`. In F#, open the namespaces above and
`Axiotypic.Statistics.Bayesian.FSharp`, and write `open type Axiotypic.Statistics.Bayesian.Functions`.

```csharp
double[] days = [0, 1, 3, 7, 14];
int[] recalled = [51, 44, 35, 22, 12]; // Out of 60 people on each day.

var model = new Model();
var start = model.Parameter("start", new Uniform(0, 1));
var rate = model.Parameter("rate", new Exponential(1));
model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial(recalled, 60));

var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1)).GetFitOrThrow();
foreach (var estimate in fit.Estimates)
{
    Console.WriteLine($"{estimate.Name}: {estimate.Value:F3} ± {estimate.StandardError:F3}");
}

Console.WriteLine($"Log likelihood: {fit.LogLikelihood:F4}");
Console.WriteLine($"Searches that agree: {fit.SearchesThatAgree} of {fit.Searches}");
```

```fsharp
let days = [| 0.; 1.; 3.; 7.; 14. |]
let recalled = [| 51; 44; 35; 22; 12 |] // Out of 60 people on each day.

let model =
    bayes {
        let! start = parameter "start" (Uniform(0., 1.))
        let! rate = parameter "rate" (Exponential 1.)
        let share = start * Exp(-rate * days)
        do! observeSuccesses "recalled" (Binomial share) (Response.Binomial(recalled, 60))
    }
    |> build

let fit = model.FitMaximumLikelihood(BestFitOptions 1UL).GetFitOrThrow()

for estimate in fit.Estimates do
    printfn $"{estimate.Name}: {estimate.Value:F3} ± {estimate.StandardError:F3}"

printfn $"Log likelihood: {fit.LogLikelihood:F4}"
printfn $"Searches that agree: {fit.SearchesThatAgree} of {fit.Searches}"
```

Both print:

```text
start: 0.834 ± 0.039
rate: 0.110 ± 0.016
Log likelihood: -10.9194
Searches that agree: 32 of 32
```

The number after ± is the **standard error**. It says roughly how much the estimate would vary if you collected the data
again in the same way.

Two kinds of model need something else from you:

- **A parameter without a prior.** `FreeParameter` has none, so
  [name a value for the searches to start from](#choose-where-the-searches-start).
- **A model that uses `AddLogDensity`.** `FitMaximumLikelihood` refuses it, because the library cannot tell whether a term
  describes the data. Declare the data with `Observe` or [`ObserveLogLikelihoods`](#supply-log-likelihoods-directly) instead.

### Choose where the searches start

If a parameter has no prior, or you know roughly where its best value lies, name a starting value for it. Write the value
as you would read it from the estimates. Each search draws the other parameters from their priors. Here `rate` has no
prior, and the data are those of the recall model:

```csharp
var free = new Model();
var share = free.Parameter("start", new Uniform(0, 1)) * Exp(-free.FreeParameter("rate") * days);
free.Observe("recalled", new Binomial(share), Response.Binomial(recalled, 60));

var first = new Dictionary<string, double[]> { ["rate"] = [0.1] };
var same = free.FitMaximumLikelihood(new BestFitOptions(Seed: 1), [first]).GetFitOrThrow();
```

```fsharp
let free = Model()
let share = free.Parameter("start", Uniform(0., 1.)) * Exp(-free.FreeParameter("rate") * days)
free.Observe("recalled", Binomial share, Response.Binomial(recalled, 60))

let first = readOnlyDict [ "rate", [| 0.1 |] ]
let same = free.FitMaximumLikelihood(BestFitOptions 1UL, [| first |]).GetFitOrThrow()
```

The estimates are the same as before.

Searches that start close together are less able to find another peak, so their agreement says less. To give each search
its own values, pass one set per search. If one set names every parameter, all the searches would be the same. The
method then throws, unless `Searches` is 1. The rules for the values are
[those for the chains of a fit](Sampling.md#choose-where-the-chains-start).

### When there is no best fit

`GetFitOrThrow` throws an exception if the data give no best fit. To handle that case, match the result.

Two examples follow. In the first, all 20 of 20 tries succeed. In the second, three groups share a mean and a spread.

```csharp
var certain = new Model();
var p = certain.Parameter("p", new Uniform(0, 1));
certain.Observe("hits", new Binomial(p), Response.Binomial([20], 20));

int[] hits = [12, 17, 6]; // Out of 20 tries in each group.
var groups = new Model();
var mean = groups.Parameter("mean", new Normal(0, 1.5));
var spread = groups.Parameter("spread", new HalfNormal(1));
var z = groups.Parameter("z", new Normal(0, 1), new Dimension("group", 3));
groups.Observe("hits", new Binomial(Logistic(mean + (spread * z))), Response.Binomial(hits, 20));

static string Describe(Model model) => model.FitMaximumLikelihood(new BestFitOptions(Seed: 1)) switch
{
    BestFit fit => string.Join(", ", fit.Estimates.Select(e => $"{e.Name} = {e.Value} ({e.Position})")),
    FlatLikelihood => "The data do not settle every parameter.",
    SeveralBestFits several => $"{several.Fits.Count} different fits are equally good.",
    SearchStopped => "No search ended at a clear best fit.",
};

Console.WriteLine(Describe(certain));
Console.WriteLine(Describe(groups));
```

```fsharp
let certain =
    bayes {
        let! p = parameter "p" (Uniform(0., 1.))
        do! observeSuccesses "hits" (Binomial p) (Response.Binomial([| 20 |], 20))
    }
    |> build

let groups =
    bayes {
        let! mean = parameter "mean" (Normal(0., 1.5))
        let! spread = parameter "spread" (HalfNormal 1.)
        let! z = parameterOn "z" (Dimension("group", 3)) (Normal(0., 1.))
        let logOdds = mean + spread * z
        do! observeSuccesses "hits" (Binomial(Logistic logOdds)) (Response.Binomial([| 12; 17; 6 |], 20))
    }
    |> build

let describe (model: Model) =
    match model.FitMaximumLikelihood(BestFitOptions 1UL).Value with
    | :? BestFit as fit ->
        fit.Estimates
        |> Seq.map (fun e -> $"{e.Name} = {e.Value} ({e.Position})")
        |> String.concat ", "
    | :? FlatLikelihood -> "The data do not settle every parameter."
    | :? SeveralBestFits as several -> $"{several.Fits.Count} different fits are equally good."
    | _ -> "No search ended at a clear best fit."

printfn $"{describe certain}"
printfn $"{describe groups}"
```

Both print:

```text
p = 1 (AtEdge)
The data do not settle every parameter.
```

- **The best value is at the edge of the range.** In `certain` the best probability is 1. The log likelihood is still
  rising there, so its curvature gives no standard error, and `StandardError` is null. Report the probability as 1,
  without a standard error.
- **Many values fit equally well.** In `groups` five unknowns describe three shares of hits. If you double the spread and
  halve the three numbers that it multiplies, every probability stays the same. To estimate a spread between groups,
  [give the group effects a prior](Groups.md) and sample. For a best fit, use `GeneralizedLinearMixedModel` from the
  [regression library][regression]. It averages over the group effects, so the spread has a best value.

### Check the estimates

- **A higher peak that no search found.** All the searches can end at the same lower peak, and then they all agree. Repeat
  the call with other seeds and more `Searches`. This makes a miss less likely, but
  [no number of searches rules it out](../docs/bayesian-best-fit.md#a-peak-that-no-search-found).
- **A standard error near an edge.** The position `NearEdge` means that the estimate plus or minus 1.96 standard errors
  goes past the edge of the range. The standard error [can then mislead](../docs/bayesian-best-fit.md#standard-errors-near-an-edge).
  Give each unknown a prior that you believe, and [sample the model](src/Axiotypic.Statistics.Bayesian/README.md) instead.

### Compare two models

- **A likelihood ratio test** compares a model with a simpler one that is a special case of it. Fit both to the same
  data. Twice the difference between their log likelihoods has approximately a chi-squared distribution if the simpler
  model is right. Its degrees of freedom are the number of extra parameters. The approximation fails if the simpler model
  puts a parameter at the edge of its range, such as a rate of zero.
- **AIC** is 2k − 2 × log likelihood, where k is the number of free parameters, `fit.ParameterCount`. Lower is better.
  The recall model has 2 × 2 + 2 × 10.9194, or 25.84. Three proportions that sum to one give three estimates but only
  two free parameters. For counts of 10, 20 and 30, the log likelihood at the best fit is −4.15435, so AIC is 12.31.
- **BIC** replaces 2k with k × ln(n), where n is the number of observations. The recall data have five rows but 300
  answers, so say which number you use.

## Find the peak of the posterior

The **posterior** combines the prior with the data. It says how plausible each parameter value is once you have both.
Stan's [`optimize`][stan-optimize], PyMC's [`find_MAP`][pymc-find-map] and R's [`quap`][quap] look for its peak, which is
also called the posterior mode or the maximum a posteriori (MAP) estimate. `FitMaximumLikelihood` maximizes the
probability of the data. The prior matters there only through the range that it allows.

To find the peak of the posterior, climb the log density of a compiled model with
[`Lbfgs`](../numerics/Optimization.md#l-bfgs). First choose a scale, because the peak of a density depends on it. Suppose
six of nine tries succeed, and the prior for the chance of success is `Beta(2, 2)`, which favors values near 0.5. There
are then three answers:

| Method | Estimate | What is highest there |
| --- | --- | --- |
| `FitMaximumLikelihood` | 6/9 = 0.667 | The probability of the data |
| `Lbfgs`, with the prior added by hand | 7/11 = 0.636 | The posterior density of the chance, as in Stan by default |
| `Lbfgs`, with the prior in `Parameter` | 8/13 = 0.615 | The posterior density of the log odds, as in Stan with `jacobian = true` |

None of them is wrong. They answer different questions. This program finds all three:

```csharp
using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

var model = new Model();
var chance = model.Parameter("chance", new Beta(2, 2));
model.Observe("successes", new Binomial(chance), Response.Binomial([6], 9));

var byHand = new Model();
var share = Logistic(byHand.FreeParameter("logOdds"));
byHand.AddLogDensity(Log(share) + Log(1 - share)); // Beta(2, 2), without its constant.
byHand.Observe("successes", new Binomial(share), Response.Binomial([6], 9));

var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1)).GetFitOrThrow();
Console.WriteLine($"Best fit: {fit["chance"].Value:F3}");
Console.WriteLine($"Peak for the chance: {Peak(byHand):F3}");
Console.WriteLine($"Peak for the log odds: {Peak(model):F3}");

// Climbs from log odds of zero, and converts the peak to a chance.
static double Peak(Model model)
{
    var target = model.Compile();
    var search = Lbfgs.Minimize((point, gradient) =>
    {
        // Lbfgs looks for the lowest point, so turn the density upside down.
        var value = target.Evaluate(point, gradient);
        TensorPrimitives.Negate(gradient, gradient);
        return -value;
    }, [0]);
    return search.Converged ? 1 / (1 + Math.Exp(-search.Point.Span[0]))
        : throw new InvalidOperationException($"The search stopped with {search.Status}.");
}
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Numerics.Optimization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let model =
    bayes {
        let! chance = parameter "chance" (Beta(2., 2.))
        do! observeSuccesses "successes" (Binomial chance) (Response.Binomial([| 6 |], 9))
    }
    |> build

let byHand =
    bayes {
        let! logOdds = freeParameter "logOdds"
        let share = Logistic logOdds
        do! addLogDensity (Log share + Log(1. - share)) // Beta(2, 2), without its constant.
        do! observeSuccesses "successes" (Binomial share) (Response.Binomial([| 6 |], 9))
    }
    |> build

// Climbs from log odds of zero, and converts the peak to a chance.
let peak (model: Model) =
    let target = model.Compile()

    let objective =
        ObjectiveGradient(fun point gradient ->
            // Lbfgs looks for the lowest point, so turn the density upside down.
            let value = target.Evaluate(point, gradient)
            TensorPrimitives.Negate<float>(gradient, gradient)
            -value)

    let search = Lbfgs.Minimize(objective, ReadOnlySpan [| 0. |])

    if not search.Converged then failwith $"The search stopped with {search.Status}."

    1. / (1. + exp -search.Point.Span[0])

let fit = model.FitMaximumLikelihood(BestFitOptions 1UL).GetFitOrThrow()
let best = fit["chance"]
printfn $"Best fit: {best.Value:F3}"
printfn $"Peak for the chance: {peak byHand:F3}"
printfn $"Peak for the log odds: {peak model:F3}"
```

Both print:

```text
Best fit: 0.667
Peak for the chance: 0.636
Peak for the log odds: 0.615
```

**Why the scale matters.** A density is an amount of probability per unit of a scale. The log odds of a chance p are
ln(p / (1 − p)). They stretch the scale near 0 and 1: from 0.5 to 0.6 is 0.4 units of log odds, but from 0.89 to 0.99 is
2.5. The same probability then covers more units, so the density there is lower, and the peak moves toward 0.5. The
factor that accounts for this is called the **Jacobian**. Here it is p(1 − p). The probability of the data is not a
density of the chance, so a change of scale leaves the best fit where it is.

**How the two models differ.** `Parameter` gives the chance a coordinate without limits, its log odds, and
[`Evaluate`][compiled-model] includes the Jacobian. `FreeParameter` is a number without limits or a prior. If you convert
it to a chance yourself, nothing adds the Jacobian, so the peak is that of the density of the chance. If every parameter
can take any real value, no scale changes, and both ways give the same peak.

For another model, start `Lbfgs` from one value for each coordinate. `target.Parameters` gives their order and the scale
of each, which you need to convert the peak back.

Before you use a peak:

- **Check it yourself.** This recipe searches from one point and does not check the curvature. `Converged` says only that
  the slope is close to zero. That is also true at a lower peak, and in a dip between two peaks.
  `FitMaximumLikelihood` searches from several points and checks that the log likelihood falls in every direction
  from the best one.
- **Do not sample `byHand`.** Without the Jacobian, its draws match a flat prior for the chance and not `Beta(2, 2)`.
- **Use `Sample` for estimates and intervals.** A peak can be far from the typical values of the posterior, above all
  with many parameters. Take 100 independent values, each with a standard normal distribution. The peak is at zero for
  all of them. But the distance from there to a draw, the square root of the sum of the 100 squares, is usually about 10.

## Execution and validation

[Expressions][expr] support arithmetic, negation, scalar broadcasting, constants and the
[functions][functions] for logarithms, exponentials, logistic and normal probabilities, sums, sums of logarithms,
gathers, design columns and fixed matrix products. Match vector lengths exactly except for single values. Keep all
parameters in the same model and connect each to the target.

Use `LogLogistic(x)` and `Log1mLogistic(x)` for success and failure log probabilities. With a normal probability, use
`LogPhi(x)` and `LogPhi(-x)`. The graph also recognizes `Log(Logistic(x))`, `Log(1 - Logistic(x))`, `Log(Phi(x))`,
`Log(1 - Phi(x))` and `Log(Exp(x))` directly. This keeps log values and gradients finite even when a separately computed
probability would round to zero or one. A binomial likelihood of `Phi(x)` or `1 - Phi(x)` also uses x itself.

[Compilation][compiled-model] walks the graph iteratively and gives each distinct node one slice of
storage. It evaluates nodes in dependency order and propagates derivatives in reverse order, as described
by [Baydin et al.](https://jmlr.org/papers/v18/17-468.html). Each operation runs over its whole slice
with `TensorPrimitives`. Exponentials and logarithms use its vector approximations, which are within a few
units in the last place of `Math.Exp` and `Math.Log` and can vary with the processor's vector support.

In the density, a sum with a value for each row joins its lookups, products and inner sums into one step if nothing else
reads them. An example is `a + (b * x) + level[group] + (slope[group] * x)`. Each term then goes straight into the result
and needs no storage. The additions keep the order of the expression. An operation keeps its own step if the derivatives
of a parameter would otherwise add up in another order. The [measurements][row-sum-timings] compare this with a step for
each operation.

A sum of 4,096 or more rows that is added straight into the density, such as the likelihood of an `Observe` call, runs
in [blocks][row-blocks] of 1,024 rows instead. Each block runs forward and then backward while its values are still in
the processor's cache. The model alone decides the blocks and the order in which their results are added, so the number
of threads does not change the result. The [measurements][row-block-timings] compare blocks with whole vectors. Other
calculations run as a whole, among them:

- a Gaussian process
- a binomial likelihood of a probability that is neither
  [converted to log odds](Likelihoods.md#fit-counts-with-any-probability) nor a normal probability from `Phi`
- a beta prior, or a gamma, inverse gamma, exponential, Student t or half-Student t distribution, with an input that has
  one value per element
- a multivariate normal likelihood
- a vector of rows that two sums use, before the blocks of each sum read it

The two-span call rents private workspace. It and the call below run on the calling thread.
For repeated calls, allocate `new double[target.WorkspaceLength]` once and pass it as a third argument.
Each simultaneous evaluation needs its own gradient and scratch space. A non-finite graph value or final gradient
rejects the position with negative infinity and a NaN gradient. The one exception is
[the logarithm of zero](#add-up-probabilities-stored-as-logarithms). Check for rejection before using the derivative.

[change-year]: samples/ChangeYear/README.md
[change-csharp]: samples/ChangeYear/ChangeYearModel.cs
[change-fsharp]: samples/ChangeYear/ChangeYear.fsx
[normal-mixture]: samples/NormalMixture/README.md
[mixture-csharp]: samples/NormalMixture/NormalMixtureModel.cs
[mixture-fsharp]: samples/NormalMixture/NormalMixture.fsx
[custom-sample]: samples/CustomDistribution/README.md
[custom-csharp]: samples/CustomDistribution/CustomDistribution.cs
[custom-fsharp]: samples/CustomDistribution/CustomDistribution.fsx
[diffusion]: samples/Diffusion/README.md
[diffusion-checks]: samples/Diffusion/README.md#how-we-checked-it
[stan-optimize]: https://mc-stan.org/docs/2_40/reference-manual/optimization.html
[pymc-find-map]: https://www.pymc.io/projects/docs/en/stable/api/generated/pymc.find_MAP.html
[quap]: https://github.com/rmcelreath/rethinking/blob/63705e7fffb809f5a90bd2e641803840448bdb16/man/quap.Rd#L5-L26
[regression]: ../numerics/src/Axiotypic.Statistics.Regression/README.md
[expr]: src/Axiotypic.Statistics.Bayesian/Expr.cs
[functions]: src/Axiotypic.Statistics.Bayesian/Functions.cs
[compiled-model]: src/Axiotypic.Statistics.Bayesian/CompiledModel.cs
[row-blocks]: src/Axiotypic.Statistics.Bayesian/CompiledModel.RowBlocks.cs
[row-block-timings]: benchmarks/Row-blocks-performance.md
[row-sum-timings]: benchmarks/GradientSteps/README.md
