# Write models of memory, choice and learning

You may know models of forgetting, of hits and false alarms, or of learning from rewards. How do you write them in C# or
F#?

The sample fits one model of each kind to data that it simulates or invents. The questions come from *Computational
Modeling of Cognition and Behavior* by Simon Farrell and Stephan Lewandowsky (2018). The code and the data are new, so
they do not match the book's.

| Model | Question | What the code shows |
| --- | --- | --- |
| Forgetting | How fast does each of 24 people forget a list of words? | Estimates that share information between people |
| Signal detection and a threshold model | Which one explains 60 hits and 11 false alarms better? | Two models of the same counts, and the Bayes factor between them |
| Learning from rewards | How fast do 20 people learn which of two options pays more often? | An ordinary loop that builds the model one trial at a time |

## Run the sample

From the repository root, run [BehaviorModels.cs](BehaviorModels.cs) or [BehaviorModels.fsx](BehaviorModels.fsx) with
the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/BehaviorModels/BehaviorModels.cs -c Release --
dotnet fsi bayesian/samples/BehaviorModels/BehaviorModels.fsx
```

## Find the code for an idea

| Idea | In C# | In F# | Where it runs |
| --- | --- | --- | --- |
| A power, (b t + 1) to the power −c | `Exp(-c * Log((b * t) + 1))` | `Exp(-c * Log(b * t + 1.))` | `Forgetting` |
| One rate per person, in a table with one row per test | `rate[people]` | `rate[people]` | `Forgetting` |
| A parameter between 0 and 1 in a least-squares fit | Fit its log odds, because `LevenbergMarquardt` has no bounds | The same | `LeastSquares` |
| The area under a normal curve, `pnorm` in R | `Phi((d / 2) - b)` | `Phi(d / 2. - b)` | `Detection` |
| A Bayes factor | `EstimateEvidence` for each model | The same | `Detection` |
| A value that each trial updates | `value += rate * (reward[t] - value)` in a `for` loop | `value <- value + rate * (reward[t] - value)` | [LearningModel.cs](LearningModel.cs) and `learn` |
| A choice and its response time | One number per trial, negative for one of the two choices | The same | [Diffusion](../Diffusion/) |
| Metropolis, Gibbs or JAGS | `model.Sample(options)` | `model.Sample options` | Every model |

The F# functions have the same names in lower case. In the loop, `value`, `rate` and `reward[t]` have one element per
person, so one line updates everybody. The sample also multiplies the change by 1 for the option that the person took
and by 0 for the other. [Translate models from *Statistical Rethinking*](../Rethinking/README.md#match-the-notation) has
a table for priors, regressions and predictions.

## Read the output

Both programs print the same lines. The excerpts below leave some of them out. [How to read the table][table] explains
the columns. The numbers come from an x64 processor with AVX2, and the last digits can differ on another processor.

### Forgetting

Each person studies 20 words. The chance of recalling a word after t days is `start × (b t + 1)^−rate`. All 24 people
share `start` and `b`, and each has a rate of their own. 16 people take tests after 1, 2, 4, 7, 14 and 28 days. The
other eight leave after the second test.

```text
name       mean       sd      5%     95%     mcse  ess bulk  ess tail  rank R-hat
-------  ------  -------  ------  ------  -------  --------  --------  ----------
start    0.9406  0.04101  0.8635  0.9945  0.00063      3913      4159       1.001
b         0.679   0.2171  0.3625   1.066   0.0033      4178      5264       1.001
typical   0.560  0.09763  0.4213  0.7378    0.002      2287      3576       1.001
spread    0.442  0.09824  0.3071  0.6195   0.0025      1510      2923       1.002

