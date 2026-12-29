# How well does each word separate children, and does the model fit?

Children are asked whether they know certain words. Some words tell you more than others. If a word is known by nearly
all the children who know many words and by few of the rest, one answer says a lot about a child. This sample estimates
how hard each word is, how well it separates children and how able each child is. It then checks the model in two ways.

The words and the answers are invented, so the true values are known. They come from no published test.

## Run the sample

From the repository root, run [ItemResponse.cs](ItemResponse.cs) or [ItemResponse.fsx](ItemResponse.fsx) with the .NET
SDK. Both print the same results.

```shell
dotnet run --file bayesian/samples/ItemResponse/ItemResponse.cs -c Release --
dotnet fsi bayesian/samples/ItemResponse/ItemResponse.fsx
```

## The model

```text
log odds of a yes = discrimination[word] × (ability[child] − difficulty[word])
```

- **Ability** says how likely a child is to know words in general.
- **Difficulty** is the ability at which the chance of a yes is one half.
- **Discrimination** says how sharply the chance of a yes rises near that ability. A higher value separates children
  better.

This is the two-parameter logistic model, often written 2PL.

```csharp
var ability = model.ParameterBy("ability", new Normal(0, 1), children);
var discrimination = model.ParameterBy("discrimination", new LogNormal(0, 0.5), items);
var difficulty = model.ParameterBy("difficulty", new Normal(0, 2), items);
var chance = Functions.Logistic(discrimination[items] * (ability[children] - difficulty[items]));
model.Observe("says", new Binomial(chance), Response.Bernoulli(says));
```

The table has one row for each answer. Each of the 400 children was asked for about 70% of the 15 words. A word that was
not asked has no row.

### The prior of ability sets the scale

Adding 1 to every ability and every difficulty changes no probability. Nor does doubling them all and halving every
discrimination. The answers cannot choose between such scales, so the prior does. The normal prior puts the average
child at 0 and makes one unit the standard deviation of ability between children.

### Discrimination needs a positive prior

Changing the sign of every ability, difficulty and discrimination also changes no probability. A prior that allows
negative values lets each chain choose its own direction. We tried `Normal(0, 1)` on these answers. The average
discrimination of "boat" was −1.7 in one chain and 1.9 in two others, and the largest R-hat was 2.85. R-hat compares the
chains and should be close to 1. The log-normal prior allows only positive values. With it, every check passes.

## Read the estimates

The program prints a table for discrimination, one for difficulty and one for ability. Each row has the true value, the
mean of the posterior draws and their standard deviation. These are three rows of the first table:

```text
Word       True value  Mean    SD
---------  ----------  ----  ----
boat             1.80  2.67  0.54
snow             0.96  0.88  0.18
ship             1.80  1.73  0.34
```

Discrimination is hard to learn. With about 280 answers for each word, the standard deviation is about a fifth of the
estimate. Report it with the estimate.

"boat" looks sharper than it is. The section on pairs shows why.

The third table shows the first five children:

```text
Child  Asked  Yes  True value   Mean    SD
-----  -----  ---  ----------  -----  ----
    1     12    3       -0.55  -1.14  0.51
    2     11    3        0.15  -0.25  0.47
    3      8    7        1.50   1.29  0.62
    4     10    8        1.23   1.24  0.55
    5     12    6       -0.54   0.17  0.46
```

Children 1 and 2 each know three words, but child 2 gets a higher ability for two reasons. Child 2 was asked for words
that are a little harder, and knows "leaf", "boat" and "garden". Those words separate children better than "cup",
"table" and "bridge", which child 1 knows, so each yes counts for more.

Each standard deviation is about half a unit, where one unit is the standard deviation between children. About ten
answers leave a lot unknown about a child.

## Score a child that the model has not seen

How well does the model predict all the answers of a new child? Leaving out one child at a time answers this. A higher
log score is better.

```text
Method                Log score  Std. error  Children  Warnings
--------------------  ---------  ----------  --------  --------
Fitted ability          -2236.9        37.0       400       262
Average over ability    -2304.9        36.2       400         0

Log score of the true values: -2290.3
```

- **Fitted ability.** `ByGroup(child).Loo()` adds up the rows of each child, but it still uses the ability that was
  fitted to those same answers. The method then has to correct for this, and it warns that it cannot do so for 262 of
  the 400 children. The score is too high by about 68.
- **Average over ability.** Nobody knows the ability of a new child. The program multiplies the probabilities of all the
  child's answers at each of 41 abilities from −5 to 5, and averages the products with the weights of the normal prior.
  No child has a warning.

Use the second score. The last line shows why. It gives the score of the true discriminations and difficulties, averaged
over ability in the same way. A model that has to estimate those values should do a little worse than the values
themselves, and the second score does. The first score is better than the truth, so it cannot be right.

To check the grid, use twice as many points. Here the score changes by less than 0.001. [Held-out
data](../../Held-out-data.md#score-an-entire-new-group) explains the method.

## Look for words that are too alike

The model says that ability is the only reason why two answers of a child go together. Real questions can share more,
such as a picture or a topic. The simulation breaks this rule on purpose. When a child was asked for both "boat" and
"ship", the answer for "ship" repeats the one for "boat" 60% of the time.

For each pair, the program compares two numbers:

1. The log odds ratio in the answers. It is above 0 if children who know one word tend to know the other.
2. The same ratio in 4,000 sets of answers that the model simulates.

```text
Pair           Log odds ratio  Simulated median  Share at least as large
-------------  --------------  ----------------  -----------------------
boat, ship               4.31              1.87                   0.0000
cup, garden              1.37              0.65                   0.0243
table, garden            1.32              0.63                   0.0262
river, pocket            1.92              1.20                   0.0267
```

No simulated set has a ratio as large as the one for "boat" and "ship", so the model does not explain that pair. The
function that calculates the ratio gets the answers in row order. It looks up the row of each child and word in a table.

- **Some pairs stand out by chance.** With 105 pairs, expect about one share below 0.01 even if the model is right. In
  four trials with other answers, one to three pairs fell below it besides the copied one. Look for a pair that stands
  far apart from the rest, and for a reason why the two questions go together.
- **A pair like this distorts the estimates.** We ran the same simulation without the copies. The discrimination was
  then 2.08 for "boat" and 1.07 for "ship", against 2.67 and 1.73 with them. The model takes the extra agreement as a
  sign that both words measure ability well.

If you find such a pair, drop one of the questions or combine the two into one.

## How long it takes

The time grows with the number of answers. We ran these fits on a cloud container with four 2.1 GHz Intel Xeon
processors.

| Children | Words | Answers | Draws | Seconds |
| ---: | ---: | ---: | ---: | ---: |
| 400 | 15 | 4,219 | 4,000 | 8 |
| 500 | 20 | 10,000 | 2,000 | 11 |
| 1,000 | 60 | 60,000 | 2,000 | 54 |

The first row is this sample. The others use the same model with simulated answers.

## What this model leaves out

- **Guessing.** The chance of a yes goes to 0 for a child of low ability. A question with a few choices needs a floor.
- **Graded answers.** Each answer is yes or no.
- **Reasons.** The model does not say why a child knows more words or why a word is harder.
