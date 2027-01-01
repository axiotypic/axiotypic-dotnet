# MachineLearning reference values

Each script here writes the JSON file with the same name. The .NET build and tests only read the JSON, so they do not
need Python.

## Sparse ridge regression

[`SparseRidgeTests`](../SparseRidgeTests.cs), [`SparseScalerTests`](../SparseScalerTests.cs) and
[`SparseValidationTests`](../SparseValidationTests.cs) compare our sparse ridge regression and column scales with
`sparse_ridge.json`.

The script solves each problem with fractions, so it does not round until it writes each result as a double. It then
checks the results against two solvers of
[scikit-learn's `Ridge`](https://scikit-learn.org/stable/modules/generated/sklearn.linear_model.Ridge.html), one for dense
and one for sparse features. That shows that the penalty and the intercept mean the same as in scikit-learn.

The example data is made up, from a fixed seed. The five problems have:

- more rows than columns;
- more columns than rows;
- columns on scales from 0.001 to 1,000;
- a constant column and an empty one;
- a column that is a multiple of another.

The script also runs cross-validation with four folds of neighboring rows. It fits each problem without one fold, again
with fractions, and predicts that fold. scikit-learn's `cross_val_predict` gives the same predictions.

The script also gives the scale of each column, and runs cross-validation again with scaled columns. A scale is a square
root, so it is not a fraction. The script does not need it for the predictions: dividing a column by its scale has the
same effect as multiplying the penalty on its slope by the square of the scale, which is a fraction. scikit-learn's
`StandardScaler` without centering gives the same scales and predictions.

The test of a single fit does not use a fixed tolerance. Each fit reports a bound on its distance from the exact fit,
and the test checks that the distance is within that bound, for tolerances from 0.1 to 10⁻¹². It allows 10⁻¹³ for
rounding in the predictions, which are about 40. That bound does not cover held-out rows, so the test of cross-validation
allows 10⁻⁹.

## Lasso and elastic net

[`ElasticNetTests`](../ElasticNetTests.cs) compares our lasso and elastic net with `elastic_net.json`.

If we know which slopes are zero and the signs of the others, the rest follow from linear equations. The script searches
for that pattern and solves the equations with 60 digits. It then checks the conditions that only a best fit meets, so a
mistake in the search cannot go unnoticed. It also compares the training and held-out predictions with scikit-learn's
[`ElasticNet`](https://scikit-learn.org/stable/modules/generated/sklearn.linear_model.ElasticNet.html), `Lasso` and
`Ridge`. scikit-learn divides the squared residuals by the number of rows, so the script divides the penalty by it too.

The example data is made up, from a fixed seed. Each problem has a ratio of 0, 0.25 and 1. The six problems have:

- correlated columns;
- more columns than rows;
- columns on scales from 0.001 to 1,000;
- a constant column and a column of years;
- a repeated column and a multiple of another;
- columns with a correlation of 0.9999.

With a ratio of 1 and a repeated column, many slopes give the same best fit. The file marks that case. The tests then
compare the predictions, the loss, the conditions for a best fit and the sum of the two slopes.

The script also runs cross-validation with four folds of neighboring rows, with and without standardized columns. It
learns the means and scales from the training rows of each fold.

As for ridge, the test of a single fit checks that the error is within the bound that the fit reports, for tolerances
of 0.1, 0.001 and 10⁻⁶. It allows 10⁻¹² for rounding in the predictions, which are about 40. The bound also limits the
loss and, for a ratio below 1, the slopes. The test of cross-validation uses the default tolerance of 10⁻⁶ and allows
10⁻⁴, because the bound does not cover held-out rows.

## Logistic regression

[`LogisticClassifierTests`](../LogisticClassifierTests.cs) and [`SparseLogisticTests`](../SparseLogisticTests.cs)
compare our logistic regression with `logistic.json`. The script finds each fit by Newton's method in 60-digit
arithmetic, until a step is smaller than 10⁻⁴⁰. It then checks the results against scikit-learn's
[`LogisticRegression`](https://scikit-learn.org/stable/modules/generated/sklearn.linear_model.LogisticRegression.html),
with the features in a dense and in a sparse matrix. The two agree to 10⁻⁷ on every probability, so the penalty and the
intercept mean the same in both.

The example data is made up, from a fixed seed. The eight problems have:

- more rows than columns;
- more columns than rows;
- columns on scales from 0.001 to 1,000;
- a column of years, which vary little beside their size;
- a constant column and a column that is a multiple of another;
- labels that a plane separates perfectly, with a small penalty;
- few positive rows;
- counts that are mostly zero, with more columns than rows and some empty columns.

The script also runs cross-validation with four folds of neighboring rows, with and without standardized columns.
`cross_val_predict` agrees with it to 10⁻⁷ again. For a sparse matrix, scikit-learn scales the columns without
subtracting the means. That gives the same probabilities, because the intercept has no penalty.

As for ridge, the test of a single fit checks that the error is within the bound that the fit reports, for tolerances
from 0.1 to 10⁻¹². It allows 10⁻¹⁴ for rounding in the probabilities. The test of cross-validation allows 10⁻⁸.

The script also writes how much log(1 + exp(x)) changes when x moves, for moves from 10⁻³⁰ to 1,000. The solver needs
these changes to more digits than the difference of two rounded values would have.

## Logistic regression for several classes

[`MultinomialLogisticClassifierTests`](../MultinomialLogisticClassifierTests.cs) compares our multinomial logistic
regression with `multinomial.json`. As for two classes, the script finds each fit by Newton's method in 60-digit
arithmetic. It then checks the results against scikit-learn's `LogisticRegression`, with the same classes in the same
order. The two agree to 10⁻⁷ on every probability, and to a relative 10⁻⁵ on the slopes and intercepts, so the penalty
means the same in both. Our intercepts add up to zero over the classes. The script subtracts the mean from those of
scikit-learn before it compares them, which changes no probability.

The example data is made up, from a fixed seed. The eight problems have:

- more rows than columns;
- more columns than rows;
- four classes and columns on scales from 0.01 to 100;
- a column of years, which vary little beside their size;
- a constant column and a column that is a multiple of another;
- classes that lines separate perfectly, with a small penalty;
- a class with 4 of the 80 rows;
- two classes.

The script also runs cross-validation with four folds of neighboring rows, with and without standardized columns, and
gives the log loss of the held-out rows.

The test of a single fit checks that the error is within the bound that the fit reports, for tolerances from 0.1 to
10⁻¹². It allows 10⁻¹⁴ for rounding in the probabilities.

The script also writes how much the log loss of a row changes when its scores move, for moves of very different sizes.
The solver needs these changes to more digits than the difference of two rounded values would have.

## Several classes from named columns

[`FrameMulticlassValidationTests`](../../Axiotypic.MachineLearning.Modeling.Tests/FrameMulticlassValidationTests.cs)
compares cross-validation of a data frame with `frame_multinomial.json`. The script makes up 36 visits by nine people,
from a fixed seed. Some visits have no recorded hours. The three folds keep the visits of each person together.

In each fold, the script fills the missing hours with the mean of the training rows, standardizes them and gives each
site an indicator. It then finds the fit for three penalties by Newton's method in 60-digit arithmetic. The script checks
that a scikit-learn pipeline, which learns the same steps from the same rows, agrees to 10⁻⁷ on every probability.

The data covers two cases that are easy to get wrong. The test rows of one fold lack a class. The test rows of another
have a site that none of its training rows have. The penalty in the middle has the lowest log loss, so a search that
always chose the first or the last plan would fail the test.

The tests allow 10⁻⁹ for the probabilities, because our fit stops at a tolerance.

## Yes-or-no predictions

[`ClassificationMetricsTests`](../ClassificationMetricsTests.cs) compares the areas, curves, calibration groups, log
loss and Brier score with `classification.json`.

The script works out each score from its definition, with fractions. For the area under the ROC curve it compares every
positive row with every negative one, which is slow but simple. The logarithms have 60 digits. It then checks the
results against scikit-learn, which also gives the curves and the groups.

The example data is made up, from a fixed seed. It has 200 rows, 34 of them positive. One case has 200 different scores.
The other rounds them to two decimals, which leaves 50. scikit-learn never divides equal scores between two groups, so
only the first case has groups. The tests check the rule for equal scores by trying every order of the rows.

The tests allow 10⁻¹⁴ for rounding.

## K-means

[`KMeansTests`](../KMeansTests.cs) compares our clusters, centers, sums and numbers of iterations with `kmeans.json`.

The script repeats the two steps of Lloyd's algorithm with fractions, from first centers that it chooses from the rows.
It compares every row with every center. It then checks the clusters and the sum against scikit-learn's
[`KMeans`](https://scikit-learn.org/stable/modules/generated/sklearn.cluster.KMeans.html) from the same first centers.
No problem has an empty cluster, because scikit-learn handles those in another way. The tests work out such cases by
hand.

The example data is made up, from a fixed seed. The tests allow 10⁻¹⁵ times the largest value for the centers, and 10⁻⁹
times the sum for the sum.

## Row weights

[`RowWeightTests`](../RowWeightTests.cs) compares weighted fits with `weights.json`, and
[`WeightedMetricsTests`](../WeightedMetricsTests.cs) compares weighted scores with it.

The script solves the weighted normal equations with fractions, for least squares and for ridge with a penalty of 0.75.
It works out the weighted means, scales and scores from their definitions. It then checks everything against
scikit-learn's `sample_weight`. The one exception is the median absolute error, which the tests check by repeating rows.

The example data is made up, from a fixed seed. It has 60 rows and 3 features. Some rows have weight 0.

## Word counts

[`WordCounterTests`](../WordCounterTests.cs), [`WordPairTests`](../WordPairTests.cs),
[`WordWeighterTests`](../WordWeighterTests.cs) and [`TextPipelineTests`](../TextPipelineTests.cs) compare our word counts
and weights, and predictions from them, with `word_counts.json`.

The script counts words with scikit-learn's
[`CountVectorizer`](https://scikit-learn.org/stable/modules/generated/sklearn.feature_extraction.text.CountVectorizer.html).
It splits each document with its own version of the rule for a word, which uses the Unicode data of Python. scikit-learn
joins adjacent words into pairs, and keeps the words and pairs that at least two documents contain.

[`TfidfTransformer`](https://scikit-learn.org/stable/modules/generated/sklearn.feature_extraction.text.TfidfTransformer.html)
with `sublinear_tf=True` gives the weights. It learns them from the first eight documents, and one of those is empty. Some
of the other documents have words that it did not see. The test allows a relative difference of 10⁻¹².

The documents are made up, from a fixed seed. They contain accents in both encodings, several scripts, and digits.

The script then fits ridge regression to the counts with five folds. Each fold learns its own words, and keeps those that
at least four of its documents contain. The tests allow 10⁻⁹ for the predictions, because our fit stops at a tolerance.

## Principal components

[`PrincipalComponentsTests`](../PrincipalComponentsTests.cs) compares our axes, variances and reconstructions with
`principal_components.json`.

The script forms the covariance matrix with 50 digits and finds its eigenvectors with
[mpmath](https://mpmath.org/doc/current/matrices.html). Our fit decomposes the centered rows instead, so the two share
no method. The script then checks its values against scikit-learn's
[`PCA`](https://scikit-learn.org/stable/modules/generated/sklearn.decomposition.PCA.html).

An axis can point either way, and equal variances allow any axes in their plane. So the file holds the matrix that
projects a centered row onto the kept axes. It is the same for every choice, because the problem with equal variances
keeps both of those components.

The example data is made up, from a fixed seed. The six problems have:

- more rows than columns;
- more columns than rows;
- columns on scales from 0.001 to 100;
- columns that are far from zero, one of them near 10⁹;
- a constant column and a column that is a multiple of another;
- two equal variances.

All but the last also have reconstructions of held-out rows, with the means and axes of each fold's training rows. The
tests allow a relative 10⁻¹² for variances, 10⁻¹¹ for the projection matrix and, for reconstructions, 10⁻¹¹ of the
largest distance from a training mean.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run the scripts from this directory:

```shell
uv run --locked sparse_ridge.py
uv run --locked elastic_net.py
uv run --locked logistic.py
uv run --locked multinomial.py
uv run --locked frame_multinomial.py
uv run --locked classification.py
uv run --locked kmeans.py
uv run --locked weights.py
uv run --locked word_counts.py
uv run --locked principal_components.py
```

With nothing changed, the scripts should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and
run `uv lock` first. Commit `uv.lock` and the JSON together.
