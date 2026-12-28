// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Writes and reads the <c>axiotypic.binary-classifier</c> format: a classifier for two labels, with a
/// standardizer or a column scaler before it, or alone.</summary>
/// <remarks>One format serves dense and sparse features, because one fitted classifier can take both.</remarks>
internal static class BinaryClassifierFormat
{
    private const string LogisticKind = "logistic";
    private const string PositiveShareKind = "positiveShare";

    // How far the share may be from the probability that its log odds give, as a part of the share. Rounding gives less.
    private const double ShareTolerance = 1e-12;

    private static readonly SavedFormat s_format = new("axiotypic.binary-classifier", 1, SavedElementType.Float64);

    /// <param name="model">A dense or a sparse classification model. No interface covers both.</param>
    public static SavedTrainingData TrainingDataOf(object model)
    {
        _ = Supported(model);
        return SavedTrainingData.None;
    }

    /// <summary>Writes a pipeline for dense features.</summary>
    public static void Save(Stream destination, FittedStandardizer standardizer, IBinaryClassificationModel model,
        SavedFileLimits limits, LabelRule? rule = null) =>
        Save(destination, Supported(model), limits, rule, standardizer.FeatureCount,
            writer => PipelineFormat.Write(writer, standardizer));

    /// <summary>Writes a pipeline for sparse features.</summary>
    public static void Save(Stream destination, FittedSparseScaler scaler, ISparseBinaryClassificationModel model,
        SavedFileLimits limits, LabelRule? rule = null) =>
        Save(destination, Supported(model), limits, rule, scaler.FeatureCount,
            writer => SparsePipelineFormat.Write(writer, scaler));

    /// <summary>Writes a model alone.</summary>
    public static void Save(Stream destination, LogisticClassificationModel model, SavedFileLimits limits,
        LabelRule? rule = null) => Save(destination, model, limits, rule, model.FeatureCount, null);

    public static FittedClassificationPipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : IBinaryClassificationModel
    {
        var (transform, model) = Load(source, limits);
        return transform is FittedStandardizer standardizer
            ? new FittedClassificationPipeline<TModel>(standardizer, As<TModel>(model))
            : throw OtherMethod(transform);
    }

    public static FittedSparseClassificationPipeline<TModel> LoadSparsePipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseBinaryClassificationModel
    {
        var (transform, model) = Load(source, limits);
        return transform is FittedSparseScaler scaler
            ? new FittedSparseClassificationPipeline<TModel>(scaler, As<TModel>(model))
            : throw OtherMethod(transform);
    }

    public static LogisticClassificationModel LoadLogistic(Stream source, SavedFileLimits limits)
    {
        var (transform, model) = Load(source, limits);
        return transform is null ? (LogisticClassificationModel)model : throw OtherMethod(transform);
    }

    private static BinaryClassificationModel Supported(object model) => model switch
    {
        LogisticClassificationModel logistic => logistic,
        PositiveShareClassificationModel share => share,
        _ => throw SavedFileError.Save(SavedFileError.UnknownStep, $"The model '{model.GetType().Name}' has no saved form."),
    };

    private static void Save(Stream destination, BinaryClassificationModel model, SavedFileLimits limits,
        LabelRule? rule, int features, Action<StepWriter>? writeTransform)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (model.FeatureCount != features)
        {
            // An application's classifier can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            var writer = new StepWriter(json, arrays);
            json.WriteStartObject();
            PipelineFormat.WriteStart(json, s_format, features);
            Write(json, rule ?? model.LabelRule);
            json.WriteStartArray("steps");
            if (writeTransform is not null)
            {
                json.WriteStartObject();
                writeTransform(writer);
                json.WriteEndObject();
            }

            json.WriteStartObject();
            Write(writer, model);
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        SavedFile.Write(destination, s_format, SavedTrainingData.None, writer => writer.WriteRawValue(content.WrittenSpan),
            arrays, limits);
    }

