# How hard is each word, and how able is each child?

Children are asked whether they know certain words. The table of answers can tell you how hard each word is and how many
words each child knows. A child who was asked only hard words should not look less able than one who was asked only easy
ones. The Rasch model separates the two.

The words and the answers are invented. They come from no published test.

## Run the sample

From the repository root, run [RaschModel.cs](RaschModel.cs) or [RaschModel.fsx](RaschModel.fsx) with the .NET SDK. Both
print the same results.

```shell
dotnet run --file numerics/samples/RaschModel/RaschModel.cs -c Release --
dotnet fsi numerics/samples/RaschModel/RaschModel.fsx
```

## The model

The log odds of a yes are the **ability** of the child minus the **difficulty** of the word:

```text
log odds of a yes = ability[child] − difficulty[word]
ability[child]    ~ Normal(0, sd)
```

This is a logistic mixed model. It has one coefficient for each word and an intercept that varies between children. [De
Boeck and others (2011)][lmer] describe this link, and more models of the same kind, for the R package lme4.

```csharp
var rasch = Bernoulli(says).On(Categorical(word, Coding.Indicators()) + Varying(Intercept, child));
```

- **One row for each answer.** If a child was not asked for a word, leave out the row. If the child was asked and did
  not answer, think before you do that. Children often skip what they find hard, and then look more able than they are.
- **The order of the words.** An unordered set of categories sorts them. The program uses an ordered set, so that the
  first coefficient belongs to the first word.

## The scale

Adding 1 to every ability and to every difficulty changes no probability, so the answers cannot fix the zero. The model
does, because abilities vary around 0. Zero is the average child.

- **Difficulty.** A coefficient is the log odds of a yes from the average child. The difficulty is minus the
  coefficient.
- **The unit.** One unit is one unit of log odds. Many programs use the standard deviation of ability as the unit
  instead. Divide both the difficulty and the ability by that standard deviation to change the scale. The last column of
  the tables of words and of abilities does this. To predict from these columns, multiply again: the log odds are the
  standard deviation × (ability − difficulty). For the average child and "cup", they are 1.34456 × (0 + 0.88329) = 1.18763,
  a probability of 0.766.

```text
Word      Yes  Difficulty  Std. error  In SDs of ability
--------  ---  ----------  ----------  -----------------
cup       709    -1.18763     0.09401           -0.88329
boat      575    -0.40578     0.08620           -0.30179
bridge    400     0.54574     0.08705            0.40589
umbrella  302     1.11943     0.09303            0.83257
```

## Why the fit needs quadrature

Nobody knows the ability of a child, so the likelihood averages over it. The Laplace approximation, which is the
default, replaces the average by one point for each child. Four answers say little about a child, and one point is then
too few. Adaptive quadrature uses 25 points here.

```text
Method      Points  SD of ability  Log likelihood
----------  ------  -------------  --------------
Laplace          1        1.25065    -2451.679128
Quadrature      25        1.34456    -2437.846583
```

Here Laplace makes the children look more alike than they are. To check a fit, repeat it with twice as many points and
compare the log likelihoods.

## The ability of a child

The program prints the most likely ability for each number of yes answers. In this model that number is all that
matters. Two children who were asked for all four words and know two of them get the same ability, whichever two they
were. Children who were asked different words can differ, because the model takes the difficulty into account.

The model pulls each ability toward the average, and more so if the child gave few answers. A child who knows all four
words gets 1.541, not infinity.

## Put age and length in the same model

Do older children know more words, and are long words harder? The second part simulates 400 children in 20 schools and
24 words. It adds age and word length to the model. The intercept varies between children, schools and words, for what
age and length do not explain. Quadrature allows one varying intercept, so this fit uses Laplace. With 24 answers from
each child one point does well, as the average slope below shows.

```text
Effect             True value  Estimate  Std. error
-----------------  ----------  --------  ----------
Age, one model           0.80     0.856       0.054
Length, one model       -0.50    -0.571       0.062
Age, from scores         0.80     0.738       0.049
```

It is tempting to estimate the abilities first and then fit a line to them. The last row does that. We repeated both on
100 simulated sets:

| Method | Average slope for age | 95% intervals that hold the true 0.8 |
| --- | ---: | ---: |
| One model | 0.80 | 96 of 100 |
| A line through the scores | 0.69 | 40 of 100 |

The scores are pulled toward the average, so the slope is too small. The line also treats the children as independent,
although those in one school share an effect. Its standard error was 0.046 on average, and the 100 slopes had a standard
deviation of 0.053.

To repeat this, run the second part of the program once for each seed from 1445 to 1544. Each seed draws new effects of
the schools and the words, and new ages, abilities and answers, from the same true values. An interval is the estimate ±
1.96 standard errors.

## How long it takes

Each answer is a row and each word is a coefficient, so the time grows quickly with the number of words. These fits have
1,000 children and 25 points. They ran on one thread of a 2.1 GHz Intel Xeon in a cloud container.

| Words | Seconds |
| ---: | ---: |
| 20 | 2.6 |
| 50 | 11 |
| 100 | 48 |

Do not start this with hundreds of words. To measure your own computer, add `times` to the C# command:

```shell
dotnet run --file numerics/samples/RaschModel/RaschModel.cs -c Release -- times
```

## What this model cannot do

- **It assumes that every word separates children equally well.** Often some words do so better than others. Then the
  number of yes answers no longer says everything about a child.
- **It does not give the full uncertainty of an ability.** `fit.Varying[0].ModeErrors` gives an error for each value in
  `Modes`, but takes the estimated difficulties and the standard deviation of ability as known. The true uncertainty is
  larger.
- **It does not score new children.** They have to be part of the fit.

[lmer]: https://doi.org/10.18637/jss.v039.i12
