# Axiotypic.MachineLearning.MLNet

Use this adapter to fit an Axiotypic regression model to an ML.NET table, or to use a fitted model in an ML.NET
pipeline. Regression predicts a number, such as a delivery time in minutes.

This [trial](../../../docs/machine-learning-execution.md#mlnet) is available from source only.
Run each example separately in a .NET 11 console project outside the checkout, with a project reference to
[Axiotypic.MachineLearning.MLNet.csproj](Axiotypic.MachineLearning.MLNet.csproj). The checkout applies extra
rules for file headers and imports to C# files inside it.

For a file-based C# app, put `App.cs` outside the checkout. Start it with `#:project` followed by a space and
the path to the adapter project. Run `dotnet run --file App.cs -p:PublishAot=false --` in that folder.
This uses a just-in-time (JIT) build. ML.NET generates code at runtime to read records in the last example.

## Choose how to read or score rows

An ML.NET `IDataView` describes a table. Its **schema** lists the columns and their types. A **cursor** visits
one row at a time and can request just the columns you need. The view can supply rows without knowing their
total count in advance.

| Goal | Use | What stays in memory |
| --- | --- | --- |
| Make a view from a matrix | `DataViews.FromMatrix` | A copy of the supplied data |
| Fit a model to a view | `plan.Fit(view)` | All training rows during the fit |
| Get predictions as doubles | `model.Predict(view)` | A batch of features and the full set of predictions |
| Read batches yourself | `DataViewBatchReader` | Reusable buffers for one batch |
| Add predictions to the view | `new ScoredDataView(view, model)` | The input view and model, scoring one row on demand |
| Round a label for an ML.NET evaluator | `view.WithSingleLabel()` | The input view, converting one label on demand |
| Check the slot names before scoring | `model.WithFeatureNames(train)` | The model and its feature names |

The adapter expects a fixed-length vector of `Single` or `Double` values in the feature column. Each position in the
vector is a **slot**. For a row such as `[3, 12]`, slot 0 could hold distance and slot 1 could hold the number of
parcels. A training row also needs one numeric target in a scalar `Single` or `Double` column. The default column names
are `Features` and `Label`. You can pass other names with `features` and `label`.

`Single` uses 32 bits (`float` in C# and `float32` in F#). `Double` uses 64 bits (`double` in either language).

Keep the same slot order and units for prediction. The adapter checks the vector length, but two slots that have
changed places keep that length. If your views name their slots,
[bind the model to the names](#check-the-order-of-named-features).

## Fit a line and check its predictions

Three deliveries of 1, 2 and 3 kilometers took 3, 5 and 7 minutes. Ordinary least squares chooses the line
that minimizes the sum of squared residuals. A residual is the observed time minus the predicted time.
Here the line `minutes = 1 + 2 × kilometers` goes through every training point. The intercept is one minute
and the slope adds two minutes per kilometer.

Test on two other deliveries. The matrix shape `[3, 1]` below means three observations and one feature.
The times go in a separate array. The name `"km"` describes slot 0 of `Features`.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.MLNet;
using Microsoft.ML;

var train = DataViews.FromMatrix(Tensor.Create<double>([1, 2, 3], [3, 1]), [3, 5, 7], ["km"]);
double[] actual = [5, 4];
var test = DataViews.FromMatrix(Tensor.Create<double>([1.5, 2.5], [2, 1]), actual, ["km"]);
var model = Regressors.OrdinaryLeastSquares().Fit(train);
var predictions = model.Predict(test); // About 4 and 6, in minutes

var ml = new MLContext(seed: 1);
var scored = new ScoredDataView(test, model).WithSingleLabel();
var metrics = ml.Regression.Evaluate(scored, labelColumnName: "SingleLabel");
var mae = metrics.MeanAbsoluteError;     // 1.5
var rmse = metrics.RootMeanSquaredError; // About 1.581

var doubleMae = Metrics.MeanAbsoluteError(actual, predictions);
var doubleRmse = Metrics.RootMeanSquaredError(actual, predictions);
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.MLNet
open Microsoft.ML

let column (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint values.Length; 1n |]))

let train = DataViews.FromMatrix(column [| 1.; 2.; 3. |], [| 3.; 5.; 7. |], [| "km" |])
let actual = [| 5.; 4. |]
let test = DataViews.FromMatrix(column [| 1.5; 2.5 |], actual, [| "km" |])
let model = Regressors.OrdinaryLeastSquares().Fit(train)
let predictions = model.Predict(test) // About 4 and 6, in minutes

let ml = MLContext(seed = 1)
let scored = ScoredDataView(test, model).WithSingleLabel()
let metrics = ml.Regression.Evaluate(scored, labelColumnName = "SingleLabel")
let mae = metrics.MeanAbsoluteError     // 1.5
let rmse = metrics.RootMeanSquaredError // About 1.581

let doubleMae = Metrics.MeanAbsoluteError(ReadOnlySpan actual, ReadOnlySpan predictions)
let doubleRmse = Metrics.RootMeanSquaredError(ReadOnlySpan actual, ReadOnlySpan predictions)
```

| Kilometers | Observed minutes | Predicted minutes | Residual |
| ---: | ---: | ---: | ---: |
| 1.5 | 5 | 4 | 1 |
| 2.5 | 4 | 6 | −2 |

The **mean absolute error** averages the absolute residuals, giving `(1 + 2) / 2 = 1.5` minutes.
The **root mean squared error** squares the errors, averages them and takes the square root. Here it is
`sqrt((1² + 2²) / 2)`, about 1.581 minutes. Squaring gives the larger error more influence. Even though the line fits
the training points exactly, it misses both new delivery times.

### Where precision changes

- **Training.** `FromMatrix` copies features and targets as doubles. A fit to that view uses the same numbers as a
  fit to the matrix and the array. The adapter can also fit to a `Single` label column from another view.
- **Scoring.** `Predict` needs only the features and returns doubles. `ScoredDataView` adds a `Single` column named
  `Score` and preserves the original columns, including the label type. Reading a score twice runs the model twice.
- **ML.NET evaluation.** `ml.Regression.Evaluate` and `ml.Regression.CrossValidate` require `Single` labels and
  scores. A `Double` label column causes `ArgumentOutOfRangeException` during evaluation. `WithSingleLabel` adds a
  rounded copy of the label in a column named `SingleLabel`. Give that name to ML.NET as `labelColumnName`. The
  original column stays, so a `RegressionStage` in cross-validation still trains on the doubles.
- **The size of the rounding.** `Single` holds about seven significant decimal digits. It has no value between
  16,777,216 and 16,777,218, so a target of 16,777,217 rounds to 16,777,216. If a model predicts 16,777,216 for that
  target, ML.NET reports an error of 0. The error is 1.
- **Double-precision evaluation.** The last two lines in each example use Axiotypic's `Metrics` with the original
  test targets and the predictions from `model.Predict(test)`. Keep them in the same row order. On these small
  numbers the two evaluations agree up to rounding.

If converting a finite label or score to `Single` would give infinity, the adapter throws `OverflowException`.
It converts both when a cursor reads them.

### Check the order of named features

A linear model multiplies each slot by the coefficient for its position. If a later view swaps distance and parcels,
the vector keeps its length and the predictions are wrong without an error. `WithFeatureNames` binds a model to the slot
names of its training view, and the adapter then compares the names before it reads a row.

Here a delivery takes one minute, plus two per kilometer and three per parcel.

```csharp
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.MLNet;

var train = DataViews.FromMatrix(
    Tensor.Create<double>([0, 0, 1, 0, 0, 1], [3, 2]), [1, 3, 4], ["km", "parcels"]);
var model = Regressors.OrdinaryLeastSquares().Fit(train);
var named = model.WithFeatureNames(train);

var query = DataViews.FromMatrix(Tensor.Create<double>([5, 2], [1, 2]), featureNames: ["km", "parcels"]);
var minutes = named.Predict(query)[0]; // About 17

var swapped = DataViews.FromMatrix(Tensor.Create<double>([2, 5], [1, 2]), featureNames: ["parcels", "km"]);
var wrong = model.Predict(swapped)[0]; // About 20, because this model uses positions alone
try
{
    named.Predict(swapped);
}
catch (System.ArgumentException error)
{
    System.Console.WriteLine(error.Message); // Slot 0 of column 'Features' is named 'parcels', but ...
}
```

```fsharp
open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.MLNet

let matrix (rows: int) (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint rows; 2n |]))

