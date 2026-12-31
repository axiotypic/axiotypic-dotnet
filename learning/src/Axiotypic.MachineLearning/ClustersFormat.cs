// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads the <c>axiotypic.clusters</c> format: a projection and then the centers of clusters, or the
/// centers alone.</summary>
/// <remarks>The order of the centers gives the cluster numbers. The kind of the last step also stands for the rule that
/// assigns a row, including the lowest number for a tie. Another rule needs another kind or a new version.</remarks>
internal static class ClustersFormat
{
    private const string ComponentsKind = "principalComponents";
    private const string KMeansKind = "kMeans";

    // The squares of a fitted axis add up to 1 apart from rounding, which is far smaller than this.
    private const double AxisTolerance = 1e-6;

    private static readonly SavedFormat s_format = new("axiotypic.clusters", 1, SavedElementType.Float64);

    /// <summary>Writes a file. The components are null if the clusters are those of the features themselves.</summary>
    public static void Save(Stream destination, FittedPrincipalComponents? components, KMeansModel model,
        SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        PipelineFormat.WriteFile(destination, s_format, SavedTrainingData.None, limits,
            components?.FeatureCount ?? model.FeatureCount, null,
            components is null ? null : writer => Write(writer, components), writer => Write(writer, model));
    }

    public static FittedKMeansPipeline LoadPipeline(Stream source, SavedFileLimits limits)
    {
        var (components, model) = Load(source, limits);
        return components is not null
            ? new FittedKMeansPipeline(components, model)
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds clusters without a projection. " +
                $"Load it with {nameof(KMeansModel)}.{nameof(KMeansModel.Load)}.");
    }

    public static KMeansModel LoadModel(Stream source, SavedFileLimits limits)
    {
        var (components, model) = Load(source, limits);
        return components is null
            ? model
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds clusters after a projection. " +
                $"Load it with {nameof(FittedKMeansPipeline)}.{nameof(FittedKMeansPipeline.Load)}.");
    }

    private static (FittedPrincipalComponents? Components, KMeansModel Model) Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content);
        var kinds = PipelineFormat.ReadKinds(steps, 2, ComponentsKind, KMeansKind);
        if (kinds is not ([KMeansKind] or [ComponentsKind, KMeansKind]))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"This library reads perhaps one '{ComponentsKind}' step, and then one '{KMeansKind}' step, at {steps.Path}.");
        }

        var components = kinds.Length == 2 ? ReadComponents(file, steps.At(0), features) : null;
        var model = ReadModel(file, steps.At(kinds.Length - 1), components?.ComponentCount ?? features);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        return (components, model);
    }

    private static void Write(StepWriter writer, FittedPrincipalComponents components)
    {
        var (means, meanRemainders, axes, variances) = components.State;
        writer.Json.WriteString("kind", ComponentsKind);
        writer.Json.WriteNumber("components", components.ComponentCount);
        writer.Json.WriteNumber("rank", components.Rank);
        SavedJson.WriteFiniteNumber(writer.Json, "totalVariance", components.TotalVariance);
        writer.WriteArray("means", "means", means);
        writer.WriteArray("meanRemainders", "meanRemainders", meanRemainders);
        writer.WriteMatrix("axes", "axes", axes, components.FeatureCount);
        writer.WriteArray("variances", "variances", variances);
    }

    private static FittedPrincipalComponents ReadComponents(SavedFile file, SavedField step, int features)
    {
        step.CheckObject("kind", "components", "rank", "totalVariance", "means", "meanRemainders", "axes", "variances");
        var count = PositiveInteger(step, "components");
        var rankField = step.Required("rank");
        var rank = rankField.Integer<int>();
        if (rank < count || rank > features)
        {
            throw rankField.Invalid("a number from the number of components to the number of features");
        }

        var axesField = step.Required("axes");
        var axes = PipelineFormat.Finite(file, axesField, count, features);
        for (var k = 0; k < count; k++)
        {
            // Without this, an entry far above 1 could hide that the terms of a projection cancel.
            var axis = axes.AsSpan(k * features, features);
            if (!(Math.Abs(PinnedPrimitives.Dot<double>(axis, axis) - 1) <= AxisTolerance))
            {
                throw axesField.Invalid("axes of length 1");
            }
        }

        var variances = ReadVariances(file, step, count, out var totalVariance);
        return new FittedPrincipalComponents(PipelineFormat.Finite(file, step.Required("means"), features),
            PipelineFormat.Finite(file, step.Required("meanRemainders"), features), axes, variances, totalVariance, rank);
    }

    private static double[] ReadVariances(SavedFile file, SavedField step, int count, out double total)
    {
        var field = step.Required("variances");
        var variances = PipelineFormat.Finite(file, field, count);
        var sum = 0.0;
        for (var k = 0; k < count; k++)
        {
            if (variances[k] <= 0 || !double.IsNormal(variances[k]) || (k > 0 && variances[k] > variances[k - 1]))
            {
                throw field.Invalid("positive numbers in descending order");
            }

            sum += variances[k];
        }

        // A fit adds the same variances in the same order, and then those of the axes that it leaves out.
        var totalField = step.Required("totalVariance");
        total = totalField.FiniteNumber();
        return total >= sum ? variances : throw totalField.Invalid("at least the sum of the variances");
    }

    private static void Write(StepWriter writer, KMeansModel model)
    {
        writer.Json.WriteString("kind", KMeansKind);
        writer.Json.WriteNumber("clusters", model.ClusterCount);
        SavedJson.WriteFiniteNumber(writer.Json, "sumOfSquaredDistances", model.SumOfSquaredDistances);
        writer.Json.WriteNumber("iterations", model.Iterations);
        writer.WriteMatrix("centers", "centers", model.State, model.FeatureCount);
    }

    private static KMeansModel ReadModel(SavedFile file, SavedField step, int columns)
    {
        step.CheckObject("kind", "clusters", "sumOfSquaredDistances", "iterations", "centers");
        var clusters = PositiveInteger(step, "clusters");
        var iterations = PositiveInteger(step, "iterations");
        var sum = step.Required("sumOfSquaredDistances");
        return sum.FiniteNumber() >= 0
            ? new KMeansModel(PipelineFormat.Finite(file, step.Required("centers"), clusters, columns), columns,
                sum.FiniteNumber(), iterations)
            : throw sum.Invalid("a number that is not negative");
    }

    private static int PositiveInteger(SavedField step, string name)
    {
        var field = step.Required(name);
        return field.Integer<int>() is > 0 and var number ? number : throw field.Invalid("a positive number");
    }
}
