# Axiotypic.Statistics.ItemResponse

Turn the answers to a test, a questionnaire or a checklist into a score for each person, with an error. The values of
the items can come from a published list, or from [a fit to the answers of many people](#fit-the-items).

This library is in development and has no package yet. The
[plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md) describes what comes next.

An **item** is one question, task or word. Two numbers describe it:

- **Difficulty** is the ability at which a person has an even chance of a yes, or of a correct answer.
- **Discrimination** says how quickly that chance changes with ability. Items with a larger value separate people near
  the difficulty more sharply.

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

Published lists write the same model in several ways. The wrong choice gives scores that look plausible and are wrong,
so read how the source defines its numbers. Here θ is ability.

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
  the
  [plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#1-guides-for-what-works-today)
  explains.
- **Maximum likelihood can have no answer.** A person who says yes to everything has no finite score, and neither does
  one who says no to everything. `HasValue` is then `false`, and `Value` and `StandardError` are NaN. The last row of
  the table leaves out the 7% of people who said yes to every item, so its errors look better than they are.

A person with no answers gets the mean and the standard deviation of the prior from `PosteriorMean`, with an
`AnswerCount` of 0.

## Fit the items

`ItemResponseModel.Fit` finds the values of the items from the answers. This example simulates 1,000 people from the
bank [above](#score-some-answers), so you can compare the result with the truth.

```csharp
var sample = bank.Simulate(people: 1_000, seed: 42);
var fit = ItemResponseModel.Fit(sample, ItemModel.TwoParameter).GetFitOrThrow();

var milk = fit.Items[2];                           // the true values are 1.8 and -0.7
Console.WriteLine(milk);
var (easiest, hardest) = milk.GetDifficultyInterval(level: 0.95);  // -0.76 to -0.51
var zoeAgain = fit.Bank.Score(answers)["Zoe"];     // 0.50 with an error of 0.66
```

```fsharp
let sample = bank.Simulate(people = 1_000, seed = 42UL)

match ItemResponseModel.Fit(sample, ItemModel.TwoParameter) with
| :? ItemFitResult.Fitted as result -> printfn "%O" result.Fit.Items[2]
| :? ItemFitResult.Failure as failure -> printfn "%O" failure.Error
| _ -> ()
```

```text
milk: discrimination 1.78 with an error of 0.19, difficulty -0.63 with an error of 0.07
```

`fit.Bank` holds the items, ready to score people. `ToDataFrame()` gives the items as a table, and printing `fit` shows
it.

### Choose a model

Name the model in each call. There is no default, because the choice changes what the values mean.

| `ItemModel` | What it assumes | What follows |
| --- | --- | --- |
| `Rasch` | All items separate people equally well | Two people who answered the same items and have the same number of yes answers get the same score |
| `TwoParameter`, often called the 2PL | Each item has its own discrimination | Some answers count for more than others. The fit needs more people |

The fit puts ability on a scale with a mean of 0 and a standard deviation of 1. Other programs report a Rasch fit on a
scale where the discrimination is 1. To move a difficulty to that scale, multiply it by the shared discrimination.

A short test of weak items often cannot support the two-parameter model. We simulated 400 sets of 300 people and four items
with discriminations of 0.3 to 0.8. That model placed all four items in 263 sets, and gave no fit at all in 102. The Rasch
model placed them in 398. With discriminations of 0.8 to 2, the two-parameter model placed them in 394.

### Know what the fit assumes

- **Everyone comes from one population.** If age or expected ability decided who got which items, [name the
  groups](#name-the-groups-if-age-chose-the-items).
- **Ability follows a normal curve.** You can also [let the fit estimate the
  shape](#check-the-result-with-another-shape-of-ability).
- **People can answer different items.** A missing row means that the item was not asked.
- **If a first score chose the next items, include the answers behind that score.** We simulated 2,000 people and 40
  items, where a score below 5 on the first ten items led to ten more items instead of 30. Over 120 such sets, the largest
  average error in difficulty was 0.11. It was 0.88 when the fit left out the first ten answers. Do not make a group of
  each route, because that [makes the errors larger](#name-the-groups-if-age-chose-the-items).
- **People must link the items.** Two items are linked if one person answered both, and links can form chains. If
  `LinkedSetCount` is more than 1, nothing in the answers ties one set to another. Their difficulties can be compared
  only if the people behind each set have the same average ability and the same spread.

### Name the groups if age chose the items

Suppose that younger children get the easy words and older children get the hard ones. A fit with one population takes
the two ages for people of the same kind. It then makes the easy words too hard and the hard words too easy. To avoid
this, pass a group for each person. Each group then has its own mean and standard deviation.

This example simulates such a test with the eight words [above](#score-some-answers). Both ages were asked "car" and
"jump":

```csharp
List<string> children = [], asked = [];
List<int> said = [];
var ages = new Dictionary<string, string>();
foreach (var (age, average, range, seed) in new[] { ("younger", -0.8, ..5, 1UL), ("older", 0.8, 3.., 2UL) })
{
    var form = ItemBank.FromDifficulty(words[range], discrimination[range], difficulty[range])
        .WithPrior(AbilityPrior.Normal(average, standardDeviation: 0.6));
    var rows = form.Simulate(people: 1_000, seed).ToDataFrame();
    foreach (var (number, item, answer) in rows.Column<string>("person")
        .Zip(rows.Column<string>("item"), rows.Column<int>("answer")))
    {
        children.Add($"{age} {number}");
        asked.Add(item);
        said.Add(answer);
        ages[$"{age} {number}"] = age;
    }
}

var twoAges = ItemResponses.Create(Series.Create([.. children]), Series.Create([.. asked]), Series.Create([.. said]));
var one = ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter).GetFitOrThrow();
var two = ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter, ages).GetFitOrThrow();

Console.WriteLine(one.Items[2].Difficulty);        // -0.20, but the true value is -0.7
Console.WriteLine(two.Items[2].Difficulty);        // -0.61
Console.WriteLine(two.Groups[0]);
```

```text
younger: 1000 people, with a mean of -0.76 and a standard deviation of 0.65
```

In F#, pass the groups as a dictionary too:

```fsharp
let ages = dict [ for child in twoAges.People -> child, child.Split(' ')[0] ] |> Dictionary

match ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter, ages) with
| :? ItemFitResult.Fitted as result -> printfn "%O" result.Fit.Groups[0]
| :? ItemFitResult.Failure as failure -> printfn "%O %s" failure.Error failure.Group
| _ -> ()
```

- **You must decide whether you need groups.** Nothing in the result shows that they were left out. The errors of the fit
  with one population look as small as ever. In a trial, half of 2,000 people were two standard deviations below the
  others and got only the easier 20 of 40 items. The largest average error in difficulty was 0.18 with one population and
  0.03 with groups.
- **A group is something you knew before the first answer,** such as age, school or country. If everyone could get every
  item, or chance decided, you do not need groups.
- **A route through a test is not a group.** People who took the same route have similar scores on the first items, so
  their abilities do not follow a normal curve. In the trial with a first score [above](#know-what-the-fit-assumes), the
  largest average error in difficulty was 0.11 with one population and 0.34 with a group for each route.
- **The groups must share items.** The fit fails with `UnlinkedGroup` if a group shares no item with the others, directly
  or through a third group. It fails with `UnresolvedGroup` if the answers do not settle the mean or the spread of a
  group. `Failure.Group` names the group. It is null if the groups form separate sets of two or more, because then no
  single group is the cause. A shared item that the fit [set aside](#look-at-the-items-that-were-set-aside) does not
  count.

Over everyone, ability still has a mean of 0 and a standard deviation of 1. `fit.Bank` scores people with the mix of all
the groups, so two people with the same answers get the same score. To use the curve of one group, pass its mean and
standard deviation to [`WithPrior`](#use-the-spread-of-one-group).

### Check the result with another shape of ability

If ability is far from normal, a normal curve puts the items in the wrong places. `AbilityShape.Estimated` bends the
curve with two numbers, which the fit finds along with the items. The curve can then lean to one side, be flatter than
normal, or have two humps.

```csharp
var bent = ItemResponseModel.Fit(sample, ItemModel.TwoParameter, AbilityShape.Estimated);
Console.WriteLine(bent is ItemFitResult.Failure { Error: ItemFitError.UnresolvedShape });  // True
```

```fsharp
match ItemResponseModel.Fit(sample, ItemModel.TwoParameter, AbilityShape.Estimated) with
| :? ItemFitResult.Fitted as result -> printfn "%O" result.Fit
| :? ItemFitResult.Failure as failure -> printfn "%O" failure.Error
| _ -> ()
```

The 1,000 people and eight words of the sample do not settle the shape, so this fit fails. Then use the normal curve, or
ask more items. We simulated 100 sets of 1,000 people and 10 items with each of two true shapes:

| True ability | Sets that settled the shape | Value | Largest average error, normal curve | Largest average error, estimated shape |
| --- | --- | --- | --- | --- |
| Exponential, far from normal | 99 | Discrimination | 1.50 | 0.39 |
| | | Difficulty | 0.79 | 0.28 |
| Normal | 60 | Discrimination | 0.08 | 0.17 |
| | | Difficulty | 0.08 | 0.08 |

Both columns use only the sets that settled the shape. We averaged the signed error of each item over those sets. The
table gives the size of the largest of these averages. Over all 100 sets with normal ability, the normal curve gives
0.08 for discrimination and 0.10 for difficulty.

The estimated shape helps a lot if ability is far from normal, but it does not remove the error. It costs some accuracy
if ability is normal. So run both shapes. If the items hardly move, keep the normal curve. If they move, look closer at
who answered and at the items that moved most. The fit can also refuse a longer test if the people form two groups that
lie far apart.

A normal curve can fail to place an item that the estimated shape places, and the other way round. The fit tries the
shape that you ask for before it sets such an item aside.

You cannot combine an estimated shape with groups.

### Look at the items that were set aside

Some answers cannot place an item. One such item can spoil the values of the others, so the fit removes it and starts
again. `Unresolved` lists these items, and the bank leaves them out.

| `UnresolvedReason` | What happened | What to do |
| --- | --- | --- |
| `TooFewAnswers` | Fewer than five people said yes, or fewer than five said no | Ask more people |
| `UnlimitedDiscrimination` | Only the ablest people said yes, or only the least able said no. The fit then gets better without end as the discrimination grows. In a short test of weak items this can happen by chance | Ask more people near that ability, or use the Rasch model |
| `FlatLikelihood` | Different values fit equally well. In a two-parameter fit this happens if the people who answered the item answered nothing else, or only one other item | Ask people who also answer other items |
| `NoPositiveDiscrimination` | A yes was not more likely from people with more ability | Check whether the answers were coded the wrong way round |

If too few items are left, or the answers show no shared ability, the result is a `Failure` with the reason. The same
happens if the answers do not settle a group or an estimated shape. `GetFitOrThrow` throws in that case.

### Trust the errors within limits

The errors come from the second derivatives of the likelihood, which say how fast the fit gets worse as a value moves
away from its best one. For 500 simulated people and 10 items, 95% intervals held the true discrimination in 95.2% of
1,000 sets on average, and the true difficulty in 95.6%. For the Rasch model the shares were 95.4% and 95.1%. This trial
had no items that almost everyone said yes to, or almost no one.

A fit with more than one group or with an estimated shape gives no errors, because no trial has shown yet that their
intervals hold. `HasErrors` is then `false`, and each error is NaN.

## Check the items

A score misleads if the model does not describe the answers. `CheckItems` asks how well the curve of each item describes
the answers to it. A fit does not keep the answers, so pass the same ones again. If the fit has groups, pass those too.
`CheckItems` refuses most other answers, but it cannot find every change. In a Rasch fit, for example, two people can swap
some answers and leave the likelihood as it was.

In this example, one child in five says yes to "think" without knowing it:

```csharp
var rows = bank.Simulate(people: 2_000, seed: 42).ToDataFrame();
var asked = rows.Column<string>("item");
var said = rows.Column<int>("answer")
    .Select((answer, row) => asked[row] == "think" && row / words.Length % 5 == 0 ? 1 : answer);
var guesses = ItemResponses.Create(rows.Column<string>("person"), asked, Series.Create([.. said]));

var guessFit = ItemResponseModel.Fit(guesses, ItemModel.TwoParameter).GetFitOrThrow();
var checks = guessFit.CheckItems(guesses);
Console.WriteLine(checks);
Console.WriteLine(checks["think"].Levels[0]);
```

```fsharp
let showDoubtful (fit: ItemFit) (answers: ItemResponses) =
    for check in fit.CheckItems answers do
        if check.PValue < 0.05 then
            printfn "%O" check
```

```text
Item     Answers         Gap      P-value
-------  -------  ----------  -----------
think       2000   0.0661253  2.51856E-05
milk        2000   0.0260516     0.133934
jump        2000   0.0148548     0.399317
car         2000  0.00699851     0.699738
ball        2000   0.0065562     0.713412
because     2000  0.00545661      0.74581
dog         2000  0.00442335     0.789158
tree        2000  0.00320969     0.833833

8 items have a p-value. If the model is right for all of them, about 0.4 fall below 0.05 by chance.
Some numbers are rounded to 6 significant digits or to a whole number.

below -1.5: 134 people, 0.22 said yes, and the model expects 0.10
```

- **The gap says how large the problem is.** It is the typical distance between the curve of the model and the curve that
  describes the answers to the item best. A gap of 0.07 means that the chance of a yes is typically wrong by 7
  percentage points.
- **The p-value says whether it can be chance.** It is the share of samples with a result at least this far from the
  model if the model is right. Read both numbers. With thousands of people, a gap too small to matter can have a tiny
  p-value. With few people or items, chance alone gives large gaps. For 500 simulated people and a right model, the
  average gap of one item was 0.017 in a test of 20 items, and 0.037 in a test of 5.
- **A gap can be NaN.** With few people or items, a curve can fit better and better as it gets steeper, without an end.
  Then there is no best curve to compare with. This happened to 3% of the items in the simulations with 5 items, and to
  none with 20. Such an item still has a p-value.
- **The levels say where the problem is.** `Levels` splits the people into five ranges of ability. Too many yes answers
  in the lowest range suggest guessing, or parents who say yes too easily. In a Rasch fit, a gap can also mean that the
  item is steeper or flatter than the others. Then try the two-parameter model.
- **A search finds some items by chance.** The note under the table says how many to expect. In simulations with a right
  model, 4.6% to 5.2% of the items had a p-value below 0.05. This held for complete answers and for two forms that
  shared items, with both models. In tests of 3 and 4 items it was 4.4% to 5.5%.
- **A check can miss a problem.** If one person in five guessed one of 20 items, the check found it in 42% of the sets of
  500 people, and in 95% of the sets of 2,000.
- **If many items fail, [look at ability](#look-at-the-shape-of-ability) first.** A normal curve for abilities that are
  far from normal makes good items look bad. We simulated 1,500 people with exponential ability and 20 good items. The
  check flagged 85% of the items after a normal fit, and 15% after a fit with an [estimated
  shape](#check-the-result-with-another-shape-of-ability).

The library removes no items. Before you drop one, read the question and look at who answered it.

### Look for items that are alike

The model says that two answers of a person have nothing in common except the ability of that person. Two questions about
one picture break that rule, and so do two words that mean almost the same. The score then counts the same evidence
twice, and its error is too small. `CheckPairs` checks every pair of items.

In this example, one parent in four gives "dog" the answer to the word before it, which is "ball":

```csharp
using Axiotypic.Statistics;

var table = bank.Simulate(people: 1_000, seed: 42).ToDataFrame();
var listed = table.Column<string>("item");
int[] ticks = [.. table.Column<int>("answer")];
var copied = ticks.Select((tick, row) => listed[row] == "dog" && row / words.Length % 4 == 0 ? ticks[row - 1] : tick);
var lists = ItemResponses.Create(table.Column<string>("person"), listed, Series.Create([.. copied]));

var listFit = ItemResponseModel.Fit(lists, ItemModel.TwoParameter).GetFitOrThrow();
var pairs = listFit.CheckPairs(lists);
Console.WriteLine(pairs.TestedCount);  // 28

// Allow for the number of pairs. A pair without a p-value was not tested, so leave it out.
ItemPairCheck[] tested = [.. pairs.Where(pair => !double.IsNaN(pair.PValue))];
var adjusted = PValueAdjustment.BenjaminiHochberg([.. tested.Select(pair => pair.PValue)]);
foreach (var (pair, value) in tested.Zip(adjusted).Where(pair => pair.Second < 0.05))
{
    Console.WriteLine($"{pair} ({value:G2} after the adjustment)");
}
```

```fsharp
let showAlike (fit: ItemFit) (answers: ItemResponses) =
    for pair in fit.CheckPairs answers do
        if pair.PValue < 0.001 then
            printfn "%O" pair
```

```text
28
ball and dog: an extra correlation of 0.24, with a p-value of 1.1E-09 (2.9E-08 after the adjustment)
ball and milk: an extra correlation of -0.12, with a p-value of 0.00065 (0.009 after the adjustment)
```

- **The extra correlation says how alike the answers are among people of equal ability.** The model expects 0. If one
  answer repeats the other for three people in ten, it is about 0.3. A negative value means that a yes to one item goes
  with a no to the other.
- **A search of many pairs finds some by chance.** A test of 20 items has 190 pairs, and about 10 of them have a p-value
  below 0.05 if the model is right. A test of 680 items has 230,860 pairs, and about 11,500 do. So adjust the p-values,
  as the example does, or look only at the pairs with a large correlation.
- **One pair that is alike makes other pairs look less alike.** The copied answers make the curves of "ball" and "dog"
  too steep, so "ball" and "milk" seem to go together too little. After a fit without "dog", their correlation is −0.07
  with a p-value of 0.044. That is the smallest of 21 p-values, so it can be chance. Start with the pair that has the
  smallest p-value, leave out one of its items, and fit and check again.
- **The p-values work if people answered different items.** We simulated 1,000 sets of 20 items for 500 people, and
  1,000 sets of two forms with 1,000 people. The model was right. Of the pairs, 5.0% had a p-value below 0.05, and 0.1%
  had one below 0.001. The share below 0.05 of a single pair went from 2.8% to 7.4%.
- **They are less exact if earlier answers choose the later items.** The check does not know that rule. In two simulated
  tests of this kind, 4% and 5% of the pairs had a p-value below 0.05, but the share of a single pair went from 0% to
  14%. Trust the average, and look twice at a pair with an item that helped to choose the others. The correlation stays
  near 0 for a right model. If everyone with both items gave the same answer to one of them, the pair has no p-value and
  no correlation. This happens if only the people who said yes to the first item got the second.
- **A pair can have no p-value.** Two answers have four combinations. If the model expects fewer than two people with
  one of them, the p-value and the correlation are NaN. This is common for two very easy items, and for items of forms
  that few people both answered. It also happens if people gave more than 64 answers that together say little about their
  ability.
- **A short test can have p-values without correlations.** In a two-parameter fit to a few items, steeper curves can
  explain the likeness away. The correlation would then be too small, so it is NaN. In simulations of the two-parameter
  model this happened to 66% of the pairs with 4 items, to 31% with 5 items and to none with 8. It also happens in a long
  test if each person answers only a few of the items. We simulated 12 items with 4 answers from each person, where one
  item repeated another for three people in ten. For two such pairs, 7 and 39 of 40 sets had no correlation. The average
  of the others was 8% and 14% too small.
- **A check can miss a problem.** In a test of 20 items and 500 people, the check found a pair where one answer repeated
  the other for two people in ten in 97% of 200 sets. For one person in ten it was 57%. These shares use p-values
  below 0.05 for one pair, without an adjustment.
- **A large correlation is rough.** If one of 12 items repeated another for six people in ten, the average estimate was
  0.69 and the truth 0.63.

If two items are alike, keep one of them, or join them into one item with your own rule. The library does neither.

### Look for items that are harder for one group

Two groups can differ in ability, and that is no fault of an item. But an item can also be harder for the people of one
group than for equally able people of the other. Their scores are then too low. `CheckGroups` checks this for a fit with
two [groups](#name-the-groups-if-age-chose-the-items). It fits each item twice: once with the same values in both
groups, and once with values of its own in each. Both fits give each group its own average ability.

In this example, children in the south seldom see snow. Five of the ten words have to do with snow, and each of them is
harder there by 1. The children of both towns are equally able:

```csharp
string[] snowWords = ["snow", "sled", "mitten", "scarf", "boot"];
string[] townWords = ["milk", "dog", "ball", "tree", "jump", .. snowWords];
double[] inNorth = [-1.6, -1.0, -0.2, 0.6, 1.2, -0.8, 0.9, 0.2, 0.5, -0.4];
double[] inSouth = [.. townWords.Zip(inNorth, (word, place) => snowWords.Contains(word) ? place + 1 : place)];

List<string> names = [], heard = [];
List<int> known = [];
var towns = new Dictionary<string, string>();
foreach (var (town, places, seed) in new[] { ("north", inNorth, 1UL), ("south", inSouth, 2UL) })
{
    var table = ItemBank.FromDifficulty(townWords, Enumerable.Repeat(1.5, 10), places).Simulate(people: 600, seed).ToDataFrame();
    foreach (var (number, item, answer) in table.Column<string>("person")
        .Zip(table.Column<string>("item"), table.Column<int>("answer")))
    {
        names.Add($"{town} {number}");
        heard.Add(item);
        known.Add(answer);
        towns[$"{town} {number}"] = town;
    }
}

var twoTowns = ItemResponses.Create(Series.Create([.. names]), Series.Create([.. heard]), Series.Create([.. known]));
var townFit = ItemResponseModel.Fit(twoTowns, ItemModel.Rasch, towns).GetFitOrThrow();
Console.WriteLine(townFit.CheckGroups(twoTowns, towns));
```

```text
Item    Difficulty      Error  Chance of a yes      P-value
------  ----------  ---------  ---------------  -----------
tree     -0.685482   0.096142          0.17386  9.68189E-13
snow      0.585241   0.102511        -0.152052  4.71849E-09
dog      -0.561133   0.111085         0.116685  4.35827E-07
mitten    0.483598   0.105033        -0.118009  2.37464E-06
scarf     0.520409   0.113844        -0.111351    2.397E-06
jump      -0.52276   0.110794         0.100592   2.9469E-06
ball     -0.407792  0.0954518         0.108987  2.03188E-05
boot      0.406007  0.0992468        -0.108381  3.20376E-05
sled      0.411047   0.126679       -0.0714803  0.000851329
milk     -0.308344   0.131454        0.0467843    0.0193732

Each difference is south minus north, for people of equal ability.
10 items have a p-value. If the model is right for all of them, about 0.5 fall below 0.05 by chance.
Some numbers are rounded to 6 significant digits or to a whole number.
```

The check blames "tree" first, and nothing is wrong with that word. The items that the groups share are the only way to
tell how able one group is beside the other. They are called links. For each item, the check takes all the others as
links. Here five of them are harder in the south, so the children there seem less able than they are. The good words
then seem too easy for them.

If you know some items that work in the same way in both groups, name them. The check then trusts only those:

```csharp
Console.WriteLine(townFit.CheckGroups(twoTowns, towns, linkingItems: ["milk", "dog", "ball"]));
```

```fsharp
let showUnequal (fit: ItemFit) (answers: ItemResponses) (groups: Dictionary<string, string>) (links: string list) =
    for check in fit.CheckGroups(answers, groups, links) do
        if check.PValue < 0.01 then
            printfn "%O" check
```

```text
Item    Difficulty     Error  Chance of a yes      P-value
------  ----------  --------  ---------------  -----------
snow      0.931932  0.117713        -0.235966  1.80788E-16
mitten    0.887932  0.124212        -0.214339  1.02182E-13
scarf     0.934707  0.133474        -0.198286  2.23508E-13
boot      0.795679  0.116667        -0.208826  1.96277E-12
sled      0.850739  0.146342         -0.14658   1.2273E-09
tree     -0.181565  0.114989        0.0459488     0.115024
jump    -0.0037965  0.131427      0.000725407     0.976956

Each difference is south minus north, for people of equal ability.
7 items have a p-value. If the model is right for all of them, about 0.4 fall below 0.05 by chance.
Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Wrong links make the check blame the wrong item.** Nothing in the answers says which items to trust. If half of the
  items are harder for one group, the other half can seem easier for that same group, and both descriptions fit equally
  well.
  So choose the links by what you know about them, before you look at the result. The check does not test the links.
- **A few good links are better than many doubtful ones,** but each good link makes the differences more exact. With only
  one, the whole result rests on that item.
- **The check can fail to use a link.** A link that only one group answered cannot say how far apart the groups are. With
  few people, the answers sometimes also cannot place a link once every other item has values of its own in each group.
  Then the other links do all the work. `UnresolvedLinks` and a note under the table say which link it was and why.
- **The difference in difficulty is in units of ability.** The standard deviation of ability over everyone is 1. The
  error says how far the estimate is from the truth, typically.
- **The chance of a yes is easier to read.** It is the average difference for the people who answered the item. At equal
  ability, a child in the south is 24 percentage points less likely to know "snow". With thousands of people, a
  difference too small to matter can still have a small p-value, so look at this number too.
- **The two-parameter model adds the difference in discrimination.** An item can say more about ability in one group than
  in the other. The p-value then covers both differences at once, and the average chance can be near 0.
- **The p-values work if the groups differ in ability.** We simulated 1,000 sets of 10 good items for two groups of
  1,000 people, whose averages were one standard deviation apart. Of the items, 5.4% had a p-value below 0.05 in the
  Rasch model and 5.5% in the two-parameter model. With three named links it was 4.4% and 5.1%. With 8 items and two
  groups of 200 people it was 5.5% and 5.6%.
- **A check can miss a problem.** We made one of 20 items harder by 0.5 for one group, in 200 sets for each model. With
  300 people in each group, the check found it in 91% of the sets for the Rasch model and in 92% for the two-parameter
  model. These shares use p-values below 0.05 without an adjustment. With 1,000 people in each group and the two-parameter
  model, it found the item in all of 150 sets.
- **One faulty item also moves the others a little.** The faulty item is one of the links when the check looks at a good
  one. In those 150 sets, 7% of the good items had a p-value below 0.05. Start with the smallest p-value, leave that item
  out, and fit and check again.
- **Some items have no p-value,** and [the check says why](#see-why-an-item-has-no-p-value).

A difference is no proof that an item is unfair. Perhaps one school taught the topic and the other did not. Someone has
to read the item and decide. The library removes nothing and changes no score.

#### See why an item has no p-value

Sometimes the answers cannot tell whether an item works in the same way in both groups. Its row in the table is then
blank, or has no difference in difficulty. `BlankReason` says why, and so do the text of the check and a note under the
table. It is null if the item has both numbers. `ToDataFrame()` has the name of the reason in the column `blankReason`,
which is empty for such an item.

Suppose that nobody asked the children in the south about "jump":

```csharp
int[] asked = [.. Enumerable.Range(0, names.Count).Where(row => heard[row] != "jump" || towns[names[row]] == "north")];
var fewer = ItemResponses.Create(Series.Create([.. asked.Select(row => names[row])]),
    Series.Create([.. asked.Select(row => heard[row])]), Series.Create([.. asked.Select(row => known[row])]));
var fewerFit = ItemResponseModel.Fit(fewer, ItemModel.Rasch, towns).GetFitOrThrow();
foreach (var check in fewerFit.CheckGroups(fewer, towns, linkingItems: ["milk", "dog", "ball"]))
{
    if (check.BlankReason is not null)
    {
        Console.WriteLine(check);
    }
}
```

```fsharp
let showBlank (fit: ItemFit) (answers: ItemResponses) (groups: Dictionary<string, string>) (links: string list) =
    for check in fit.CheckGroups(answers, groups, links) do
        match Option.ofNullable check.BlankReason with
        | Some ItemGroupBlankReason.TooFewAnswers -> printfn "%s needs more answers" check.Name
        | Some _ -> printfn "%O" check
        | None -> ()
```

```text
jump: no p-value, because a group gave fewer than five yes or fewer than five no answers
```

The F# function prints `jump needs more answers` for the same answers.

| Reason | What it means | What you can do |
| --- | --- | --- |
| `TooFewAnswers` | In at least one group, fewer than five people said yes, or fewer than five said no. | Collect more answers. |
| `OnlyLink` | The groups share no other item, so nothing else says how far apart they are. | Nothing with these answers. This item alone links the groups. |
| `NoSeparateFit` | The fit with values of the item's own in each group has no result. | Collect more answers, or look at the item. |
| `NoSharedFit` | The fit with the same values in both groups has no result. | Look at the item, and name more links. |
| `NoLinkFit` | The links could not be fitted together with the other items, so no item has a p-value. | Name more links, or other ones. `UnresolvedLinks` can say which link failed. |
| `NoDifficulty` | The item has no usable difficulty in one of the groups. There, the chance of a yes falls as ability rises, or is almost flat, or gives a difficulty more than 1,000 from 0. The item still has a p-value. | Look at the item. If the chance falls, perhaps someone coded the answers the wrong way round. If it is almost flat, the item says little about ability in that group. |

**A blank row does not show that an item is faulty, or that it is good.** We simulated 8 items in the two-parameter
model with two named links. With groups of 100 and 120 people, 33 of 3,031 checks of good items were blank. With 400 and
500 people, none of 2,399 were. Then we turned the answers to one item round in one group of these larger sizes. In the
105 sets where the first fit kept that item, 63 of its checks were blank with two links, and 4 with four links.

### Look at the shape of ability

The fit assumes that ability follows a normal curve. Two populations that are far apart break that rule, such as children
who have and have not started school. A wrong curve changes how often each total score comes up. It also makes good items
look bad. `CheckAbility` asks whether the normal curve is right. Like the other checks, it needs the answers that you
fitted, and the groups if the fit has them.

In this example, three children in ten come from a population with a higher ability:

```csharp
var twoAges = AbilityPrior.Mixture(weights: [0.3, 0.7], means: [1.4, -0.6], standardDeviations: [0.4, 0.4]);
var mixed = bank.WithPrior(twoAges).Simulate(people: 2_000, seed: 42);

var normalFit = ItemResponseModel.Fit(mixed, ItemModel.TwoParameter).GetFitOrThrow();
Console.WriteLine(normalFit.CheckAbility(mixed));
Console.WriteLine(normalFit.CheckItems(mixed).Count(check => check.PValue < 0.05));  // 5

var bentFit = ItemResponseModel.Fit(mixed, ItemModel.TwoParameter, AbilityShape.Estimated).GetFitOrThrow();
Console.WriteLine(bentFit.CheckItems(mixed).Count(check => check.PValue < 0.05));    // 1
```

```fsharp
let showWrongCurves (fit: ItemFit) (answers: ItemResponses) =
    for check in fit.CheckAbility answers do
        if check.PValue < 0.05 then
            printfn "%O" check
```

```text
Ability       Assumed share  Estimated share
------------  -------------  ---------------
below -1.5            0.067             0.01
-1.5 to -0.5          0.242            0.411
-0.5 to 0.5           0.383            0.273
0.5 to 1.5            0.242            0.192
above 1.5             0.067            0.115

2000 people. The gap is 0.152. The p-value is 9.9E-15.
```

With the normal curve, five of the eight good items look bad. With an estimated shape, one does.

- **The gap says how wrong the curve is.** Take any ability, and compare the share of people below it under the normal
  curve with the share that the answers suggest. The gap is the largest difference. Here it is 0.15, and in the
  population that we simulated it is 0.17.
- **The ranges say where the curve is wrong.** They are in standard deviations from the mean. Here almost nobody is far
  below the mean, and more people than expected are far above it.
- **The p-value says whether it can be chance.** Read both numbers, because chance alone gives a gap too. In sets of 500
  people with normal ability and 20 items, the average gap was about 0.025. With 1,000 people and 8 items it was 0.04.
- **The gap is an estimate.** It comes from a second fit with an [estimated
  shape](#check-the-result-with-another-shape-of-ability), and two bends cannot follow every curve. We simulated 500
  people and 20 items. For two populations the average was 0.085 and the truth 0.081. For exponential ability it was
  0.124 and the truth 0.159. In a test of 8 items, small gaps come out too large: 0.055 on average for a truth of 0.034.
- **The gap can be NaN.** This happens if the answers do not settle the second fit. It is common if the normal curve is
  right. Of the sets with normal ability above, a third had no gap with 20 items, and about 60% had none with 8. There is
  still a p-value.
- **The p-value works if people answered different items.** We simulated 1,000 sets of 20 items for 500 people, and
  1,000 sets of two forms with 1,000 people. Ability was normal. With both models, 4.4% to 5.5% of the sets had a
  p-value below 0.05. In tests of 4, 5 and 8 items it was 4.0% to 5.8%, and for groups of 500 people it was 4.2% to
  6.3%. For a group of only 40 people it was 5.4% with the Rasch model and 6.5% with the two-parameter model.
- **It is less exact if earlier answers choose the later items.** The check does not know that rule. In 2,000 simulated
  sets of such a test, 7.3% had a p-value below 0.05 with the Rasch model, and 3.4% with the two-parameter model.
- **A check can miss a problem.** We simulated 500 people with 20 items, where three people in ten came from a higher
  population. If the two were 3 standard deviations apart, 99% of the sets had a p-value below 0.05. If they were 2
  apart, about a third did.
- **A faulty item can set it off.** If one person in five guessed one of 20 items, about 11% of the sets of 2,000 people
  had a p-value below 0.05. So look at the items too. If one or two stand out, start with them. If many do, start with
  ability.
- **With groups, each group has a check.** The answer then is a table with a row for each group, and `Levels` holds the
  ranges. The gap of a group comes from a fit to the people of that group alone.

If the curve is wrong, fit again with `AbilityShape.Estimated`. If you know who belongs to which population, [name the
groups](#name-the-groups-if-age-chose-the-items) instead. A fit that already estimated the shape assumed no normal curve,
so `CheckAbility` throws for it.

### Look at one person's answers

The model says that a person fails hard items sooner than easy ones. Someone who guesses, who gives up halfway or whose
answer sheet was read wrongly can fail easy items and pass hard ones. The score of that person then means little.
`CheckPeople` checks each person. It needs only the values of the items and the answers, so it is a method of the bank.
It works with a published list too, and for a single new person. After a fit, use `fit.Bank`.

In this example, the computer read the answer sheet of one of 500 pupils from the bottom up:

```csharp
var questions = Enumerable.Range(1, 20).Select(number => $"question {number}");
var quiz = ItemBank.FromDifficulty(questions, Enumerable.Repeat(1.4, 20),
    Enumerable.Range(0, 20).Select(place => -1.9 + 0.2 * place));
var sheets = quiz.Simulate(people: 500, seed: 42).ToDataFrame();
int[] marks = [.. sheets.Column<int>("answer")];
Array.Reverse(marks, 6 * 20, 20);  // the seventh pupil
var marked = ItemResponses.Create(sheets.Column<string>("person"), sheets.Column<string>("item"), Series.Create(marks));

var people = quiz.CheckPeople(marked);
Console.WriteLine(people.Count(person => person.PValue < 0.05));  // 23

var allowed = PValueAdjustment.BenjaminiHochberg([.. people.Select(person => person.PValue)]);
foreach (var (person, value) in people.Zip(allowed).Where(person => person.Second < 0.05))
{
    Console.WriteLine($"{person} ({value:G2} after the adjustment)");
}
```

```fsharp
let showUnusual (bank: ItemBank) (answers: ItemResponses) =
    for person in bank.CheckPeople answers do
        if person.PValue < 0.001 then
            printfn "%O" person
```

```text
23
person 7: an agreement of -1.29, with a p-value of 7.2E-11 (3.6E-08 after the adjustment)
```

- **The agreement says how closely the answers follow the difficulty of the items.** It is about 1 on average if the
  model is right. It is about 0 for someone who tosses a coin, and below 0 for someone who mostly fails the easy items
  and passes the hard ones.
- **One person's agreement is rough.** Nine in ten people had a value between 0.5 and 1.4 in simulations of a right
  Rasch model with 20 items. In a short test the average is a little above 1. It was 1.11 with 5 items.
- **The p-value says whether it can be chance.** It is how often a person who follows the model would give answers that
  follow the items this little or less. Answers that follow the items more closely than usual get a value near 1.
- **A search of many people finds some by chance.** In the example, 23 of the 500 pupils have a p-value below 0.05, and
  22 of them answered as the model says. So adjust the p-values, as the example does.
- **The p-values are a little cautious.** Nobody knows the exact ability of a person, so the p-value is an average over
  the abilities that the answers allow. That makes very small values slightly rarer. We simulated 1,000 sets of 20 items
  for 500 people, and 1,000 sets of two forms with 1,000 people. The model was right. Of the people, 4.4% to 4.6% had a
  p-value below 0.05 and not 5%. About 0.1% had one below 0.001. The check treats the values of the items as exact.
- **Some tests give fewer false alarms, and can also miss more.** In tests of 5 and 8 items, 3.1% to 4.5% of the people
  had a p-value below 0.05. In a test where earlier answers choose the later items it was 3.4% and 3.5%. In tests that
  were too easy or too hard for most people it was 1.8% to 3.5%.
- **A short test gets an exact count.** With up to 16 different items, or a few groups of identical ones, the library
  counts every pattern of answers that the person could give. In a longer test it uses a formula. In simulations of
  tests where the formula takes over, a p-value below 0.1 was 0.85 to 1.09 times the exact one.
- **A check can miss a problem.** We let one person toss a coin in each of 200 sets, or 1,000 for the test of 10 items.
  The share of them with a p-value below 0.05 depends on the number of items. The first figure is for the Rasch model
  and the second for the two-parameter model:

  | Items answered by a coin | Found |
  | --- | --- |
  | All of 10 | 74% and 79% |
  | All of 20 | 90% and 94% |
  | About half of 20 | 61% and 63% |
  | About a quarter of 20 | 30% and 40% |

- **A value can be NaN.** One answer says nothing about a pattern, and neither do items of equal difficulty. Then there
  is no p-value. If all the answers of a person are the same, there is a p-value but no agreement.
- **If many people stand out, look at the items first.** An item with the wrong values makes good answers look unusual.

A small p-value does not say why the answers are unusual. It is no proof that someone cheated or did not try. A pupil who
missed the first lessons can also fail easy questions and pass hard ones. Look at the answers, and ask. The library
removes nobody.

## Save the items

A fit needs the answers of many people, but a score needs only the bank. Save the bank to a file, and another program can
load it and score people.

```csharp
using (var file = File.Create("words.bank"))
{
    fit.Bank.Save(file);
}

using var saved = File.OpenRead("words.bank");
var loaded = ItemBank.Load(saved);
var zoeLater = loaded.Score(answers)["Zoe"];       // 0.50 with an error of 0.66
```

```fsharp
open System.IO

let save (path: string) (bank: ItemBank) =
    use file = File.Create path
    bank.Save file

let load (path: string) =
    use file = File.OpenRead path
    ItemBank.Load file

save "words.bank" bank
let loaded = load "words.bank"
```

- **The bank keeps its prior.** That includes one that you set with [`WithPrior`](#use-the-spread-of-one-group), the mix
  of several groups and an estimated shape. Everyone who loads the file scores people in the same way.
- **To keep the errors of the items too, save the fit.** `fit.Save` also writes the groups, the counts of answers and the
  items that were set aside. `ItemFit.Load` reads that file, and `ItemBank.Load` does not.
- **Neither file has the names of the people or a list of their answers.** That does not make them anonymous. They have
  the names of the items, and the file of a fit also has the names of the groups. If only one person answered an item,
  the counts in the file of a fit show what that person said.
- **The scores have the same bits** on the same machine with the same version of .NET. Elsewhere the last digits can
  differ, as they do without a file.
- **A damaged file does not load.** `Load` throws a `FormatException` if the file is too short or if any byte has changed.

The [rules for saved files](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/saved-files.md#the-fields-of-an-item-bank)
list the fields.

## Ask fewer items

An item that is far too easy or far too hard for a person says little about them. An **adaptive test** looks at the
answers so far and asks the item that says the most at the current score. It can reach the same error with fewer items
than a fixed test. First read [when not to use one](#know-when-not-to-use-an-adaptive-test).

`AdaptiveTest` holds the answers and the score of one person. It has no clock, screen or storage, so your program asks
the question:

```csharp
var range = Enumerable.Range(0, 200);
var vocabulary = ItemBank.FromDifficulty(
    range.Select(i => $"word {i}"), range.Select(i => 1.5 + 0.1 * (i % 10)), range.Select(i => -2.5 + 0.025 * i));

// Stop when the error reaches 0.25, but ask at least 10 words and at most 40.
var rules = new AdaptiveTestOptions { MinimumItems = 10, MaximumItems = 40, StandardError = 0.25 };
var test = new AdaptiveTest(vocabulary, rules);
while (test.Next is { } next)
{
    test.Record(next, Says(next));
}

Console.WriteLine($"{test.Score}, after {test.Answers.Count} words");  // 0.52 with an error of 0.25, after 14 words

// Stands in for the person, who knows the easier words.
static bool Says(string word) => int.Parse(word.AsSpan(5)) < 120;
```

```fsharp
let vocabulary =
    ItemBank.FromDifficulty(
        [ for i in 0..199 -> $"word {i}" ],
        [ for i in 0..199 -> 1.5 + 0.1 * float (i % 10) ],
        [ for i in 0..199 -> -2.5 + 0.025 * float i ]
    )

let rules = AdaptiveTestOptions(MinimumItems = 10, MaximumItems = 40, StandardError = 0.25)

let rec run (test: AdaptiveTest) says =
    match test.Next with
    | null -> test
    | next ->
        test.Record(next, says next)
        run test says

let finished = run (AdaptiveTest(vocabulary, rules)) (fun word -> int (word.Substring 5) < 120)
printfn $"{finished.Score}, after {finished.Answers.Count} words"
```

- **The next item is the one with the most [information](#see-where-a-test-measures-well) at the current score.** If two
  items give the same, the test takes the first of them in the bank. So the same answers always lead to the same items.
- **The score starts from the prior of the bank.** It is the score that `Score` gives for the same answers. The error
  also depends on the prior, so [another prior](#use-the-spread-of-one-group) can make a test stop sooner or later.
- **Without a limit, a test asks every item.** Set `MaximumItems`, `StandardError` or both.
- **`StartAbility` chooses a first item for someone you know something about,** such as their age. It does not change
  how the score is worked out.
- **`ExcludedItems` are never asked.** Use it for the items of the last visit.
- **`Record` takes any item that has no answer yet.** So a test can start with items that you choose.

### Continue a test later

Save `AnsweredItems` and `Answers` in your own way, and pass them to `Resume`. With the same bank, rules and order, the
test gives the same next item and the same score.

```csharp
var started = new AdaptiveTest(vocabulary, rules);
started.Record("word 99", answer: true);
string[] savedItems = [.. started.AnsweredItems];
int[] savedAnswers = [.. started.Answers];

var continued = AdaptiveTest.Resume(vocabulary, savedItems, savedAnswers, rules);
Console.WriteLine(continued.Next == started.Next);  // True
```

```fsharp
let continued = AdaptiveTest.Resume(vocabulary, finished.AnsweredItems, finished.Answers, rules)
```

### Try the rules on answers that you have

`Replay` gives each person in a table of answers a short test. It offers a person only the items that they answered, and
never counts a missing answer as a no.

```csharp
var pupils = vocabulary.Simulate(people: 2_000, seed: 7);
var replay = AdaptiveTest.Replay(vocabulary, pupils, rules);
Console.WriteLine(replay);
```

```fsharp
let pupils = vocabulary.Simulate(people = 2_000, seed = 7UL)
let replay = AdaptiveTest.Replay(vocabulary, pupils, rules)
printfn "%O" replay
```

```text
Result                             Value
---------------------------------  -----
People                              2000
Mean number of items                14.9
Items never used                      75
Correlation with the full score    0.976
Correlation with the true ability   0.97

The short score and the full score share answers, so their correlation looks better than it should.
```

- **`Correlation` looks better than it should.** It compares the short score with the score from all of the person's
  answers. The same answers are in both.
- **`TrueCorrelation` compares the short score with the true ability.** Only answers from `Simulate` have one. It is
  null for all others.
- **`UnusedItems` names the items that nobody got.** An item that nobody answered, or that you excluded, does not count.
- **`Scores`, `FullScores` and `UsedAnswers` hold the details.** Use them to compare the scores of each person.

**A replay does not show that the short test works.** The people gave these answers in a full test. In a short one they
get other items before each question, and they can be less tired.
[Kachergis and others (2022)](https://doi.org/10.1044/2022_JSLHR-21-00372) found a correlation of .99 between an
adaptive test and the full form in a simulation. When 204 families answered both forms, it was .92. So run a trial in
which the same people answer both forms.

### Know when not to use an adaptive test

- **You need the answer to certain items.** A study that teaches some words needs those words asked. An adaptive test
  may leave them out. Ask them all, or record them first and let the test add others.
- **You want to compare people item by item.** Each person gets other items, so only the scores can be compared.
- **The content must be balanced.** The test looks only at information. It can ask ten verbs and no noun. This library
  has no rule for that yet.
- **The items must stay secret.** Everyone starts with the same item, and a few items do most of the work. In a
  simulation with 680 items and 25 for each of 2,000 people, 504 items were never asked. Nothing here limits how often
  an item is used.
- **Few people stand behind the item values.** The next section shows what that does to the error.

### Know how far to trust the error of an adaptive test

We simulated tests of 20 items from a bank of 200. If the item values are exact and people come from the population of
the bank, 95% intervals held the true ability of 95.0% of 20,000 people. For tests that stopped at an error of 0.3, it
was 95.1%.

**The rate is not 95% at each ability.** The score pulls people toward the average, so the intervals miss more often for
people far from it. Each rate comes from 20,000 people of that ability:

| True ability | Intervals that held it |
| --- | --- |
| −2 | 92.5% |
| −1 | 94.9% |
| 0 | 96.1% |
| 1 | 95.6% |
| 2 | 92.9% |

**The rate is too low if few people stand behind the item values.** The error treats the values as exact. An adaptive
test prefers items with a large discrimination, and some of those are large only by chance. We fitted the 200 items with
the two-parameter model to simulated people, and then tested 1,000 new people with each fit:

| People behind the items | Fits | Intervals that held the true ability |
| --- | --- | --- |
| 200 | 60 | 88.8% |
| 500 | 40 | 92.8% |
| 2,000 | 20 | 94.5% |

Chance alone moves these three rates by about 0.4, 0.2 and 0.2 points, which is one standard error. The
[plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#scores-and-adaptive-tests) has
another trial with other items. It gave 85.8%, 92.7% and 95.3%. Real answers also break the model in ways that no
simulation here covers, so expect lower rates.

**Chosen items say more than random ones.** We fitted 680 items to 1,461 simulated people and tested 2,000 new ones.
After 25 chosen items, the scores had a correlation of .977 with the true ability. After 25 random items it was .928.

## Know what the error of a score leaves out

- **The error treats the item values as exact.** Values that came from a few hundred people are uncertain, and the true
  error is then larger. The [trial in the
  plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#scores-and-adaptive-tests)
  gives examples.
- **A 95% interval is an approximation.** It is a normal curve around the score. For the eight words above, the
  intervals of the default score held the true ability of 95% of 20,000 simulated people. For people far from the
  average they hold it less often. They can also fail if the prior mixes groups that lie apart and the items cannot tell
  them apart. With two such groups and one weak item, the intervals held it for only 86% of people.
  [Simulate](#simulate-people) your own test to find its rate.
- **A missing row means that the item was not asked.** A skipped item is different. If people skip what they find hard,
  leaving out those rows makes them look more able.

## Use the spread of one group

A bank starts from a normal curve with a mean of 0 and a standard deviation of 1. `WithPrior` makes a copy that starts
from another curve, or from a mix of several. Only the first two scores use it.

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
| Difficulty in the bank, and the mean of each normal curve in a prior | −1,000 to 1,000 |
| Standard deviation of each normal curve in a prior | 0.01 to 10 |

Look closely at a very large discrimination. In the [trial in the
plan](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/item-response-plan.md#what-a-dedicated-fit-can-do),
only three people said yes to one item, and a fit gave it a discrimination of 119. One mistaken yes to that item then
moved a score from −0.02 to 2.81.

A fit to 7,633 people and 680 items took 2.9 seconds on four threads of a cloud machine for the two-parameter model, and
1.4 seconds for the Rasch model. A
[benchmark](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/benchmarks/ItemFit/README.md) gives the
details. A fit uses a square matrix with two rows per item in a two-parameter fit, or one per item and one for the
shared discrimination in a Rasch fit. With one normal curve, the array can hold at most 23,170 items in a two-parameter
fit and 46,339 in a Rasch fit. Each additional group or an estimated shape takes two more rows. Pass a
`CancellationToken` to stop a long fit.

`CheckPairs` took about 30 seconds for the 230,860 pairs of those 680 items on four threads, and about 95 seconds on
one. A [benchmark](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/benchmarks/ItemPairs/README.md)
gives the details.

`CheckPeople` took about 33 seconds for 7,633 people with 680 answers each on one thread, and about 9 seconds on four.
For 20,000 people with 15 answers each it took about 14 seconds on one thread, because it counts every pattern.

`CheckGroups` fits the answers again for each item that it checks. On four threads that took about 1.5 seconds for 2,000
people with 20 items. For 7,633 people with 680 items it takes about 3 seconds for each item in the two-parameter model
and 1.3 seconds in the Rasch model, so about 34 and 14 minutes for all of them.

One step of an adaptive test, which takes an answer and chooses the next of 680 items, took about 30 millionths of a
second on one thread of a 4-core cloud machine. This is an average over the first 50 items. A replay of 2,000 people
with 680 answers each and 50 items took about 3.5 seconds.

On one thread of a 4-core cloud machine, the default method scored 7,633 people on 680 items each in under 3 seconds. It
scored 20,000 people on 15 items in about 0.2 seconds. Very steep items and a very wide prior take longer.