let train =
    DataViews.FromMatrix(matrix 3 [| 0.; 0.; 1.; 0.; 0.; 1. |], [| 1.; 3.; 4. |], [| "km"; "parcels" |])
let model = Regressors.OrdinaryLeastSquares().Fit(train)
let named = model.WithFeatureNames(train)

let query = DataViews.FromMatrix(matrix 1 [| 5.; 2. |], featureNames = [| "km"; "parcels" |])
let minutes = named.Predict(query)[0] // About 17

let swapped = DataViews.FromMatrix(matrix 1 [| 2.; 5. |], featureNames = [| "parcels"; "km" |])
let wrong = model.Predict(swapped)[0] // About 20, because this model uses positions alone
try
    named.Predict(swapped) |> ignore
with :? ArgumentException as error ->
    printfn "%s" error.Message // Slot 0 of column 'Features' is named 'parcels', but ...
```

| Names | A model bound to names | Any other model |
| --- | --- | --- |
| The same, in the same order | Scores the view | Uses the slots by position |
| Swapped or different | `ArgumentException` | Uses the slots by position |
| Missing from the view to score | `ArgumentException` | Uses the slots by position |
| Missing, empty or repeated in training | `WithFeatureNames` throws `ArgumentException` | Uses the slots by position |

The comparison is case-sensitive, and the adapter never reorders slots. If a view has no names, use the original model,
which `named.Model` also returns. A matrix has no names either, so `named.Predict(matrix)` uses positions. If you bind a
model again, the names must be the same and in the same order. Otherwise the call throws `ArgumentException`.

`Concatenate` in ML.NET names a slot after its scalar input column. Slots from a vector without names get an empty name,
so you cannot bind a model to them. To bind inside an ML.NET pipeline, pass `bindFeatureNames: true` to
`RegressionStage`. An Axiotypic pipeline file does not hold the names. Keep them with the file, and after a load
use `new NamedRegressionModel(model, names)`.

### Batches and missing values

`Fit` reads the view once and assembles a dense matrix before training. `Predict` reads up to 256 rows at a
time by default. Set `batchRows` to change that limit. For both calls, the adapter checks for cancellation
before advancing the cursor. A slow row can delay cancellation.

Use `DataViewBatchReader` if you want to consume each batch and discard it. Pass the label column name to read
targets as well as features. After each successful `Read()`, `Features` has shape `[RowCount, FeatureCount]`.
Copy anything you need to keep before the next read reuses the buffers. Dispose the reader when finished.

The adapter fills omitted slots in sparse vectors with zero. It throws `InvalidDataException` for NaN or infinity
in features it reads or targets it uses for training. This applies even if the model accepts missing inputs.
Replace missing values first. Learn replacements, such as a column mean, from training rows alone.

## Turn categories into numeric features

Suppose a delivery uses a bike or a van. An ML.NET key identifies the vehicle. The key numbers have no units
and their order is arbitrary, so the adapter rejects keys as numeric features. Give each vehicle its own slot
with a 1 when present and a 0 otherwise. This is called one-hot encoding.

| Vehicle | `KeyColumn.Rows` | ML.NET key | Bike slot | Van slot |
| --- | ---: | ---: | ---: | ---: |
| Van | 1 | 2 | 0 | 1 |
| Missing | `null` | 0 | 0 | 0 |
| Bike | 0 | 1 | 1 | 0 |

```csharp
using Axiotypic.MachineLearning.MLNet;
using Microsoft.ML;

