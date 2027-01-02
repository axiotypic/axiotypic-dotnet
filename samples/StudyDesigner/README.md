# Study Designer

A Windows app that helps to plan a study. It has two pages:

- **Power and assurance.** How likely is the study to find a gain, and how many people does it need?
- **Causal graph.** Which analyses answer your question, and how many people does each one need?

The app brings several libraries together:

| Library                                                    | What it does here                                                            |
| ---------------------------------------------------------- | ---------------------------------------------------------------------------- |
| [Axiotypic.Statistics](../../numerics/)                    | Power, probability of success, the needed size and simulated studies         |
| [Axiotypic.Statistics.Bayesian](../../bayesian/)           | The Bayesian analysis of each simulated study                                |
| [Axiotypic.Causal](../../causal/)                          | Which analyses are valid, what is wrong with the others, and graphs in files |
| [Axiotypic.Causal.Plot](../../causal/)                     | The arrangement of a graph                                                   |
| [Axiotypic.Plot](../../plot/)                              | Every chart                                                                  |
| [Axiotypic.Drawing](../../drawing/)                        | The labels in the charts, and the bitmaps that the window shows              |
| [Axiotypic.Content](../../content/)                        | The report that you can paste into a document                                |

## Run the app

You need Windows 10 version 2004 or later and the .NET SDK that [global.json](../../global.json) names. From the
repository root:

```shell
dotnet run --project samples/StudyDesigner/src/StudyDesigner.WinUI -c Release
```

On both pages, _Copy report_ copies the results for a document, and _Show code_ gives a short C# program that calculates
the same numbers with the libraries.

### Run the code that the app shows

The program takes the latest packages from the [Axiotypic feed](../../docs/versioning.md#use-the-feed). The app itself uses
the libraries of your checkout, which can be newer than any package. The program may then not compile, for example because
a method has a new name. To run it with the libraries of your checkout, replace each `#:package` line with a `#:project`
line that gives the path of the library:

| In place of                                 | Write                                                                                                  |
| ------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `#:package Axiotypic.Causal@*`              | `#:project <checkout>/causal/src/Axiotypic.Causal/Axiotypic.Causal.csproj`                             |
| `#:package Axiotypic.Statistics@*`          | `#:project <checkout>/numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj`                   |
| `#:package Axiotypic.Statistics.Bayesian@*` | `#:project <checkout>/bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj` |

## Power and assurance

Enter the gain that you expect. The app starts with a standard deviation of 10 points and 64 people in each group. It
handles a t test and a Bayesian analysis, and it keeps what you think is true apart from what the analysis assumes.

**Power** is the chance that the study finds the gain, if the gain is exactly what you entered. You are rarely that sure.
Tick _The gain is uncertain_ and say how much the plausible gains vary. The **probability of success** then averages the
power over all of them. It has a ceiling: if 5% of the plausible gains are losses, no study finds a gain more than 95% of
the time.

For a gain of 5 points, give or take 3, a study with 64 people in each group has a power of 80.1% but a probability of
success of 66.7%. It takes 148 people in each group for an 80% probability of success.

Choose _Posterior probability_ for a Bayesian analysis. No formula gives its chances, so the app makes up many studies,
fits the model to each one and counts. The default of 200 studies for each size and each truth took 13 seconds on a
computer with 32 logical processors. It gives a first idea. Enter more for a plan that matters.

## Causal graph

Draw what affects what, and choose a cause and an outcome. The graph says which variables an analysis has to adjust for,
and which ones it must leave alone. Each arrow has an effect, in standard deviations, so the app can also say what each
choice finds and what it costs.

The app starts with a study of tutoring and a score, in which better pupils get more tutoring:

- Adjust for the prior grade and the exam version, and 132 people give a power of 80%.
- Leave out the exam version, and the answer is still right, but it takes 178 people.
- Leave out the prior grade, and the study finds an effect of 0.36 instead of 0.20. More people do not help.

Say that nobody can measure the prior grade. Then adjusting does not answer the question, whichever variables you choose.
The page shows what would make it work: measure the grade, or choose at random who gets tutoring. Below the graph, it
lists the pairs of variables that should have no link. Test them in your data before you trust the graph.

Sometimes no choice works, but another analysis does. Say that a hidden genotype affects both smoking and cancer, and
that smoking affects cancer only through tar. The page then gives the regressions of a **front-door analysis**, which
follows the effect through tar. It does not say how many people that analysis needs.

The page does not look for every kind of analysis. Say that age affects both smoking and tar, and that you measure it. A
front-door analysis then works only if both regressions also have age, and the page does not find it.

- **Edit the graph.** Drag a variable to move it. Drag from its edge to another variable to add an arrow. Select an arrow
  and drag one of its ends to join it to another variable. An arrow cannot make a loop, and the page says why.
- **Use the keyboard.** The Tab key goes through the variables and the effects. The arrow keys move a variable, and Delete
  removes what you selected. Ctrl+Z and Ctrl+Y undo and redo, and Ctrl+O and Ctrl+S open and save.
- **Open and save.** The app saves a graph with its question as JSON. It also opens a text file with a [DAGitty][dagitty]
  graph. Such a file has no effects, so each arrow gets the same one. If it has several causes or outcomes, the page says
  which one it asks about.
- **Go on with the plan.** _Plan this study in Power and assurance_ takes a valid analysis to the other page.

The effects are guesses, and the numbers are only as good as they are. The app assumes that every effect is linear and
that the variables have normal distributions. It plans a regression with a one-sided test at level 0.025. The cause varies
more in some studies than in others, so the power is an average over that. This matters most in a small study.

## How it is built

- [StudyDesigner.Core](src/StudyDesigner.Core/) has everything except the window: the inputs and their checks, the
  calculations, the charts, the drawing of the graph and what a drag does to it, all texts and the report. It does not
  know about WinUI, so another user interface can use it.
- [StudyDesigner.WinUI](src/StudyDesigner.WinUI/) has the window, written in C# with [Reactor][reactor] and no XAML.
  Reactor is experimental, and only previews of it exist.
- [StudyDesigner.Core.Tests](test/StudyDesigner.Core.Tests/) checks the numbers against SciPy, NumPy and the
  [StudyPlanning](../../bayesian/samples/StudyPlanning/) sample. It also compiles and runs the code that the app shows.

The window builds on Windows only, so `Axiotypic.slnx` has the core and its tests but not the window.

### Add a kind of study

Each kind of study is a module in [Kinds](src/StudyDesigner.Core/Kinds/): its inputs, their checks, its form, its
calculation or simulation, the assumptions in its report and the code that it shows. Nothing else in the app asks which
kind it has. To add one:

1. Write a record for its inputs that derives from `StudyInputs`. Use the parts that other kinds have too, such as
   `ExpectedGain` and `TargetChance`, and override `Share` and `Take` to give and to take over these parts. What a person
   enters in a shared part then carries over from one kind to the next.
2. Write a class that derives from `StudyKind<TInputs>`. It describes the form as data, with fields for a number, a list,
   a switch, a choice and a small table. The window draws any such form.
3. Add it to the list in [StudyKinds.cs](src/StudyDesigner.Core/Kinds/StudyKinds.cs).

[PrecisionStudy.cs](test/StudyDesigner.Core.Tests/Kinds/PrecisionStudy.cs) in the tests is a small example.

[dagitty]: https://www.dagitty.net/
[reactor]: https://microsoft.github.io/microsoft-ui-reactor/latest/
