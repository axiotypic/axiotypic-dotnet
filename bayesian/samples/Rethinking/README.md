# Translate models from *Statistical Rethinking*

Richard McElreath's *Statistical Rethinking* teaches Bayesian models with code in R. How do you write the same models in
C# or F#?

The sample fits four kinds of model from the second edition. Each one shows a different part of the translation. The
names, such as m6.1, are the book's, so you can compare the code with [the R original][code] and with the
[Julia version][julia] that it is adapted from. All the data are made up. The programs simulate three of the datasets,
and the admissions counts are invented.

| Model | Question | What the translation shows |
| --- | --- | --- |
| m6.1 | How well can you predict height from two legs of almost equal length? | A linear regression |
| m11.7 and m11.8 | Do men and women have the same chance of admission, overall and within departments? | One parameter for each category |
| m13.3 | What share of tadpoles survives in each of 60 ponds? | Estimates that share information between groups |
| m12.3 | How often do the monks drink instead of copying manuscripts? | A likelihood that the library does not have |

## Run the sample

From the repository root, run [Rethinking.cs](Rethinking.cs) or [Rethinking.fsx](Rethinking.fsx) with the .NET SDK. Both
commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/Rethinking/Rethinking.cs -c Release --
dotnet fsi bayesian/samples/Rethinking/Rethinking.fsx
```

On macOS and Linux, run `./bayesian/samples/Rethinking/Rethinking.cs` or `./bayesian/samples/Rethinking/Rethinking.fsx`
directly.

## Match the notation

The book writes a model as a list of formulas for `quap` or `ulam`. Here you declare each part in order, and a parameter
must exist before you use it. So the priors come first and the data come last.

| In R | In C# | In F#, inside `bayes { }` |
| --- | --- | --- |
| `sigma ~ dexp(1)` | `var sigma = model.Parameter("sigma", new Exponential(1));` | `let! sigma = parameter "sigma" (Exponential 1.)` |
| `a[gid] ~ dnorm(0, 1.5)` | `var a = model.ParameterBy("a", new Normal(0, 1.5), gender);` | `let! a = parameterBy "a" gender (Normal(0., 1.5))` |
| `a[gid]` in a formula | `a[gender]` | `a[gender]` |
| `b * x` | `b * x` | `b * x` |
| `mu <- a + b * x` | `var mu = ...` | `let mu = ...` |
| `logit(p) <- a` | `Logistic(a)` | `Logistic a` |
| `height ~ dnorm(mu, sigma)` | `model.Observe("height", new Normal(mu, sigma), height);` | `do! observeValues "height" (Normal(mu, sigma)) height` |
| `admit ~ dbinom(n, p)` | `model.Observe("admit", new Binomial(p), Response.Binomial(admit, n));` | `do! observeSuccesses "admit" (Binomial p) (Response.Binomial(admit, n))` |
| `precis(fit)` | `fit.Summary(0.89)` | `fit.Summary 0.89` |
| `extract.samples(fit)$sigma` | `fit["sigma"].ToArray()` | `fit["sigma"].ToArray()` |
| `extract.samples(fit)$a[, 1]` | `fit["a"].ToArray(0)` | `fit["a"].ToArray 0` |
| `link(fit)` | `model.PredictExpectedResponse(fit)` | `model.PredictExpectedResponse fit` |
| `sim(fit)` | `model.Simulate(fit, seed)` | `model.Simulate(fit, seed)` |
| `PSIS(fit)` | `model.LogLikelihood(fit, "admit").Loo()` | `model.LogLikelihood(fit, "admit").Loo()` |

For a binomial outcome, `link` gives a probability. `PredictExpectedResponse` gives the expected count, which is the
number of trials times that probability.

## Read the output

Both programs print the same lines. Each model has its own heading. Its table gives the posterior mean and standard
deviation, the 89% interval that the book uses, and four checks on the sampler. [How to read the table][table] explains
those checks. The line below the table says whether the fit passed every sampling check. If it did not, each problem
gets a line that starts with `Warning:`.

The output of m6.1 below is complete. For the other models, you see only the lines that the text discusses. The numbers
come from an x64 processor with AVX2. The last digits can differ on another processor, because the library's
[approximations of exponentials and logarithms][approximations] depend on its vector instructions.

### Two legs, m6.1

```text
m6.1
====

Divergences: 0

89% central interval

name      mean       sd     5.5%   94.5%    mcse  ess bulk  ess tail  rank R-hat
-------  -----  -------  -------  ------  ------  --------  --------  ----------
a        0.487   0.3019  0.01657  0.9706  0.0066      2086      1922       1.001
bl        0.86     1.98   -2.293   4.089   0.051      1539      1694       1.001
br        1.27    1.977   -1.912   4.408    0.05      1546      1713       1.001
sigma    0.625  0.04509   0.5579  0.6998   0.001      1875      1843       1.001
bl + br  2.126  0.06771    2.018   2.233  0.0015      2142      2096       1.001

Limits interpolate between sorted draws (Linear).

Every sampling check ran and found no problem. This does not prove that the sampler reached every region.
```

The two legs carry almost the same information. The data settle the sum of the two slopes, but say little about how to
split it. The standard deviation of each slope is about 29 times that of the sum. `Deterministic` records the sum at
each draw, so it gets a row of its own.

The book fits this model with `quap`, which finds the peak of the posterior and draws a normal curve around it. This
library has no `quap`. `Sample` draws from the posterior itself, and takes longer. The likely pairs of slopes lie on a
long, narrow ridge. The sampler needs long paths to cross it, so this fit raises the limit on their length.

### Admissions, m11.7 and m11.8

```text
m11.7
=====