Mean error on day 28 after 6 tests: 0.024 with their own rates, 0.096 with the typical rate
Mean error on day 28 after 2 tests: 0.104 with their own rates, 0.133 with the typical rate
```

The program simulates the data, so it knows the true values. They are 0.95 for `start`, 0.8 for `b`, and 0.5 for both
`typical` and `spread`. All four lie inside their intervals. `typical` is the median rate in the population, and
`spread` is the standard deviation of the logarithm of the rate.

The last two lines compare the predicted share on day 28 with the true one. The model estimates the typical rate and the
spread together with every person's rate, so somebody with two tests borrows from the others. In this dataset a rate of
their own helps those eight people only a little. We also simulated and fitted 100 other datasets. There the mean error
for these people averaged 0.064 with their own rates and 0.110 with the typical rate. Their own rates were better in 91
of the 100.

#### Keep a least-squares fit in range

A common shortcut fits the same curve to the average share at each test by least squares. The program does this for the
16 people who took every test. It then draws 16 of them with replacement 200 times and fits the curve again each time.

```text
Fitted                 All people  Refits  Failed  Above 1  Largest
---------------------  ----------  ------  ------  -------  -------
Start itself                0.959     200      14       74     2.73
Log odds of the start       0.959     200       0        0     1.00
```

`start` is a probability, but `LevenbergMarquardt` does not know that. Of the 200 refits, 186 converged, and 74 of those
put it above 1. In 99 of the 100 other datasets, at least one refit that converged did. The first test comes a day after
the list, so nothing in the data shows the start directly. When b is large, the curve is close to
`start × b^−rate × t^−rate`. A larger b can then make up for a larger start, and the start can grow without limit.

The other 14 refits failed. The solver stopped at its iteration limit while the start was still growing, and by then one
had passed 400. Such a point is not a fit. Check `Converged` before you use a result, and count the failures instead of
hiding them. The last two columns leave them out.

Fit the log odds of the start, and turn them into a probability with `1 / (1 + Math.Exp(-x))`. The fit to all 16 people
is the same, every refit converges, and none leaves the range. A refit that would have gone above 1 now ends at 1 or
very close to it. So the largest values show where the range ends, and not what the data say.

You can also set bounds with [L-BFGS-B][bounds], or write a model and call [`FitMaximumLikelihood`][best-fit].
The Bayesian model above keeps the start in its range through its beta prior.

### Signal detection and a threshold model

One person looks for a faint signal. They say "yes" in 60 of 100 trials with a signal, and in 11 of 100 trials without
one. Two models can explain that.

- **Signal detection.** Every trial gives an impression of some strength, and the person says "yes" above a cutoff. `d`
  is how far a signal shifts the impression, and `b` is how far the cutoff lies above the midpoint. The chance of a hit
  is Φ(d/2 − b), and the chance of a false alarm is Φ(−d/2 − b). Φ is the area under a standard normal curve.
- **Threshold.** The person notices a signal with chance `t`. Otherwise they guess, and say "yes" with chance `g`. The
  chance of a hit is t + (1 − t) g, and the chance of a false alarm is g.

The priors are normal with mean 1 and standard deviation (SD) 1 for `d`, standard normal for `b`, and uniform from 0 to
1 for `t` and `g`.

```text
Prior SD of d  Log evidence  Threshold  Bayes factor  Error  Probability
-------------  ------------  ---------  ------------  -----  -----------
            1       -8.6891    -9.1098         1.523  0.013        0.604
            2       -9.2842    -9.1098         0.840  0.008        0.457
```

The evidence for a model is the average chance of the data over its prior. The Bayes factor is the ratio of the two. The
data are 1.5 times as likely under signal detection with the first prior, and less likely with the second. Numerical
integration gives 1.507 and 0.833. `Error` is one standard error of the simulation. `Probability` is the chance that
signal detection is right, if you thought both models equally likely before you saw the data and one of them must be
right.

**These data cannot tell the two models apart.** Both have two parameters for two rates, so both can match the counts
exactly. The Bayes factor then compares only how well each prior guessed the counts. To separate the models, ask the
same person to be more or less willing to say "yes" in several blocks of trials. The threshold model then predicts hit
rates that rise along a straight line as the false alarm rate rises, and signal detection predicts a curve.

### Learning from rewards

Each person chooses between two options in 60 trials. One pays in 80% of trials and the other in 20%, and they swap
after every 20 trials. A person keeps a value for each option, which starts at 0.5. After each trial the value of the
option that they took moves toward the reward, which is 1 or 0. The learning rate is the share of the gap that it
closes. The log odds of taking the first option are the difference between the two values times `sensitivity`.

```text
name          mean       sd      5%     95%    mcse  ess bulk  ess tail  rank R-hat
-----------  -----  -------  ------  ------  ------  --------  --------  ----------
typical      0.230  0.04822  0.1578  0.3139  0.0014      1176      1951       1.002
spread       1.063   0.2224  0.7462   1.467  0.0057      1464      1857       1.001
sensitivity  4.497    0.407   3.849   5.175  0.0069      3515      3010       1.001

