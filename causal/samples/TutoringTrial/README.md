# Plan and analyze a trial of tutoring

Does tutoring raise test scores? This is the example at the start of the [repository's README](../../../README.md), in C#
and F#. That page explains each step.

1. A causal graph shows that the school's records cannot answer, because nobody measured motivation. A trial can.
2. Power and assurance give the number of students in the trial.
3. A Bayesian model estimates the gain from made-up scores, in which tutoring adds 4 points. Its prior says that a loss
   is as likely as a gain, although the plan expects a gain.

## Run the sample

Run [TutoringTrial.cs](TutoringTrial.cs) or [TutoringTrial.fsx](TutoringTrial.fsx) from the repository root with the SDK
in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file causal/samples/TutoringTrial/TutoringTrial.cs -c Release --
dotnet fsi causal/samples/TutoringTrial/TutoringTrial.fsx
```

## Read the results

| Line | Meaning |
| --- | --- |
| `False` | No set of variables in the records separates the effect of tutoring from that of motivation |
| `True` | In the trial, a plain comparison of the two groups is enough |
| `64` | Students in each group for 80% power, if the gain is exactly 5 points |
| `0.67` | Assurance with 64 students in each group, if the gain is uncertain |
| `148` | Students in each group for an assurance of 80% |
| `True` | The fit passed the sampling checks |
| `1.5 to 5.9` | Estimated 95% credible interval for the gain, in points |

The last digits of the interval can vary by processor, even with the same seed.

## How we checked it

- **The interval.** We worked out the posterior of the same scores with numerical integration, which draws no random
  numbers. Its 95% interval is 1.47 to 5.90.
- **The two programs.** A [test](../../test/Axiotypic.Causal.Samples.Tests/TutoringTrialSampleTests.cs) runs both.
- **The repository's README.** It shows the C# code of this sample. If you change one, change the other. This script
  compares them, and the lint workflow runs it:

  ```shell
  dotnet run --file eng/CheckReadme.cs
  ```
