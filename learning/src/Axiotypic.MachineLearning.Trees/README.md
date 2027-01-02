# Axiotypic.MachineLearning.Trees

A regression tree predicts a number. It asks a series of questions about the features, such as "Is the value at most
2.5?" Each answer selects a branch. A leaf ends the questions and gives the prediction. You can fit [one
tree](#fit-one-tree), or [many trees in a sequence](#boost-many-trees) that try to correct earlier errors. A sequence
can also [predict how likely a yes-or-no outcome is](#predict-a-yes-or-no-outcome).

The Trees API is in development. For these examples, reference
[`Axiotypic.MachineLearning.Trees.csproj`](Axiotypic.MachineLearning.Trees.csproj) from a .NET 11 C# or F# project.
Each example starts afresh except two. The first TreeSHAP example continues the two-tree regression example, and the
example that corrects probabilities continues the one that checks the defaults.
In a feature matrix of shape `[N, P]`, each of the `N` rows is an observation and each of the `P` columns is an
input called a feature. The target is the value to predict. Supply one target per training row.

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

For each numeric column, the fitter learns up to 254 ordered bins and a separate bin for missing values. It uses only
training rows. To choose cuts, it inspects up to 65,536 evenly spaced rows and sorts the observed values. If the sample
misses every observed value, the fitter looks for values from the start of the column. When there are more distinct
values than bins, it places cuts near equally spaced ranks. A sample smaller than the training set can miss rare values,
so the fitter reserves space for values outside the sampled range.

At each node the fitter counts the rows and sums the targets in each bin. A value equal to a cut goes left.
The fitter tries missing rows on both sides of each cut. It can also separate all missing values from all observed
values. If there are no missing values at that node, a future missing value follows the larger group. In a weighted
fit the group sizes use the row weights. Equal sizes favor the left.

For equal gains, the first column wins, then the lowest numeric cut. Gains count as equal if rounding could explain the
difference. Workers evaluate columns independently, so changing `FitOptions.MaxDegreeOfParallelism` leaves the fitted
tree unchanged.

A column can also hold [categories](#split-on-categories), which have no order.

## Limit the tree

The tree splits the leaf with the largest gain first. By default it stops at 31 leaves. Use `maxDepth` to limit the
number of questions on a path, or `minRowsPerLeaf` to require enough rows on both sides of a cut. If no cut at the root
qualifies, an unpenalized tree predicts the training mean.

A leaf with value `v` adds `2 × l1Penalty × |v| + l2Penalty × v²` to the sum of squared errors. The gain is the decrease
in this total after a split. It must exceed `minGain` by more than rounding could explain. Both penalties and the
minimum gain default to zero. For a numeric tree, subtract `l1Penalty` from the magnitude of the target sum, down to
zero. Restore the sign and divide by the row count plus `l2Penalty`. For targets 2 and 4, the unpenalized prediction is
3. With both penalties set to 1, it becomes `(6 − 1) / (2 + 1) = 5/3`.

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

Supply integer codes from 0 to 2,147,483,647, with `NaN` for missing values. `CategoryCodes.Encode` assigns
zero-based positions in an ordered set. A null string in the input gets `NaN`. The ordered set contains only
non-null keys. Choose the order before fitting and keep it fixed afterward. A model trained with `b` at
position 1 will interpret every later 1 as `b`.

Values outside the set all get the same code, here 3. Since the tree learned only codes 0, 1 and 2, it counts
`d` as new. If any training row had code 3, the tree would already know that code and could not tell different
out-of-set names apart.

Boosted trees and classifiers take the marks with their tree, as in `BoostedTrees(tree: tree)`.

- **Finding the split.** With squared loss, the tree sorts categories by mean target for a single tree or mean residual
  for a boosted tree. It then tries each cut in that order, except between categories with equal means. Without limits
  on the rows, no other set of categories has a larger gain ([Fisher,
  1958](https://doi.org/10.1080/01621459.1958.10501479)). With limits, another set can have one, and categories with
  equal means can leave a node without a split. Means count as equal if rounding could explain the difference. For a
  classifier the ordering uses the sum of observed minus expected positives divided by the sum of `p × (1 − p)`, with
  row weights applied to both sums.
- **New categories.** A model knows only the categories in its own training rows. In early stopping and
  cross-validation, that leaves out the rows held out. A new category gets the prediction for a missing value.
  `CountNewCategories` says how many rows have one, and in which columns. The early stopping report gives the same count
  for the held-out rows.
- **Many categories.** A model tells up to 254 categories of a column apart. If there are more, it keeps those with the
  most rows, or the most weight. The others count as missing. `Categories` lists all of them, and those that count as
  missing. The latter are pooled codes. They still count as known when you call `CountNewCategories`.

Boosted trees with categories can be [saved](#save-a-model), and a single tree cannot.
[TreeSHAP](#explain-a-prediction-with-treeshap) can explain all of them.

### Limit rare categories

A category with two rows can have an extreme mean by chance. Two settings limit its influence.

- **`minRows`** is the least number of rows that a category needs in a node, 10 by default. With fewer, it goes the same
  way as the missing values in that split. Each side of the split also needs this many rows. In a weighted fit this is a
  total weight.
- **`shrinkage`** adds rows with the mean of the node to each side of a split on categories, 10 by default. This lowers
  the gain and pulls each side toward the node, most of all a side with few rows. A side that splits again on a number
  loses the pull.

For absolute loss, shrinkage affects split selection and the final leaf corrections still use median errors.
For a classifier, `shrinkage` uses units of curvature, the sum of `p × (1 − p)` for rows of weight one.
If p is 0.5, 40 rows have a curvature of 10. If p is 0.001, it takes about 10,000 rows.
Try a lower value [for a rare outcome](#limit-the-trees-for-a-rare-outcome).

For example, suppose a node predicts 5 and a child of a categorical split contains ten targets with mean 9. With no
other penalties, the default shrinkage makes the child predict `(10 × 9 + 10 × 5) / 20 = 7`. A child with 90 targets and
the same mean predicts 8.6. Shrinkage has less influence when there is more evidence in the child.

Both defaults come from LightGBM 4.7.0. Its `cat_smooth` is 10 and also sets the least number of rows of a category. Its
`cat_l2` is 10, but pulls toward 0. A single tree learns the targets themselves, so a pull toward 0 would bias it if
they are far from 0. The two libraries differ in other ways:

| | LightGBM 4.7.0 | This package |
| --- | --- | --- |
| Order of the categories | By a mean with `cat_smooth` added to its denominator | By the mean |
| Cuts that it tries | Up to 32 categories from either end, in steps of 100 rows or more | Every cut in the order, except between equal means |
| Four bins or fewer | One category against the others, without `cat_l2` | The same as for more |
| Missing, rare and new categories | Always on the right | On the side with the larger gain |

On made-up data with 40 categories and 20,000 training rows, the two libraries had the same mean held-out log loss to
within 0.01%. With 2,000 rows ours was 0.08% higher, but that test
[can show little](../../test/Axiotypic.MachineLearning.Trees.Tests/ReferenceValues/README.md#splits-on-categories).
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
noise closely. With few rows or a weak pattern, the defaults can do worse than predicting the training mean for every
row. For real data, raise `minRowsPerLeaf` and compare settings by cross-validation, with `Regressors.Mean()` in the
list. A [classifier needs the same check](#check-the-defaults-on-a-small-data-set). The bins come from all the training
rows, once per fit.

### Choose a loss

The loss says how much an error costs. It decides how hard an extreme target pulls on the trees.

| Loss | Start | Each tree learns | Use it when |
| --- | --- | --- | --- |
| `RegressionLoss.Squared` | Mean | The errors | You want to predict the mean and few targets are extreme |
| `RegressionLoss.Huber(threshold)` | Mean | The errors, cut off at the threshold on both sides | Some targets are extreme |
| `RegressionLoss.Absolute` | Median | Only the sign of each error | You want to predict the median |

Write the residual as `r = target − prediction`. With squared loss, the training cost is `r² / 2`.
Huber loss uses the same cost up to an absolute residual of `t`, then grows linearly as `t × (|r| − t / 2)`.
For example, with `t = 2` and `r = 5`, a tree learns from a clipped residual of 2 and the loss is 8.
With absolute loss, each leaf uses the median residual of its sampled rows. The penalties affect which
rows fall into the leaf. The learning rate scales the final correction for all three losses.

`RegressionLoss.GetHuberThreshold(targets)` suggests 1.345 × 1.4826 × the median distance of the targets
from their median. If the median distance is zero, it uses 1.345 × the mean distance from the median and sets
`UsesMeanDeviation` to true. For targets 2, 2 and 5 the distances are 0, 0 and 3, giving a cutoff of 1.345.
Use varying training targets only. In cross-validation, estimate the cutoff within each training set.

### Stop early

Early stopping reserves some rows for scoring. The training rows determine the bins and the trees.
The held-out scores decide when to stop and how many trees to keep. When several rows belong to one person,
holding out whole people avoids testing on someone whose other visits helped train the trees.

Each of four people below has two visits. The grouped holdout keeps both visits of one person for scoring.
The training mean is 5. Each tree halves the remaining errors, so the root mean squared error falls from
5 at round zero to 0.3125 at round four.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

var features = Tensor.Create<double>([1, 4, 1, 4, 1, 4, 1, 4], [8, 1]);
double[] targets = [0, 10, 0, 10, 0, 10, 0, 10];
int[] person = [1, 1, 2, 2, 3, 3, 4, 4];
var stopping = TreeRegressors.BoostedTrees(trees: 4, learningRate: 0.5)
    .StopEarly(Splits.GroupHoldout(0.25, person), patience: 2);
var stopped = stopping.Fit(features, targets, new FitOptions { Seed = 42 });
var scores = stopped.EarlyStopping!.Scores[0];
var best = scores[stopped.TreeCount]; // 0.3125
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let features =
    Tensor.Create([| 1.; 4.; 1.; 4.; 1.; 4.; 1.; 4. |], ReadOnlySpan<nativeint>([| 8n; 1n |]))
let targets = [| 0.; 10.; 0.; 10.; 0.; 10.; 0.; 10. |]
let person = [| 1; 1; 2; 2; 3; 3; 4; 4 |]
let stopping =
    TreeRegressors
        .BoostedTrees(trees = 4, learningRate = 0.5)
        .StopEarly(Splits.GroupHoldout(0.25, person), patience = 2)

let stopped = stopping.Fit(features, targets, FitOptions(Seed = 42UL))
let scores = (nonNull stopped.EarlyStopping).Scores[0]
let best = scores[stopped.TreeCount] // 0.3125
```

- **Metrics.** The default is root mean squared error for squared loss, mean absolute error for absolute loss and mean
  Huber loss for Huber. For root mean squared error, square the residuals, average them and take the square root. Only
  the first score decides. To select the largest R², pass `scores: [ValidationScore.RSquared]` in C# or
  `scores = [| ValidationScore.RSquared |]` in F#. A custom `ValidationScore` specifies which direction wins.
  For weighted fits, use `ValidationScore.FromMetrics` to supply both the unweighted and weighted functions.
- **Report.** `EarlyStopping` lists the held-out rows and the scores for every round, starting at zero trees.
  The fewest trees win a tie. The model keeps zero trees if no round beats the starting value.
- **Judge the model on other rows.** The number of trees was chosen to suit the held-out rows, so their best score is a
  potentially optimistic estimate of performance on new data.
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
using System.Numerics.Tensors;
using System.Threading;
using System.Threading.Tasks;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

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

let model, last = (fit CancellationToken.None).GetAwaiter().GetResult()
```

Both examples queue the synchronous call. The F# console example waits for the result. In a user interface,
await the task and poll `progress.Read()` from a timer. Keep the borrowed inputs unchanged until the fit
ends. A command line program can also call `FitWithProgress` directly.

| `Phase` | What the snapshot means |
| --- | --- |
| `Waiting` | The fit has yet to start. |
| `Preparing` | The fit is checking inputs, preparing bins or computing the starting value and its scores. |
| `InitialPrediction` | No tree has finished. The starting prediction alone gives a held-out score of 2.5 here. |
| `TreeCompleted` | `CompletedTrees` includes every tree whose prediction updates and requested scores have finished. |

`TreeLimit` is the requested maximum. With early stopping, `Score` gives the latest value of the first metric.
`BestScore` and `BestTreeCount` give the best value and the first round that achieved it. Round zero can win.
`ScoreName` identifies that metric. After a successful fit, `RetainedTreeCount` gives the number of trees kept.
Without early stopping all five properties stay null. The monitor keeps only the latest snapshot. A slow reader can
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

With `rowShare: 0.8`, each tree learns from a random 80% of the training rows. With `columnShare: 0.8`, it can
split on a random 80% of the columns. Each count rounds to the nearest integer, with halves rounded up and a
minimum of one. Each tree draws its own samples without replacement. Its prediction updates every row, even
those outside the sample. The seed in `FitOptions` determines the samples for any number of workers.

### Weigh the rows

`FitWeighted` takes a finite, nonnegative weight per row. A weight of 2 contributes twice as much as a weight
of 1 to a sum. A weight of 0 leaves the row out of training. Among rows with positive weight, a larger weight
does not give a row a higher chance of being sampled or more influence on numeric bin boundaries. It can affect
which category codes the model keeps separate. Only boosted plans accept weights.

`minRowsPerLeaf` measures total weight in a weighted fit, including any multiplier for positive labels. If the sampled
total is less than twice this minimum, the tree cannot split. For instance, a total weight of 1 rules out a split with
the default minimum of 1. Dividing each weight by the mean weight makes the total equal the row count. Changing this
scale also changes the influence of fixed penalties.

### Train on tens of millions of rows

A feature matrix needs eight bytes per value, so 33.5 million rows and 48 columns take 12.9 GB before a fit starts. A
`BinnedTable` keeps one byte per value, which makes 1.6 GB. Add one column at a time, each with its own type. After each
call you can release the column and load the next, so the whole matrix never has to exist. The table can hold more
values than one .NET array.

Here the site decides the target. The code -1 marks a missing site, and `NaN` a missing age.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

float[] ages = [1, 2, 3, 4, 5, float.NaN];
sbyte[] sites = [0, 1, 0, 1, 0, -1];
double[] y = [0, 10, 0, 10, 0, 10];
var builder = new BinnedTableBuilder(rowCount: 6);
builder.AddNumbers<float>(ages);
builder.AddCategories<sbyte>(sites);
var table = builder.Build();

var categories = new CategoryColumns([1], minRows: 1, shrinkage: 0);
var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories);
var plan = TreeRegressors.BoostedTrees(trees: 1, learningRate: 1, tree: tree);
var model = plan.FitTable(table, y);
var predictions = model.Predict(Tensor.Create<double>([9, 0, 9, 1], [2, 2])); // 0, 10

var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
var validation = plan.CrossValidateTable(scores, table, y, Splits.KFold(3));
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let ages = [| 1f; 2f; 3f; 4f; 5f; nanf |]
let sites = [| 0y; 1y; 0y; 1y; 0y; -1y |]
let y = [| 0.; 10.; 0.; 10.; 0.; 10. |]
let builder = BinnedTableBuilder(rowCount = 6)
builder.AddNumbers(ReadOnlySpan ages)
builder.AddCategories(ReadOnlySpan sites)
let table = builder.Build()

let categories = CategoryColumns([ 1 ], minRows = 1, shrinkage = 0.)
let tree = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories)
let plan = TreeRegressors.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
let model = plan.FitTable(table, y)
let rows = Tensor.Create([| 9.; 0.; 9.; 1. |], ReadOnlySpan<nativeint>([| 2n; 2n |]))
let predictions = model.Predict rows // 0, 10

let scores = ValidationScores(ValidationScore.RootMeanSquaredError)
let validation = plan.CrossValidateTable(scores, table, y, Splits.KFold 3)
```

Mark the same columns in the plan's `CategoryColumns` as you add with `AddCategories`. `FitTable` and
`CrossValidateTable` work for regression and classification, with a fixed number of trees or with `StopEarly`. Both
take weights, a seed, a worker limit and a cancellation token. `FitTable` also takes a `BoostingProgress`.

For the same values and seed, `FitTable` gives the same model as `Fit`, bit for bit. There are two exceptions, because a
table counts every row once when it chooses its bins. Weights do not affect which 254 categories it keeps in a longer
list, and rows of weight 0 or rows held out for early stopping still affect the bins.

#### Share one table between folds

Every fold of `CrossValidateTable` reads the same table and selects its rows by number. What does a fold then learn
about the rows that it holds out?

- The cuts between bins come from the numbers in all the rows. The held-out values of a feature can therefore move the
  place of a threshold, but the held-out targets cannot.
- Each fold lists the categories of its own training rows, as with a matrix. A category that only held-out rows have
  counts as new.
- A column with more than 254 categories is different, because some of them share a bin. All the rows then decide which
  254 to keep, and each fold lists the categories of the whole table. None of them counts as new, even one that only
  held-out rows have.

Early stopping treats its held-out rows in the same way.

To learn the bins from the training rows alone, pass a matrix to `Validation.CrossValidate`, or build one table for
each fold.

#### Plan the memory

The table takes one byte per row and column. A fit adds the working memory below for each training row. Add the eight
bytes per row of your own targets, and as much again for weights.

| Fit | Bytes per training row |
| --- | ---: |
| Squared or Huber loss | 40 |
| Squared or Huber loss, weighted | 56 |
| Classification | 72 |
| Classification, weighted | 96 |
| Classification with a `positiveWeight` other than 1 | 104 |

- The absolute loss adds up to 40 bytes, mostly for the copies that find the median of all the targets and of each leaf.
- Early stopping, and each fold, adds 16 bytes to list the training rows and copy their targets, or up to 24 with weights.
  Weights that include 0 also add up to 24, because the fit then selects the other rows.
- The trees take at most about 200 bytes per leaf, so 1,000 trees of 31 leaves need about 6 MB.

So classification with 33.5 million rows and 48 columns needs 1.6 GB for the table, 2.4 GB for the fit and 0.3 GB for
the targets, or 4.3 GB in total. In [one run](../../benchmarks/Large-trees.md) the process reached 4.9 GB, which includes
the columns that it made and memory that .NET had yet to collect.

**Held-out rows.** Early stopping and folds also keep the number, target and prediction of each row that they hold out.
Add these bytes to those of the training rows.

| Held-out rows | Bytes per held-out row |
| --- | ---: |
| Squared, Huber or absolute loss | 20 |
| Squared, Huber or absolute loss, weighted | 36 |
| Classification | 36 |
| Classification, weighted | 52 |

A score that sorts the rows, such as the area under the ROC curve, adds up to 18 bytes. For example,
`Splits.Holdout(0.9)` on one million rows leaves 100,000 to train on. Regression without weights then needs 56 bytes
for each of those and 20 for each of the other 900,000, or 23.6 MB. `Splits.Holdout` itself needs up to 20 bytes per
row to divide the rows, but releases them before the fit needs its own memory, so they do not add to the total.

**Folds.** The whole run of `CrossValidateTable` keeps 12 bytes per row for the predictions and the fold numbers. Folds
that run at the same time each need their own working memory. At most `MaxDegreeOfParallelism` folds run together, so a
lower limit needs less memory. If there are more workers than folds, each fold uses several. Early stopping inside a fold
adds up to 24 bytes for each row of the data.

**Categories.** The builder holds four more bytes per row from the first column of categories until `Build`. A column
also keeps nine bytes for each distinct code. This matters only for a column with very many codes, such as one for each
person. One million rows with a different code each need 10 MB in the table, rather than 1 MB. While `AddCategories` runs,
it needs up to 37 bytes per distinct code and four per row.

### See which columns matter

For each column, `SplitCounts` counts splits and `TotalGains` sums their gains in the trees the model kept. A gain
measures improvement in the split criterion before applying the learning rate. For Huber loss this calculation uses
clipped residuals. For classification it uses a local approximation to log loss.

Both measures describe how the model used a column. A column with many distinct values offers more cuts and
can win by chance. If two identical columns are always available, the first can get all the credit because it
wins ties. Neither measure establishes cause and effect.

### Save a model

[Run the SavedTrees sample](../../samples/SavedTrees/README.md) to exchange a model between C# and F#.

For a boosted regression model, `Save` writes a file for prediction and `BoostedTreesRegressionModel.Load` reads it. A
[classifier](#save-a-classifier) has its own `Load`. The loaded model gives the same predictions. The file omits the
training rows but stores numbers derived from them.

- **Cuts.** Each comes from the training values of a column. It lies halfway between two of them, equals one, or is the
  next double below one. A split that only separates missing values stores the largest double.
- **Leaf values.** A leaf with few rows can reveal their targets.
- **Starting value.** It is the mean or median of the training targets, taking row weights into account.
- **Categories.** The file lists every code in the training rows of a marked column, including the pooled ones. After a
  fit to a `BinnedTable`, a column with more than 254 codes lists those of every row in the table, also held-out rows.

The file has the codes of the categories, not their names. If you used `CategoryCodes.Encode`, keep the ordered set
with the file. Another order would give other predictions without an error. A model with a marked column needs [version
2](../../../docs/saved-files.md#columns-of-categories) of the format. An older build of the library refuses it with
`UnknownVersion`. It can still read a file of a model without one.

The [training data](../../../docs/saved-files.md#training-data) field and `TrainingData` report `derived` when the model
has trees. If early stopping kept no trees, they report `none`, but the file still holds the starting value. Protect
the file as you would the training data. It leaves out the early stopping report.

## Predict a yes-or-no outcome

`TreeClassifiers.BoostedTrees` estimates the probability of the positive label, such as whether a customer
renews a subscription. Choose the output that answers your question.

- **Raw score.** `PredictLogOdds` gives the natural logarithm of the odds, `f = ln(p / (1 − p))`. A score of
  zero means the labels are equally likely.
- **Probability.** `PredictProbabilities` converts the score to `p = 1 / (1 + exp(−f))`.
- **Label.** By default `PredictLabels` returns 1 for a probability of at least 0.5 and 0 otherwise. A
  [`LabelRule`](../Axiotypic.MachineLearning/README.md#predict-one-of-two-labels) sets the labels, threshold and tie
  rule.

The model starts at the log odds of the weighted share of positives. Both labels need positive training weight.
Each tree tries to lower log loss. For one row this loss is the negative natural logarithm of the probability
assigned to the observed label. A confident wrong prediction incurs a large loss.

Here half of the rows are positive, so the log odds start at 0. One tree with a learning rate of 1 moves them by 2 in
each direction.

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

The classifier also takes missing values, samples of rows and columns, and row weights, as in regression. You can
[save it](#save-a-classifier). To see what each input adds to the log odds,
[explain it with TreeSHAP](#explain-a-classifier).

### Check the defaults on a small data set

**The defaults can do worse than ignoring the features.** They allow 31 leaves per tree and a leaf with one row. With
few rows, the trees then follow noise and give probabilities too close to 0 or 1. Log loss punishes that heavily.

This table gives the mean log loss on test rows from a
[trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1510). Lower is better. The simulated data have 5% positive
rows. The other data are [UCI Bank Marketing](https://archive.ics.uci.edu/dataset/222/bank+marketing), with 11.7%.

| Model | Simulated, 1,000 rows | Simulated, 10,000 rows | Bank, 1,000 rows | Bank, 10,000 rows |
| --- | ---: | ---: | ---: | ---: |
| The training share for every row | 0.200 | 0.201 | 0.357 | 0.357 |
| `BoostedTrees()` with the defaults | 0.409 | 0.180 | 0.453 | 0.296 |
| Settings chosen by log loss | 0.176 | 0.159 | 0.313 | 0.288 |

So compare a few settings by log loss, and put `Classifiers.PositiveShare()` in the list. It ignores the features. If it
wins, do not use any of these trees. Here most of the last 20 of 60 rows are positive, but one label in six goes against
the pattern.

```csharp
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);
var x = Column([.. Enumerable.Range(1, 60).Select(i => (double)i)]);
double[] labels = [.. Enumerable.Range(1, 60).Select(i => (i > 40) != (i % 6 == 0) ? 1.0 : 0.0)];

var small = TreeRegressors.RegressionTree(maxLeaves: 2, minRowsPerLeaf: 5);
IBinaryClassifier<IBinaryClassificationModel>[] plans =
    [Classifiers.PositiveShare(), TreeClassifiers.BoostedTrees(), TreeClassifiers.BoostedTrees(trees: 20, tree: small)];
var logLoss = new ValidationScores(ValidationScore.LogLoss);
var folds = Splits.StratifiedKFold(5, labels);
var options = new FitOptions { Seed = 1 };
var search = Validation.SelectBest(logLoss, plans, x, labels, folds, options);
var losses = search.Scores.Select(score => score.PooledScore); // 0.659, 2.551, 0.515
var best = search.BestIndex;                                   // 2, the small trees
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let column (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint values.Length; 1n |]))

let x = column [| 1. .. 60. |]
let labels = [| for i in 1..60 -> if (i > 40) <> (i % 6 = 0) then 1. else 0. |]

let asPlan<'Model when 'Model: not struct and 'Model :> IBinaryClassificationModel> (plan: IBinaryClassifier<'Model>) =
    plan :?> IBinaryClassifier<IBinaryClassificationModel>

let small = TreeRegressors.RegressionTree(maxLeaves = 2, minRowsPerLeaf = 5)
let plans =
    [ asPlan (Classifiers.PositiveShare())
      asPlan (TreeClassifiers.BoostedTrees())
      asPlan (TreeClassifiers.BoostedTrees(trees = 20, tree = small)) ]

let logLoss = ValidationScores(ValidationScore.LogLoss)
let folds = Splits.StratifiedKFold(5, labels)
let options = FitOptions(Seed = 1UL)
let search = Validation.SelectBest(logLoss, plans, x, labels, folds, options)
let losses = [ for score in search.Scores -> score.PooledScore ] // 0.659, 2.551, 0.515
let best = search.BestIndex                                      // 2, the small trees
```

### Fit a single tree to labels

A regression tree on labels 0 and 1 is already a classification tree. Each leaf predicts its share of positive rows, and
the cuts are those of the usual Gini criterion. A pure leaf then gives a probability of exactly 0 or 1. The log loss is
infinite if such a leaf is wrong once.

To avoid that, fit one boosted regression tree with a learning rate of 1 and set `l2Penalty` to a positive number m. A
leaf with k positives in n rows then predicts (k + m × p) / (n + m), where p is the share of positives in the training
rows. It is as if each leaf had m more rows with the overall share. Here p is 0.5 and m is 1, so the right leaf predicts
(2 + 0.5) / (2 + 1).

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
double[] labels = [0, 0, 1, 1];
var shares = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, labels).Predict(x); // 0, 0, 1, 1
var tree = TreeRegressors.RegressionTree(maxLeaves: 2, l2Penalty: 1);
var plan = TreeRegressors.BoostedTrees(trees: 1, learningRate: 1, tree: tree);
var smoothed = plan.Fit(x, labels).Predict(x); // 0.167, 0.167, 0.833, 0.833
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let labels = [| 0.; 0.; 1.; 1. |]
let shares = TreeRegressors.RegressionTree(maxLeaves = 2).Fit(x, labels).Predict x // 0, 0, 1, 1
let tree = TreeRegressors.RegressionTree(maxLeaves = 2, l2Penalty = 1.)
let plan = TreeRegressors.BoostedTrees(trees = 1, learningRate = 1., tree = tree)
let smoothed = plan.Fit(x, labels).Predict x // 0.167, 0.167, 0.833, 0.833
```

- **Use labels 0 and 1.** Labels such as 1 and 2 also fit without an error, but the predictions are then not
  probabilities.
- **Boost once, with a rate of 1.** The same penalty on `RegressionTree` alone moves each share toward 0 and not toward
  p.
- **Row weights** work with the boosted plan. `RegressionTree` alone does not accept them.
- **`TreeClassifiers.BoostedTrees` with one tree is different.** It does not predict shares. On these rows it gives
  0.119 and 0.881, as in the [first example](#predict-a-yes-or-no-outcome).

### Limit the trees for a rare outcome

For a numeric split, a leaf moves the log odds by the learning rate times `S / (C + l2Penalty)`. For each row, let `p`
be its current estimated probability and `y` be 1 for a positive label and 0 otherwise. Add up `y − p` to get S, the
excess of observed over expected positives. Add up `p × (1 − p)` to get C, the curvature of log loss. Weights multiply
each row's contribution to both sums. An L1 penalty reduces the magnitude of S by `l1Penalty`, down to zero.

In the example above, the right leaf contains two positives, each with `p = 0.5` before the tree. This gives
`S = 1` and `C = 0.5`. With no penalties and a learning rate of 1, the change is `1 / 0.5 = 2`.

Now suppose `p = 0.001` for each of 20 rows in a leaf and only one is positive. Then S is 0.98 and C is 0.01998. At the
same learning rate the change is about 49. With `l2Penalty: 1` it drops to about 0.96. Compare penalties and larger
values of `minRowsPerLeaf` by cross-validation. A split needs C of at least 0.001 on each side.

### Stop a classifier early

`StopEarly` can watch average precision, log loss or both. Average precision rewards ranking positives first.
Log loss also measures the quality of the probabilities. In this example the stratified holdout reserves one
row of each label. The first tree ranks the held-out positive first, giving average precision 1. The next two
trees improve log loss but cannot beat that ranking. Training ends after three trees and the model keeps one.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

var features = Tensor.Create<double>([1, 1, 1, 1, 4, 4, 4, 4], [8, 1]);
double[] labels = [0, 0, 0, 0, 1, 1, 1, 1];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
var stopping = TreeClassifiers.BoostedTrees(trees: 8, learningRate: 0.5, tree: tree)
    .StopEarly(Splits.StratifiedHoldout(0.25, labels), patience: 2,
        scores: [ValidationScore.AveragePrecision, ValidationScore.LogLoss]);
var stopped = stopping.Fit(features, labels, new FitOptions { Seed = 42 });
var reason = stopped.EarlyStopping!.EndedBy?.Name; // "AveragePrecision"
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let features =
    Tensor.Create([| 1.; 1.; 1.; 1.; 4.; 4.; 4.; 4. |], ReadOnlySpan<nativeint>([| 8n; 1n |]))
let labels = [| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
let stopping =
    TreeClassifiers
        .BoostedTrees(trees = 8, learningRate = 0.5, tree = tree)
        .StopEarly(
            Splits.StratifiedHoldout(0.25, labels),
            patience = 2,
            scores = [| ValidationScore.AveragePrecision; ValidationScore.LogLoss |]
        )

let stopped = stopping.Fit(features, labels, FitOptions(Seed = 42UL))
let ended = (nonNull stopped.EarlyStopping).EndedBy // average precision
```

- **What ends a fit.** By default, the fit stops when the first score has gone `patience` trees without improving.
  To let any score stop training, set `stopOnAnyScore` to true. The model then keeps the best round for the first
  score to run out of patience. List order breaks ties between scores.
- **Report.** `EndedBy` names the score that ended the fit. If the fit reaches the tree limit without meeting the
  stopping condition, `EndedBy` is null and the first score decides. `BestTreeCounts` gives each score's best round.
- **Weights.** Check `AcceptsWeights` before fitting with weights. Each score must accept weights, including scores
  used only for comparison.
- **Undefined scores.** Average precision needs a positive row among those held out. Without one the fit throws
  `InvalidOperationException`.
- **Cross-validation.** Use `Splits.Holdout` inside a `Validation` method. A holdout with labels, such as a stratified
  one, works only if you call `Fit` yourself. A random holdout can miss every positive row if there are few.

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
    scores: [ValidationScore.LogLoss, ValidationScore.AveragePrecision], stopOnAnyScore: true);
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
let stopping =
    plan.StopEarly(Splits.FromAssignments [| 0; -1; -1; 0 |], patience = 2, scores = scores, stopOnAnyScore = true)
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
- `last.BestTreeCount` is 3. `last.ScoreName` identifies the first score, log loss. Its latest value (`Score`) is also
  its best (`BestScore`). A tie keeps the earliest round, including the starting prediction at round zero.
- `last.RetainedTreeCount` and `model.TreeCount` are 1. Average precision stopped this fit. The model keeps
  the best round for `model.EarlyStopping.EndedBy`. If `EndedBy` is null, the first metric decides.

### Give positive rows more weight

`positiveWeight: 3` triples the training weight of every positive row. It affects the starting log odds, which
splits qualify and how far each leaf moves the score. The held-out scores use the original row weights.

Suppose one of 100 equally weighted rows is positive. The starting odds triple from `1 / 99` to `3 / 99`, giving a
starting probability of `3 / 102`, about 0.029. Subtracting `ln(3)` from the starting score undoes that shift. It cannot
undo changes in the trees themselves. Check probabilities on independent rows representative of the population. Among
rows assigned a probability near 0.1, about one in ten should be positive.

### Correct the probabilities

**Try without `positiveWeight` first.** In the [trial](https://github.com/axiotypic/axiotypic-dotnet/issues/1510) above,
trees chosen by log loss had better probabilities than weighted trees with a correction. They ranked the rows about as
well. Subtracting `ln(positiveWeight)` from every score was not enough with 1,000 rows.

If weighted trees do rank your rows better, correct their probabilities. Let s be the log odds from the trees. Fit a
logistic regression of the label on s, which replaces s with a + b × s. Learn a and b from held-out predictions, where a
model that did not train on a row predicts it. `Validation.SelectBest` keeps these predictions, also for a list with one
plan.

This example continues the [comparison above](#check-the-defaults-on-a-small-data-set). Tripling the positive rows moves
the mean probability to 0.552, but only 0.367 of the rows are positive. The correction brings the mean back to 0.367.

```csharp
static double LogOdds(double p)
{
    p = Math.Clamp(p, 1e-12, 1 - 1e-12); // The log odds of exactly 0 or 1 are infinite
    return Math.Log(p / (1 - p));
}

var weighted = TreeClassifiers.BoostedTrees(trees: 20, positiveWeight: 3, tree: small);
var heldOut = Validation.SelectBest(logLoss, [weighted], x, labels, folds, options);
var correction = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(penalty: 1e-6))
    .Fit(Column([.. heldOut.Predictions.Select(LogOdds)]), labels);
var slope = correction.Model.Slopes[0]; // 1.173, and it must be positive

var rows = Column([5, 55]);
var before = heldOut.Model.PredictProbabilities(rows);                                    // 0.266, 0.880
var after = correction.PredictProbabilities(Column(heldOut.Model.PredictLogOdds(rows))); // 0.127, 0.717
```

```fsharp
let logOdds probability =
    let p = Math.Clamp(probability, 1e-12, 1. - 1e-12) // The log odds of exactly 0 or 1 are infinite
    log (p / (1. - p))

let weighted = TreeClassifiers.BoostedTrees(trees = 20, positiveWeight = 3., tree = small)
let heldOut = Validation.SelectBest(logLoss, [ asPlan weighted ], x, labels, folds, options)

let correction =
    Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(penalty = 1e-6))
        .Fit(column [| for p in heldOut.Predictions -> logOdds p |], labels)

let slope = correction.Model.Slopes[0] // 1.173, and it must be positive

let rows = column [| 5.; 55. |]
let before = heldOut.Model.PredictProbabilities rows                                    // 0.266, 0.880
let after = correction.PredictProbabilities(column (heldOut.Model.PredictLogOdds rows)) // 0.127, 0.717
```

- **Never fit the correction to predictions for the training rows.** The trees have seen those labels, so the correction
  would trust them too much.
- **Check the slope.** A negative slope reverses the ranking. In the trial this happened only with 300 rows.
- **Keep `Standardize`.** Without it, the small penalty changed some probabilities by up to 0.012 in the trial.
- **Keep groups together.** If several rows belong to one person, use folds that keep them on the same side.
- **Score the result on other rows.** The held-out predictions were used to fit the correction, so they no longer give a
  fair score.

### Save a classifier

`Save` writes the trees together with the labels, the threshold and the tie rule. `BoostedTreesClassificationModel.Load`
reads them. Here the label 2 means that a customer renews, and 7 that they leave. The loaded model returns the same two
labels.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
var renews = new LabelRule(positiveLabel: 2, negativeLabel: 7);
var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
var model = TreeClassifiers.BoostedTrees(trees: 1, learningRate: 1, labelRule: renews, tree: tree).Fit(x, [7, 7, 2, 2]);
using (var output = File.Create("renewals.trees"))
{
    model.Save(output);
}

using var input = File.OpenRead("renewals.trees");
var loaded = BoostedTreesClassificationModel.Load(input);
var scores = loaded.PredictLogOdds(x); // -2, -2, 2, 2
var labels = loaded.PredictLabels(x);  // 7, 7, 2, 2
```

```fsharp
open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Trees

let x = Tensor.Create([| 1.; 2.; 3.; 4. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
let renews = LabelRule(positiveLabel = 2., negativeLabel = 7.)
let tree = TreeRegressors.RegressionTree(maxLeaves = 2)

let plan = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., labelRule = renews, tree = tree)
let model = plan.Fit(x, [| 7.; 7.; 2.; 2. |])

using (File.Create "renewals.trees") model.Save

let loaded = using (File.OpenRead "renewals.trees") BoostedTreesClassificationModel.Load
let scores = loaded.PredictLogOdds x // -2, -2, 2, 2
let labels = loaded.PredictLabels x  // 7, 7, 2, 2
```

- **Privacy and categories.** The advice for [a regression model](#save-a-model) applies. A leaf with few rows can reveal
  their labels. Keep the names of the categories with the file.
- **A chosen threshold.** After `Validation.SelectThreshold`, call `Save` on the selection. The file then has the chosen
  rule. `ProbabilityModel.Save` keeps the rule of the plan.
- **Version.** A classifier needs [version 3](../../../docs/saved-files.md#boosted-trees-for-two-labels) of the format.
  An older build of the library refuses it with `UnknownVersion`.
- **What cannot be saved.** A pipeline that ends in boosted trees has no saved form, and neither does a model for
  [several classes](#predict-several-classes).

### Predict several classes

These trees know only two labels. For more classes, `Classifiers.OneVersusRest` fits them
[once for each class][one-versus-rest] and combines the probabilities.

Here the outcome is "low" for the rows 1 to 20, "middle" up to 40 and "high" up to 60. Every sixth row goes against this
pattern and has the next class instead. A single slope cannot single out the middle, but a tree can split twice.

```csharp
using Axiotypic.MachineLearning;

string[] names = ["low", "middle", "high"];
var bands = new ClassLabels(names);
var position = Tensor.Create(Enumerable.Range(1, 60).Select(i => (double)i).ToArray(), [60, 1]);
string[] observed = Enumerable.Range(1, 60).Select(i => names[((i - 1) / 20 + (i % 6 == 0 ? 1 : 0)) % 3]).ToArray();

var threeLeaves = TreeRegressors.RegressionTree(maxLeaves: 3, minRowsPerLeaf: 5);
var bandPlan = Classifiers.OneVersusRest(bands, TreeClassifiers.BoostedTrees(trees: 20, tree: threeLeaves));
var bandModel = bandPlan.Fit(position, observed);
var places = Tensor.Create<double>([10, 30], [2, 1]);
var bandChances = bandModel.PredictProbabilities(places); // 0.775, 0.181, 0.044 and 0.065, 0.748, 0.187
string[] likeliest = bandModel.PredictLabels(places);     // "low" and "middle"

var measures = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);
var check = Validation.CrossValidate(measures, bandPlan, position, observed, Splits.StratifiedKFold(5, observed),
    new FitOptions { Seed = 1 });
double heldOutLoss = check.PooledScore;                      // 0.635
double heldOutAccuracy = check.Metrics[1].PooledScore.Value; // 0.8
```

```fsharp
open Axiotypic.MachineLearning

let names = [| "low"; "middle"; "high" |]
let bands = ClassLabels names
let position = Tensor.Create([| 1. .. 60. |], ReadOnlySpan<nativeint>([| 60n; 1n |]))
let observed = [| for i in 1..60 -> names[((i - 1) / 20 + (if i % 6 = 0 then 1 else 0)) % 3] |]

let threeLeaves = TreeRegressors.RegressionTree(maxLeaves = 3, minRowsPerLeaf = 5)
let bandPlan = Classifiers.OneVersusRest(bands, TreeClassifiers.BoostedTrees(trees = 20, tree = threeLeaves))
let bandModel = bandPlan.Fit(position, observed)
let places = Tensor.Create([| 10.; 30. |], ReadOnlySpan<nativeint>([| 2n; 1n |]))
let bandChances = bandModel.PredictProbabilities places // 0.775, 0.181, 0.044 and 0.065, 0.748, 0.187
let likeliest = bandModel.PredictLabels places          // "low" and "middle"

let measures = ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy)
let check =
    Validation.CrossValidate(
        measures, bandPlan, position, observed, Splits.StratifiedKFold(5, observed), FitOptions(Seed = 1UL))
let heldOutLoss = check.PooledScore                      // 0.635
let heldOutAccuracy = check.Metrics[1].PooledScore.Value // 0.8
```

On the same folds, logistic regression for several classes has a loss of 0.844 and an accuracy of 0.75. The share of
each class has 1.100 and 0.35. This data set was made to suit trees, so the comparison says nothing about your data.

Missing features, samples of rows and columns, and row weights work as for two labels. A plan that stops early works too.
The model of each class then chooses its own number of trees.

[one-versus-rest]: ../Axiotypic.MachineLearning/README.md#use-a-classifier-for-two-labels

## Explain a prediction with TreeSHAP

[Run the TreeShap sample](../../samples/TreeShap/README.md) to check both contributions against the reference mean.

Why does the two-tree model(#boost-many-trees) predict 8.75 for the last row? It predicts 5 on average over
the four rows in `x`. Its only input explains the difference of +3.75. For the first row that same input contributes
-3.75. Continue the [two-tree regression example](#boost-many-trees) with its `model` and `x`.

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

Choose reference rows that describe the population you want to compare with. Each has equal weight.
Imagine starting from one reference row and replacing its values with the query's values one column at a
time. Credit each column with the change in prediction when it enters. TreeSHAP computes the average credit
over all column orders and all reference rows without listing every order.

Repeated tests of a column always use the same value in a given combination. A numeric value equal to a cut goes left. A
missing value follows the learned direction, and so does a category that is new to the model. Mixing columns can create
combinations rarely seen together, so interpret the contributions as an explanation of the model's prediction. They do
not measure causal effects.

`TreeShap.Exact` accepts a `RegressionTreeModel` or `BoostedTreesRegressionModel`, including a loaded ensemble.
It returns a `ShapResult` with method `ShapMethod.Tree` and one signed change per column in prediction units.
Add the changes to `BaseValue` to recover `Predictions[row]` up to rounding. The boosting start enters the
prediction and the reference mean once. It cancels in the changes. You can use the result with
[`ShapPlot.FromDense`](../Axiotypic.MachineLearning.Explainability.Plot/README.md#read-the-numbers).

Large leaf values that cancel do not hide a small contribution, whichever input splits first. With three or more
inputs, the average uses weights such as 1/3, which a `double` cannot hold exactly. This can leave an error of up to
about 1e-16 times the largest leaf in each tree.

### Choose a method and a budget

- Use [`Shap.Exact`](../Axiotypic.MachineLearning.Explainability/README.md) for a few inputs. With just one, the
  difference between the prediction and the reference mean is the entire answer.
- Try `TreeShap.Exact` for repeated explanations when enumerating all subsets costs too much. It walks the
  trees for each query and reference pair. More reference rows mean more walks. See the
  [time, memory and accuracy measurements](../../benchmarks/TreeShap.md).
- Use the general methods for a fitted pipeline or to treat a group of columns as one input.
  `Shap.Permutation` estimates changes from a fixed number of paired orders when exact work exceeds your budget.

`EvaluationCount` counts each reference and query row once. `BatchCount` is zero because TreeSHAP reads the
nodes directly. `NodeVisits` counts every split and leaf read for those predictions and for the paired walks.
In this example there are six evaluations and 64 node visits.

`TreeShapLimits` defaults to ten million evaluations, one hundred million node visits and 64 MiB of array data. The byte
limit covers results, sums, source choices, the lookup for categories and the traversal stack. It excludes array
headers, the borrowed matrices and the fitted model. A request that exceeds a limit throws `NotSupportedException`. A
cancellation token can stop the work within a long walk. Neither case returns a partial explanation.

### Explain a classifier

`TreeShap.ExactBinary` divides the log odds of the positive label in the same way. Here sites a and c had a positive
outcome and site b did not. The column holds [categories](#split-on-categories), and one tree separates b from the
others.

```csharp
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Trees;

var names = CategorySet.CreateOrdered("a", "b", "c");
var sites = Tensor.Create<double>(CategoryCodes.Encode<string>(["a", "b", "c"], names), [3, 1]);
var categories = new CategoryColumns([0], minRows: 1, shrinkage: 0); // no limits, for three rows
var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories);
var model = TreeClassifiers.BoostedTrees(trees: 1, learningRate: 1, tree: tree).Fit(sites, [1, 0, 1]);

var result = TreeShap.ExactBinary(model, sites, sites, ShapOutput.LogOdds);
var start = result.BaseValue;   // 0.693, which is ln(2)
var a = result.GetValues(0)[0]; // 1.5
var b = result.GetValues(1)[0]; // -3
var multiplier = Math.Exp(b);   // 0.050
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.MachineLearning.Explainability
open Axiotypic.MachineLearning.Trees

let names = CategorySet.CreateOrdered(ReadOnlySpan [| "a"; "b"; "c" |])
let codes = CategoryCodes.Encode(ReadOnlySpan [| "a"; "b"; "c" |], names)
let sites = Tensor.Create(codes, ReadOnlySpan<nativeint>([| 3n; 1n |]))
let categories = CategoryColumns([| 0 |], minRows = 1, shrinkage = 0.) // no limits, for three rows
let tree = TreeRegressors.RegressionTree(maxLeaves = 2, categories = categories)
let model = TreeClassifiers.BoostedTrees(trees = 1, learningRate = 1., tree = tree).Fit(sites, [| 1.; 0.; 1. |])

let result = TreeShap.ExactBinary(model, sites, sites, ShapOutput.LogOdds)
let start = result.BaseValue   // 0.693, which is ln(2)
let a = result.GetValues(0)[0] // 1.5
let b = result.GetValues(1)[0] // -3
let multiplier = exp b         // 0.050
```

The base value is the mean of the log odds over the reference rows. Here it corresponds to odds of 2 to 1. Site b
multiplies the odds by 0.05, so they fall to about 1 to 10. Add the contribution to `BaseValue` to recover
`PredictLogOdds`, up to rounding.

- **Which label.** `PositiveLabel` names the label that the numbers describe, for every row. If a `LabelRule` makes the
  other label positive, the signs change for the three sites in this example. A missing or new category can keep its
  sign, because the new fit can send it down the other branch. The threshold has no effect.
- **Which trees.** After early stopping, only the trees that the model kept count. The starting log odds are part of
  `BaseValue`.
- **Which scale.** The contributions add up as log odds and not as probabilities, so the call requires
  `ShapOutput.LogOdds`. To explain a probability, use
  [`Shap.ExactBinary`](../Axiotypic.MachineLearning.Explainability/README.md) or `Shap.PermutationBinary`.

Changing the numbers that stand for the categories does not change the contributions, provided that you fit the model
with the same numbers.

## See how pairs of inputs act together

A SHAP value gives one number for each input. It cannot show whether the effect of one input depends on another.
`TreeShap.Interactions` divides the same values among pairs of inputs. It takes the models that `TreeShap.Exact` takes,
with or without categories, but not a classifier.

Suppose a model returns 1 if inputs 0 and 1 are both 1, and otherwise 0. Compare a row where both are 1 with a
reference row where both are 0. Each input has a SHAP value of 0.5, but neither changes the prediction alone.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

var x = Tensor.Create<double>([0, 0, 0, 1, 1, 0, 1, 1], [4, 2]);
var model = TreeRegressors.RegressionTree().Fit(x, [0, 0, 0, 1]);
var reference = Tensor.Create<double>([0, 0], [1, 2]);
var rows = Tensor.Create<double>([1, 1], [1, 2]);

var result = TreeShap.Interactions(model, reference, rows);
var alone = result.GetValues(0, 0)[0];       // 0
var together = result.GetValues(0, 0)[1];    // 0.5
var largest = result.RankPairs()[0];         // inputs 0 and 1, with a mean absolute interaction of 1
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

let matrix rows columns (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint rows; nativeint columns |]))

let x = matrix 4 2 [| 0.; 0.; 0.; 1.; 1.; 0.; 1.; 1. |]
let model = TreeRegressors.RegressionTree().Fit(x, [| 0.; 0.; 0.; 1. |])
let reference = matrix 1 2 [| 0.; 0. |]
let rows = matrix 1 2 [| 1.; 1. |]

let result = TreeShap.Interactions(model, reference, rows)
let alone = result.GetValues(0, 0)[0]       // 0
let together = result.GetValues(0, 0)[1]    // 0.5
let largest = result.RankPairs()[0]         // inputs 0 and 1, with a mean absolute interaction of 1
```

`GetValues(row, input)` reads one row of the table for an explained row. The whole table for this one is:

| | Input 0 | Input 1 | SHAP value |
| --- | ---: | ---: | ---: |
| Input 0 | 0 | 0.5 | 0.5 |
| Input 1 | 0.5 | 0 | 0.5 |

- **Pairs.** The two cells for a pair are equal, and each holds half of the interaction. Add them for the whole.
- **Rows.** Each row adds up to the value that `TreeShap.Exact` gives for that input.
- **Diagonal.** This is what remains of the SHAP value after the pairs. When three or more inputs act together, it can
  differ from the change that the input makes alone.
- **Total.** The whole table adds up to the prediction minus `BaseValue`.

`RankPairs` lists the pairs by the mean absolute size of their interaction over the explained rows, largest first.
Print the result to see the same ranking as a table. Use it to find pairs worth a closer look, then read the signs in
`Values`. A large interaction describes how the model combines two inputs. It does not show that either one causes the
outcome.

### Choose the inputs

The table grows with the square of the number of inputs. Pass `inputs: [3, 7]` in C# or `inputs = [| 3; 7 |]` in F# to
include only those columns, in that order. The cells for a pair stay the same whichever other inputs you choose.
Interactions with an input you leave out stay on the diagonal, so include an input to see its pairs.
`OtherContributions` holds the total of the SHAP values you left out. Add it to the table to recover the difference.

The same `TreeShapLimits` apply. The call checks the size of the tables before it allocates them. It reads the same
nodes as `TreeShap.Exact`. It also adds to one sum for each chosen input above a split where the two rows disagree.
`MaxNodeVisits` does not count these additions.

### Compare with Python

`TreeShap.Interactions` uses the definition behind `shap_interaction_values` in Python's `shap.TreeExplainer`. The
reference can differ. Without background data, `TreeExplainer` uses the fraction of training rows that took each
branch. This method always uses the rows you pass as the reference. In `shap` 0.54.1, `shap.explainers.Exact` with
`interactions=True` divides the difference by another rule, the Shapley-Taylor index, so its cells differ too.
