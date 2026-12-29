// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Exports a fitted standardizer followed by ridge regression as an Open Neural Network
/// Exchange (ONNX) graph for prediction.</summary>
/// <remarks>
/// The graph contains the arithmetic and learned constants for both steps. Run it in an ONNX runtime
/// with the original numeric features in training order. Keep a separate copy of the column names and
/// units so that callers can build the input matrix correctly.
/// </remarks>
public static class OnnxExporter
{
    /// <summary>The input name, <c>features</c>. Supply a matrix of raw numeric values with shape
    /// <c>[N, P]</c>, where <c>N</c> is the batch size and <c>P</c> is the pipeline's fixed feature count.</summary>
    public const string Input = "features";

    /// <summary>The output name, <c>predictions</c>. The result has shape <c>[N, 1]</c> with one
    /// predicted response for each input row, in the same order.</summary>
    public const string Output = "predictions";

    /// <summary>Builds an ONNX file in memory from a fitted standardizer and ridge model.</summary>
    /// <typeparam name="TModel">The declared type of the predictor. The fitted instance must be a
    /// <see cref="RidgeRegressionModel"/>.</typeparam>
    /// <param name="pipeline">A fitted pipeline whose standardizer and ridge model use the same number of features.</param>
    /// <param name="precision">The element type for the input, constants and output. The default is
    /// <see cref="OnnxPrecision.Double"/>.</param>
    /// <returns>All bytes of an ONNX file with one <see cref="Input"/> and one <see cref="Output"/>.
    /// The graph uses ONNX intermediate representation version 8 and standard operator set 13.</returns>
    /// <remarks>
    /// For each feature, the graph subtracts its training mean and divides by its training scale.
    /// For a varying feature, this gives the distance above or below the mean in population standard
    /// deviations. A constant training column uses scale one. Ridge multiplies each standardized value
    /// by its fitted slope, sums the products and adds the intercept.
    /// <para>Check that inputs and predictions are finite. The graph uses rounded coefficients and ordinary
    /// floating-point operations. When large positive and negative terms nearly cancel, the pipeline can
    /// recompute the result with higher precision. The graph can lose the small difference even in double
    /// precision. It can also return infinity or NaN when the pipeline rejects a value or avoids an overflow
    /// by scaling before subtraction.</para>
    /// <para>For very small scales, the standardizer can change units before centering. The graph
    /// divides by the reciprocal of each unit multiplier. In either precision, export checks that
    /// the stored divisor times the original multiplier rounds to one in double precision.</para>
    /// <para>To reload the original pipeline in .NET, use <see cref="FittedPipeline{TModel}.Save"/> and
    /// <see cref="Pipeline.Load{TModel}"/>. The ONNX file omits the extra information used for precise
    /// recalculation.</para>
    /// </remarks>
    /// <example>
    /// Fit a line to two visits with durations 0 and 2 hours and scores 2 and 6. The mean duration is 1 hour
    /// and the scale is 1 hour. With this penalty the intercept is 4 and the fitted slope is approximately 1.
    /// For an input of shape <c>[2, 1]</c> containing 1 and 3 hours, expect scores of 4 and 6 up to rounding.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Onnx;
    ///
    /// var hours = Tensor.Create&lt;double&gt;([0, 2], [2, 1]);
    /// var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 2));
    /// var fitted = plan.Fit(hours, [2, 6]);
    /// byte[] model = OnnxExporter.Export(fitted);
    ///
    /// var visits = Tensor.Create&lt;double&gt;([1, 3], [2, 1]);
    /// double[] expected = fitted.Predict(visits); // [4, 6] for comparison with the graph
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="precision"/> is not a defined precision.</exception>
    /// <exception cref="NotSupportedException">The final step is not a ridge model, the feature counts differ,
    /// a unit multiplier fails the reciprocal check, or a constant fails the checks for
    /// <see cref="OnnxPrecision.Single"/>. The message identifies the step.
    /// No partial file is returned.</exception>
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
        // [N, P] times [P, 1] produces one dot product per row. Add broadcasts the intercept to all N rows.
        var product = model.Apply("MatMul", standardized, "slopes", slopes, [features, 1], "weighted");
        var output = model.Apply("Add", product, "intercept", intercept, [1], Output);
        return model.ToArray(Input, features, output, 1);
    }

    // Use the stored units and both parts of the mean. The public summaries round back to the original units.
    // Each length-P vector applies to every row of the [N, P] input.
    private static string Standardize(OnnxModel model, FittedStandardizer standardizer, OnnxPrecision precision)
    {
        var (means, scales, remainders, multipliers) = standardizer.State;
        long[] shape = [means.Length];
        Check(means, nameof(FittedStandardizer), "mean", precision);
        Check(scales, nameof(FittedStandardizer), "scale", precision);
        var value = Input;
        if (multipliers is not null)
        {
            // Fitting can change units by a power of two to handle tiny scales. A loaded pipeline can
            // supply other multipliers, so check the divisors before emitting this extra Div.
            value = model.Apply("Div", value, "units", Reciprocals(multipliers, precision), shape, "rescaled");
        }

        value = model.Apply("Sub", value, "means", means, shape, "shifted");
        var rest = new double[means.Length];
        for (var j = 0; j < rest.Length; j++)
        {
            // Subtract the rounded mean first, then its correction. Near a large mean the rounding error
            // alone can be as large as a typical distance from the mean.
            var rounded = precision == OnnxPrecision.Single ? (float)means[j] : means[j];
            rest[j] = means[j] - rounded + (remainders?[j] ?? 0);
            // A loaded pipeline can have a finite correction outside the range of a float.
            if (precision == OnnxPrecision.Single && !float.IsFinite((float)rest[j]))
            {
                throw Refused(nameof(FittedStandardizer), "mean correction", j, rest[j], precision);
            }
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

            // Test the divisor after conversion to the graph's precision. The product is evaluated in double.
            if (reciprocals[j] * multipliers[j] != 1)
            {
                throw Refused(nameof(FittedStandardizer), "multiplier", j, multipliers[j], precision);
            }
        }

        return reciprocals;
    }

    // Check the main constants when narrowing to float. The optional correction to a mean can round to zero.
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