    // The transform is a FittedStandardizer, a FittedSparseScaler or null. Without one, the model is always logistic.
    private static (object? Transform, BinaryClassificationModel Model) Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content, "labelRule");
        var kinds = steps.Items(step => PipelineFormat.KindOf(step) is var kind && kind is PipelineFormat.StandardizerKind or
            SparsePipelineFormat.ScalerKind or LogisticKind or PositiveShareKind
                ? kind
                : throw PipelineFormat.UnknownStep(step, kind));
        if (kinds is not ([LogisticKind] or
            [PipelineFormat.StandardizerKind or SparsePipelineFormat.ScalerKind, LogisticKind or PositiveShareKind]))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, $"This library reads one '{LogisticKind}' step, " +
                $"or one standardizer or scaler and then one classifier, at {steps.Path}.");
        }

        var labelRule = ReadLabelRule(file.Content.Required("labelRule"));
        object? transform = kinds[0] switch
        {
            PipelineFormat.StandardizerKind => PipelineFormat.ReadStandardizer(file, steps.At(0), features),
            SparsePipelineFormat.ScalerKind => SparsePipelineFormat.ReadScaler(file, steps.At(0), features),
            _ => null,
        };
        var last = steps.At(kinds.Length - 1);
        BinaryClassificationModel model = kinds[^1] == LogisticKind
            ? ReadLogistic(file, last, features, labelRule)
            : ReadPositiveShare(last, features, labelRule);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        return (transform, model);
    }

    private static TModel As<TModel>(BinaryClassificationModel model) => model is TModel typed
        ? typed
        : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{model.GetType().Name}', not a '{typeof(TModel).Name}'.");

    private static FormatException OtherMethod(object? transform) => SavedFileError.Load(SavedFileError.UnsupportedContent,
        transform switch
        {
            FittedStandardizer => "The file holds a pipeline for dense features. Load it with " +
                $"{nameof(Pipeline)}.{nameof(Pipeline.LoadClassifier)}.",
            FittedSparseScaler => "The file holds a pipeline for sparse features. Load it with " +
                $"{nameof(SparsePipeline)}.{nameof(SparsePipeline.LoadClassifier)}.",
            _ => "The file holds a model alone. Load it with " +
                $"{nameof(LogisticClassificationModel)}.{nameof(LogisticClassificationModel.Load)}.",
        });

    private static void Write(Utf8JsonWriter json, LabelRule rule)
    {
        json.WriteStartObject("labelRule");
        SavedJson.WriteFiniteNumber(json, "positiveLabel", rule.PositiveLabel);
        SavedJson.WriteFiniteNumber(json, "negativeLabel", rule.NegativeLabel);
        SavedJson.WriteFiniteNumber(json, "threshold", rule.Threshold);
        json.WriteBoolean("tieIsPositive", rule.TieIsPositive);
        json.WriteEndObject();
    }

    private static LabelRule ReadLabelRule(SavedField field)
    {
        field.CheckObject("positiveLabel", "negativeLabel", "threshold", "tieIsPositive");
        var positive = field.Required("positiveLabel").FiniteNumber();
        var negative = field.Required("negativeLabel");
        if (negative.FiniteNumber() == positive)
        {
            throw negative.Invalid("a label that differs from the positive one");
        }

        var threshold = field.Required("threshold");
        return threshold.FiniteNumber() is >= 0 and <= 1
            ? new LabelRule(positive, negative.FiniteNumber(), threshold.FiniteNumber(), field.Required("tieIsPositive").Boolean())
            : throw threshold.Invalid("a number from 0 to 1");
    }

    private static void Write(StepWriter writer, BinaryClassificationModel model)
    {
        if (model is PositiveShareClassificationModel share)
        {
            writer.Json.WriteString("kind", PositiveShareKind);
            SavedJson.WriteFiniteNumber(writer.Json, "positiveShare", share.PositiveShare);
            SavedJson.WriteFiniteNumber(writer.Json, "logOdds", share.LogOdds);
            return;
        }

        var logistic = (LogisticClassificationModel)model;
        var (centerLogOdds, centers, slopes) = logistic.State;
        writer.Json.WriteString("kind", LogisticKind);
        SavedJson.WriteFiniteNumber(writer.Json, "penalty", logistic.Penalty);
        SavedJson.WriteFiniteNumber(writer.Json, "centerLogOdds", centerLogOdds);
        writer.WriteArray("centers", "centers", centers);
        writer.WriteArray("slopes", "slopes", slopes);
        writer.Json.WriteNumber("iterations", logistic.Iterations);
        SavedJson.WriteFiniteNumber(writer.Json, "errorBound", logistic.ErrorBound);
    }

    private static LogisticClassificationModel ReadLogistic(SavedFile file, SavedField step, int features, LabelRule labelRule)
    {
        step.CheckObject("kind", "penalty", "centerLogOdds", "centers", "slopes", "iterations", "errorBound");
        var (penalty, iterations, errorBound) = PipelineFormat.ReadFit(step);
        var model = new LogisticClassificationModel(step.Required("centerLogOdds").FiniteNumber(),
            PipelineFormat.Finite(file, step.Required("centers"), features),
            PipelineFormat.Finite(file, step.Required("slopes"), features), labelRule, penalty, iterations, errorBound);
        return double.IsFinite(model.Intercept)
            ? model
            : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The intercept at {step.Path} is too large.");
    }

    private static PositiveShareClassificationModel ReadPositiveShare(SavedField step, int features, LabelRule labelRule)
    {
        step.CheckObject("kind", "positiveShare", "logOdds");
        var shareField = step.Required("positiveShare");
        var share = shareField.FiniteNumber();
        if (share is < 0 or > 1)
        {
            throw shareField.Invalid("a number from 0 to 1");
        }

        // The methods for the log odds and for the probability must not contradict each other.
        var logOdds = step.Required("logOdds");
        Span<double> probability = [logOdds.FiniteNumber()];
        LogOdds.ToProbabilities(probability);
        // Both labels can have weight even when their ratio makes the share round to an endpoint.
        if (share is 0 or 1 && probability[0] != share)
        {
            throw shareField.Invalid("the probability given by the log odds");
        }

        return Math.Abs(probability[0] - share) <= ShareTolerance * share
            ? new PositiveShareClassificationModel(features, labelRule, share, logOdds.FiniteNumber())
            : throw logOdds.Invalid("the log odds of the share");
    }
}
