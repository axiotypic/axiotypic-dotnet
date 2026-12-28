# Axiotypic.Learning.Trees

A regression tree predicts a number. It asks a series of questions about the features, such as "Is the value at most
2.5?" Each answer selects a branch. A leaf ends the questions and gives the prediction. You can fit
[one tree](#fit-one-tree), or [many trees in a sequence](#boost-many-trees) that each correct the ones before.

## Fit one tree

Here the first two rows have target 0 and the next two have target 10. A cut at 2.5 separates the groups. The last
two rows have no feature value. Their targets teach the tree to send a missing value to the group that predicts 10.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Learning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4, double.NaN, double.NaN], [6, 1]);
var plan = TreeRegressors.RegressionTree(maxLeaves: 2);
var model = plan.Fit(x, [0, 0, 10, 10, 10, 10]);
var predictions = model.Predict(Tensor.Create<double>([1, 4, double.NaN], [3, 1])); // 0, 10, 10
```

The same fit in F# uses the same assembly.

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Learning.Trees

let column (data: double[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint data.Length; 1n |]))

let x = column [| 1.; 2.; 3.; 4.; nan; nan |]
let plan = TreeRegressors.RegressionTree(maxLeaves = 2)
let model = plan.Fit(x, [| 0.; 0.; 10.; 10.; 10.; 10. |])
let predictions = model.Predict(column [| 1.; 4.; nan |]) // 0, 10, 10
```

`Fit` borrows the inputs. The model keeps the tree, including the cuts, leaf values and row counts. It holds no
references to the input arrays. Use `PredictInto` to write predictions to your own buffer. Features can contain
`NaN` for missing values. Infinity is invalid and every target must be finite.

## How a split works

The tree learns the cuts from training rows alone, once per fit. Each column has up to 254 ordered bins and a
separate bin for missing values. The fitter sorts up to 65,536 evenly spaced training values per column. If the
sample has more distinct values than bins, the fitter puts cuts near equally spaced ranks. With a sample smaller
than the training set, it reserves space for values outside the sampled range. A sample can miss rare values.

At each node the fitter counts the rows and sums the targets in each bin. It tries the missing rows on both sides
of each cut. If the column has no missing value at this node, a missing value at prediction time follows the larger
group. Equal counts favor the left. Equal gains favor the first column, then the lowest cut. Workers evaluate
columns independently, so changing `FitOptions.MaxDegreeOfParallelism` leaves the fitted tree unchanged.

## Limit the tree

The tree splits the leaf with the largest gain first. By default it stops at 31 leaves. Use `maxDepth` to limit
the number of questions on a path, or `minRowsPerLeaf` to require enough rows on both sides of a cut. If no cut
qualifies, an unpenalized tree predicts the training mean.

A leaf with value `v` adds `2 × l1Penalty × |v| + l2Penalty × v²` to the sum of squared errors. The gain is the
decrease in this total after a split. It must exceed `minGain`. Both penalties and the minimum gain default to zero.
To get the leaf prediction, subtract the first penalty from the magnitude of the target sum, down to zero. Restore
the sign and divide by the row count plus the second penalty.

## Boost many trees

One small tree is a rough guess. Boosting fits a second tree to the errors that the first one leaves, a third to what is
left then, and so on. A prediction is a starting value plus a part of each tree's correction. The learning rate is
that part.

Here the start is the mean, 5. The first tree finds errors of -5 and 5, and half of them is used. The second tree finds
-2.5 and 2.5, and again half is used. That gives 5 - 2.5 - 1.25 = 1.25 and 5 + 2.5 + 1.25 = 8.75.

```csharp
using System.Numerics.Tensors;
using Axiotypic.Learning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] y = [0, 0, 10, 10];
var plan = TreeRegressors.BoostedTrees(trees: 2, learningRate: 0.5, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
var model = plan.Fit(x, y);
var predictions = model.Predict(x); // 1.25, 1.25, 8.75, 8.75
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.Learning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let y = [| 0.; 0.; 10.; 10. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
let plan = TreeRegressors.BoostedTrees(trees = 2, learningRate = 0.5, tree = tree)
let model = plan.Fit(x, y)
let predictions = model.Predict x // 1.25, 1.25, 8.75, 8.75
```

