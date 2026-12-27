# Axiotypic.Learning.Trees

A regression tree predicts a number. It asks a series of questions about the features, such as "Is the value at most
2.5?" Each answer selects a branch. A leaf ends the questions and gives the prediction.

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