var vehicles = new KeyColumn(["bike", "van"], [1, null, 0]);
var view = vehicles.ToDataView("Vehicle");
var ml = new MLContext(seed: 1);
var encode = ml.Transforms.Conversion.MapKeyToVector("Features", "Vehicle").Fit(view);
using var reader = new DataViewBatchReader(encode.Transform(view));
while (reader.Read())
{
    for (var i = 0; i < reader.RowCount; i++)
    {
        System.Console.WriteLine($"{reader.Features[i, 0]}, {reader.Features[i, 1]}");
    }
}
```

```fsharp
open System
open Axiotypic.MachineLearning.MLNet
open Microsoft.ML

let vehicles = KeyColumn([| "bike"; "van" |], [| Nullable 1; Nullable(); Nullable 0 |])
let view = vehicles.ToDataView("Vehicle")
let ml = MLContext(seed = 1)
let encode = ml.Transforms.Conversion.MapKeyToVector("Features", "Vehicle").Fit(view)

let printSlots () =
    use reader = new DataViewBatchReader(encode.Transform(view))
    while reader.Read() do
        let slots = Array.zeroCreate<double> (reader.RowCount * reader.FeatureCount)
        reader.Features.FlattenTo(Span slots)
        for i in 0 .. reader.RowCount - 1 do
            printfn "%g, %g" slots[2 * i] slots[2 * i + 1]