The limits and penalties of `RegressionTree` apply to each tree. The defaults allow a leaf with one row, which follows
noise closely. For real data, raise `minRowsPerLeaf` and compare settings by cross-validation. The bins come from all
the training rows, once per fit.

### Choose a loss

The loss says how much an error costs. It decides how hard an extreme target pulls on the trees.

| Loss | Start | Each tree learns | Use it when |
| --- | --- | --- | --- |
| `RegressionLoss.Squared` | Mean | The errors | You want to predict the mean and few targets are extreme |
| `RegressionLoss.Huber(threshold)` | Mean | The errors, cut off at the threshold on both sides | Some targets are extreme |
| `RegressionLoss.Absolute` | Median | Only the sign of each error | You want to predict the median |

With the absolute loss, each leaf then moves its rows by the median of their errors. The two penalties affect where
such a tree splits, but not that median.

`RegressionLoss.GetHuberThreshold(targets)` suggests a threshold: 1.345 × 1.4826 × the median distance of the targets from
their median. If more than half of the targets are equal, that distance is 0. The method then uses 1.345 × the mean
distance from the median, and says so in `UsesMeanDeviation`. Give it training targets only.

### Stop early

Too few trees miss the pattern, and too many learn the noise. `StopEarly` holds out some rows, scores them after each
tree and keeps the number of trees with the best score. The held-out rows never affect a tree. If rows come in groups,
such as several visits of one person, hold out whole groups. Otherwise the score is too good.

```csharp
int[] person = [.. Enumerable.Range(0, targets.Length).Select(row => row / 4)];
var stopping = TreeRegressors.BoostedTrees(trees: 1000, learningRate: 0.05)
    .StopEarly(Splits.GroupHoldout(0.2, person), patience: 50);
var stopped = stopping.Fit(features, targets, new FitOptions { Seed = 42 });
var scores = stopped.EarlyStopping!.Scores[0]; // scores[stopped.TreeCount] is the lowest
```

```fsharp
let person = Array.init targets.Length (fun row -> row / 4)

let stopping =
    TreeRegressors
        .BoostedTrees(trees = 1000, learningRate = 0.05)
        .StopEarly(Splits.GroupHoldout(0.2, person), patience = 50)

let stopped = stopping.Fit(features, targets, FitOptions(Seed = 42UL))
let scores = (nonNull stopped.EarlyStopping).Scores[0] // scores[stopped.TreeCount] is the lowest
```

- **Metrics.** The default score is that of the loss. You can pass a list of metrics. The first one decides, and the
  others are only recorded. Set `higherIsBetter` for one such as R².
- **Report.** `EarlyStopping` lists the held-out rows, and the scores from no trees up to the last tree that was
  fitted. The fewest trees win a tie. A model can keep no trees, if none beats the starting value.
- **Judge the model on other rows.** The number of trees was chosen to suit the held-out rows, so their best score is a
  little too good.
- **Cross-validation.** With `CrossValidate` or `SelectBest`, use `Splits.Holdout` to set aside part of each fold's
  training rows. For a holdout with group or class labels, fit each fold yourself.
- **Nested validation.** With `Validation.EvaluateSelection`, give `StopEarly` a holdout for the original rows.
  Each inner fit and each outer refit takes the matching group labels, class labels or fixed assignments from it.
  Each fit must still have rows on both sides of the holdout. If only one row of a class remains, the error gives its
  original row number. To repeat the search on all development rows with one of these holdouts, build the holdout
  for each fit yourself. `SelectBest` can reuse a plain `Splits.Holdout` across fits.
- **Rows of weight 0.** They have no effect with `Splits.Holdout`. With `Splits.GroupHoldout` they count toward the
  share to hold out. In a pipeline that fit fails, because a pipeline leaves these rows out first and the
  labels no longer match. Leave out the rows and their labels yourself there.

### Sample rows and columns

With `rowShare: 0.8`, each tree learns from a new random 80% of the rows. With `columnShare: 0.8`, it can split only
on a new random 80% of the columns. This makes the trees differ more, which often helps on new rows. The seed in
`FitOptions` decides the samples. The same seed gives the same model for any number of workers.

### Weigh the rows