name              mean       sd     5.5%    94.5%     mcse  ess bulk  ess tail  rank R-hat
-------------  -------  -------  -------  -------  -------  --------  --------  ----------
male - female    0.688   0.1102   0.5128   0.8643    0.001     11685      9768       1.000

m11.8
=====

name             mean      sd     5.5%    94.5%    mcse  ess bulk  ess tail  rank R-hat
-------------  ------  ------  -------  -------  ------  --------  --------  ----------
a[male]         -0.25  0.6864   -1.334   0.8422    0.02      1157      1592       1.006
delta[A]         0.67  0.6881  -0.4208    1.768    0.02      1163      1621       1.006
male - female  -0.064   0.134  -0.2784   0.1482  0.0011     15873     11527       1.000
```

The book uses real counts from Berkeley. The counts here are invented, but show the same reversal. Overall, 50% of the
men and 33% of the women get in, and m11.7 finds a clear gap. The gap compares log odds, where 0 means equal chances.
Most of the women apply to department C, which admits few people. m11.8 adds a parameter for each department. Its
interval for the gap includes 0.

`a[male]` and `delta[A]` have wide intervals in m11.8. You can add a number to every `a` and subtract it from every
`delta` without changing any probability, so only the priors limit the levels. Read the difference and not the levels.

### Ponds, m13.3

```text
Mean error in ponds of 5: 0.153 from the raw share, 0.099 from the model
Mean error in ponds of 10: 0.091 from the raw share, 0.084 from the model
Mean error in ponds of 25: 0.072 from the raw share, 0.069 from the model
Mean error in ponds of 35: 0.037 from the raw share, 0.037 from the model
```

The program simulates the ponds, so it knows the true chance of survival in each one. The prior for each pond has a mean
and a standard deviation that the model also estimates. That pulls an extreme pond toward the others, and pulls hardest
where there are few tadpoles. The model cuts the mean error by about a third in the smallest ponds. It makes no visible
difference in the largest. This is one simulated dataset, so other seeds give other errors.

### Monks, m12.3

```text
name     mean       sd      5.5%   94.5%     mcse  ess bulk  ess tail  rank R-hat
-----  ------  -------  --------  ------  -------  --------  --------  ----------
drink   0.149  0.05169   0.06506   0.231   0.0015      1228      1624       1.002
rate    1.041  0.08219    0.9153   1.183   0.0023      1263      1492       1.001
zeros  0.4513  0.02551     0.411  0.4926  0.00049      2708      2097       1.003
```

In the simulation, the monks drink on 20% of days and finish one manuscript on an average working day. A day with no
manuscript can be of either kind. Both true values lie inside their intervals. `zeros` is the share of days with no
manuscript that the model expects. The data have 0.452.

The library has no zero-inflated Poisson distribution, so the program writes the log probability of each day and passes
it to `ObserveLogLikelihoods`. `LogAddExp` adds the two ways to get a zero.

## Watch for these differences

- **Count from zero.** R counts from 1, but `a[0]` is the first element here. If you copy codes from R, `a[codes]` fails
  only if a code is too large. Otherwise it uses the wrong parameters without an error. Build a `GroupIndex` from the
  names and write `a[gender]`. It works out the codes for you, and refuses a grouping that does not match the parameter.
- **Your own likelihood cannot simulate.** After `ObserveLogLikelihoods` you can fit the model and compare it with
  others. `Simulate` and `PredictExpectedResponse` throw, because the library knows only the log probabilities. Record
  what you need with `Deterministic`, as `zeros` does here. To simulate counts, [define a distribution of
  counts](../../Custom-models.md#define-a-distribution-of-counts) and give it a function that draws one.
- **In F#, name a sum before you pass it to a distribution.** `Normal(a + b, 1.)` does not compile. First write
  `let mean = a + b`, and then `Normal(mean, 1.)`.
- **The draws differ from R.** The two programs here agree with each other at the same seed. Stan and `quap` use other
  random numbers and other methods, so compare results within their Monte Carlo error.

## Translate other models

Some models in the book need a distribution that the library does not have. You can build these from expressions.

| In the book | What to use |
| --- | --- |
| `dbetabinom` and `dgampois`, chapter 12 | `BetaBinomial.FromMeanAndConcentration` and `NegativeBinomial` |
| Categorical outcomes, chapter 11 | Subtract `LogSumExp` of the scores, look up each row's category by position and call `ObserveLogLikelihoods` |
| Ordered outcomes, `dordlogit`, chapter 12 | A `FreeParameter` for the cut points, with their prior in `AddLogDensity`, then `ObserveLogLikelihoods` |
| A Dirichlet prior, chapter 12 | Divide independent `Gamma` parameters by their sum |
| Correlated varying effects, chapter 14 | `GroupEffects` with `GaussianGroupPrior.Correlated` |
| Missing values, chapter 15 | A parameter for each missing value, joined to the known ones with `Concat` |

For more on distributions of your own, see [CustomDistribution](../CustomDistribution/) and
[NormalMixture](../NormalMixture/). [Globe](../Globe/) fits the book's first model.

## Check the results

The [sample tests](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/RethinkingSampleTests.cs) compare all five
posteriors with
[numerical integration](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#rethinking).
They have not been compared with R.

## Source and license

The programs are adapted from Max Lapan's [Julia version][julia] of the book's code, which has the MIT license. The
[notice](THIRD-PARTY-NOTICES.txt) names the models and the commit. The R original is part of the
[rethinking package][package], which has GPL-3.0 or later. Check those terms before you copy from it.

[approximations]: ../../Custom-models.md#execution-and-validation
[code]: https://xcelab.net/rmpubs/sr2/code.txt
[julia]: https://github.com/Shmuma/rethinking-2ed-julia
[package]: https://github.com/rmcelreath/rethinking
[table]: ../../Posterior-draws.md#read-a-summary-table
