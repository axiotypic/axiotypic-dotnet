# How many pupils does a study need if its analysis is Bayesian?

A school wants to know whether a new lesson raises test scores. Half of the pupils will get the new lesson and half the
usual one, and a Bayesian model will compare their scores. How many pupils should take part?

A formula answers this for a few common tests. For most Bayesian analyses there is none, but you can simulate. This
sample makes up many studies, analyzes each one as the school will analyze the real one, and counts how many reach a
goal. [`StudySimulation`][simulated-studies] runs the studies and counts them.

## Run the sample

From the repository root, run [StudyPlanning.cs](StudyPlanning.cs) or [StudyPlanning.fsx](StudyPlanning.fsx). Both print
the same results.

```shell
dotnet run --file bayesian/samples/StudyPlanning/StudyPlanning.cs -c Release --
dotnet fsi --exec bayesian/samples/StudyPlanning/StudyPlanning.fsx
```

By default each plan has 200 studies of each size, which takes less than a minute on a computer with four cores. That
gives only a first idea. For more studies, add their number at the end of the command. The results below come from 2,000,
which took about 8 minutes.

## Two choices to keep apart

**The prior is part of the analysis.** The model gives the gain a normal prior with a mean of 0 and a standard deviation
of 5 points. Before the data, a loss is as likely as a gain, and a change of more than 10 points is unlikely. A reader
who doubts the lesson should be able to accept this prior.

**What is true is part of the plan.** Each simulated study needs a true gain, and the analysis never sees it. The
program plans with four ideas of what is true:

| Idea | True gain in each study | What it tells you |
| --- | --- | --- |
| There is no gain | 0 | How often the study would claim a gain that is not there |
| The gain is 5 points | 5 | What the study can find if that is right |
| The gain is uncertain | Drawn from a normal distribution with mean 5 and standard deviation 3 | The same, averaged over what you believe |
| The earlier study is the guide | A draw from the posterior of a study with 12 pupils in each group | The same, averaged over what that study leaves open |

The distribution in the last two rows is often called the planning distribution or design prior. It says what you
expect, so it may be more hopeful than the prior in the analysis. Report both.

For the last idea, the program takes the gain, the center and the noise from the same draw. The three can be linked in a
posterior. If you drew each one separately, the link would be lost.

## The goals

| Goal | A study meets it if |
| --- | --- |
| Claim | the posterior probability of a gain is above 0.975 |
| Right claim | it claims a gain, and its true gain is above zero |
| Narrow | the 95% interval for the gain is no wider than 7 points |
| Claim and narrow | it claims a gain, and the interval is narrow |

If the true gain varies between studies, the share of right claims is the **probability of success**. Authors do not agree
on this name. [Kunzmann and others (2021)][kunzmann] compare several definitions, so say which one you use.

## Results

Each cell has the share of studies that meet the goal, with a 95% interval for the random error of the simulation.

| Idea | In each group | Claim | Right claim | Narrow | Claim and narrow |
| --- | ---: | ---: | ---: | ---: | ---: |
| There is no gain | 50 | 1.4% (0.9 to 2.0) | 0.0% (0.0 to 0.2) | 22.8% (21.0 to 24.6) | 0.3% (0.1 to 0.7) |
| | 70 | 1.6% (1.1 to 2.2) | 0.0% (0.0 to 0.2) | 97.4% (96.6 to 98.0) | 1.6% (1.1 to 2.2) |
| The gain is 5 points | 50 | 63.0% (60.9 to 65.1) | 63.0% (60.9 to 65.1) | 22.9% (21.1 to 24.8) | 15.8% (14.3 to 17.5) |
| | 70 | 80.1% (78.3 to 81.8) | 80.1% (78.3 to 81.8) | 97.4% (96.6 to 98.0) | 78.5% (76.7 to 80.3) |
| The gain is uncertain | 50 | 58.5% (56.3 to 60.6) | 58.5% (56.3 to 60.6) | 22.6% (20.8 to 24.4) | 13.8% (12.4 to 15.4) |
| | 70 | 67.0% (65.0 to 69.1) | 67.0% (64.9 to 69.0) | 97.0% (96.2 to 97.7) | 65.3% (63.2 to 67.4) |
| The earlier study is the guide | 50 | 52.3% (50.1 to 54.5) | 52.2% (50.1 to 54.4) | 64.6% (62.5 to 66.7) | 39.2% (37.1 to 41.4) |
| | 70 | 60.9% (58.7 to 63.0) | 60.8% (58.6 to 62.9) | 91.3% (90.0 to 92.5) | 57.2% (55.1 to 59.4) |

Every study had an answer.

- **A gain of 5 points needs about 70 pupils in each group** if you want to find it in 80% of studies. With 50, the
  study would miss it more than one time in three.
- **An uncertain gain lowers the chance here.** With 70 pupils in each group it falls from 80.1% to 67.0%. The chance is
  already high at 5 points, so a larger gain adds less than a smaller gain takes away.