`FitWeighted` takes one weight per row. A row with weight 2 counts as two copies. `minRowsPerLeaf` is then a total
weight. The weights do not affect the bins, or which rows a tree samples. `RegressionTree` alone does not take weights
yet.

Check what your weights add up to. A tree cannot split if the weights of its rows add up to less than twice
`minRowsPerLeaf`. If all the weights add up to 1, the model has no splits and predicts one value for every row.
Divide such weights by their mean, so that they add up to the number of rows.

### See which columns matter

`TotalGains` adds up how much the splits on each column reduced the squared error of what the trees learned.
`SplitCounts` counts those splits. Both describe the training rows, and neither shows cause and effect. A column with many
different values has more cuts to try, so it can gain by chance. Two columns with the same information share their
gains.

### Save a model

`Save` writes a file for prediction, and `BoostedTreesRegressionModel.Load` reads it. A loaded model gives exactly the
same predictions. The file does not hold the training rows, but it holds numbers made from them:

- **Cuts.** Each lies halfway between two neighboring training values of a column, or equals one.
- **Leaf values.** A leaf with few rows can reveal their targets.
- **Starting value.** It is the mean or the median of the training targets.

So the file says `derived` under [training data](../../../docs/saved-files.md#training-data), and `TrainingData`
reports it. Treat such a file with the care that the training data need. It leaves out the early stopping report.

## Explain a prediction with TreeSHAP

Why does the [two-tree model](#boost-many-trees) predict 8.75 for the last row? It predicts 5 on average over
the four rows in `x`. Its only input explains the difference of +3.75. For the first row that same input contributes
-3.75. Continue the example above with the fitted `model` and `x`.

```csharp
var rows = Tensor.Create<double>([1, 4], [2, 1]);
var result = TreeShap.Exact(model, x, rows);
var start = result.BaseValue;          // 5
var first = result.GetValues(0)[0];    // -3.75
var last = result.GetValues(1)[0];     // +3.75
```

```fsharp
let rows = Tensor.Create([| 1.; 4. |], ReadOnlySpan<nativeint>([| 2n; 1n |]))
let result = TreeShap.Exact(model, x, rows)
let start = result.BaseValue          // 5
let first = result.GetValues(0)[0]    // -3.75
let last = result.GetValues(1)[0]     // +3.75
```

Choose reference rows that describe the population you want to compare with. TreeSHAP gives each row equal
weight. For a given set of columns it takes those values from the query and keeps the others together in one
reference row at a time. Repeated cuts on a column always use the same row. A value equal to the cut goes left.
A missing value follows the direction the tree learned.

`TreeShap.Exact` accepts a `RegressionTreeModel` or `BoostedTreesRegressionModel`, including a loaded ensemble.
It returns a `ShapResult` with method `ShapMethod.Tree` and one signed change per column in prediction units.
Add the changes to `BaseValue` to recover `Predictions[row]` up to rounding. The boosting start enters the
prediction and the reference mean once. It cancels in the changes. You can use the result with
[`ShapPlot.FromDense`](../Axiotypic.Learning.Explainability.Plot/README.md#read-the-numbers).

### Choose a method and a budget

- Use [`Shap.Exact`](../Axiotypic.Learning.Explainability/README.md) for a few inputs. With just one, the difference
  between the prediction and the reference mean is the entire answer.
- Try `TreeShap.Exact` for repeated explanations when enumerating all subsets costs too much. It walks the
  trees for each query and reference pair. More reference rows mean more walks. See the
  [time, memory and accuracy measurements](../../benchmarks/TreeShap.md).
- Use the general methods for a fitted pipeline or to treat a group of columns as one input.
  `Shap.Permutation` estimates changes from a fixed number of paired orders when exact work exceeds your budget.

`EvaluationCount` counts each reference and query row once. `BatchCount` is zero because TreeSHAP reads the
nodes directly. `NodeVisits` counts every split and leaf read for those predictions and for the paired walks.
In this example there are six evaluations and 64 node visits.

`TreeShapLimits` defaults to ten million evaluations, one hundred million node visits and 64 MiB of array
data. The byte limit covers results, sums, source choices and the traversal stack. It excludes array headers,
the borrowed matrices and the fitted model. A request that exceeds a limit throws `NotSupportedException`.
A cancellation token can stop the work within a long walk. Neither case returns a partial explanation.
