# Try other priors and keep every attempt

A study compares two groups at age 12. How much does the answer depend on the prior? The example fits the same rows with
other priors, records each attempt and shows them together. One attempt fails, and one is an idea that came after the
results. Both stay in the report.

Run the [C# file-based app](PriorScales.cs) or the [F# script](PriorScales.fsx) from the root of the repository.

```shell
dotnet run --file bayesian/samples/PriorScales/PriorScales.cs -c Release --
dotnet fsi --exec bayesian/samples/PriorScales/PriorScales.fsx
```

Without arguments, each program does all four steps in a temporary folder. It ends with `Verified.` and exit code 0, or
with what is wrong, `Not verified.` and exit code 1.

## The attempts

Each coefficient has a normal prior with a mean of zero. The prior scale is its standard deviation. A small scale says
that large effects are unlikely. The rows are those of the first study in the [replication sample](../Replication/README.md).

| Attempt | Prior scale | Kind | Log odds ratio | 95% interval | Exact mean |
| ---: | ---: | --- | ---: | --- | ---: |
| 1 | 1 | First run | 0.898 | −0.597 to 2.467 | 0.917 |
| 2 | 0.5 | Planned | 0.529 | −0.724 to 1.794 | 0.532 |
| 3 | 2 | Planned | None | None | 1.190 |
| 4 | 2 | Exploratory | 1.198 | −0.474 to 2.949 | 1.190 |
| 5 | 4 | Exploratory | 1.281 | −0.386 to 3.086 | 1.298 |

The exact means come from a [calculation on a grid](../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#other-prior-scales)
without random numbers. The difference from the estimate is simulation error, and the program prints its size.

- **Attempt 3 failed.** Its plan asks for 200,000,000 draws in each chain, not 2,000. We put this mistake in on purpose.
- **Attempt 4 repeats it with 2,000 draws.** The prior was planned. The plan that ran was not, because someone wrote it
  after they saw the first two results. The record therefore says `Exploratory`, and its reason explains the rest.
- **Attempt 5 is a new idea.** Someone tried it because the estimate still grew between the scales 1 and 2.

The answer depends on the prior. The estimate for a scale of 4 is more than twice that for 0.5. Every interval contains
zero. Report the first run as the main result, and all the others beside it. If you choose one after you have seen them,
its interval does not take that choice into account.

There is no interval for the difference between two attempts. They use the same rows, so their errors go together, and
the draws of two fits have no common order.

## Small changes and real refits

`BayesianLogitResult.Sensitivity` asks a smaller question of the first run. It raises the prior to the powers 0.99 and
1.01, then does the same to the likelihood, which is what the rows say. It gives the draws new weights and fits nothing
again.

| Part | Power | Prior scale | Weight check | Estimate |
| --- | ---: | ---: | --- | ---: |
| Prior | 0.99 | 1.005 | Passed | 0.901 |
| Prior | 1.01 | 0.995 | Passed | 0.896 |
| Likelihood | 0.99 | 1.000 | Passed | 0.896 |
| Likelihood | 1.01 | 1.000 | Passed | 0.901 |

A normal prior raised to a power p is a normal prior again. Its standard deviation is the old one divided by √p. A power
of 0.99 is therefore a scale of 1.005, and a scale of 2 is a power of 0.25. **All four weight checks passed, and that
says nothing about a scale of 2.** They say that the draws are good enough for the changes in the table.

What if you assume that the exact mean goes on changing at the same rate each time the scale doubles?

| Prior scale | At the same rate | Exact mean |
| ---: | ---: | ---: |
| 0.5 | 0.55 | 0.53 |
| 2 | 1.28 | 1.19 |
| 4 | 1.65 | 1.30 |

The direction is right. The size is not, and it gets worse with the distance. Use the small changes to find out whether
the prior matters, which is quick. Then fit the priors that you want to know about.

The sensitivities are 0.058 for the prior and 0.088 for the likelihood. Both are above 0.05, the
[guide value](../../Priors.md#how-much-does-the-prior-matter) for a closer look.

## Do one step at a time

Each step can run in either language. Choose a new folder. The programs refuse to overwrite a file.

```shell
dotnet run --file bayesian/samples/PriorScales/PriorScales.cs -c Release -- declare study
dotnet fsi --exec bayesian/samples/PriorScales/PriorScales.fsx fit study
dotnet run --file bayesian/samples/PriorScales/PriorScales.cs -c Release -- explore study
dotnet fsi --exec bayesian/samples/PriorScales/PriorScales.fsx report study
```

| Step | What it does | Files |
| --- | --- | --- |
| `declare` | Writes the rows, the main plan and the two other plans before any fit | `rows.csv`, `prior-1.plan.json`, `prior-0.5.plan.json`, `prior-2.plan.json` |
| `fit` | Fits the three plans and records each result, also the failure | `prior-1.run`, `prior-0.5.run`, `prior-2.run` |
| `explore` | Adds the two attempts that nobody planned | `prior-2-again.run`, `prior-4.run` |
| `report` | Checks the files and prints the tables. It fits the first run again to get its draws. | None |

Nothing in these files proves that the plans came first. The time of a file does not show it. For a real study, register
the plans where others can see them before you look at the outcomes.

## What the report finds

`report` prints `Not verified.` in each of these cases.

- **A record that another one follows is missing or changed.** Each later record has the hash of the one before it, so you
  cannot leave out the failed attempt.
- **A declared plan has no run.** No later attempt follows the one with the scale 0.5. If its record is gone, only the
  declared plan shows that.
- **A planned attempt used other settings than its declared plan,** such as another prior.
- **Two declared plans have the same name.** Nothing then says which of them the attempt had to follow.
- **The rows are not those of the first run,** or the file is missing or damaged.
- **The first run failed, or gives another answer now.** Every attempt stays in the report, but it has no sensitivities.

It cannot find an exploratory attempt that you delete, if no other attempt follows it. With real data, keep the whole
folder private. A record has no rows, but someone can
[guess the rows of a small study](../../../site/guides/modeling/record-a-run.qmd#read-a-record) from it.

See [how to record another analysis](../../../site/guides/modeling/record-a-run.qmd#analyze-the-same-study-again) and
[how the plans work](../../Analysis-plans.md).
