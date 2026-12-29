// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Chooses the floating-point type shared by the input, learned constants and output of an ONNX graph.</summary>
/// <remarks>The choice applies when exporting an already fitted pipeline. Supply a matrix of the chosen
/// type to the runtime and read the predictions in that same type. Check accuracy on representative rows
/// before switching precision.</remarks>
public enum OnnxPrecision
{
    /// <summary>Use 64-bit <see cref="double"/> values, the default. This preserves the pipeline's
    /// reported coefficients, though the pipeline can use extra precision during prediction.</summary>
    Double,

    /// <summary>Use 32-bit <see cref="float"/> values. Export rounds the constants and the caller supplies
    /// single-precision inputs.</summary>
    /// <remarks>
    /// Two distinct observations can round to the same input. For example, 1,000,000,000 and 1,000,000,008
    /// both round to 1,000,000,000 as floats. Standardizing those inputs in the graph cannot recover the difference.
    /// <para>Export fails if a stored mean, scale, slope or intercept becomes nonfinite or a nonzero one
    /// rounds to zero. Scales must also be normal floats, excluding the very small values with reduced precision
    /// called subnormal numbers. Corrections to the means must stay finite but can round to zero.</para>
    /// </remarks>
    Single,
}
