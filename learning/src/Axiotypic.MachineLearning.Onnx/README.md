# Axiotypic.MachineLearning.Onnx

This trial exports one kind of prediction pipeline to Open Neural Network Exchange (ONNX).
A standardizer puts each numeric input on its training scale, then a ridge regression predicts one number per row.
The ONNX file contains both steps, so a program with an ONNX runtime can use it without Axiotypic.

The exporter is available from source only. In a .NET 11 console project, add a project reference to
[`Axiotypic.MachineLearning.Onnx.csproj`](Axiotypic.MachineLearning.Onnx.csproj). The exporter has no dependency
on ONNX Runtime. For an F# project in this repository, also reference `FSharp.Core` as the
[F# tests](../../test/Axiotypic.MachineLearning.FSharp.Tests/Axiotypic.MachineLearning.FSharp.Tests.fsproj) do.

## Fit and export

Suppose we want to predict daily bike rentals from hours of sunshine and temperature in degrees Celsius.
These four invented days make it easy to check the arithmetic.

| Sunshine (hours) | Temperature (°C) | Rentals |
| ---: | ---: | ---: |
| 0 | 10 | 4 |
| 0 | 14 | 8 |
| 2 | 10 | 12 |
| 2 | 14 | 16 |

Choose either example. Both put the two inputs for each day next to each other in the array, keep the
rentals in a separate target array and write `ridge.onnx` in the working directory.

### C#

```csharp
using System.IO;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Onnx;

var days = Tensor.Create<double>([0, 10, 0, 14, 2, 10, 2, 14], [4, 2]);
var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 4));
var fitted = plan.Fit(days, [4, 8, 12, 16]);
File.WriteAllBytes("ridge.onnx", OnnxExporter.Export(fitted));

var next = Tensor.Create<double>([1, 12, 2, 10, 0, 14], [3, 2]);
var expected = fitted.Predict(next); // [10, 11, 9]
```

### F#

```fsharp
open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Onnx

let matrix (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint (values.Length / 2); 2n |]))

let days = matrix [| 0.; 10.; 0.; 14.; 2.; 10.; 2.; 14. |]
let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 4.))
let fitted = plan.Fit(days, [| 4.; 8.; 12.; 16. |])
File.WriteAllBytes("ridge.onnx", OnnxExporter.Export(fitted))

let next = matrix [| 1.; 12.; 2.; 10.; 0.; 14. |]
let expected = fitted.Predict(next) // [| 10.; 11.; 9. |]
```

## Check a prediction by hand

The training means are 1 hour and 12 °C. To find a column's population standard deviation, square each
distance from its mean, average over all four days and take the square root. The scales are 1 hour and 2 °C.
Subtracting the means and dividing by the scales turns both training columns into values of −1 and 1.

Ridge chooses an intercept and two slopes to minimize the sum of squared prediction errors plus
`4 × (sunshine slope² + temperature slope²)`. The penalty favors smaller slopes. Here the unpenalized
intercept is the average of the four targets, 10. The fitted slopes are 2 and 1. At fixed temperature, one
extra hour of sunshine raises the prediction by 2. At fixed sunshine, a rise of 2 °C adds 1.

For the second day in `next`, 2 hours and 10 °C become `(2 − 1) / 1 = 1` and `(10 − 12) / 2 = −1`. The predicted
number of rentals is `10 + 2 × 1 + 1 × (−1) = 11`. The graph uses `Sub` and `Div` to standardize each
column, `MatMul` to sum the products of standardized values and slopes, and `Add` to include the intercept.

## Run the file in ONNX Runtime

The graph takes one matrix and returns one matrix. The batch size `N` can change between calls.
The feature count `P` is fixed at two here. Even one day needs a matrix of shape `[1, 2]`.

| Name | Shape | Contents |
| --- | --- | --- |
| `features` (`OnnxExporter.Input`) | `[N, P]` | Original numeric inputs in training order |
| `predictions` (`OnnxExporter.Output`) | `[N, 1]` | One prediction per row, in input order |

Supply the original units. Standardizing again would apply the transformation twice. The graph cannot detect
a swap between sunshine and temperature because the shape and element type would still match.

Use a separate C# console project with `Microsoft.ML.OnnxRuntime`, as in the
[CPU tests](../../test/Axiotypic.MachineLearning.Onnx.Tests/OnnxGraph.cs). Run it in the directory containing
`ridge.onnx`. Reuse the session for more batches and read each result before disposing it.

```csharp
using System;
using Microsoft.ML.OnnxRuntime;

OrtEnv.Instance().DisableTelemetryEvents();
using var session = new InferenceSession("ridge.onnx");
double[] values = [1, 12, 2, 10, 0, 14];
using var input = OrtValue.CreateTensorValueFromMemory(values, [3, 2]);
using var options = new RunOptions();
using var results = session.Run(options, ["features"], [input], ["predictions"]);
var predictions = results[0].GetTensorDataAsSpan<double>();
foreach (var prediction in predictions)
{
    Console.WriteLine(prediction);
}
```

The output has shape `[3, 1]`. The program prints 10, 11 and 9 on separate lines.

## Choose the precision and check the results

- The default, `OnnxPrecision.Double`, uses 64-bit values throughout the graph.
- To use 32-bit values, call `OnnxExporter.Export(fitted, OnnxPrecision.Single)` in either language.
  In the runtime example, change `double[]` to `float[]` and read `GetTensorDataAsSpan<float>()`.
  Rounding can make distinct inputs identical. Compare the graph with the pipeline on the same rounded
  rows to isolate graph error. To measure the effect of rounding the inputs alone, compare the pipeline's
  predictions on the original rows with its predictions on the rounded rows.
- Test representative rows and check for NaN or infinity in both inputs and predictions. Even in double
  precision, large terms of opposite sign can cancel and leave a rounding error bigger than the answer.
  The original pipeline can retry a difficult calculation with extra precision. The graph uses the stored
  coefficients and can overflow even when the pipeline returns a finite result.

Export rejects other predictors, including ordinary least squares, the mean predictor and nested pipelines.
It also checks that the two steps agree on the feature count. In single precision, export fails if a nonzero
mean, scale, slope or intercept rounds to zero or infinity, or if a scale becomes subnormal. Corrections to the means
must stay finite but can round to zero. A `NotSupportedException` identifies the step that failed.

To preserve the pipeline's .NET prediction behavior, save it with `fitted.Save(stream)`. Read that file with
`Pipeline.Load<RidgeRegressionModel>(stream)` from its first byte. See the
[trial results](../../../docs/machine-learning-execution.md#export-trial) for numerical comparisons and the
[reference files](../../test/Axiotypic.MachineLearning.Onnx.Tests/ReferenceValues/README.md) for an independent check.
