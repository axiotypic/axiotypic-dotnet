# Write the kinds of model in *Statistical Rethinking*

Richard McElreath's *Statistical Rethinking* teaches Bayesian models with code in R. How do you write the same kinds of
model in C# or F#?

The sample has four examples of its own. Each one uses a method that the second edition teaches. The last column names
the models in the book to compare it with. All the data are simulated or invented.

| Example | Question | What it shows | Compare with |
| --- | --- | --- | --- |
| Heating | How much heat does a building use, given two thermometers on one wall? | A linear regression | m6.1 |
| Couriers | Which courier is on time more often, overall and on each kind of route? | One parameter for each category | m11.7 and m11.8 |
| Trays | What share of seeds sprouts in each of 45 trays? | Estimates that share information between groups | m13.3 |
| Helpline | How often is a phone line down, if you only see the number of calls? | A likelihood that the library does not have | m12.3 |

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

The book uses an R package, [rethinking][package]. Its functions `quap` and `ulam` take a model as a list of formulas.
Here you declare each part in order, and a parameter must exist before you use it. So the priors come first and the data
come last. The left column shows how you would write parts of this sample for that package.

| For `ulam` in R | In C# | In F#, inside `bayes { }` |
| --- | --- | --- |
| `noise ~ dexp(0.2)` | `var noise = model.Parameter("noise", new Exponential(0.2));` | `let! noise = parameter "noise" (Exponential 0.2)` |
| `skill[courier] ~ dnorm(0, 2)` | `var skill = model.Parameter("skill", new Normal(0, 2), Dimension.ForGroups(courier));` | `let! skill = parameterBy "skill" courier (Normal(0., 2.))` |
| `skill[courier]` in a formula | `ByRow(courier, skill)` | `byRow courier skill` |
| `slope * x` | `slope * Expr.Constant(x)` | `slope * Expr.Constant x` |
| `mean <- level + effect` | `var mean = level + effect;` | `let mean = level + effect` |
| `logit(p) <- x` | `var p = Logistic(x);` | `let p = Logistic x` |
| `heat ~ dnorm(mean, noise)` | `model.Observe("heat", new Normal(mean, noise), heat);` | `do! observeValues "heat" (Normal(mean, noise)) heat` |
| `sprouted ~ dbinom(seeds, p)` | `model.Observe("sprouted", new Binomial(p), Response.Binomial(sprouted, seeds));` | `do! observeSuccesses "sprouted" (Binomial p) (Response.Binomial(sprouted, seeds))` |

After the fit, these calls do the same work in both languages.

| In R | Here |
| --- | --- |
| `precis`, which shows 89% intervals | `fit.Summary(0.89)`. Without a number you get 90% |
| `extract.samples` | `fit["skill"].Draws()` |
| `link` | `model.PredictExpectedResponse(fit)` |
| `sim` | `model.Simulate(fit, seed)` |
| `PSIS` | `model.LogLikelihood(fit, "sprouted").Loo()` |

For a binomial outcome, `link` gives a probability. `PredictExpectedResponse` gives the expected count, which is the
number of trials times that probability.

## Read the output

Both programs print the same lines. Each table gives the posterior mean and standard deviation, a 90% interval and four
checks on the sampler. [How to read the table][table] explains those checks. If a fit fails a check, the program prints
a line that starts with `Check:`.

### Heating

```text
name             mean       sd      5%    95%    mcse  ess bulk  ess tail   rhat
north           -0.49    1.944  -3.629  2.783   0.053      1337      1413  1.002
south           -1.50    1.939  -4.761  1.628   0.053      1334      1371  1.001
north + south  -1.994  0.09368  -2.146  -1.84  0.0019      2436      2253  1.002
```

The two thermometers hang on the same wall, so their readings are almost equal. The data settle the sum of the two
slopes, but say little about how to split it. The standard deviation of each slope is about 20 times that of the sum. In
the simulation, each extra degree lowers the heat by 2. `Deterministic` records the sum at each draw, so it gets a row
of its own.

The book fits its early models with `quap`, which finds the peak of the posterior and draws a normal curve around it.
This library has no `quap`. `Sample` draws from the posterior itself, and takes longer.

### Couriers

```text
Couriers
name            mean       sd       5%      95%     mcse  ess bulk  ess tail   rhat
Red - Blue     0.691   0.1109    0.509   0.8743   0.0011     10894      9281  1.000

Couriers by route
name            mean      sd        5%     95%    mcse  ess bulk  ess tail   rhat
skill[Red]     -0.39  0.5309    -1.269  0.4983   0.015      1200      1445  1.003
ease[city]      0.81   0.531  -0.07683   1.694   0.015      1201      1494  1.003
Red - Blue    -0.059  0.1339   -0.2808  0.1587  0.0011     14961     12596  1.000
```

