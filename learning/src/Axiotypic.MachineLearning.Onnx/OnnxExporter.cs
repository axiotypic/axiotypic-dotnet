// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Exports a standardized ridge pipeline as an ONNX graph.</summary>
public static class OnnxExporter
{
    /// <summary>The name of the graph's input, a matrix with one row for each prediction.</summary>
    public const string Input = "features";

    /// <summary>The name of the graph's output, a matrix with one column.</summary>
    public const string Output = "predictions";

    /// <summary>Returns the bytes of an ONNX file that holds the whole pipeline.</summary>
    /// <remarks>
    /// The graph uses the rounded coefficients and ordinary floating-point arithmetic. The pipeline itself solves again
    /// with exact arithmetic if large terms cancel, so the two can differ for such a row. Where the pipeline throws,
    /// for example because a prediction overflows, the graph returns an infinity or NaN. If a value is so far from the
    /// mean that the subtraction overflows, the pipeline scales first and gives a finite result, and the graph returns an
    /// infinity or NaN.
    /// </remarks>
    /// <param name="pipeline">The fitted pipeline. The columns of the input keep its order.</param>
    /// <param name="precision">The type of the input, the constants and the output.</param>
    /// <exception cref="NotSupportedException">The graph cannot express a step, which the message names. Nothing is
    /// exported.</exception>
    public static byte[] Export<TModel>(FittedPipeline<TModel> pipeline, OnnxPrecision precision = OnnxPrecision.Double)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        if (precision is not (OnnxPrecision.Double or OnnxPrecision.Single))
        {
            throw new ArgumentOutOfRangeException(nameof(precision), precision, "Choose double or single precision.");
        }

        if (pipeline.Model is not RidgeRegressionModel ridge)
        {
            throw new NotSupportedException(
                $"The graph cannot express the step '{pipeline.Model.GetType().Name}'. Nothing was exported.");
        }

        var features = pipeline.FeatureCount;
        if (ridge.FeatureCount != features)
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw new NotSupportedException($"The step '{nameof(RidgeRegressionModel)}' takes {ridge.FeatureCount} " +
                $"features, but the step before it gives {features}. Nothing was exported.");
        }

        var model = new OnnxModel(precision);
        var standardized = Standardize(model, pipeline.Standardizer, precision);
        var slopes = ridge.Slopes.ToArray();
        double[] intercept = [ridge.Intercept];
        Check(slopes, nameof(RidgeRegressionModel), "slope", precision);
        Check(intercept, nameof(RidgeRegressionModel), "intercept", precision);
        var product = model.Apply("MatMul", standardized, "slopes", slopes, [features, 1], "weighted");
        var output = model.Apply("Add", product, "intercept", intercept, [1], Output);
        return model.ToArray(Input, features, output, 1);
    }

    // Repeat the operations of FittedStandardizer in the same order: (x · multiplier - mean - remainder) / scale.
    private static string Standardize(OnnxModel model, FittedStandardizer standardizer, OnnxPrecision precision)
    {
        var (means, scales, remainders, multipliers) = standardizer.State;
        long[] shape = [means.Length];
        Check(means, nameof(FittedStandardizer), "mean", precision);
        Check(scales, nameof(FittedStandardizer), "scale", precision);
        var value = Input;
        if (multipliers is not null)
        {
            // Each multiplier is a power of two, so dividing by its reciprocal gives the same bits.
            value = model.Apply("Div", value, "units", Reciprocals(multipliers, precision), shape, "rescaled");
        }

        value = model.Apply("Sub", value, "means", means, shape, "shifted");
        var rest = new double[means.Length];
        for (var j = 0; j < rest.Length; j++)
        {
            // In single precision, also keep what rounding removes from the mean. A mean that is large for its scale
            // would otherwise move every standardized value.
            var rounded = precision == OnnxPrecision.Single ? (float)means[j] : means[j];
            rest[j] = means[j] - rounded + (remainders?[j] ?? 0);
        }

        if (rest.AsSpan().ContainsAnyExcept(0))
        {
            value = model.Apply("Sub", value, "meanRemainders", rest, shape, "centered");
        }

        return model.Apply("Div", value, "scales", scales, shape, "standardized");
    }

    // A saved file can hold a multiplier whose reciprocal overflows, or underflows in single precision.
    private static double[] Reciprocals(double[] multipliers, OnnxPrecision precision)
    {
        var reciprocals = new double[multipliers.Length];
        for (var j = 0; j < reciprocals.Length; j++)
        {
            var reciprocal = 1 / multipliers[j];
            reciprocals[j] = precision == OnnxPrecision.Single ? (float)reciprocal : reciprocal;

            // An infinity, a zero and a rounded subnormal number all fail this.
            if (reciprocals[j] * multipliers[j] != 1)
            {
                throw Refused(nameof(FittedStandardizer), "multiplier", j, multipliers[j], precision);
            }
        }

        return reciprocals;
    }

    // The pipeline holds finite doubles and normal scales. Only narrowing can break that, or lose a small constant.
    private static void Check(double[] values, string step, string kind, OnnxPrecision precision)
    {
        if (precision == OnnxPrecision.Double)
        {
            return;
        }

        for (var j = 0; j < values.Length; j++)
        {
            var value = (float)values[j];
            if (!float.IsFinite(value) || (value == 0 && values[j] != 0) || (kind == "scale" && !float.IsNormal(value)))
            {
                throw Refused(step, kind, j, values[j], precision);
            }
        }
    }

    private static NotSupportedException Refused(string step, string kind, int position, double value,
        OnnxPrecision precision) =>
        new($"The graph cannot express the step '{step}' in {(precision == OnnxPrecision.Single ? "single" : "double")} " +
            $"precision, because its {kind} at position {position} is {value:R}. Nothing was exported.");
}
