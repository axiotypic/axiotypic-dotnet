// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Writes and reads the <c>axiotypic.sparse-pipeline</c> format: one regression model for sparse features, with
/// a column scaler before it or alone.</summary>
/// <remarks>It has its own name and version, so a new sparse step does not change the files of dense pipelines.</remarks>
internal static class SparsePipelineFormat
{
    private const string ScalerKind = "sparseScaler";
    private const string RidgeKind = "sparseRidge";

    private static readonly SavedFormat s_format = new("axiotypic.sparse-pipeline", 1, SavedElementType.Float64);

    public static SavedTrainingData TrainingDataOf(ISparseRegressionModel model) => model is SparseRidgeRegressionModel
        ? SavedTrainingData.None
        : throw SavedFileError.Save(SavedFileError.UnknownStep, $"The model '{model.GetType().Name}' has no saved form.");

    /// <param name="destination">Receives nothing until every check has passed.</param>
    /// <param name="scaler">The step before the model, or null for a model alone.</param>
    /// <param name="model">The model.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    public static void Save(Stream destination, FittedSparseScaler? scaler, ISparseRegressionModel model,
        SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var trainingData = TrainingDataOf(model);
        if (scaler is not null && scaler.FeatureCount != model.FeatureCount)
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            var writer = new StepWriter(json, arrays);
            json.WriteStartObject();
            PipelineFormat.WriteStart(json, s_format, model.FeatureCount);
            json.WriteStartArray("steps");
            if (scaler is not null)
            {
                json.WriteStartObject();
                json.WriteString("kind", ScalerKind);
                writer.WriteArray("scales", "scales", scaler.Scales.ToArray());
                json.WriteEndObject();
            }

            json.WriteStartObject();
            Write(writer, (SparseRidgeRegressionModel)model);
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        SavedFile.Write(destination, s_format, trainingData, writer => writer.WriteRawValue(content.WrittenSpan), arrays,
            limits);
    }

    public static FittedSparsePipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseRegressionModel
    {
        var (scaler, model) = Load(source, limits);
        if (scaler is null)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a model alone. Load it with {nameof(SparseRidgeRegressionModel)}.Load.");
        }

        return model is TModel typed
            ? new FittedSparsePipeline<TModel>(scaler, typed)
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a '{model.GetType().Name}', not a '{typeof(TModel).Name}'.");
    }

    public static SparseRidgeRegressionModel LoadModel(Stream source, SavedFileLimits limits)
    {
        var (scaler, model) = Load(source, limits);
        return scaler is null
            ? model
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a pipeline with a scaler. Load it with {nameof(SparsePipeline)}.Load.");
    }

    private static (FittedSparseScaler? Scaler, SparseRidgeRegressionModel Model) Load(Stream source,
        SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content);
        var count = steps.Count();
        var position = 0;
        foreach (var item in steps.Value.EnumerateArray())
        {
            var step = steps.At(item, position++);
            var kind = PipelineFormat.KindOf(step);
            if (kind is not (ScalerKind or RidgeKind))
            {
                throw PipelineFormat.UnknownStep(step, kind);
            }
        }

        if (count is not (1 or 2) || PipelineFormat.KindOf(steps.At(count - 1)) != RidgeKind ||
            (count == 2 && PipelineFormat.KindOf(steps.At(0)) != ScalerKind))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"This library reads one model, or one scaler and then one model, at {steps.Path}.");
        }

        var scaler = count == 2 ? ReadScaler(file, steps.At(0), features) : null;
        var model = ReadRidge(file, steps.At(count - 1), features);
        PipelineFormat.CheckTrainingData(file, TrainingDataOf(model));
        return (scaler, model);
    }

    private static FittedSparseScaler ReadScaler(SavedFile file, SavedField step, int features)
    {
        step.CheckObject("kind", "scales");
        var field = step.Required("scales");
        var scales = PipelineFormat.Finite(file, field, features);

        // A fit accepts no smaller scale.
        return Array.TrueForAll(scales, scale => scale > 0 && double.IsNormal(scale))
            ? new FittedSparseScaler(scales)
            : throw field.Invalid("positive numbers that are not subnormal");
    }

    private static void Write(StepWriter writer, SparseRidgeRegressionModel model)
    {
        var (intercept, interceptExponent, slopes, slopeExponent) = model.State;
        writer.Json.WriteString("kind", RidgeKind);
        SavedJson.WriteFiniteNumber(writer.Json, "penalty", model.Penalty);
        SavedJson.WriteFiniteNumber(writer.Json, "intercept", intercept);
        writer.Json.WriteNumber("interceptExponent", interceptExponent);
        writer.WriteArray("slopes", "slopes", slopes);
        writer.Json.WriteNumber("slopeExponent", slopeExponent);
        writer.Json.WriteNumber("iterations", model.Iterations);
        SavedJson.WriteFiniteNumber(writer.Json, "errorBound", model.ErrorBound);
    }

    private static SparseRidgeRegressionModel ReadRidge(SavedFile file, SavedField step, int features)
    {
        step.CheckObject("kind", "penalty", "intercept", "interceptExponent", "slopes", "slopeExponent", "iterations",
            "errorBound");
        var penalty = step.Required("penalty");
        if (penalty.FiniteNumber() <= 0)
        {
            throw penalty.Invalid("a positive number");
        }

        var iterations = step.Required("iterations");
        if (iterations.Integer<int>() < 0)
        {
            throw iterations.Invalid("a number that is not negative");
        }

        var errorBound = step.Required("errorBound");
        if (errorBound.FiniteNumber() < 0)
        {
            throw errorBound.Invalid("a number that is not negative");
        }

        var intercept = step.Required("intercept").FiniteNumber();
        var slopes = PipelineFormat.Finite(file, step.Required("slopes"), features);
        var (interceptExponent, slopeExponent) = (Exponent("interceptExponent"), Exponent("slopeExponent"));
        try
        {
            return new SparseRidgeRegressionModel(intercept, interceptExponent, slopes, slopeExponent,
                penalty.FiniteNumber(), iterations.Integer<int>(), errorBound.FiniteNumber());
        }
        catch (OverflowException)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"A coefficient at {step.Path} is too large.");
        }

        int Exponent(string name)
        {
            var field = step.Required(name);
            return field.Integer<int>() is >= -PipelineFormat.LargestExponent and <= PipelineFormat.LargestExponent and var exponent
                ? exponent
                : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The exponent at {field.Path} is out of range.");
        }
    }
}