Mean error of the learning rates: 0.051
90% intervals that contain the true rate: 19 of 20
Last choices with an unreliable score: 0 of 20
Average chance that the model gave to a last choice it had not seen: 0.740
```

The true values are 0.3, 0.8 and 4. `spread` is the standard deviation of the log odds of the learning rate. Everybody
has the same `sensitivity`, to keep the example short.

- **19 of 20 is not a test of the model.** The 20 people share a center and a spread. If the fit puts those too high, it
  puts many rates too high at once. [The tests](#check-the-results) use many separate datasets instead.
- **Only the last trial gives a fair score.** `Loo` estimates the chance that the model would give to each choice
  without the term for that choice. But an earlier choice also decides which value the reward changes, and so it moves
  the chances of the person's later choices. Those stay in the fit, so it has still seen the choice. Nothing follows the
  last trial, so the program scores only those 20 choices.
- **The score is rough.** The average is a geometric mean. Guessing scores 0.5, and the true values of this simulation
  score 0.745 on the same choices. With only 20 choices, its standard error is about 0.06. To score more of the
  task, fit the earlier trials and predict the later ones.
- **`Simulate` does not play the task again.** Each choice in the model depends on the rewards that the person really
  got. `model.Simulate` draws every choice given that history. To see what a new person would do, write a loop that
  plays the task, as `Play` does.

## Set up the data

The first three of these steps stopped our own first attempts.

- **Give `GroupIndex.Create` the names of the groups.** A column of text has no list of its groups, so pass one as
  `levels`. Without it, `Create` throws an exception.
- **Label the observations before `EstimateEvidence`.** Call `IdentifyObservations` for every set of observations, which
  is twice in each model here. A Bayes factor needs the same data in both models. `ProbabilityAgainst` compares the
  labels and throws an exception if they differ. No label may appear twice in a model, even in different sets.
- **Ask the model for log likelihoods.** `model.LogLikelihood(fit, "tookFirst")` calculates them. The similar
  `fit.LogLikelihood("tookFirst")` returns only those that you have already added to the fit.
- **Sample standard normal numbers for the people.** The programs declare `z` with a `Normal(0, 1)` prior and calculate
  each rate from `center + spread * z`. We first gave the logarithm of each forgetting rate its own normal prior. The
  sampler then moved so slowly that the fit failed its sampling check. [Choose what the sampler moves][sampler-moves]
  explains when each form works better.

## Check the results

The [tests of the programs][program-tests] compare the forgetting and detection results with numerical integration. The
[tests of the learning model][model-tests] have no exact posterior to compare with, so they check it in two other ways.

- **One choice at a time.** Changing only the last choice changes the log density by the log odds of that choice. The
  test compares that change with log odds that we worked out by hand.
- **Many datasets.** Draw every true value from its prior, play the task, fit the model, and count how many of four
  independent draws lie below the truth. If the model is right, the counts from 0 to 4 are equally common. The test does
  this for 100 datasets. The [Calibration sample][calibration] explains the method.

Each check finds a mistake that the other misses. The first notices a wrong starting value, and the second a wrong
prior. The [test notes][notes] give the limits. We have not compared the results with the book's.

[best-fit]: ../../Custom-models.md#find-the-best-fit-estimates
[bounds]: ../../../numerics/Optimization.md#l-bfgs-b
[calibration]: ../Calibration/README.md#do-the-truth-and-the-draws-follow-the-same-law
[model-tests]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/LearningModelTests.cs
[notes]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#behavior-models
[program-tests]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/BehaviorModelsTests.cs
[sampler-moves]: ../../Groups.md#choose-what-the-sampler-moves
[table]: ../../Posterior-draws.md#read-a-summary-table
