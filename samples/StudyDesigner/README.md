# Study Designer

A Windows app that answers two questions before a study starts: how likely is it to find a gain, and how many people does
it need? It handles a t test and a Bayesian analysis, and it keeps what you think is true apart from what the analysis
assumes.

The app brings several libraries together:

| Library                                                    | What it does here                                                   |
| ---------------------------------------------------------- | ------------------------------------------------------------------- |
| [Axiotypic.Statistics](../../numerics/)                    | Power, probability of success, the needed size and simulated studies |
| [Axiotypic.Statistics.Bayesian](../../bayesian/)           | The Bayesian analysis of each simulated study                       |
| [Axiotypic.Plot](../../plot/)                              | Every chart                                                         |
| [Axiotypic.Drawing](../../drawing/)                        | The labels in the charts, and the bitmaps that the window shows     |
| [Axiotypic.Content](../../content/)                        | The report that you can paste into a document                       |

## Run the app

You need Windows 10 version 2004 or later and the .NET SDK that [global.json](../../global.json) names. From the
repository root:

```shell
dotnet run --project samples/StudyDesigner/src/StudyDesigner.WinUI -c Release
```

Enter the gain that you expect. The app starts with a standard deviation of 10 points and 64 people in each group.

## What the page shows

**Power** is the chance that the study finds the gain, if the gain is exactly what you entered. You are rarely that sure.
Tick _The gain is uncertain_ and say how much the plausible gains vary. The **probability of success** then averages the
power over all of them. It has a ceiling: if 5% of the plausible gains are losses, no study finds a gain more than 95% of
the time.

For a gain of 5 points, give or take 3, a study with 64 people in each group has a power of 80.1% but a probability of
success of 66.7%. It takes 148 people in each group for an 80% probability of success.

Choose _Posterior probability_ for a Bayesian analysis. No formula gives its chances, so the app makes up many studies,
fits the model to each one and counts. The default of 200 studies for each size and each truth took 13 seconds on a
computer with 32 logical processors. It gives a first idea. Enter more for a plan that matters.

_Show code_ gives a short C# program that calculates the same numbers with the libraries.

## How it is built

- [StudyDesigner.Core](src/StudyDesigner.Core/) has everything except the window: the inputs and their checks, the
  calculations, the charts, all texts and the report. It does not know about WinUI, so another user interface can use it.
- [StudyDesigner.WinUI](src/StudyDesigner.WinUI/) has the window, written in C# with [Reactor][reactor] and no XAML.
  Reactor is experimental, and only previews of it exist.
- [StudyDesigner.Core.Tests](test/StudyDesigner.Core.Tests/) checks the numbers against SciPy and against the
  [StudyPlanning](../../bayesian/samples/StudyPlanning/) sample. It also compiles and runs the code that the app shows.

The window builds on Windows only, so `Axiotypic.slnx` has the core and its tests but not the window.

[reactor]: https://microsoft.github.io/microsoft-ui-reactor/latest/