printSlots ()
```

To read an existing scalar key column, use `KeyColumn.Read(view, "Vehicle")`. It needs a `KeyValues` annotation
with a distinct text label for every key. Keep the same mapping for later rows. An encoder can map an unknown
vehicle to key zero, so the all-zero vector alone cannot distinguish an unknown vehicle from a missing one.

If every training row has exactly one known vehicle, the two slots sum to 1 in every row. Their sum duplicates
the constant column used for the intercept. Ordinary least squares then cannot determine unique coefficients.
This is called rank deficiency. Both `DataViews.Fit` and `RegressionStage.Fit` pass through the resulting
`InvalidOperationException`. Omit one slot as a reference category or use ridge regression with a positive penalty.

## Use a model in an ML.NET pipeline

Choose the stage based on who fits the model.

- Use `RegressionStage<TModel>` to let ML.NET train the regressor. For example,
  `new RegressionStage<MeanRegressionModel>(Regressors.Mean())` predicts the mean training time. Appending
  the stage to an ML.NET estimator lets each cross-validation fold learn its own model.
- Use `FittedRegressionStage` when you already have the model. Its `Transform` method returns a scored view.
  For a single row, `GetRowToRowMapper` needs the exact schema instance of the rows it will receive.

### Save and reload both parts

Saving a chain containing `FittedRegressionStage` with `ml.Model.Save` throws `NotSupportedException`. Keep the fitted
ML.NET preprocessing steps and the [Axiotypic pipeline](../Axiotypic.MachineLearning/README.md#save-and-load-a-pipeline)
in separate files. These examples use two memory streams so you can run them without writing files.

ML.NET turns each scalar distance into a vector called `Features`. Axiotypic then standardizes the distances
and fits ridge regression. Standardizing subtracts the training mean and divides by the training population
standard deviation. Ridge adds a penalty proportional to the squared slope on that standardized scale.
The intercept has no penalty by default.

```csharp
using System.IO;
using System.Linq;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.MLNet;
using Microsoft.ML;
using Microsoft.ML.Data;

var ml = new MLContext(seed: 1);
var trips = ml.Data.LoadFromEnumerable(new[] { new Trip(1, 3), new Trip(2, 5), new Trip(3, 7) });
var prepare = ml.Transforms.Concatenate("Features", "Km").Fit(trips);
var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 3));
var fitted = plan.Fit(prepare.Transform(trips));

using var inputs = new MemoryStream();
using var regression = new MemoryStream();
ml.Model.Save(prepare, trips.Schema, inputs);
fitted.Save(regression);

inputs.Position = 0;
regression.Position = 0;
var restored = ml.Model.Load(inputs, out _);
var model = Pipeline.Load<RidgeRegressionModel>(regression);
var chain = restored.Append(new FittedRegressionStage(model));
var scores = chain.Transform(trips).GetColumn<float>("Score").ToArray(); // 4, 5, 6

internal sealed record Trip(float Km, float Label);
```

```fsharp
open System.IO
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.MLNet
open Microsoft.ML
open Microsoft.ML.Data

[<CLIMutable>]
type Trip = { Km: float32; Label: float32 }

let ml = MLContext(seed = 1)
let trips =
    ml.Data.LoadFromEnumerable(
        [| { Km = 1.f; Label = 3.f }; { Km = 2.f; Label = 5.f }; { Km = 3.f; Label = 7.f } |]
    )
let prepare = ml.Transforms.Concatenate("Features", "Km").Fit(trips)
let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.))
let fitted = plan.Fit(prepare.Transform(trips))

let reload () =
    use inputs = new MemoryStream()
    use regression = new MemoryStream()
    ml.Model.Save(prepare, trips.Schema, inputs)
    fitted.Save(regression)

    inputs.Position <- 0L
    regression.Position <- 0L
    let restored, _ = ml.Model.Load(inputs)
    let model = Pipeline.Load<RidgeRegressionModel>(regression)
    restored.Append(FittedRegressionStage(model))

let chain = reload ()
let scores = chain.Transform(trips).GetColumn<float32>("Score") |> Seq.toArray // 4, 5, 6
```

The training distances have mean 2. Subtracting it gives −1, 0 and 1. Their population standard deviation
is `sqrt((1 + 0 + 1) / 3)`. Dividing each centered distance by that value gives standardized distances whose
squares sum to 3.

For one standardized feature, ridge multiplies the least squares slope by the sum of squared feature values divided by
that sum plus the penalty. Here the factor is `3 / (3 + 3) = 1/2`. The slope drops from 2 to 1 minute per kilometer. The
prediction at the mean distance stays at the mean time of 5 minutes. That gives 4, 5 and 6 minutes for the three trips.

Keep the two saved parts together. A different preprocessing step can produce the same number of slots
with different meanings. Reload the original steps in training order and use the original feature column name.
