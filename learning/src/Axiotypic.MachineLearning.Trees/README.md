# Axiotypic.MachineLearning.Trees

A regression tree predicts a number. It asks a series of questions about the features, such as "Is the value at most
2.5?" Each answer selects a branch. A leaf ends the questions and gives the prediction. You can fit
[one tree](#fit-one-tree), or [many trees in a sequence](#boost-many-trees) that each correct the ones before. A sequence
can also [predict how likely a yes-or-no outcome is](#predict-a-yes-or-no-outcome).

## Fit one tree

[Run the RegressionTree sample](../../samples/RegressionTree/README.md) to see how the tree handles a missing input.

Here the first two rows have target 0 and the next two have target 10. A cut at 2.5 separates the groups. The last
two rows have no feature value. Their targets teach the tree to send a missing value to the group that predicts 10.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4, double.NaN, double.NaN], [6, 1]);
var plan = TreeRegressors.RegressionTree(maxLeaves: 2);
var model = plan.Fit(x, [0, 0, 10, 10, 10, 10]);
var predictions = model.Predict(Tensor.Create<double>([1, 4, double.NaN], [3, 1])); // 0, 10, 10
```

The same fit in F# uses the same assembly.

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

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

A column can also hold [categories](#split-on-categories), which have no order.

## Limit the tree

The tree splits the leaf with the largest gain first. By default it stops at 31 leaves. Use `maxDepth` to limit
the number of questions on a path, or `minRowsPerLeaf` to require enough rows on both sides of a cut. If no cut
qualifies, an unpenalized tree predicts the training mean.

A leaf with value `v` adds `2 × l1Penalty × |v| + l2Penalty × v²` to the sum of squared errors. The gain is the
decrease in this total after a split. It must exceed `minGain`. Both penalties and the minimum gain default to zero.
To get the leaf prediction, subtract the first penalty from the magnitude of the target sum, down to zero. Restore
the sign and divide by the row count plus the second penalty.

## Split on categories

A category is a name, such as a hospital or a type of soil. A tree can use its number in a list, but then a cut can only
separate the low numbers from the high ones. Mark the column with `CategoryColumns`, and one split can send any set of
categories to the left and the others to the right. Here one split separates b from both a and c.

```csharp
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Trees;

var sites = CategorySet.CreateOrdered("a", "b", "c");
var x = Tensor.Create<double>(CategoryCodes.Encode<string>(["a", "b", "c"], sites), [3, 1]); // 0, 1, 2
double[] y = [10, 0, 10];
var categories = new CategoryColumns([0], minRows: 1, shrinkage: 0); // no limits, for three rows
var model = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories).Fit(x, y);
var predictions = model.Predict(x); // 10, 0, 10

var later = Tensor.Create<double>(CategoryCodes.Encode<string>(["b", "d"], sites), [2, 1]);
var unknown = model.CountNewCategories(later).RowCount; // 1
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.MachineLearning.Trees

let sites = CategorySet.CreateOrdered(ReadOnlySpan [| "a"; "b"; "c" |])

let encode (values: string[]) =
    Tensor.Create(CategoryCodes.Encode(ReadOnlySpan values, sites), ReadOnlySpan [| nativeint values.Length; 1n |])

