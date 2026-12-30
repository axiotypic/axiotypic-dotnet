# Axiotypic.Statistics.ItemResponse

Turn the answers to a test, a questionnaire or a checklist into a score for each person, with an error. You need a list
of items whose values are already known, such as a published one.

This library is in development and has no package yet. It does not estimate the values of items. The
[plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md) describes what comes next.

An **item** is one question, task or word. Two numbers describe it:

- **Difficulty** is the ability at which a person has an even chance of a yes, or of a correct answer.
- **Discrimination** says how quickly that chance changes with ability. Items with a larger value separate people near the
  difficulty more sharply.

Ability is on a scale where the population has a mean of 0 and a standard deviation of 1. People who answered different
items get scores on the same scale, so you can compare them.

## Score some answers

Each row holds one answer. Zoe was asked three of the eight words, and Adam five.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.ItemResponse;

string[] words = ["ball", "dog", "milk", "car", "jump", "tree", "think", "because"];
double[] discrimination = [1.2, 1.5, 1.8, 2.0, 1.6, 1.4, 1.9, 1.3];
double[] difficulty = [-1.6, -1.2, -0.7, -0.3, 0.2, 0.6, 1.1, 1.7];
var bank = ItemBank.FromDifficulty(words, discrimination, difficulty);

var child = Series.Create(["Zoe", "Zoe", "Zoe", "Adam", "Adam", "Adam", "Adam", "Adam"]);
var word = Series.Create(["milk", "jump", "think", "ball", "dog", "milk", "car", "jump"]);
var says = Series.Create([1, 1, 0, 1, 1, 1, 1, 1]);
var answers = ItemResponses.Create(child, word, says);

var scores = bank.Score(answers);
var zoe = scores["Zoe"];                            // 0.44 with an error of 0.64
var (lower, upper) = zoe.GetInterval(level: 0.95);  // -0.81 to 1.69
Console.WriteLine(scores);
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.ItemResponse

let words = [| "ball"; "dog"; "milk"; "car"; "jump"; "tree"; "think"; "because" |]
let discrimination = [| 1.2; 1.5; 1.8; 2.0; 1.6; 1.4; 1.9; 1.3 |]
let difficulty = [| -1.6; -1.2; -0.7; -0.3; 0.2; 0.6; 1.1; 1.7 |]
let bank = ItemBank.FromDifficulty(words, discrimination, difficulty)

let child = Series.Create [| "Zoe"; "Zoe"; "Zoe"; "Adam"; "Adam"; "Adam"; "Adam"; "Adam" |]
let word = Series.Create [| "milk"; "jump"; "think"; "ball"; "dog"; "milk"; "car"; "jump" |]
let says = Series.Create [| 1; 1; 0; 1; 1; 1; 1; 1 |]
let answers = ItemResponses.Create(child, word, says)

let scores = bank.Score answers
let zoe = scores["Zoe"]
let struct (lower, upper) = zoe.GetInterval 0.95
printfn "%O" scores
```

The output shows both children:

```text
Person     Score     Error  Answers
------  --------  --------  -------
Zoe     0.441749  0.639172        3
Adam    0.974159  0.696586        5