Overall, Red delivers 50% of its parcels on time and Blue delivers 33%, so the first model finds a clear gap. The gap
compares log odds, where 0 means equal chances. But most of Blue's parcels go to the island, where both couriers are
often late. The second model adds a parameter for each kind of route. Its interval for the gap includes 0.

`skill[Red]` and `ease[city]` have wide intervals in the second model. You can add a number to every `skill` and
subtract it from every `ease` without changing any probability, so only the priors limit the levels. Read the difference
and not the levels.

### Trays

```text
Mean error in trays of 4: 0.132 from the share that sprouted, 0.088 from the model
Mean error in trays of 12: 0.131 from the share that sprouted, 0.089 from the model
Mean error in trays of 40: 0.050 from the share that sprouted, 0.046 from the model
```

The program simulates the trays, so it knows the true chance of sprouting in each one. The prior for each tray has a
mean and a standard deviation that the model also estimates. That pulls an extreme tray toward the others, and pulls
hardest where there are few seeds. The model cuts the mean error by about a third in trays of 4 and of 12, and by less
in trays of 40. This is one simulated dataset, so other seeds of the random numbers give other errors.

### Helpline

```text
name          mean       sd      5%     95%     mcse  ess bulk  ess tail   rhat
down        0.2330  0.04012  0.1655  0.2986   0.0009      2011      1974  1.001
rate         2.086     0.14   1.857   2.317   0.0032      1944      2068  1.002
quiet days  0.3295  0.03253  0.2767   0.383  0.00064      2565      2418  1.001
```

In the simulation, the line is down on 25% of days. On the other days it gets two calls on average. A day with no calls
can be of either kind. Both true values lie inside their intervals. `quiet days` is the share of days without a call
that the model expects. The data have 0.330.

This is a zero-inflated Poisson distribution. The library does not have one, so the program writes the log probability
of each day and passes it to `ObserveLogLikelihoods`. `LogAddExp` adds the two ways to get no calls.

## Watch for these differences

- **Count from zero.** R counts from 1 and `Gather` counts from 0. If you copy codes from R, `Gather(skill, codes)`
  fails only if a code is too large. Otherwise it uses the wrong parameters without an error. Build a `GroupIndex` from
  the names and use `ByRow`. It works out the codes for you, and refuses a grouping that does not match the parameter.
- **Your own likelihood cannot simulate.** After `ObserveLogLikelihoods` you can fit the model and compare it with
  others. `Simulate` and `PredictExpectedResponse` throw, because the library knows only the log probabilities. Record
  what you need with `Deterministic`, as `quiet days` does here.
- **In F#, name a sum before you pass it to a distribution.** `Normal(a + b, 1.)` does not compile. First write
  `let mean = a + b`, and then `Normal(mean, 1.)`. Bind an array of positions in the same way before `Gather`.
- **The draws differ from R.** The two programs here agree with each other at the same seed. Stan and `quap` use other
  random numbers and other methods, so compare results within their Monte Carlo error.

## Write other models

Some models in the book need a distribution that the library does not have. You can build these from expressions.

| In the book | What to use |
| --- | --- |
| Beta-binomial and gamma-Poisson outcomes, chapter 12 | `BetaBinomial.FromMeanAndConcentration` and `NegativeBinomial` |
| Categorical outcomes, chapter 11 | Subtract `LogSumExp` of the scores, choose each row's category with `Gather` and call `ObserveLogLikelihoods` |
| Ordered outcomes, chapter 12 | A `FreeParameter` for the cut points, with their prior in `AddLogDensity`, then `ObserveLogLikelihoods` |
| A Dirichlet prior, chapter 12 | Divide independent `Gamma` parameters by their sum |
| Correlated varying effects, chapter 14 | `GroupEffects` with `GaussianGroupPrior.Correlated` |
| Missing values, chapter 15 | A parameter for each missing value, joined to the known ones with `Concat` |

For more on distributions of your own, see [CustomDistribution](../CustomDistribution/) and
[NormalMixture](../NormalMixture/). [Globe](../Globe/) answers the question that opens the book.

## Check the results

The [sample tests](../../test/Axiotypic.Bayesian.Samples.Tests/RethinkingSampleTests.cs) compare all five posteriors
with [numerical integration](../../test/Axiotypic.Bayesian.Samples.Tests/ReferenceValues/README.md#rethinking). They
have not been compared with R.

## License of the book's code

The `rethinking` package holds the book's code and data under GPL-3.0 or later. This repository uses the MIT license, so
the sample contains neither. If you translate the book's own code, the terms of the GPL may apply to your translation.

[package]: https://github.com/rmcelreath/rethinking
[table]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/src/Axiotypic.Bayesian/README.md#read-a-summary-table
