// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Exports a fitted standardizer and ridge regression as one Open Neural Network Exchange
/// (ONNX) graph for prediction.</summary>
/// <remarks>
/// The graph describes the operations to perform and stores the constants learned during
/// training. An ONNX runtime executes both steps on a matrix of raw features, such as hours
/// of sunshine and temperature for several days. It returns one number per row. Keep the
/// feature names, units and order alongside the file.
/// </remarks>
public static class OnnxExporter
{
    /// <summary>The graph input name, <c>features</c>. Supply a matrix of shape <c>[N, P]</c>
    /// in the original units and training column order.</summary>
    /// <remarks>Each row is one observation. The row count <c>N</c> can change between calls.
    /// The pipeline fixes the feature count <c>P</c>. A single observation with two features
    /// needs shape <c>[1, 2]</c>. Omit the training target and let the graph add the intercept.</remarks>
    public const string Input = "features";

    /// <summary>The graph output name, <c>predictions</c>. The matrix has shape <c>[N, 1]</c>,
    /// with one prediction per input row in the same order.</summary>
    /// <remarks>The entry at row <c>i</c>, column zero corresponds to element <c>i</c> of the
    /// pipeline's prediction array. Both graph matrices use the exported <see cref="OnnxPrecision"/>.</remarks>
    public const string Output = "predictions";

