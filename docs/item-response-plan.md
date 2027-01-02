# A plan for item response models

**Proposed on 29 December 2026.** Add what someone needs to turn answers into scores, and to check that the questions
work. It should serve a test, a questionnaire or a checklist, in a classical and in a Bayesian analysis.

An **item** is one question, task or word. An **item response model** gives each person a value, called **ability**, and
each item a **difficulty** on the same scale. In the Rasch and two-parameter models below, a person whose ability equals
the difficulty has an even chance of a yes. Two people can then be compared even if they answered different items, and
an error comes with each score.

This plan adds to the [workplan](workplan.md). It overlaps with the [categorical models](categorical-models-plan.md),
which plan ordered and single-choice outcomes without an ability. [Decisions](#decisions) says how the two could share
that work.

## Questions to answer

| Question | What answers it |
| --- | --- |
| How able is this person, and how sure are we? | A score with a standard error, from items whose values are known |
| How hard is each item, and how well does it tell people apart? | A fit to the answers of many people |
| Can we compare people who were asked different items? | The same fit. Items that both groups answered link the two. If age or expected ability decides who gets which items, the fit also needs a group for each person. If earlier answers decide, it needs those answers |
| Does an item belong in the test? | Checks of each item, and of pairs of items that are too alike |
| Is the assumed curve of ability right? | A check of its shape |
| Did this person answer as the model says? | A check of each person |
| Is an item harder for one group of equally able people? | A test of the item between groups |
| Where on the scale does the test measure well? | Its information at each ability. More information means a smaller standard error |
| Can we ask fewer items? | An adaptive test, which picks each item from the answers so far |
| Do age, school or the length of a word explain the answers? | One model with those predictors, not a second analysis of the scores |

## The models

Here θ is the ability of the person, and *b* is the difficulty of the item. The formulas give the log odds of a yes.

| Model | Log odds of a yes | What it adds |
| --- | --- | --- |
| Rasch | θ − *b* | Every item tells people apart equally well |
| Two-parameter (2PL) | *a*(θ − *b*) | Each item has its own **discrimination** *a*. A larger value separates people near its difficulty more sharply |
| Three-parameter (3PL) | No simple form | A chance of a yes by guessing, however low the ability |
| Graded, and partial credit | One formula for each step | Ordered answers, such as never, sometimes and often |

The Rasch formula leaves the spread of ability free, so the fit estimates it. If ability is divided by its standard
deviation σ, the same model has a discrimination of σ for every item. [Design choices](#design-choices) gives the
conversion.

## What works today

When this plan was proposed, no guide or API in the repository named these models. Several could be fitted all the same.

| Task | Classical | Bayesian |
| --- | --- | --- |
| Rasch | Yes. It is a logistic mixed model with one coefficient for each item and a varying intercept for each person | Yes |
| Rasch with predictors for people, items and groups | Yes, with the Laplace approximation | Yes, not tried |
| 2PL and 3PL | No. The product *a*θ is not a mixed model | Yes, written by hand |
| Graded answers | No | Yes, with a `CustomCountDistribution` of about 15 lines |
| Score for a new person from known items | No | By hand |
| Checks of items, information and adaptive tests | No | By hand |

## What the sources say

| Source | What it shows | What follows here |
| --- | --- | --- |
| [Fischer and Molenaar (1995)][fischer] | In the Rasch model, the number of yes answers holds all the information about ability. That stops being true once discrimination is estimated (p. 217). Chapters 5 and 6 test the fit of items and people. Items never asked are easy to allow for, but items that a person chose to skip are not (p. 39) | Offer Rasch beside the 2PL. Treat a missing row as "not asked", and say so |
| [Fox (2010)][fox] | A second analysis that takes estimated abilities as data gives standard errors that are too small (p. 150). If the items that people get depend on something like their grade, a fit that ignores it gives wrong item values (p. 150). Mixed models cover only the Rasch family (p. 145). Checks can compare item pairs, total scores and people with simulated answers (pp. 122-128) | Always return a standard error with a score. Recommend one model where there are predictors. Let a fit take a group for each person. Show how a Bayesian check can look up the person and item of each row |
| [Makransky and others (2016)][makransky] | A 2PL for 680 words, from 1,461 children. A test of 50 chosen words correlated .952 with all 680. It never used 386 of the words | A fit must handle hundreds of items. Report which items an adaptive test ignores |
| [Wang, Chen and Jiang (2020)][wang] | A score on the first items can decide which items come next. One population is then enough, if the fit includes the first answers. A separate normal curve for each route gives biased item values (section 4 of the manuscript) | Do not treat a route as a group. Keep the answers that chose the route |
| [Kachergis and others (2022)][kachergis] | A 2PL for the same checklist from 7,633 children, some of whom had a shorter form. In simulation, an adaptive test correlated .99 with the full form. When 204 families answered both, it was .92 | Accept different items for different people. Do not present a replay of old answers as proof |

The sources disagree on two points.

- **Whether items should fit the model, or the model the items.** Chapter 1 of Fischer and Molenaar recommends items
  that satisfy the Rasch model wherever possible (p. 5). Both vocabulary papers used the 2PL. Kachergis and others first
  compared four models, and the 2PL did best on every dataset by the stricter of their two criteria. Code cannot settle
  this. Offer both, name the model in every call and let a guide explain the choice.
- **Which score to use.** Makransky and others use an estimate corrected for bias, by weighted likelihood. Kachergis and
  others use the most likely value under a normal prior, which pulls scores toward the average, because it may be
  steadier and less extreme. The trial below shows what each one gives up.

## Results of a trial

Throwaway programs tested the library and a prototype with simulated answers and fixed seeds. They are not part of the
test suite. The first task in each step is to reproduce its results from committed code.

### What the library does now

| Check | Result |
| --- | --- |
| Rasch as a mixed model, 1,000 people, with 25 nodes | It finds the true values. It takes 2.7 seconds for 20 items, 11 for 50 and 46 for 100 |
| 400 children in 20 schools and 24 words, with age, word length and three varying intercepts | Age is 0.78 (true value 0.8) and length −0.55 (true value −0.5). It takes 1.4 seconds |
| Bayesian 2PL with 2,000 draws, no divergences | 10 seconds for 500 people and 20 items. 50 seconds for 1,000 people and 60 items |
| The same model, where discrimination may be negative | The chains disagree, with an R-hat of 2.42. Turning the whole scale around gives the same answers, so each chain can choose a direction |
| Rasch as a mixed model, with 1,000 people and only four items | With 25 nodes it gives the [reference values](#reference-values). The Laplace approximation puts the standard deviation of ability at 1.25 instead of 1.34 |
| Leave one person out with `ByGroup(person).Loo()`, 500 people and 20 items | 353 people have a warning. The score is too high by 162 on the log scale |
| The same, after averaging over the ability of each person | No warnings. The [guide to held-out data](../bayesian/Held-out-data.md#score-an-entire-new-group) gives the method, but the caller writes the integral |
| Every pair of 15 items, for 400 people who each got about 70% of them. One item often repeats the answer to another | In four of four sets, no simulated value for that pair was as large as the real one. The check looks up the person and item of each row, and 105 pairs take 3 seconds |
| Graded answers as a custom count, 400 people and 10 items | It finds the true values and can simulate. It takes 20 seconds. The answers are then called counts |

### What a dedicated fit can do

| Check | Result |
| --- | --- |
| Rasch, 1,000 people and 100 items | 0.2 seconds, with the same log likelihood as the mixed model, −48857.79. The mixed model uses one thread and gives standard errors. The prototype used four and gave none here |
| 2PL with 2,000 people and 12 items, against two other programs | A separate likelihood in SciPy gives the same log likelihood to four decimals, −12732.4374, and the same items within 0.0002. The Python package girth agrees within 0.002 |
| 2PL with 7,633 people and 680 items, half of the people asked about one item in seven | 2.4 seconds |
| 95% intervals in 1,000 sets of 500 people and 10 items | They hold the true discrimination in 95.4% of cases and the true difficulty in 95.0%. The errors came from the products of each person's first derivatives, which is not the method that step 3 proposes |
| An item with 1 yes among 1,461 people | Its values never settle. The answers cannot place it |
| Such an item beside 40 ordinary ones | It can spoil the others. When the yes came from an average person, the errors of the first ordinary item rose from 0.11 to 0.28 for discrimination and from 0.14 to 1.83 for difficulty |
| An item with 3 yes answers, from the three ablest people, left in the bank | Its discrimination reached 119. One mistaken yes then moved a person's score from −0.02 to 2.81, with an error of only 0.04 |
| An item that only the 12 highest scorers said yes to | Its discrimination was 49 after 200 rounds and still rising, so a count of answers does not find every such item |
| 2PL with 2,000 people in two age groups and 40 items. The mean abilities of the groups are two standard deviations apart, and half of the people get a form with 20 of the items | The largest average error in difficulty over 30 sets is 0.03 if the short form goes to random people and 0.24 if it goes to the younger group. It is 0.03 again if the fit gives each group its own mean and spread |
| 2PL with 2,000 people from one population and 40 items. A score below 5 on 10 first items leads to a form with 20 of the items, including those 10 | The largest average error in difficulty over 120 sets is 0.05 for one population. It is 0.49 with a normal curve for each route, and 0.76 if the fit leaves out the first 10 answers |
| 1,000 people in two age groups who share no item | Four starts gave the same log likelihood to six decimals. They put the average of the second group anywhere from 0.42 to 0.87 on the scale of the first. With one shared item all four gave 2.18. The true value is 2.67, so one item makes a weak link |
| 100 people who answered only one item, half of them with a yes, beside 500 people with 10 other items | Every discrimination fits that item equally well. The prototype stopped at 1.12 and did not list the item, but its error was 2 × 10¹³ |
| 2PL with 1,461 people and 679 items, on several grids | With 241, 481 and 961 nodes the log likelihood is the same to one decimal, and so are the items. With 61 nodes the fit settles on a wrong answer, where discrimination is 6% too small on average |

A fit has to assume something about how ability is spread. The usual assumption is a normal curve. The trial compared it
with two ways to estimate the shape:

- **A free weight for each node.** The fit had 121 nodes and stopped when the likelihood hardly moved.
- **Two numbers that bend a normal curve.** They change the logarithm of the curve by a smooth function with four fixed
  points. A fit is refused if its likelihood is almost flat in some direction.

Each fit used 1,000 people and 10 items. Ability was normal in 200 sets. In 200 others it was exponential, which is far
from normal. The table gives the largest average error of any item in a 2PL.

| True ability | Value | Normal curve | Free weights | Two numbers |
| --- | --- | --- | --- | --- |
| Normal | Difficulty | 0.02 | 0.04 | 0.02 |
| Normal | Discrimination | 0.02 | 0.08 | 0.03 |
| Exponential | Difficulty | 0.73 | 0.09 | 0.20 |
| Exponential | Discrimination | 0.64 | 0.05 | 0.14 |

The refusals matter. With normal ability, 7 of the 200 fits with two numbers were refused. If they are kept, the last
error in the second row rises from 0.03 to 0.11, mainly because two of the seven had a discrimination that was too high
by 8.4 or 12.8. No fit was refused with exponential ability.

Free weights had smaller errors with exponential ability, but the answers do not settle them. In the four-item
[reference table](#reference-values), 101 weights reach the likelihood through only 16 patterns of answers. Four starts
gave log likelihoods within 0.05 of each other, and discriminations for item 3 from 2.2 to 3.8. The result then depends
on where the fit stops. Two numbers were not enough to settle that table either, and the check for flatness refused it.

The Rasch model also has a **conditional** fit, which needs no assumption because it compares only people with the same
number of yes answers. With exponential ability its typical error in the difference between difficulties was 0.057 over
100 sets. Free weights also gave 0.057, and the normal curve gave 0.075. Two numbers gave 0.058 over 100 other sets,
where the normal curve gave 0.077.

### Checks of an item

The trial compared two tests of the answers to one item, after a 2PL fit.

- **A score test.** It asks whether the item would describe the answers better if its log odds also depended on the
  square of ability.
- **S-X².** [Orlando and Thissen (2000)][orlando] compare the share of yes answers with the share that the model expects,
  among people with the same total score. Total scores only compare people who answered the same items.

Each number is the share of items with a p-value below 5%. In the first four rows the model is right, so it should be
near 5%.

| Answers | Score test | S-X² |
| --- | --- | --- |
| 500 people, all 20 items | 4.6% | 4.9% |
| Two forms of 20 items with 10 in common, 500 people each | 5.0% | 4.6% |
| 1,000 people, where 10 first items decide who gets an easy or a hard form | 4.7% | 29.1% |
| 1,000 people, each with a random 15 of 30 items | 4.8% | Cannot run |
| 500 people, where one person in five guesses one of 20 items | 42% | 15% |
| 2,000 people, with the same fault | 93% | 55% |

The third row comes from which answers are missing. People with a high score got the hard form, so the total score says
which form a person had. S-X² then finds fault with good items, one of them in 83% of the sets.

The logarithm of the hyperbolic cosine of ability, in place of the square, found guessing about as often. A test of both
at once found it less often.

The size of a fault needs care too. A common one is the typical distance between the model and the share of yes answers
among people weighed by the model. It gets too small in a short test, because the model helps to say what ability each
person has. The better measure compares the model with the curve that describes the item best. This table gives the
average for 3,000 people, where one person in five guesses one item.

| Items | True distance | People weighed by the model | The curve that describes the item best |
| --- | --- | --- | --- |
| 5 | 0.044 | 0.006 | 0.040 |
| 10 | 0.045 | 0.017 | 0.046 |
| 20 | 0.044 | 0.028 | 0.042 |
| 60 | 0.044 | 0.039 | 0.042 |

The score test needs one more step in a short test. The fit finds the values of all the items from the same answers, and
so takes up part of the evidence against each of them. With 20 items that part is too small to matter. With 3 items, a 2PL
fit and no allowance for this, one item had a p-value below 5% in only 0.7% of 1,000 sets from a right model. The library
goes through every pattern of answers that a person with at most 8 answers could give, and works out how much evidence is
left. The share for that item was then 4.4%.

A wrong shape of ability also looks like a fault of the items. With exponential ability, 1,500 people and 20 good items,
the score test flagged 85% of the items after a normal fit and 15% after a fit with two numbers for the shape.

### Scores and adaptive tests

A 15-item 2PL test was simulated 20,000 times at an ability of 2. The mean ability is 0, with a standard deviation of 1.

| Score | Average error | Typical error | No finite score |
| --- | --- | --- | --- |
| Mean of the posterior | −0.43 | 0.58 | 0 |
| Most likely value under the prior | −0.46 | 0.60 | 0 |
| Weighted likelihood | −0.02 | 0.59 | 0 |
| Maximum likelihood | −0.01 | 0.53 | 1,627 |

The last row leaves out people who answered every item with a yes, so its errors look better than they are. At an
ability of 0 the first two have the smallest typical error, at 0.39 and 0.38, against 0.46 and 0.47 for the others.

A 95% interval from the mean of the posterior is right for a whole population, but not at every ability. In this test it
held the true ability of 95.2% of people drawn from the population. At an ability of 0 it held 96.7%, and at an ability
of 2 only 88.5%. The interval from weighted likelihood held 96.1% and 96.9% at those two abilities.

The error of a score also treats the item values as exact. An adaptive test makes this worse, because it prefers items
whose discrimination came out too high by chance. In another trial, each person answered 20 of 200 items. The intervals
held 85.8% when the items had been fitted to 200 people, 92.7% with 500 and 95.3% with 2,000.

An adaptive test then chose from 680 items for 2,000 new people. Its item values came from a separate simulated sample
of 1,461. After 25 items its scores correlated .990 with the true ability, against .959 for 25 random items. After 50
items, 361 of the 680 had never been used. Choosing and recording one item took about 17 millionths of a second.

The trial has limits. All answers were simulated, mostly from the model that was fitted, so real answers are likely to
do worse. Each person had one ability. The times are single runs on four cores.

## Design choices

- **The caller names the model.** `Fit` has no default between Rasch and 2PL.
- **One stored form.** An item bank keeps *a*(θ − *b*) in log odds, for a population with a mean of 0 and a standard
  deviation of 1. Published lists also use *a*θ + *d*, or multiply *a* by 1.702. A named method converts each one as it
  is read. A caller who mixes them up would get scores that look plausible and are wrong.
- **A Rasch bank stores the spread of ability as its discrimination.** On the scale θ − *b*, a fit estimates the
  standard deviation σ of ability. In the bank ability has a standard deviation of 1, so each item gets a discrimination
  of σ and a difficulty of *b*/σ, once the mean is 0. For the [reference table](#reference-values), the mixed model
  gives σ = 1.34456 and a first coefficient of 1.18763. The first difficulty in the bank is −1.18763/1.34456 = −0.88329.
  A discrimination of 1 would fix the spread as well, and lowers the log likelihood from −2437.85 to −2449.34. A
  published Rasch list does not contain σ, so the method that reads one must ask for the mean and spread of ability.
- **A missing row means that the item was not asked.** Two answers from one person to one item are an error. The guide
  must warn that a skipped item is different. If people skip what they find hard, leaving out the row makes them look
  more able.
- **A person with no answers gets the prior.** The default score is then the mean of the prior, its error is the standard
  deviation of the prior, and the count of answers is 0. The scores that use no prior have no finite value.
- **A discrimination must be positive.** A negative one usually means that an answer was coded the wrong way round, so
  the bank refuses it and says so.
- **A person can belong to a group.** If age or expected ability decides who gets which items, the caller gives `Fit` a
  group for each person. Each group then has its own mean and spread. Over everyone, the scale still has a mean of 0 and
  a standard deviation of 1. Without the groups the item values are wrong, and nothing in the result shows it, so the
  guide must say when to use them.
- **A route is not a group.** If a score on earlier items decides which items come next, the caller includes those
  earlier answers and gives no group for the route. The answers already carry the reason for the choice. The people on
  one route do not follow a normal curve, so a group for each route gives wrong item values. If age also plays a part,
  age is still a group.
- **A fit sets aside the items that it cannot place.** There are three kinds: items with fewer than five yes answers or
  fewer than five no answers, items that keep moving after the others have settled, and items whose likelihood is flat.
  A flat likelihood means that different values fit equally well, so the item may never move. The fit removes one item
  and tries again, because a bad item can drag good items with it. `Unresolved` lists what was removed. Those items are
  not in the bank, so they cannot affect a score. In the trial the first two rules found each bad item with few or
  one-sided answers, left the other items as they were without it, and removed none of 1,600 ordinary items. They missed
  the item that 100 people answered alone. The check for flatness finds it, and [step 3](#3-items-and-scores) gives the
  trial that set its limit.
- **Every group must stay linked.** Setting an item aside can remove the only item that two groups share. After each
  removal, the fit checks that every group still shares an item with the others, directly or through a third group. If
  one does not, the fit fails and names it, and there is no bank. A mean of 0 and a standard deviation of 1 over
  everyone do not say where one group sits beside the other. The check for flatness also covers a link that is too weak.
- **The shape of ability is a choice.** A normal curve is the default. `AbilityShape.Estimated` bends it with two
  numbers, which multiply tanh(*z*) and log cosh(*z*) in the logarithm of the curve. The trial above used a smooth
  function with four fixed points. That function has kinks in its third derivative, which a sum over equal steps does
  not handle as well. If the answers cannot settle the two numbers, the fit fails and says to use the normal curve or
  more items. At first, a fit accepts groups or an estimated shape, but not both. The guide should tell callers to run
  both shapes and to look closer if the items move.
- **The nodes must suit the length of the test.** With the 680 items of the trial, the standard error of an average
  person is about 0.045. Nodes 0.2 apart are then more than four standard errors apart, and the fit went wrong without a
  warning. The fit should compare the spacing with the smallest standard error, add nodes if they are too far apart and
  record how many it used.
- **A score has an error, a method and a count of answers.** The default is the mean of the posterior, because it always
  exists and has a small typical error. It pulls extreme people toward the average, so the guide should not recommend it
  for comparing groups. The error leaves out the doubt about the item values. The documentation must say so and give the
  numbers from the trial.
- **The bank holds the prior for its scores.** The prior is the spread of ability that a score starts from. A published
  list and a normal fit use a normal curve with a mean of 0 and a standard deviation of 1. A fit with an estimated shape
  uses that shape. A fit with groups uses the mix of the groups, so that two people with the same answers get the same
  score. `Score`, `AdaptiveTest` and `Replay` all read the prior from the bank, and a saved bank keeps it. The caller
  can ask for a copy of the bank with another prior, such as the curve of one group. The choice matters: for the answers
  1100 and the 2PL reference items, the normal curve gives −0.040 with an error of 0.635. An equal mix of two groups,
  with means of ±0.8 and a spread of 0.6, gives −0.051 with an error of 0.710. The curve of the higher group alone gives
  0.492 with an error of 0.483. An adaptive test that stops at a set error could then stop at a different item.
- **A bank can come from any fit.** The caller can build one from a published list, a classical fit or the draws of a
  Bayesian model. Scoring and adaptive tests then work the same way.
- **An adaptive test holds one person's state.** It gives the next item and takes the answer. It has no clock, screen or
  storage. The caller can exclude items, such as those asked at the last visit.
- **A replay is not a validation.** `Replay` runs a test on answers that already exist. It offers each person only the
  items that they answered, and never counts a missing answer as a no. `Correlation` compares the result with the score
  from all of a person's answers. The two share answers, so it looks better than a comparison with the true ability.
  `TrueCorrelation` makes that comparison, and has a value only for simulated answers. The report says this. It also
  counts the items never used.
- **No published test is included.** Items and their values can belong to a publisher. Samples use invented ones.

### What a caller might write

The names are proposals. The trial compiled and ran these calls against a prototype. The comments give its results.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.ItemResponse;

// Eight words from a list. Discrimination and difficulty are on the log odds scale.
string[] words = ["ball", "dog", "milk", "car", "jump", "tree", "think", "because"];
double[] discrimination = [1.2, 1.5, 1.8, 2.0, 1.6, 1.4, 1.9, 1.3];
double[] difficulty = [-1.6, -1.2, -0.7, -0.3, 0.2, 0.6, 1.1, 1.7];
var listed = ItemBank.FromDifficulty(words, discrimination, difficulty);

// Simulate answers from 1,000 children, then check that a fit finds the values again.
var answers = listed.Simulate(people: 1_000, seed: 42);
var fit = ItemResponseModel.Fit(answers, ItemModel.TwoParameter).GetFitOrThrow();
var milk = fit.Items[2];                    // 1.76 with an error of 0.17, and −0.61 with an error of 0.06

// Score two children. Zoe was asked only three of the words.
string[] child = [.. Enumerable.Repeat("Adam", 8), .. Enumerable.Repeat("Zoe", 3)];
string[] word = [.. words, "milk", "jump", "think"];
int[] says = [1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 0];
var visit = ItemResponses.Create(Series.Create(child), Series.Create(word), Series.Create(says));
var scores = fit.Bank.Score(visit);         // Adam 0.00 with an error of 0.45, and Zoe 0.44 with an error of 0.63
```

```csharp
using Axiotypic.Statistics.ItemResponse;

var range = Enumerable.Range(0, 200);
var bank = ItemBank.FromDifficulty(
    range.Select(i => $"word {i}"), range.Select(i => 1.5 + (0.1 * (i % 10))), range.Select(i => -2.5 + (0.025 * i)));

// Stop when the standard error reaches 0.25, but ask at least 10 words and at most 40.
var options = new AdaptiveTestOptions { MinimumItems = 10, MaximumItems = 40, StandardError = 0.25 };
var test = new AdaptiveTest(bank, options);
while (test.Next is { } next)
    test.Record(next, Says(next));

var score = test.Score;                     // 0.52 with an error of 0.25, after 14 words

// Try the same rules on answers that already exist.
var report = AdaptiveTest.Replay(bank, bank.Simulate(people: 2_000, seed: 7), options);
double length = report.MeanLength;          // 14.8 words
double agreement = report.Correlation;      // 0.976 with the score from all 200 words
double? accuracy = report.TrueCorrelation;  // 0.968 with the true ability, which only simulated answers have
int unused = report.NeverUsed;              // 71 of the 200 words

static bool Says(string word) => int.Parse(word.AsSpan(5)) < 120;   // Stands in for the child's answer.
```

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics.ItemResponse

let words = [| "ball"; "dog"; "milk"; "car"; "jump"; "tree"; "think"; "because" |]
let discrimination = [| 1.2; 1.5; 1.8; 2.0; 1.6; 1.4; 1.9; 1.3 |]
let difficulty = [| -1.6; -1.2; -0.7; -0.3; 0.2; 0.6; 1.1; 1.7 |]
let listed = ItemBank.FromDifficulty(words, discrimination, difficulty)

let answers = listed.Simulate(people = 1_000, seed = 42UL)
let fit = ItemResponseModel.Fit(answers, ItemModel.TwoParameter).GetFitOrThrow()

let child = Series.Create [| "Zoe"; "Zoe"; "Zoe" |]
let word = Series.Create [| "milk"; "jump"; "think" |]
let scores = fit.Bank.Score(ItemResponses.Create(child, word, Series.Create [| 1; 1; 0 |]))

let options = AdaptiveTestOptions(MinimumItems = 3, MaximumItems = 6, StandardError = 0.5)

let rec run (test: AdaptiveTest) says =
    match test.Next with
    | null -> test.Score
    | next ->
        test.Record(next, says next)
        run test says

let score = run (AdaptiveTest(listed, options)) (fun word -> word <> "because")
```

The Bayesian 2PL needs no new type. This code runs today, where `child`, `word` and `says` hold one row for each answer.

```csharp
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var children = GroupIndex.Create(Series.Create(child, name: "child"), levels: [.. child.Distinct()]);
var items = GroupIndex.Create(Series.Create(word, name: "word"), levels: words);

var model = new Model();
var ability = model.ParameterBy("ability", new Normal(0, 1), children);     // Sets the zero and the unit of the scale.
var slope = model.ParameterBy("slope", new LogNormal(0, 0.5), items);       // Positive, so the scale cannot flip.
var location = model.ParameterBy("difficulty", new Normal(0, 2), items);
var chance = Functions.Logistic(slope[items] * (ability[children] - location[items]));
model.Observe("says", new Binomial(chance), Response.Bernoulli(says));
var posterior = model.Sample(new NutsOptions(Seed: 1));
```

With the 8,000 simulated answers of the first example, "milk" has a discrimination of 1.71 and a difficulty of −0.63.

## Where each part goes

| Project | Additions |
| --- | --- |
| `Axiotypic.Statistics.ItemResponse`, new | `ItemResponses`, `ItemResponseModel`, `ItemBank`, `AdaptiveTest` and their results |
| `Axiotypic.Statistics.Bayesian` | Ordered and single-choice outcomes, ordered thresholds, the normal distribution function, and scores that average over a group effect |
| `Axiotypic.Statistics.Regression` | A standard error for each group deviation of a count mixed model |
| `numerics/samples` and `bayesian/samples` | The guides in step 1, and later a sample that builds a bank from Bayesian draws |

The new package depends on Numerics, Statistics, DataFrames and Content. It does not refer to Regression, Bayesian or
Plot. Keep it unpublished until step 4 is done.

## Work in priority order

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/1444) divides each step into tasks, with their
sizes, blockers and checks. Steps 1 and 2 help people who never use the new package. Step 3 does not depend on them.
Steps 4 and 5 need step 3.

### 1. Guides for what works today

Write one sample for the Rasch model as a mixed model, and one for the Bayesian 2PL. Show both in C# and F#. Use
invented words and simulated answers.

**Explain** what sets the zero and the unit of the scale, and why discrimination needs a positive prior. Show how to
leave out a whole person. Give the times from the trial, so that nobody starts a mixed model with 680 items. Show the
model with age, school and word length, because a regression on the scores makes effects too small. Scores are pulled
toward the average. In 100 simulated sets with 400 children and 24 words, the average effect of age was 0.69 per year
when the true effect was 0.80. One model gave 0.80.

**Tests.** The sample tests compare the output with a file, as for the other samples. Check that each estimate from a
fixed seed is within four standard errors of the true value. Do not require every 95% interval to hold it, because one
in 20 misses even when the code is right.

### 2. Shared pieces

Each of these is a separate task.

- **Average over a group effect when scoring.** The caller names the effect, and the library integrates it at each draw.
  Accept one normal effect for each group at first. `ByGroup` stays, and its documentation points here.
- **Ordered outcomes in Bayesian,** with thresholds that keep their order. Use the same signs and names as the
  [cumulative logits](https://github.com/axiotypic/axiotypic-dotnet/issues/1068) in the categorical plan. A
  single-choice outcome can follow, with the names of the [nominal
  likelihood](https://github.com/axiotypic/axiotypic-dotnet/issues/1064). Test all three with one example.
- **A normal distribution function in model expressions,** with a logarithm that stays accurate in the tails. Many
  published items use this curve instead of the logistic one. [Task
  N62](https://github.com/axiotypic/axiotypic-dotnet/issues/1431) already plans it.
- **Errors for group deviations.** `Modes` in a mixed model gives a value for each person with no error. The curvature
  at the most likely value gives one for every kind of fit, but it can be too small. For the answers 1100 in the
  reference table it is 0.848, and the standard deviation of the posterior is 0.874.

Checks of item pairs need no new library code. A statistic receives its values in row order, so it can look up the
person and item of each one. The Bayesian guide in step 1 should show this.

**Tests.** The average over an effect must match the 500-person example of the trial, with no warnings. Compare it with
adaptive integration for one person. The ordered outcome must match a binary one when there are two answers, and the
custom count of the trial when there are four. Use one example with two named answers, such as "no" and "yes", in both
the categorical and the Bayesian library, and compare the probability of "yes". A reversed sign or order of the answers
would then show. Check the logarithm of the normal distribution function against 40-digit values from −40 to 10.

### 3. Items and scores

Add the data type, the bank and the scores first. They are useful alone, because someone with a published list of item
values needs no fit. Then add the fit for Rasch and 2PL, and then groups of people.

**Method.** For each person, weigh a grid of abilities by the answers. From those weights, count the expected yes
answers for each item at each node, then update each item alone. In a Rasch fit the items share one discrimination, so
update that number from all of them together, and then each difficulty. Repeat. This is called marginal maximum
likelihood, and Makransky and others used it. The trial found two things that a plain version gets wrong. The scale of
ability moves very slowly with many items. After each round, set the ability to a mean of 0 and a standard deviation of
1 and adjust the items to match. With 679 items the 2PL then took 6 rounds and 0.8 seconds. The plain version took 341
rounds and 40 seconds, and still stopped too early. The likelihood also becomes flat before the items stop moving. Set
aside the items that cannot be placed. Finish with Newton steps on all remaining parameters, and stop on the gradient.
The prototype stopped on the likelihood and missed one value below by 0.0015.

A Newton step divides by the second derivatives of the likelihood, so it fails where the likelihood is flat. Free
weights for the nodes would always cause that in a short test. The two numbers of an estimated shape join the Newton
steps instead. Before these steps, and again at the end, find the direction in which the answers say the least compared
with what they would say if each person's ability were known. That share is 1 if nothing is missing and 0 if the
likelihood is flat. If the flat direction belongs to one item, set the item aside. If it belongs to a group or to the
shape, the fit fails and says which.

The first plan was to scale the second derivatives so that each parameter has a value of 1, and to call a smallest
eigenvalue below 10⁻⁴ flat. A larger trial showed that this does not separate the cases. It fitted the 2PL to 684 sets
of 3 to 150 items with a normal curve, and changed how many people linked one item to the others. An item that 100
people answered alone gave values up to 0.15, because at a difficulty of 0 the second derivative of its discrimination
is itself zero. Ordinary sets gave values down to 1.8 × 10⁻⁶. The share of the complete information was at most 3.6 ×
10⁻⁸ for the items answered alone, and at least 2.4 × 10⁻⁵ for every other set. The limit is 10⁻⁶.

The same limit works for groups. In 40 sets of two groups that shared one item, the share was at least 0.0028. If they
shared no item it was at most about 10⁻⁷.

It does not work for an estimated shape. The four-item table gave a share of 2.8 × 10⁻⁵, which passes. In other sets, the
fit bent the curve and gave the steepest item a discrimination of 88 instead of 2.3. So the fit also asks how many people
of known ability would say as much about the shape as the answers do. The four-item table gives 0.06 people, and the set
with the discrimination of 88 gives 2. The limit is 5 people. We chose it from one trial and checked it with 308 fits to
new sets. Their largest error in a discrimination was 2.2, and 13 for the normal curve.

Take standard errors from the second derivatives of the likelihood, without the unresolved items. In 1,000 sets of 500
people and 10 items, their 95% intervals held the true values of a 2PL in 95.2% of cases for discrimination and 95.6%
for difficulty. Errors from the products of each person's first derivatives gave 95.6% and 95.8%. Give no errors for
an estimated shape or for groups of people until a simulation shows that their intervals hold. Save a bank with its
prior, and a fit, under the [rules for saved files](saved-files.md).

**Tests.** Match the [reference values](#reference-values). Match a Rasch fit with the mixed model, for the likelihood
and the items after the conversion. Give a short form to half the people at random, then to the younger half, and then
to people with a low score on the first items. Compare each with a fit to complete answers. Convert a bank to each
published form and back. Check that intervals hold the true value in 95% of simulated sets, within four standard errors.
Repeat the trial with exponential ability, where an estimated shape must reduce the error. Add an item with one yes, and
then one that only the highest scorers said yes to. Require `Unresolved` to name each, the bank to leave it out, and the
other items to keep the values and errors that they have without it. Fit 680 items with too few nodes and require the
fit to add more. Run on one thread and on four with the same result.

Test three cases that must not look like a success:

- Two age groups take different forms, and their only shared item has four yes answers. The fit must fail and name a
  group.
- An item is answered only by 100 people who answered nothing else, half of them with a yes. `Unresolved` must name it.
- The 2PL is fitted to the four-item table with an estimated shape. The fit must fail and say that the answers cannot
  settle the shape.

Save and load a bank whose prior is not normal, and require the same scores.

### 4. Checks of the items

Poor items give misleading scores, so finish this before a release.

| Check | What it finds | Basis |
| --- | --- | --- |
| Answers to one item, by level of ability | An item whose curve has the wrong shape | Chapter 5 of Fischer and Molenaar |
| Pairs of items | Two items that are more alike than ability explains, such as two questions about one picture | Fox, pp. 122-128 |
| Total scores | A wrong shape of ability | Fox, pp. 122-128 |
| One person's answers | A person who fails easy items and passes hard ones | Chapter 6 of Fischer and Molenaar |
| One item in two groups | An item that is harder for equally able people in one group | Chapter 7 of Fox, and chapter 5 of Fischer and Molenaar |

Report the size of each problem beside its p-value. With thousands of people, a difference that does not matter can
still be significant. Makransky and others removed items by the size of the effect. Do not remove items automatically.
Kachergis and others removed a word only if it failed two checks.

**Tests.** Simulate answers from the model and count false alarms at a level of 5%. Then add one fault at a time, such
as a copied item or one with a group difference, and require the right check to find it. Compare with an independent
program where one exists.

### 5. Adaptive tests

Add `AdaptiveTest` and `Replay`. Start with the choice of the most informative item, a start value, the three stopping
rules and excluded items. Content limits, such as a number of verbs, can follow.

**Tests.** With known items, compare each choice with a search over the whole bank. For people drawn from the
population, check that 95% intervals hold the true ability in 95% of cases. Report the rate at several abilities too,
but do not require 95% there, because the default score cannot give it. Report the rate for items fitted to 200, 500 and
2,000 people as well, because it shows how many people a bank needs. Replay answers in which some people had a short
form, and require that nobody is asked an item that they did not answer. Repeat the comparison with random items from
the trial. Resume a test from saved answers and require the same next item. For a bank whose prior is not normal,
require `AdaptiveTest`, `Replay` and `Score` to give the same score for the same answers.

**Guide.** Say when not to use one. A study that teaches certain words needs those words asked, and an adaptive test may
leave them out. Advise a trial in which people answer both forms, as Kachergis and others did.

## Reference values

Use at least two independent sources for each calculation, as the [validation
rules](numerical-validation.md#rules-for-every-reference) ask. This table counts the answers of 1,000 simulated people
to four items. The first digit is the answer to item 1.

| Answers | People | Answers | People | Answers | People | Answers | People |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 0000 | 138 | 0100 | 52 | 1000 | 141 | 1100 | 149 |
| 0001 | 19 | 0101 | 15 | 1001 | 28 | 1101 | 58 |
| 0010 | 16 | 0110 | 28 | 1010 | 47 | 1110 | 127 |
| 0011 | 7 | 0111 | 16 | 1011 | 29 | 1111 | 130 |

With normal ability, a fit in SciPy gives the values below. They are the same with 101 Gauss-Hermite nodes and with
1,201 evenly spaced ones, to the 10 decimals that were compared. Adaptive integration confirms both likelihoods to six
decimals. The mixed model of this repository gives the Rasch values below to eight decimals, after the conversion. The
score is the mean of the posterior for the answers 1100 under a normal prior, with these item values taken as known.

| Quantity | 2PL | Rasch |
| --- | --- | --- |
| Discrimination of item 1 | 1.12724010 | 1.34455639 |
| Discrimination of item 2 | 1.43811229 | 1.34455639 |
| Discrimination of item 3 | 1.80261498 | 1.34455639 |
| Discrimination of item 4 | 1.12008270 | 1.34455639 |
| Difficulty of item 1 | −0.98524221 | −0.88328557 |
| Difficulty of item 2 | −0.29006150 | −0.30179478 |
| Difficulty of item 3 | 0.35011921 | 0.40588634 |
| Difficulty of item 4 | 0.93254584 | 0.83256565 |
| Log likelihood | −2434.16341378 | −2437.84658286 |
| Score | −0.03998884 | 0.00968669 |
| Standard error of the score | 0.63488196 | 0.64999157 |
| Information at an ability of 0 | 1.71009733 | 1.51293089 |

A test must match each value within an absolute difference of 10⁻⁷. The references agree far more closely than that.

The R package mirt, which Kachergis and others used, checks the fits with normal ability and the sizes that the item
check reports. It can also check the graded model. Real answers must come with a license that allows their use here.

## Later or elsewhere

| Topic | Where it belongs |
| --- | --- |
| Guessing, and graded answers in the new package | After step 4. The Bayesian library covers both until then |
| Conditional fit of the Rasch model | When someone needs it. An estimated shape gave the same accuracy in the trial. Some tests in chapter 5 of Fischer and Molenaar need it |
| Several abilities, groups of items that share a text, and hidden classes of people | A later design. Try them in the Bayesian library first |
| Response times | The Bayesian library, with the model in chapter 8 of Fox |
| Placing two separate banks on one scale | After step 4. A single fit to linked answers avoids the need |
| Choosing a fixed test from a bank by linear programming | Outside this plan. Chapter 7 of Fischer and Molenaar describes it |
| Curves, information and a map of people and items | Plot, once step 3 has settled the result types |

## Decisions

| Decision | Proposal | Reason and alternative |
| --- | --- | --- |
| Whether to build the package | Build it, one task at a time. The maintainer decided this on 30 December 2026 | Someone must maintain the package, and no real use is recorded yet. The use settles choices that are hard to change later, so record it before the package is published. The alternative was to stop after step 2 and leave the rest to samples |
| Where it goes | A new package | Its data, results and users differ from those of a regression. The alternative is Regression, which already fits the Rasch model |
| Rasch or 2PL | Both, with no default | The sources disagree. The alternative is a default of 2PL, which both vocabulary papers used |
| Shape of ability | Normal by default, with a choice to bend it by two numbers | Two numbers removed most of the error with exponential ability, and the fit has one answer or fails. The alternative is a free weight for each node with a fixed rule for stopping. It had smaller errors with exponential ability, but the result depends on the rule |
| Prior for scores | The bank holds it, and it is the same for everyone | People with the same answers get the same score, and an adaptive test agrees with `Score`. One alternative is a normal curve for every bank, whose intervals fit less well when ability is not normal. The other is the curve of each person's group, which has smaller errors but gives two people with the same answers different scores |
| Check of an item | A score test for the square of ability, with the distance to the best curve as its size | It works when people answered different items, and it found guessing more often in the trial. The alternative is S-X², which many programs offer. It gives false alarms when earlier answers decide which items come next |
| Check of a pair of items | A score test for an odds ratio of the two answers that is the same at every ability, with the correlation at equal ability as its size | It works when people answered different items, and its p-values were right in the trial even at 0.01%. The alternative is the X² of [Chen and Thissen][chen], which compares each pair with its expected table and which mirt offers |
| Check of ability | A score test for the two numbers that bend the curve, with the largest distance between the two cumulative curves as its size | It works when people answered different items, and it finds any shape that the fit can estimate. The alternative is to compare the counts of the total scores with the expected counts. That needs people who answered the same items, and it found two populations in 66% of the sets in the trial, against 99% |
| Check of a person | The log odds of the answers, without the part that ability explains, with the slope of the answers on the log odds as its size. The bank offers it, and not the fit | It needs only the items and the prior, so it works for a new person and a published list. A test with few different items counts every pattern of answers, because several patterns can have the same statistic. A longer test uses the formula of [Barndorff-Nielsen][barndorff] for small samples. Averaging over ability makes the p-values a little cautious, so about 4.6% of people are below 5%. The alternative is a normal curve with the correction of [Snijders][snijders], which the R package PerFit offers. In the trial, a simpler correction of the normal curve gave p-values that were four or more times too small for the most unusual people |
| Check of an item in two groups | Two fits, one with the same values of the item in both groups and one with its own values in each, with the difference in difficulty as its size. All the other items are links unless the caller names some | The likelihood ratio needs no new library code for the second fit, because an item with its own values in each group is two items. Each group keeps its own average ability, so a less able group is no false alarm. The alternative is the test of Mantel and Haenszel, which compares people with the same total score. That needs people who answered the same items, and it can miss an item that only says more about ability in one group |
| Default score | The mean of the posterior | It always exists, but its intervals hold too rarely for extreme people. The alternative is weighted likelihood, which has almost no average error at the extremes and a larger typical error in the middle |
| Next item of an adaptive test | The item with the most information at the current score, and the first in the bank if two are equal | It is simple to check and to repeat, and it needs one number for each item. The alternative is the average information over all the abilities that the answers allow, which guards against a wrong score after the first few answers. Nobody has tried that here |
| Ordered outcomes | One definition of thresholds, shared with the categorical plan | Whichever comes first sets the names. The alternative is two definitions, which users would have to convert |

[barndorff]: https://doi.org/10.1093/biomet/73.2.307
[chen]: https://doi.org/10.3102/10769986022003265
[fischer]: https://doi.org/10.1007/978-1-4612-4230-7
[fox]: https://doi.org/10.1007/978-1-4419-0742-4
[kachergis]: https://doi.org/10.1044/2022_JSLHR-21-00372
[makransky]: https://doi.org/10.1044/2015_JSLHR-L-15-0202
[orlando]: https://doi.org/10.1177/01466216000241003
[snijders]: https://doi.org/10.1007/BF02294437
[wang]: https://doi.org/10.1111/jedm.12241