Score: mean of the posterior. The error treats the item values as exact.
```

`ToDataFrame()` gives the same columns as numbers. `ScorePerson` scores one person without a table.

## Match the form of your list

Published lists write the same model in several ways. The wrong choice gives scores that look plausible and are wrong, so
read how the source defines its numbers. Here θ is ability.

| The list says that the log odds of a yes are | Use |
| --- | --- |
| *a*(θ − *b*) | `ItemBank.FromDifficulty` |
| *a*θ + *d* | `ItemBank.FromIntercept` |
| 1.702*a*(θ − *b*), or it uses a normal curve with *a*(θ − *b*) | `ItemBank.FromNormalMetric` |
| θ − *b*, as in a Rasch model | `ItemBank.FromRasch` |

If the factor is 1.7 and not 1.702, multiply each discrimination by 1.7 yourself and call `FromDifficulty`.

A Rasch list leaves the spread of ability free, so `FromRasch` also needs the mean and the standard deviation of ability
in the population. Find them in the source of the list. A guess changes every score.

```csharp
var rasch = ItemBank.FromRasch(["ball", "dog"], difficulty: [-2.1, 0.4], abilityMean: 0.5, abilityStandardDeviation: 1.3);
var ball = rasch.Items[0];                         // discrimination 1.3, difficulty -2
```

A negative discrimination is an error. It usually means that an answer was coded the wrong way round.

## Choose a score

| `ScoreMethod` | What it is | Average error | Typical error |
| --- | --- | --- | --- |
| `PosteriorMean`, the default | The mean of what the prior and the answers say together | −0.46 | 0.60 |
| `PosteriorMode` | The most likely ability under the prior and the answers | −0.50 | 0.62 |
| `WeightedLikelihood` | The most likely ability from the answers, corrected for bias | −0.01 | 0.65 |
| `MaximumLikelihood` | The most likely ability from the answers | 0.03 | 0.60 |

The errors are for people whose ability is 2, far above the average, on one invented test of 15 items. The average error
shows the pull in one direction. The typical error is the square root of the mean squared error. A
[script](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/test/Axiotypic.Statistics.ItemResponse.Tests/ReferenceValues/README.md)
adds up all 32,768 patterns of answers. Other tests give other numbers.

- **The first two pull people toward the average.** That makes the error small over a whole population. It also makes
  differences between groups look too small. To compare groups, fit one model that holds the groups and the answers, as
  the [plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#1-guides-for-what-works-today)
  explains.
- **Maximum likelihood can have no answer.** A person who says yes to everything has no finite score, and neither does
  one who says no to everything. `HasValue` is then `false`, and `Value` and `StandardError` are NaN. The last row of the
  table leaves out the 7% of people who said yes to every item, so its errors look better than they are.

A person with no answers gets the mean and the standard deviation of the prior from `PosteriorMean`, with an `AnswerCount`
of 0.

## Know what the error leaves out

- **The error treats the item values as exact.** Values that came from a few hundred people are uncertain, and the true
  error is then larger. The [trial in the
  plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#scores-and-adaptive-tests) gives
  examples.
- **A 95% interval is an approximation.** It is a normal curve around the score. For the eight words above, the intervals
  of the default score held the true ability of 95% of 20,000 simulated people. For people far from the average they hold
  it less often. They can also fail if the prior mixes groups that lie apart and the items cannot tell them apart. With
  two such groups and one weak item, the intervals held it for only 86% of people. [Simulate](#simulate-people) your own
  test to find its rate.
- **A missing row means that the item was not asked.** A skipped item is different. If people skip what they find hard,
  leaving out those rows makes them look more able.

## Use the spread of one group

A bank starts from a normal curve with a mean of 0 and a standard deviation of 1. `WithPrior` makes a copy that starts from
another curve, or from a mix of several. Only the first two scores use it.

```csharp
var older = bank.WithPrior(AbilityPrior.Normal(mean: 0.8, standardDeviation: 0.6));
var zoeAmongOlder = older.Score(answers)["Zoe"];   // 0.78 with an error of 0.49
var both = bank.WithPrior(
    AbilityPrior.Mixture(weights: [300, 200], means: [-0.4, 0.8], standardDeviations: [0.9, 0.6]));
```

Two people with the same answers get different scores from different priors. Use one prior for everyone you compare.

## See where a test measures well

Information says how much the items tell about a person at each ability. One over its square root is about the error of
a score that does not use a prior, for someone who answers every item.

```csharp
var middle = bank.Information(ability: 0);         // 3.45, so an error of about 0.54
var high = bank.Information(ability: 2);           // 1.32, so an error of about 0.87
```

## Simulate people

`Simulate` draws people from the prior and lets each one answer every item. `TrueAbilities` holds what the scores should
find, so you can test your own analysis.

```csharp
var simulated = bank.Simulate(people: 1_000, seed: 42);
var held = bank.Score(simulated)
    .Zip(simulated.TrueAbilities!,
        (score, truth) => score.GetInterval(0.95) is var (low, high) && low <= truth && truth <= high)
    .Count(isHeld => isHeld);                       // 950 of the 1,000 intervals hold the true ability
```

```fsharp
let simulated = bank.Simulate(people = 1_000, seed = 42UL)

let held =
    Seq.zip (bank.Score simulated) (nonNull simulated.TrueAbilities)
    |> Seq.filter (fun (score, truth) ->
        let struct (low, high) = score.GetInterval 0.95
        low <= truth && truth <= high)
    |> Seq.length
```

The same bank and seed give the same people on any number of threads. Person *i*, counting from 0, draws from
`PhiloxStreams.Create(seed, RandomStreamOperation.NumericsItemResponses, job: i)`.

## Limits

| Value | Limits |
| --- | --- |
| Discrimination, in log odds | 0.001 to 100 |
| Difficulty in the bank, and the mean of a prior | −1,000 to 1,000 |
| Standard deviation of a prior | 0.01 to 10 |

Look closely at a very large discrimination. In the [trial in the
plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#what-a-dedicated-fit-can-do), only
three people said yes to one item, and a fit gave it a discrimination of 119. One mistaken yes to that item then moved a
score from −0.02 to 2.81.

On one thread of a 4-core cloud machine, the default method scored 7,633 people on 680 items each in under 3 seconds. It
scored 20,000 people on 15 items in about 0.2 seconds. Very steep items and a very wide prior take longer.