    /// <summary>Builds a complete ONNX model in memory from a fitted ridge pipeline.</summary>
    /// <param name="pipeline">A fitted standardizer followed by ridge regression on the same number
    /// of features. It can come from a fit or from <see cref="Pipeline.Load{TModel}"/>.</param>
    /// <param name="precision">The element type for the graph input, constants and output.
    /// The default is <see cref="OnnxPrecision.Double"/>. Export leaves the fitted pipeline unchanged.</param>
    /// <returns>A new byte array containing the graph, its learned constants and the shapes and types
    /// of <see cref="Input"/> and <see cref="Output"/>. Pass it to an ONNX runtime or write it to a file.
    /// The model uses ONNX intermediate representation version 8 and standard operator set 13.</returns>
    /// <remarks>
    /// <para>
    /// For each feature the graph subtracts the training mean and divides by the training scale.
    /// For a varying column, the result is the signed distance from its mean in population standard
    /// deviations. A constant column uses scale one. The graph multiplies each standardized value by
    /// its slope and adds the intercept to the sum of those products. For a slope of 2, an increase
    /// of one training standard deviation adds 2 to the prediction, holding other features fixed.
    /// </para>
    /// <para>
    /// Check inputs and predictions for NaN and infinity. The graph can overflow in a calculation
    /// that the pipeline rescales to keep finite. Large terms of opposite sign can also nearly cancel,
    /// leaving a prediction smaller than the rounding error. The pipeline can recompute a difficult
    /// prediction with extra precision. To retain that behavior, use <see cref="FittedPipeline{TModel}.Save"/>
    /// and <see cref="Pipeline.Load{TModel}"/> for the .NET copy.
    /// </para>
    /// <para>
    /// When the training mean has a correction, the graph can subtract it in a second step.
    /// For very small scales the standardizer can change units before centering. The graph does this
    /// by dividing by the reciprocal of a multiplier. After rounding to the requested precision,
    /// that divisor times the original multiplier must round to one in double precision.
    /// </para>
    /// </remarks>
    /// <example>
    /// Fit a line to two visits with durations 0 and 2 hours and scores 2 and 6. The durations
    /// have mean 1 and scale 1, so they become −1 and 1. The unpenalized intercept is the mean
    /// score, 4. For slope <c>b</c> the squared errors sum to <c>2 × (2 − b)²</c>. Adding the
    /// penalty <c>2 × b²</c> gives a minimum at <c>b = 1</c>. The fitted line predicts about
    /// 4 and 6 for visits of 1 and 3 hours.
    /// <code language="csharp">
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
    /// double[] expected = fitted.Predict(visits);
    /// </code>
    /// Compare the two elements of <c>expected</c> with the two rows of the graph output.
    /// Supply the original durations 1 and 3 to both predictors. The graph standardizes them to 0 and 2.
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="precision"/> is outside the enum.</exception>
    /// <exception cref="NotSupportedException">The feature counts differ, a unit multiplier fails the
    /// reciprocal check, or a constant fails the checks for <see cref="OnnxPrecision.Single"/>.
    /// The message names the step. Positions in a list of constants start at zero. No partial file is
    /// returned.</exception>
    public static byte[] Export(FittedPipeline<RidgeRegressionModel> pipeline,
        OnnxPrecision precision = OnnxPrecision.Double)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        CheckPrecision(precision);
        return Build(pipeline.Standardizer, pipeline.Model, precision);
    }

    /// <summary>Checks that the final model of a pipeline is a ridge regression, then builds the same ONNX
    /// model as <see cref="Export(FittedPipeline{RidgeRegressionModel}, OnnxPrecision)"/>.</summary>
    /// <param name="pipeline">A fitted pipeline that declares its final model only as
    /// <see cref="IRegressionModel"/>, such as one that <see cref="Pipeline.Load{TModel}"/> read from a file
    /// of any kind. The model itself must be a <see cref="RidgeRegressionModel"/>.</param>
    /// <param name="precision">The element type for the graph input, constants and output.
    /// The default is <see cref="OnnxPrecision.Double"/>.</param>
    /// <returns>A new byte array with the same content as the other overload gives for the same pipeline.</returns>
    /// <remarks>If you expect a ridge model, load the file as a pipeline of <see cref="RidgeRegressionModel"/>
    /// instead. A file with another model then fails when you load it, and the compiler checks the call to
    /// export.</remarks>
    /// <example>
    /// Load a saved pipeline without naming its model, then export it if the model is a ridge regression.
    /// <code language="csharp">
    /// using System;
    /// using System.IO;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Onnx;
    ///
    /// using var file = File.OpenRead("rentals.pipeline");
    /// var loaded = Pipeline.Load&lt;IRegressionModel&gt;(file);
    /// try
    /// {
    ///     File.WriteAllBytes("rentals.onnx", OnnxExporter.Export(loaded));
    /// }
    /// catch (NotSupportedException error)
    /// {
    ///     Console.WriteLine(error.Message); // Names the step that the graph cannot express.
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="precision"/> is outside the enum.</exception>
    /// <exception cref="NotSupportedException">The final model is not a ridge regression, or the other overload
    /// would refuse the pipeline. The message names the step. No partial file is returned.</exception>
    public static byte[] Export(FittedPipeline<IRegressionModel> pipeline,
        OnnxPrecision precision = OnnxPrecision.Double)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        CheckPrecision(precision);
        return pipeline.Model is RidgeRegressionModel ridge
            ? Build(pipeline.Standardizer, ridge, precision)
            : throw new NotSupportedException(
                $"The graph cannot express the step '{pipeline.Model.GetType().Name}'. Nothing was exported.");
    }

    private static void CheckPrecision(OnnxPrecision precision)
    {
        if (precision is not (OnnxPrecision.Double or OnnxPrecision.Single))
        {
            throw new ArgumentOutOfRangeException(nameof(precision), precision, "Choose double or single precision.");
        }
    }

    private static byte[] Build(FittedStandardizer standardizer, RidgeRegressionModel ridge, OnnxPrecision precision)
    {
        var features = standardizer.FeatureCount;
        if (ridge.FeatureCount != features)
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw new NotSupportedException($"The step '{nameof(RidgeRegressionModel)}' takes {ridge.FeatureCount} " +
                $"features, but the step before it gives {features}. Nothing was exported.");
        }

        var model = new OnnxModel(precision);
        var standardized = Standardize(model, standardizer, precision);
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
    // Each length-P vector broadcasts over all N rows. A second Sub can recover the part of a mean
    // lost when writing the first Sub, but it cannot recover digits already lost in the input.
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
