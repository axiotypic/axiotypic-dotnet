# Reference values

[ScoreReferenceTests.cs](../ScoreReferenceTests.cs) compares the scores with two files in this directory.
[ItemCheckTests.cs](../ItemCheckTests.cs) compares the checks of the items with `checks.json` and `Mirt/gaps.json`.
[ItemPairCheckTests.cs](../ItemPairCheckTests.cs) compares the checks of the pairs with `pairs.json`.
[AbilityCheckTests.cs](../AbilityCheckTests.cs) compares the checks of ability with `ability.json`.
[PersonCheckTests.cs](../PersonCheckTests.cs) compares the checks of the people with `people.json`, and
[ItemFitReferenceTests.cs](../ItemFitReferenceTests.cs) compares the fits with the others. The .NET build and tests only
read the files, so they need neither Python nor R. All items and answers are invented.

| Script | Writes | Contents |
| --- | --- | --- |
| `scores.py` | `scores.json` | The four scores and their errors for 14 people, which [mpmath](https://mpmath.org/) works out from their definitions to 30 digits. Also the average errors of a 15-item test at an ability of 2, which [NumPy](https://numpy.org/) adds up over all 32,768 patterns of answers |
| `catr.R` | `catr.json` | The same scores for the first six people, from [catR](https://doi.org/10.18637/jss.v048.i08) |
| `fits.py` | `fits.json` | Rasch and two-parameter fits to the four items in the plan, and to six items where about a quarter of the answers are missing. [SciPy](https://scipy.org/) finds the values. The file also holds the answers |
| `ltm.R` | `ltm.json` | The same four fits from [ltm](https://doi.org/10.18637/jss.v017.i05) |
| `groups.py` | `groups.json` | Rasch and two-parameter fits to two groups of people with different averages, who share four of eight items. [SciPy](https://scipy.org/) finds the values. The file also holds the answers |
| `Mirt/mirt.R` | `Mirt/mirt.json` | The same two fits from [mirt](https://doi.org/10.18637/jss.v048.i06) |
| `shape.py` | `shape.json` | Rasch and two-parameter fits to people with exponential ability, together with the two numbers that bend the normal curve, and the scores of the first 12 people. SciPy finds the values. The file also holds the answers |
| `checks.py` | `checks.json` | The p-value, the gap and the shares by range of ability for each item of the fits from `fits.py`, `groups.py` and `shape.py`, and of the fits to the answers from `shape.py` after every second person loses three. SciPy finds the curve that describes each item best |
| `pairs.py` | `pairs.json` | The p-value and the extra correlation of each pair of items of the fits in `checks.json`, and the number of people who answered both. SciPy finds the best two curves if the size needs them |
| `ability.py` | `ability.json` | The evidence against a normal curve in the fits to the four items, to the six items and to the groups: the derivatives for the two numbers that bend the curve, their variances and the p-value. Also the gap and the shares by range of ability for the fits in `shape.json`, and the variances for a group of 40 people beside one of 100,000 |
| `people.py` | `people.json` | The agreement and the p-value of nine people who answered up to 20 items, for two sets of items and two curves of ability. SciPy finds them. Also the exact p-value, from every pattern of answers that the person could give |
| `Mirt/gaps.R` | `Mirt/gaps.json` | The gap of each item after a Rasch and a two-parameter fit with normal ability to the answers from `shape.py`. mirt finds the best curve, with the other items fixed |

The scripts share no code with the library and use other methods. The library adds up equal steps that go outward from
the peak of the posterior, and `scores.py` uses Gauss-Legendre integration between fixed points. catR reports a
likelihood estimate to about four decimals, so `catr.R` solves the package's own estimating equation more closely and
checks that the result agrees with what the package reports.

The library fits items with the EM algorithm, over equal steps in ability, and finds the errors with Louis's formula.
`fits.py`, `groups.py` and `shape.py` work on the likelihood itself. They use Gauss-Legendre integration, and take
derivatives with complex steps. ltm uses Gauss-Hermite integration and differences. mirt also uses the EM algorithm, so
SciPy is the more independent check of the groups.

No package that we know of fits the same two numbers for the shape, so only SciPy checks them. The same is true of the
p-values of the items. `checks.py` works out how the chance of each answer moves with the values of the item, given the
person's other answers. It uses complex steps, and the library uses algebra. Both go through every pattern of answers.
The script puts the information about all the values in one matrix and solves for each item. The library factors a matrix
with only the values of the fit.

No package that we know of offers the same test for a pair of items either. mirt has the X² and G² of
[Chen and Thissen](https://doi.org/10.3102/10769986022003265), the Q3 of Yen and a jackknife, which measure the likeness
in other ways. `pairs.py` moves the odds ratio of two answers with complex steps, and finds the best curves from the
derivatives of the likelihood alone. The library uses algebra and Fisher's scoring steps.

The same is true of the check of ability. `ability.py` goes through every pattern of answers, and finds the derivatives
for the two numbers that bend the curve with complex steps. The library draws answers from the fit instead, because a
long test has too many patterns. So its variances differ from the exact ones by chance.

`people.py` follows the definition of the p-value of a person step by step, for one ability at a time. It lists every
pattern of answers, and the library counts them from two sorted lists. For more than 16 different items the library uses
a formula that is close to the exact chance. There SciPy finds the best multiple of the log odds with a bracket, and the
library takes Newton steps. The script adds up the posterior with many more abilities than the library. No package that
we know of offers the same p-value.

catR, ltm and mirt use the GPL. The scripts run them, and this directory holds none of their code or data.

## Tolerances

They were set before the first comparison, except the one for `ltm.json`. ltm stops when the likelihood hardly changes,
and its values are then up to 2e-6 from those of SciPy. The first limit of 1e-6 did not allow for that.

| Compared with | Largest difference allowed |
| --- | --- |
| `scores.json` | 1e-9 |
| `catr.json` | 1e-8 |
| `fits.json` | 1e-7 |
| `ltm.json` | 1e-5 |
| `groups.json` and `shape.json` | 1e-7 |
| `checks.json` | 1e-7, and 1e-5 for the shares by range of ability |
| `pairs.json` | 1e-7 |
| `ability.json` | 1e-7 for the derivatives, 5% for the variances, 0.02 for the p-values, and 1e-5 for the gaps and shares |
| `people.json` | 1e-7, and one part in a million of a p-value from the formula. A p-value from a count is within 2% of the exact one. A p-value from the formula, divided by the exact one, is from 0.85 to 1.05, or from 0.7 if all the answers are the same |
| `Mirt/mirt.json` and `Mirt/gaps.json` | 1e-4 |
| The [table in the plan](../../../../docs/item-response-plan.md#reference-values), which has eight decimals | 1e-7 |

## Make the values again

Run the scripts from this directory. The Python scripts use the environment of the Numerics reference values.
`scores.py` and `groups.py` each take about a minute, and `people.py` about three. `people.py` needs none of the other
files:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked scores.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked fits.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked groups.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked shape.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked people.py
```

Run these three last, because they read the files of the three before them:

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked checks.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked pairs.py
```

```shell
uv run --project ../../Axiotypic.Numerics.Tests/ReferenceValues --locked ability.py
```

For the others, [install R and
renv](../../Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#check-the-values). Then restore the packages
in `renv.lock`, and compare the files with new results:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

```shell
Rscript catr.R --check
```

```shell
Rscript ltm.R --check
```

The checks allow a difference of 1e-9 for catR and 1e-6 for ltm. Without `--check` a script writes its file again. To
lock newer packages, name `catR`, `jsonlite`, `ltm` and `renv` in `renv::snapshot`.

mirt needs about 70 other packages, so `Mirt` has a lock file of its own. Run these commands from that directory:

```shell
Rscript -e 'renv::load()' -e 'renv::restore(prompt = FALSE)'
```

```shell
Rscript mirt.R --check
```

```shell
Rscript gaps.R --check
```

The second takes about two minutes. These checks allow a difference of 1e-6. To lock newer packages, name `jsonlite`,
`mirt` and `renv` in `renv::snapshot`.
