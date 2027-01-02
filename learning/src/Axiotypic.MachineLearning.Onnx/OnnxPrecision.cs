// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Chooses the floating-point type of the ONNX input, learned constants and predictions.</summary>
/// <remarks>
/// Choose the precision when calling
/// <see cref="OnnxExporter.Export(FittedPipeline{RidgeRegressionModel}, OnnxPrecision)"/> after fitting.
/// The graph expects a matrix of that type. The caller converts the inputs and reads the result
/// in the same type. Compare predictions on representative rows before changing precision.
/// </remarks>
public enum OnnxPrecision
{
    /// <summary>Use 64-bit values, the default. Use <c>double</c> in C# or <c>float</c> in F#.</summary>
    /// <remarks>The graph stores the slopes and intercept reported by the fitted model.
    /// They can already contain rounding error. For example, a slope too small for a
    /// <see cref="double"/> can be zero in the graph even when the pipeline can use its
    /// more precise value to predict.</remarks>
    Double,

    /// <summary>Use 32-bit values. Use <c>float</c> in C# or <c>float32</c> in F#.</summary>
    /// <remarks>
    /// <para>
    /// Near one billion, adjacent single-precision values are 64 apart. Both 1,000,000,000
    /// and 1,000,000,008 round to 1,000,000,000. The graph then sees the same input twice.
    /// To isolate this effect, run the original pipeline on both the original values and
    /// the values rounded to single precision and converted back to double.
    /// </para>
    /// <para>
    /// Export rejects a stored mean, scale, slope or intercept that becomes nonfinite
    /// or changes from a nonzero value to zero. A scale must also remain a normal number.
    /// A subnormal number is so close to zero that it has fewer significant bits.
    /// The extra correction to a rounded mean must remain finite but can round to zero.
    /// </para>
    /// </remarks>
    Single,
}
