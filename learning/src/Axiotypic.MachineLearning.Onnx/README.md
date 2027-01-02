# Axiotypic.MachineLearning.Onnx

Export a fitted regression pipeline to an Open Neural Network Exchange (ONNX) file. A program with an
ONNX runtime can use the file to predict from new measurements without Axiotypic or the training data.

The exporter supports one sequence of steps. A **standardizer** puts each input on its training scale.
A **ridge regression** uses those standardized inputs to predict one number per row. The ONNX graph
contains the operations for both steps and the numbers learned during fitting.

## Fit and export

The exporter is a trial available only from source. In a .NET 11 console project, add a project reference to
[the exporter][project]. Fitting and exporting need no ONNX Runtime installation. For an F# project in this
repository, also reference `FSharp.Core` as the [F# tests][fsharp-tests] do.

[project]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/src/Axiotypic.MachineLearning.Onnx/Axiotypic.MachineLearning.Onnx.csproj
[fsharp-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/test/Axiotypic.MachineLearning.Onnx.FSharp.Tests/Axiotypic.MachineLearning.Onnx.FSharp.Tests.fsproj

Suppose we want to predict daily bike rentals from hours of sunshine and temperature in degrees Celsius.
These four invented days make it easy to check the arithmetic.

| Sunshine (hours) | Temperature (°C) | Rentals |
| ---: | ---: | ---: |
| 0 | 10 | 4 |
| 0 | 14 | 8 |
| 2 | 10 | 12 |
| 2 | 14 | 16 |

Choose either example. The first two columns are **features**, the inputs available when making a prediction. The third
is the **target**, the value to predict. In the feature matrix, each pair of numbers describes one day, with sunshine
first. A tensor is an array that records its shape. Here `[4, 2]` means four rows and two columns.

Both programs create or overwrite `ridge.onnx` in the working directory. They also use the original
pipeline to predict three new days. Keep those predictions to check the exported model.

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
var expected = fitted.Predict(next); // about 10, 11 and 9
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
let expected = fitted.Predict(next) // about 10, 11 and 9
```

## Choose the entry point

`OnnxExporter.Export` has two overloads. The type of the pipeline decides which one a call uses. Both take the
same optional precision, run the same checks and give the same bytes for the same pipeline.

| Type of the pipeline | Where it comes from | When another model is refused |
| --- | --- | --- |
| `FittedPipeline<RidgeRegressionModel>` | A ridge fit, or `Pipeline.Load<RidgeRegressionModel>` | The program does not compile |
| `FittedPipeline<IRegressionModel>` | `Pipeline.Load<IRegressionModel>`, which reads any regression pipeline | `Export` throws a `NotSupportedException` that names the model |

Use the first when you can. The compiler then refuses a pipeline that ends in ordinary least squares, for example. If
you load a file that should hold a ridge model, name `RidgeRegressionModel` in the call to `Load`. A file with another
model then fails there, before the call to `Export`.

Use the second when a program must read a file without knowing its model. These examples save a pipeline and load it
that way. They use `fitted` from the code above.

```csharp
using (var file = File.Create("rentals.pipeline"))
{
    fitted.Save(file);
}

using var saved = File.OpenRead("rentals.pipeline");
var loaded = Pipeline.Load<IRegressionModel>(saved);
byte[] single = OnnxExporter.Export(loaded, precision: OnnxPrecision.Single);
```

```fsharp
let save () =
    use file = File.Create("rentals.pipeline")
    fitted.Save(file)

let load () =
    use file = File.OpenRead("rentals.pipeline")
    Pipeline.Load<IRegressionModel>(file)

save ()
let loaded = load ()
let single = OnnxExporter.Export(loaded, precision = OnnxPrecision.Single)
```

In F#, annotate the parameter of your own function that calls `Export`, as in
`let export (pipeline: FittedPipeline<RidgeRegressionModel>) = OnnxExporter.Export(pipeline)`. F# cannot choose between
the overloads without the type.

`Export` returns the whole model as an array and finishes every check first. If it throws, there is nothing to write.
In the examples, `File.WriteAllBytes` then never opens `ridge.onnx`, so an existing file stays as it was.

## Check a prediction by hand

### Put the features on the same scale

The training means are 1 hour and 12 °C. To find a column's population standard deviation, square each distance from
its mean, average over all four days and take the square root. For temperature the scale is `sqrt((4 + 4 + 4 + 4) / 4)`,
or 2 °C. The sunshine scale is 1 hour. A constant column gets scale one to avoid dividing by zero.

Subtract each training mean and divide by its scale. The result tells you how many training standard deviations a value
lies above or below the mean. The last column shows how far each rental count is from the training average of 10.

| Standardized sunshine | Standardized temperature | Rentals minus 10 |
| ---: | ---: | ---: |
| −1 | −1 | −6 |
| −1 | 1 | −2 |
| 1 | −1 | 2 |
| 1 | 1 | 6 |

### Find the intercept and slopes

To make a prediction, multiply each standardized feature by its **slope**. Add the products to the **intercept**,
the prediction when both features are at their means. The error is the observed count minus the prediction.
Ridge minimizes the sum of squared errors plus a penalty, here `4 × (sunshine slope² + temperature slope²)`.
Both standardized columns average zero and the intercept has no penalty, so it equals the mean rental count, 10.

In this example, multiplying the two standardized columns row by row and adding gives `1 − 1 − 1 + 1 = 0`.
This lets us find each slope separately. Multiply the feature by the last column and sum the products.
Divide by the sum of squared feature values plus the penalty strength, 4.

- Sunshine gives `(6 + 2 + 2 + 6) / (4 + 4) = 2`.
- Temperature gives `(6 − 2 − 2 + 6) / (4 + 4) = 1`.

Without the penalty the slopes would be 4 and 2. Here the penalty doubles both denominators and halves both slopes. The
fitted model predicts two more rentals per extra hour of sunshine at a fixed temperature. At fixed sunshine, a 2 °C rise
adds one rental to the prediction. These are model predictions, so they can be fractional.

### Score the new rows

For the second day in `next`, 2 hours and 10 °C become `(2 − 1) / 1 = 1` and `(10 − 12) / 2 = −1`.
The predicted number of rentals is `10 + 2 × 1 + 1 × (−1) = 11`.

| Original row | Standardized row | Prediction |
| --- | --- | ---: |
| `[1, 12]` | `[0, 0]` | 10 |
| `[2, 10]` | `[1, −1]` | 11 |
| `[0, 14]` | `[−1, 1]` | 9 |

The graph uses `Sub` to subtract the training means and `Div` to divide by the scales. `MatMul` multiplies the resulting
matrix by a column of slopes, giving one sum of products per row. `Add` includes the intercept in every prediction.

## Run the file in ONNX Runtime

The graph takes one matrix and returns one matrix. The batch size `N` can change between calls.
The feature count `P` is fixed at two here. Even one day needs a matrix of shape `[1, 2]`.
An empty batch of shape `[0, 2]` gives an empty output of shape `[0, 1]` in the CPU runtime.

| Name | Shape | Contents |
| --- | --- | --- |
| `features` (`OnnxExporter.Input`) | `[N, P]` | Original numeric inputs in training order |
| `predictions` (`OnnxExporter.Output`) | `[N, 1]` | One prediction per row, in input order |

Supply the original units. Standardizing again would apply the transformation twice. Keep the order
and units of the columns alongside the file. Swapping the first row to `[12, 1]` still gives a valid
shape, but now the model sees 12 hours of sunshine at 1 °C and predicts 26.5 rentals instead of 10.

Use a separate .NET console project with `Microsoft.ML.OnnxRuntime`, as in the [CPU tests][runtime-tests].
Run either program in the directory containing `ridge.onnx`. The input and output names below are
strings so this project needs no Axiotypic reference.

[runtime-tests]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/test/Axiotypic.MachineLearning.Onnx.Tests/OnnxGraph.cs

### Read the predictions in C#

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
Console.WriteLine(string.Join(", ", predictions.ToArray()));
```

### Read the predictions in F#

```fsharp
open System
open Microsoft.ML.OnnxRuntime

OrtEnv.Instance().DisableTelemetryEvents()

let predict () =
    use session = new InferenceSession("ridge.onnx")
    let values = [| 1.; 12.; 2.; 10.; 0.; 14. |]
    use input = OrtValue.CreateTensorValueFromMemory(values, [| 3L; 2L |])
    use options = new RunOptions()
    use results = session.Run(options, [| "features" |], [| input |], [| "predictions" |])
    results[0].GetTensorDataAsSpan<double>().ToArray()

let predictions = predict ()
printfn "%A" predictions
```

Both programs read a `[3, 1]` output with values 10, 11 and 9, up to rounding. `results[0]` selects
the first output matrix. Its span contains all three predictions. The span refers to memory owned
by the results, so read it or copy it with `ToArray()` before disposing them. For repeated calls,
keep the session open across batches. See the [ONNX Runtime guide][runtime] for more on managing memory.

[runtime]: https://onnxruntime.ai/docs/tutorials/csharp/basic_csharp.html

## Choose the precision and check the results

Choose the precision when exporting. Use the same element type for both matrices at prediction time.

| Export setting | Bits per number | C# | F# |
| --- | ---: | --- | --- |
| `OnnxPrecision.Double` (default) | 64 | `double` | `float` or `double` |
| `OnnxPrecision.Single` | 32 | `float` | `float32` or `single` |

Use `OnnxExporter.Export(fitted, OnnxPrecision.Single)` to export a 32-bit graph. In the runtime examples,
change the input and output types together.

- In C#, use `float[] values` and `GetTensorDataAsSpan<float>()`.
- In F#, use `[| 1.f; 12.f; 2.f; 10.f; 0.f; 14.f |]` and `GetTensorDataAsSpan<float32>()`. Each `f`
  suffix makes a 32-bit literal. The F# type `float` is 64-bit.

### See where rounding changes a prediction

Near one billion, consecutive 32-bit floating-point numbers are 64 apart. The measurements 1,000,000,000 and
1,000,000,008 therefore become identical when converted to `float` in C#. The following standalone example needs both
the exporter project and `Microsoft.ML.OnnxRuntime`. It passes the exported bytes directly to the runtime.

```csharp
using System;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Onnx;
using Microsoft.ML.OnnxRuntime;

double low = 1_000_000_000;
double high = low + 8;
var training = Tensor.Create<double>([low, high, low, high], [4, 1]);
var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 4));
var fitted = plan.Fit(training, [1, 3, 1, 3]);

float[] values = [(float)low, (float)high];
var original = fitted.Predict(Tensor.Create<double>([low, high], [2, 1]));
var rounded = fitted.Predict(Tensor.Create<double>([values[0], values[1]], [2, 1]));

OrtEnv.Instance().DisableTelemetryEvents();
var bytes = OnnxExporter.Export(fitted, OnnxPrecision.Single);
using var session = new InferenceSession(bytes);
using var input = OrtValue.CreateTensorValueFromMemory(values, [2, 1]);
using var options = new RunOptions();
using var results = session.Run(options, [OnnxExporter.Input], [input], [OnnxExporter.Output]);
var graph = results[0].GetTensorDataAsSpan<float>();

for (int i = 0; i < graph.Length; i++)
{
    Console.WriteLine($"{original[i]}  {rounded[i]}  {graph[i]}");
}
```

| Input | Pipeline on original input | Pipeline on rounded input | Graph on rounded input |
| ---: | ---: | ---: | ---: |
| 1,000,000,000 | 1.5 | 1.5 | 1.5 |
| 1,000,000,008 | 2.5 | 1.5 | 1.5 |

The training mean is 1,000,000,004 and the scale is 4. Standardization gives −1 and 1 for the original
inputs and −1 twice for the rounded inputs. The fitted line is `2 + 0.5 × standardized input`. The graph
subtracts the mean in two steps here, first 1,000,000,000 and then 4. That preserves the mean but cannot
recover the eight units lost from the second input.

Compare the first two prediction columns to measure the effect of changing the inputs alone.
Compare the last two to check the graph on the same rounded inputs. In this example the graph agrees
with the pipeline on every rounded row, yet the second prediction differs from the original by a full unit.

### Check your own data

Test typical rows and unusual ones. Include values close to the training means and near the ends of the
range you expect. Check that the inputs and predictions are finite. The graph can return NaN or infinity
where the pipeline would throw an exception or rescale an intermediate calculation to avoid overflow.

Choose an acceptable error in the units of your predictions. For example, the [trial results][trial] use
`|graph − pipeline| / (1 + |pipeline|)` for ordinary values. The 1 keeps the denominator away from zero. For large
predictions the ratio is close to the relative error. The tests use limits of `1e-12` for double and `1e-5` for single
precision on these cases. For very small targets the tests replace the 1 with a scale appropriate to the targets.

Even in double precision, large positive and negative terms can nearly cancel. A tiny rounding error in one product can
then dominate their sum. The .NET pipeline can recompute difficult predictions at higher precision. The graph has only
the exported coefficients. The [reference files][reference] show how to check the graph with a second implementation.

[trial]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/machine-learning-execution.md#export-trial
[reference]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/learning/test/Axiotypic.MachineLearning.Onnx.Tests/ReferenceValues/README.md

## If export fails

A `NotSupportedException` names the step that failed. For example, `scale at position 1` refers to the
second feature in training order.

- Check the last step. It must be a fitted ridge model with the same number of features as the
  standardizer. For a pipeline declared with `IRegressionModel`, export rejects ordinary least squares,
  the mean predictor and nested pipelines.
- If `Single` fails, try `Double`. A nonzero mean, scale, slope or intercept must stay finite and
  nonzero after conversion. A scale must also remain a normal number. A subnormal number is so close
  to zero that it has fewer significant bits. A correction to a mean must stay finite but may round to zero.
- If the message names a multiplier, the standardizer changed units before centering. The graph divides
  by the reciprocal of the multiplier. In either precision the stored divisor times the original multiplier
  must round to one in double precision.

To keep the original prediction behavior in .NET, save a separate copy with `fitted.Save(stream)`.
Read it from the first byte with `Pipeline.Load<RidgeRegressionModel>(stream)`. You can
[export that loaded pipeline](#choose-the-entry-point) later. An ONNX file is for prediction in a runtime
and cannot be read by `Pipeline.Load`.