let x = encode [| "a"; "b"; "c" |] // 0, 1, 2
let y = [| 10.; 0.; 10. |]
let categories = CategoryColumns([| 0 |], minRows = 1, shrinkage = 0.) // no limits, for three rows
let model = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories).Fit(x, y)
let predictions = model.Predict x // 10, 0, 10
let unknown = model.CountNewCategories(encode [| "b"; "d" |]).RowCount // 1
```

A category is a whole number from 0 to 2,147,483,647, and `NaN` stands for a missing one. If you already have such
numbers, use them as they are. `CategoryCodes.Encode` makes them from an ordered set. Use the same set for every later
row. The order only gives each category its number. Another order gives the same predictions.

Boosted trees and classifiers take the marks with their tree, as in `BoostedTrees(tree: tree)`.

- **Finding the split.** The tree sorts the categories in a node by the mean of what it learns, such as the errors of the
  trees before. It then tries each cut in that order, except between categories with equal means. Without limits on the
  rows, no other set of categories has a larger gain
  ([Fisher, 1958](https://doi.org/10.1080/01621459.1958.10501479)). With limits, another set can have one, and
  categories with equal means can leave a node without a split. Means count as equal if rounding could explain the
  difference. For a classifier the mean is the slope of the log loss divided by its curvature.
- **New categories.** A model knows only the categories in its own training rows. In early stopping and
  cross-validation, that leaves out the rows held out. A new category gets the prediction for a missing value.
  `CountNewCategories` says how many rows have one, and in which columns. The early stopping report gives the same count
  for the held-out rows.
- **Many categories.** A model tells up to 254 categories of a column apart. If there are more, it keeps those with the
  most rows, or the most weight. The others count as missing. `Categories` lists all of them, and those that count as
  missing.

A model with marked columns cannot yet be saved or explained with TreeSHAP. Both throw `NotSupportedException`.
`Shap.Exact` and `Shap.Permutation` work.

### Limit rare categories

A category with two rows can have an extreme mean by chance. Two settings limit what it can do:

- **`minRows`** is the least number of rows that a category needs in a node, 10 by default. With fewer, it goes the same
  way as the missing values in that split. Each side of the split also needs this many rows. In a weighted fit this is a
  total weight.
- **`shrinkage`** adds rows with the mean of the node to each side of a split on categories, 10 by default. This lowers
  the gain and pulls each side toward the node, most of all a side with few rows. A side that splits again on a number
  loses the pull.

For a classifier, `shrinkage` adds not rows but curvature, the sum of p(1 − p). If p is 0.5, 40 rows have a curvature of
10. If p is 0.001, it takes about 10,000 rows. Try a lower value [for a rare outcome](#limit-the-trees-for-a-rare-outcome).

Both defaults come from LightGBM 4.7.0. Its `cat_smooth` is 10 and also sets the least number of rows of a category. Its
`cat_l2` is 10, but pulls toward 0. A single tree learns the targets themselves, so a pull toward 0 would bias it if
they are far from 0. The two libraries differ in other ways:

| | LightGBM 4.7.0 | This package |
| --- | --- | --- |
| Order of the categories | By a mean with `cat_smooth` added to its denominator | By the mean |
| Cuts that it tries | Up to 32 categories from either end, in steps of 100 rows or more | Every cut in the order, except between equal means |
| Four bins or fewer | One category against the others, without `cat_l2` | The same as for more |
| Missing, rare and new categories | Always on the right | On the side with the larger gain |

Compare a few settings by cross-validation, as for the other limits.

## Boost many trees

[Run the BoostedTrees sample](../../samples/BoostedTrees/README.md) to compare one and two rounds of boosting.

One small tree is a rough guess. Boosting fits a second tree to the errors that the first one leaves, a third to what is
left then, and so on. A prediction is a starting value plus a part of each tree's correction. The learning rate is
that part.

Here the start is the mean, 5. The first tree finds errors of -5 and 5, and half of them is used. The second tree finds
-2.5 and 2.5, and again half is used. That gives 5 - 2.5 - 1.25 = 1.25 and 5 + 2.5 + 1.25 = 8.75.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] y = [0, 0, 10, 10];
var plan = TreeRegressors.BoostedTrees(trees: 2, learningRate: 0.5, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
var model = plan.Fit(x, y);
var predictions = model.Predict(x); // 1.25, 1.25, 8.75, 8.75
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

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
- **Cross-validation.** Each fit holds out part of its own training rows. If the holdout has group labels, class labels
  or fixed assignments, give one for every row of the full data. Each fit then uses those of its own rows. This works in
  every `Validation` method that takes the plan. Each fit must still have rows on both sides of the holdout. If only one
  row of a class remains, the error gives its original row number.
- **Rows of weight 0.** They have no effect with `Splits.Holdout`. With `Splits.GroupHoldout` they count toward the
  share to hold out. In a pipeline that fit fails, because a pipeline leaves these rows out first and the
  labels no longer match. Leave out the rows and their labels yourself there.

### Follow a boosted tree fit

Give `FitWithProgress` a fresh `BoostingProgress` for one fit. It works for regression and
[classification](#follow-a-classifier-fit), with a fixed tree count or with `StopEarly`. Pass `weights` for a
weighted fit. The plan stays reusable. A monitor can serve only one fit.

For example, train on the middle two rows and hold out the first and last. The starting prediction is the mean
of 0 and 10. With a learning rate of 0.5, the first tree moves the two held-out predictions from 5 to 2.5 and
7.5. They now match the targets. Two more trees finish before the fit runs out of patience.

```csharp
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;
using System.Numerics.Tensors;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] y = [2.5, 0, 10, 7.5];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
var plan = TreeRegressors.BoostedTrees(trees: 8, learningRate: 0.5, tree: tree)
    .StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2);