- **More pupils cannot remove your doubt.** In the third plan, 4.8% of the possible gains are below zero. No study there
  can have a probability of success above 95.2%, however large it is.
- **Wrong claims are rare in the last two plans,** so the first two goals hardly differ. They differ more if you expect
  a smaller gain. If there is no gain, every claim is wrong, but only about 1.5% of the studies make one.
- **The interval needs its own look.** With 50 pupils in each group and a gain of 5 points, 63.0% of the studies claim a
  gain, but only 15.8% also have a narrow interval.
- **Do not pick an earlier study for its good result.** The best result among several studies tends to exaggerate, and a
  plan based on it would be too small. The prior pulls the gain toward zero, but perhaps not far enough.

The simulation shows what follows from the assumptions. It does not show that they are right.

## When a fit does not pass its checks

The program calls `ThrowIfFailed` on the result of [`CheckSampling`][convergence]. If a fit does not pass, this throws an
exception, and the study then has no answer. The program does not draw new data, because the data that are hard to fit may
differ from the rest. If any study is missing, a cell shows the lowest and the highest share that are possible, such as
`62.0-62.5%`. The interval in brackets then allows for the missing studies as well as the random error. The last column
counts the studies without an answer.

A study without a true gain cannot make a right claim, even if we never see its answer. For that goal the program gives
`GetRate` a second function, which looks only at the true gain. `GetRate` then does not count such a study as missing.

The fourth plan depends on the fit of the earlier study. If that fit does not pass its checks, the program prints the
warnings and leaves the plan out.

A few missing studies hardly matter. If there are many, fit longer chains or write the model in another way. The real
study could fail too.

## Models with groups

Schools often teach a new lesson to whole classes, and pupils in a class tend to have similar scores. The model then
needs an effect for each class, and the size of the study is mainly the number of classes. This approach works for such
a model, but takes longer.

We timed studies with 20 classes of 20 pupils in each group, which is 800 pupils. The true means of the classes had a
standard deviation of 4 points, and the pupils within a class one of about 9. Each fit had four chains with 500 warm-up
steps and 1,000 draws. The computer had four cores.

| How the model is written | Time for one study | 1,000 studies |
| --- | ---: | ---: |
| The sampler moves the [mean of each class][coordinates] | 0.41 s | 7 minutes |
| The sampler moves [standard normal values][coordinates] | 0.31 s | 5 minutes |
| The data are the average score of each class and one sum of squares | 0.05 s | 1 minute |

All 600 fits passed their checks. The last row is a shortcut that needs classes of the same size and normal scores. The
averages and the sum then hold all that the scores say about the gain, and no class needs an effect of its own.

Leaving the groups out of the model is faster still, but the study can then claim too much. We tried this with two
processes that pass the same share of their items. Each study had 20 batches of ten items from each process, and the pass
rate changed from batch to batch. A model with one pass rate for each process claims a gain in 7.4% of the studies, which
is an [exact rate][batch-studies]. A model that also allows for differences between batches claimed a gain in 11 of 500
simulated studies. That is 2.2%, with a 95% interval from 1.2% to 3.9%. To repeat this result, use the second model in
[this test][batch-test] with 20 batches, 500 studies and the seed 726. The test itself uses fewer of both to save time.

## Plan your own study

1. Replace the model in `Analysis` with yours. Use the priors that you will use for the real data.
2. In `Plan`, replace the normal distributions with the way your data will arise. Include what can go wrong, such as
   pupils who leave.
3. Choose goals before you look at the results.
4. Run a few hundred studies to find the right range of sizes, then a few thousand near the size that you want.
5. Report the size, the goals, the prior, the planning distribution with its parameters, the number of simulated
   studies, how many had no answer, and the seed.

## How we checked it

- **Against a formula.** If the noise is known, the share of claims has an exact formula. [Tests][known-answer] compare
  the simulation and the fits with it. Run [PowerCheck](../PowerCheck/README.md) to save the design and the studies
  in one file and read it in either language. With a gain of 5 points, known noise of 10 and 63 pupils per group, the exact
  chance of a claim is 76.59%. The studies above estimate the noise, so they need a separate check.
- **Against the exact posterior.** Another [test][program-test] works out the posterior of each simulated study without
  a sampler, and compares the shares that both programs print. The [notes on the reference values][reference] explain
  how.

[simulated-studies]: ../../../numerics/src/Axiotypic.Statistics/README.md#simulated-studies
[convergence]: ../../Convergence.md
[kunzmann]: https://doi.org/10.1080/00031305.2021.1901782
[coordinates]: ../../Groups.md#choose-what-the-sampler-moves
[batch-studies]: ../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#batch-studies
[batch-test]: ../../test/Axiotypic.Statistics.Bayesian.Tests/BatchStudiesTests.cs
[known-answer]: ../../test/Axiotypic.Statistics.Bayesian.Tests/StudyPlanningTests.cs
[program-test]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/StudyPlanningTests.cs
[reference]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#study-planning