var progress = new BoostingProgress();
using var stop = new CancellationTokenSource();
var work = Task.Run(() => plan.FitWithProgress(x, y, progress, cancellationToken: stop.Token), stop.Token);
var snapshot = progress.Read(); // A display timer can repeat this call.
var model = await work;
var last = progress.Read(); // CompletedTrees is 3. BestTreeCount and model.TreeCount are 1.
```

```fsharp
open System
open System.Numerics.Tensors
open System.Threading
open System.Threading.Tasks
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let y = [| 2.5; 0.; 10.; 7.5 |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
let plan =
    TreeRegressors
        .BoostedTrees(trees = 8, learningRate = 0.5, tree = tree)
        .StopEarly(Splits.FromAssignments [| 0; -1; -1; 0 |], patience = 2)
let progress = BoostingProgress()
let fit (token: CancellationToken) =
    task {
        let work = Task.Run((fun () -> plan.FitWithProgress(x, y, progress, cancellationToken = token)), token)
        let! model = work
        return model, progress.Read()
    }
```

In F#, call `fit token` once, read `progress.Read()` on a timer and await the returned task. Both examples queue
the synchronous call. Keep the borrowed inputs unchanged until it ends. A command line program can call
`FitWithProgress` directly.

| `Phase` | What the snapshot means |
| --- | --- |
| `Waiting` | The fit has yet to start. |
| `Preparing` | The fit is checking inputs, preparing bins or computing the starting value and its scores. |
| `InitialPrediction` | No tree has finished. The starting prediction alone gives a held-out score of 2.5 here. |
| `TreeCompleted` | `CompletedTrees` includes every tree whose prediction updates and requested scores have finished. |

`TreeLimit` is the requested maximum. With early stopping, `Score` gives the latest value of the first metric.
`BestScore` and `BestTreeCount` give the best value and the first round that achieved it. Round zero can win.
Without early stopping all three fields stay null. The monitor keeps only the latest snapshot. A slow reader can
miss any round. The fitted model's `EarlyStopping` report keeps the full score history.

Cancel the source of the token to stop fitting. The trainer checks between batches of columns and rows during
binning, before each tree, before building its splits, between leaves and candidate columns, and between metrics.
For rows outside the tree's sample, including held-out rows, it checks every 4,096 prediction updates. Sampling,
one column scan, a leaf's median or a custom score can still take time. A custom score can check the same token.
The fit waits for its workers and throws `OperationCanceledException` without returning a partial model. Await the
task to learn the outcome. A canceled or failed fit leaves the last complete snapshot available.

In a Release JIT trial on .NET 11 with 65,536 rows and 12 columns, a reader waited at least 1 ms after it saw
the starting prediction before it requested cancellation. Across 12 fits each with one and four workers, the
completed count never advanced after the request. The longest wait for the call to throw was 46 ms on a shared
Arm64 machine. Larger leaves or a slow metric can take longer.

### Sample rows and columns

With `rowShare: 0.8`, each tree learns from a new random 80% of the rows. With `columnShare: 0.8`, it can split only
on a new random 80% of the columns. This makes the trees differ more, which often helps on new rows. The seed in
`FitOptions` decides the samples. The same seed gives the same model for any number of workers.

### Weigh the rows

`FitWeighted` takes one weight per row. A row with weight 2 counts as two copies. `minRowsPerLeaf` is then a total
weight. The weights do not affect the bins of numbers, or which rows a tree samples. `RegressionTree` alone does not
take weights yet.

Check what your weights add up to. A tree cannot split if the weights of its rows add up to less than twice
`minRowsPerLeaf`. If all the weights add up to 1, the model has no splits and predicts one value for every row.
Divide such weights by their mean, so that they add up to the number of rows.

### See which columns matter

`TotalGains` sums each column's reduction in penalized squared error before applying the learning rate. Each tree
measures the error on the values it learns, such as clipped errors for the Huber loss. `SplitCounts` counts the
splits on each column. Neither measure shows cause and effect. A column with many different values has more cuts to
try, so it can gain by chance. Two columns with the same information share their gains.

### Save a model

[Run the SavedTrees sample](../../samples/SavedTrees/README.md) to exchange a model between C# and F#.

`Save` writes a file for prediction, and `BoostedTreesRegressionModel.Load` reads it. A loaded model gives exactly the
same predictions. The file does not hold the training rows, but it holds numbers made from them:

- **Cuts.** Each comes from the training values of a column. It lies halfway between two of them, equals one, or is the
  next double below one. A split that only separates missing values stores the largest double.
- **Leaf values.** A leaf with few rows can reveal their targets.
- **Starting value.** It is the mean or the median of the training targets.

The [training data](../../../docs/saved-files.md#training-data) field and `TrainingData` report `derived` when the model
has trees. If early stopping kept no trees, they report `none`, but the file still holds the starting value. Protect
the file as you would the training data. It leaves out the early stopping report.

## Predict a yes-or-no outcome

`TreeClassifiers.BoostedTrees` predicts how likely an outcome is, such as a birth before 37 weeks. It gives three results
for each row:

- **Raw score.** `PredictLogOdds` gives the log odds, ln(p / (1 − p)) for a probability p. It can be any number, and 0
  means that both labels are equally likely.
- **Probability.** `PredictProbabilities` turns the raw score into a probability of the positive label, from 0 to 1.
- **Label.** `PredictLabels` compares the probability with a threshold, which is 0.5 by default. A
  [`LabelRule`](../Axiotypic.MachineLearning/README.md#predict-one-of-two-labels) sets the labels and the threshold.

The start is the log odds of the share of positive rows. Each tree then lowers the log loss. The log loss of a row is −ln
of the probability that the model gives to its label, so a confident wrong prediction costs the most.

Here half of the rows are positive, so the log odds start at 0. One tree with a learning rate of 1 moves them by 2 in each
direction.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] labels = [0, 0, 1, 1];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
var model = TreeClassifiers.BoostedTrees(trees: 1, learningRate: 1, tree: tree).Fit(x, labels);
var scores = model.PredictLogOdds(x);              // -2, -2, 2, 2
var probabilities = model.PredictProbabilities(x); // 0.119, 0.119, 0.881, 0.881
var predicted = model.PredictLabels(x);            // 0, 0, 1, 1
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let labels = [| 0.; 0.; 1.; 1. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
let model = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., tree = tree).Fit(x, labels)
let scores = model.PredictLogOdds x              // -2, -2, 2, 2
let probabilities = model.PredictProbabilities x // 0.119, 0.119, 0.881, 0.881
let predicted = model.PredictLabels x            // 0, 0, 1, 1
```

The classifier also takes missing values, samples of rows and columns, and row weights, as in regression. It cannot yet
be saved or explained with TreeSHAP.

### Limit the trees for a rare outcome

A leaf moves the log odds by S / (C + `l2Penalty`), times the learning rate. S is the number of positive rows in the leaf
minus the number that the model expected. C is the sum of p(1 − p), which is about the number expected if the outcome is
rare. Weights multiply both sums. `l1Penalty` first brings S closer to 0.

Suppose that 1 row in 1,000 is positive. A leaf with 20 rows and one of them positive has S = 0.98 and C = 0.02. It
moves the log odds by 49 times the learning rate, because of one row. With `l2Penalty: 1` it moves them by 0.96 times
the learning rate. Set that penalty or a larger `minRowsPerLeaf`, and compare settings by cross-validation. A split also
needs C to be at least 0.001 on both sides.

### Stop a classifier early

`StopEarly` can watch average precision, log loss or both. Average precision says how well the model puts the positive rows
first. Log loss also says whether the probabilities are right. A stratified holdout keeps positive rows on both
sides, which matters if there are few.

```csharp
var stopping = TreeClassifiers.BoostedTrees(trees: 1000, learningRate: 0.05, tree: tree)
    .StopEarly(Splits.StratifiedHoldout(0.2, labels), patience: 50,
        scores: [ValidationScore.AveragePrecision, ValidationScore.LogLoss]);
var stopped = stopping.Fit(features, labels, new FitOptions { Seed = 42 });
var reason = stopped.EarlyStopping!.EndedBy?.Name; // "AveragePrecision", "LogLoss" or null
```

```fsharp
let stopping =
    TreeClassifiers
        .BoostedTrees(trees = 1000, learningRate = 0.05, tree = tree)
        .StopEarly(
            Splits.StratifiedHoldout(0.2, labels),
            patience = 50,
            scores = [| ValidationScore.AveragePrecision; ValidationScore.LogLoss |]
        )

let stopped = stopping.Fit(features, labels, FitOptions(Seed = 42UL))
let ended = (nonNull stopped.EarlyStopping).EndedBy // average precision, log loss or null
```

- **What ends a fit.** The fit stops as soon as one score has not improved for `patience` trees in a row. The model keeps
  the number of trees that was best for that score. If both run out after the same tree, the first in the list
  decides. LightGBM follows the same rule.
- **Report.** `EndedBy` is the score that ended the fit. It is null if the fit reached the tree limit with patience
  left for every score. The first score then decides how many to keep. `BestTreeCounts` gives each score's best round.
- **Undefined scores.** Average precision needs a positive row among those held out. Without one the fit throws
  `InvalidOperationException`.
- **Cross-validation.** Use `Splits.Holdout` inside a `Validation` method. A holdout with labels, such as a stratified one,
  works only if you call `Fit` yourself. A random holdout can miss every positive row if there are few.

### Follow a classifier fit

Use the [same monitor as for regression](#follow-a-boosted-tree-fit). The early stopping plan trains on the middle
two rows and holds out the others. Pass the row weights after the monitor or omit them to count every row once.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] labels = [0, 0, 1, 1];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
double[] weights = [1, 2, 2, 3];
var plan = TreeClassifiers.BoostedTrees(trees: 8, learningRate: 0.5, tree: tree);
var progress = new BoostingProgress();
var full = plan.FitWithProgress(x, labels, progress);
var weighted = plan.FitWithProgress(x, labels, new BoostingProgress(), weights);

var stopping = plan.StopEarly(Splits.FromAssignments([0, -1, -1, 0]), patience: 2,
    scores: [ValidationScore.LogLoss, ValidationScore.AveragePrecision]);
var stopped = stopping.FitWithProgress(x, labels, new BoostingProgress());
var monitor = new BoostingProgress();
var model = stopping.FitWithProgress(x, labels, monitor, weights);
var last = monitor.Read();
var kept = model.TreeCount;
var reason = model.EarlyStopping!.EndedBy?.Name;
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let labels = [| 0.; 0.; 1.; 1. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
let weights = [| 1.; 2.; 2.; 3. |]
let plan = TreeClassifiers.BoostedTrees(trees = 8, learningRate = 0.5, tree = tree)
let progress = BoostingProgress()
let full = plan.FitWithProgress(x, labels, progress)
let weighted = plan.FitWithProgress(x, labels, BoostingProgress(), weights)

let scores = [| ValidationScore.LogLoss; ValidationScore.AveragePrecision |]
let stopping = plan.StopEarly(Splits.FromAssignments [| 0; -1; -1; 0 |], patience = 2, scores = scores)
let stopped = stopping.FitWithProgress(x, labels, BoostingProgress())
let monitor = BoostingProgress()
let model = stopping.FitWithProgress(x, labels, monitor, weights)
let last = monitor.Read()
let kept = model.TreeCount
let ended = (nonNull model.EarlyStopping).EndedBy
```

Both fixed fits complete eight trees. Their snapshots leave `Score`, `BestScore` and `BestTreeCount` null.
With early stopping, the first tree ranks the positive row ahead of the negative one. The next two trees improve
log loss but cannot improve that ranking. The three counts tell you which trees finished and which the model kept.

- `last.CompletedTrees` is 3. It counts every tree after its prediction updates and all held-out scores finish.
- `last.BestTreeCount` is 3. The monitor follows log loss, the first metric. Its latest value (`Score`) is also
  its best (`BestScore`). A tie keeps the earliest round, including the starting prediction at round zero.
- `model.TreeCount` is 1. The model keeps the best round for `model.EarlyStopping.EndedBy`, here average precision.
  If `EndedBy` is null, the model keeps the first metric's best round.

### Give positive rows more weight

`positiveWeight: 3` has the same effect as three copies of each positive row. It makes the trees work harder on a rare
outcome.

**The probabilities are then too high.** The model learns from data in which the outcome is more common than it really is.
A model that fits well gives about three times the true odds. If the true probability is 0.01, the odds are 1 to 99.
Three times that is 3 to 99, or a probability of 0.029. Subtract ln(3) from the log odds to correct for most of
this, or leave the weight at 1 if you need probabilities. A weight below 1 makes them too low.

The scores of early stopping leave out this weight, so they describe the rows as they are. The log loss then also counts
the error in the probabilities. With a large weight, average precision is the better score to watch.

## Explain a prediction with TreeSHAP

[Run the TreeShap sample](../../samples/TreeShap/README.md) to check both contributions against the reference mean.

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
[`ShapPlot.FromDense`](../Axiotypic.MachineLearning.Explainability.Plot/README.md#read-the-numbers).

### Choose a method and a budget

- Use [`Shap.Exact`](../Axiotypic.MachineLearning.Explainability/README.md) for a few inputs. With just one, the difference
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
