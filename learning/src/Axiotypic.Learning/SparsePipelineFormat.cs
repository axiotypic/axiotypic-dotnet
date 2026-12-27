// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Writes and reads two formats. A file of <c>axiotypic.sparse-pipeline</c> holds one regression model for sparse
/// features, with a column scaler before it or alone. A file of <c>axiotypic.text-pipeline</c> starts with a word counter,
/// and the same steps follow.</summary>
/// <remarks>Each has its own name and version, so a new kind of step does not change the files of the others.</remarks>
internal static class SparsePipelineFormat
{
    private const string WordsKind = "wordCounter";
    private const string ScalerKind = "sparseScaler";
    private const string RidgeKind = "sparseRidge";

    private static readonly SavedFormat s_format = new("axiotypic.sparse-pipeline", 1, SavedElementType.Float64);
    private static readonly SavedFormat s_textFormat = new("axiotypic.text-pipeline", 1, SavedElementType.Float64);

    public static SavedTrainingData TrainingDataOf(ISparseRegressionModel model) => model is SparseRidgeRegressionModel
        ? SavedTrainingData.None
        : throw SavedFileError.Save(SavedFileError.UnknownStep, $"The model '{model.GetType().Name}' has no saved form.");

    /// <param name="destination">Receives nothing until every check has passed.</param>
    /// <param name="scaler">The step before the model, or null for a model alone.</param>
    /// <param name="model">The model.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    /// <param name="words">The first step, or null for a pipeline that starts from counts.</param>
    public static void Save(Stream destination, FittedSparseScaler? scaler, ISparseRegressionModel model,
        SavedFileLimits limits, FittedWordCounter? words = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var trainingData = TrainingDataOf(model);
        if ((scaler is not null && scaler.FeatureCount != model.FeatureCount) ||
            (words is not null && words.FeatureCount != model.FeatureCount))
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        var format = words is null ? s_format : s_textFormat;
        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            var writer = new StepWriter(json, arrays);
            json.WriteStartObject();
            PipelineFormat.WriteStart(json, format, model.FeatureCount);
            json.WriteStartArray("steps");
            if (words is not null)
            {
                json.WriteStartObject();
                json.WriteString("kind", WordsKind);
                json.WriteString("unicodeVersion", words.UnicodeVersion.ToString());
                json.WriteStartArray("words");
                foreach (var word in words.Words)
                {
                    json.WriteStringValue(word);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            if (scaler is not null)
            {
                json.WriteStartObject();
                json.WriteString("kind", ScalerKind);
                writer.WriteArray("scales", "scales", scaler.State);
                json.WriteEndObject();
            }

            json.WriteStartObject();
            Write(writer, (SparseRidgeRegressionModel)model);
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        SavedFile.Write(destination, format, trainingData, writer => writer.WriteRawValue(content.WrittenSpan), arrays,
            limits);
    }

    public static FittedSparsePipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseRegressionModel
    {
        var (_, scaler, model) = Load(source, s_format, limits);
        return scaler is null
            ? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a model alone. Load it with {nameof(SparseRidgeRegressionModel)}.Load.")
            : new FittedSparsePipeline<TModel>(scaler, As<TModel>(model));
    }

    public static FittedTextPipeline<TModel> LoadTextPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseRegressionModel
    {
        var (words, scaler, model) = Load(source, s_textFormat, limits);
        return new FittedTextPipeline<TModel>(words!, scaler, As<TModel>(model));
    }

    public static SparseRidgeRegressionModel LoadModel(Stream source, SavedFileLimits limits)
    {
        var (_, scaler, model) = Load(source, s_format, limits);
        return scaler is null
            ? model
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a pipeline with a scaler. Load it with {nameof(SparsePipeline)}.Load.");
    }

    private static TModel As<TModel>(ISparseRegressionModel model) => model is TModel typed
        ? typed
        : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{model.GetType().Name}', not a '{typeof(TModel).Name}'.");

    // The words are null in a sparse pipeline, and never in a text pipeline.
    private static (FittedWordCounter? Words, FittedSparseScaler? Scaler, SparseRidgeRegressionModel Model) Load(
        Stream source, SavedFormat format, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, format, limits);
        var hasWords = format == s_textFormat;
        var (features, steps) = PipelineFormat.ReadStart(file.Content);
        var kinds = steps.Items(step => PipelineFormat.KindOf(step) is var kind &&
            (kind is ScalerKind or RidgeKind || (hasWords && kind == WordsKind))
                ? kind
                : throw PipelineFormat.UnknownStep(step, kind));
        var first = hasWords ? 1 : 0;
        if (hasWords && (kinds.Length == 0 || kinds[0] != WordsKind))
        {
            throw Unsupported();
        }

        var hasScaler = kinds[first..] switch
        {
            [RidgeKind] => false,
            [ScalerKind, RidgeKind] => true,
            _ => throw Unsupported(),
        };
        var words = hasWords ? ReadWords(steps.At(0), features) : null;
        var scaler = hasScaler ? ReadScaler(file, steps.At(first), features) : null;
        var model = ReadRidge(file, steps.At(kinds.Length - 1), features);
        PipelineFormat.CheckTrainingData(file, TrainingDataOf(model));
        return (words, scaler, model);

        FormatException Unsupported() => SavedFileError.Load(SavedFileError.UnsupportedContent, hasWords
            ? $"This library reads one word counter, then perhaps one scaler, and then one model at {steps.Path}."
            : $"This library reads one model, or one scaler and then one model, at {steps.Path}.");
    }

    private static FittedWordCounter ReadWords(SavedField step, int features)
    {
        step.CheckObject("kind", "unicodeVersion", "words");
        var versionField = step.Required("unicodeVersion");
        var versionText = versionField.Text();

        // Only the text that Save writes. A version without a third number has a build of -1.
        if (!Version.TryParse(versionText, out var version) || version is not { Build: >= 0, Revision: -1 } ||
            version.ToString() != versionText)
        {
            throw versionField.Invalid("a version of Unicode with three numbers");
        }

        var field = step.Required("words");
        if (field.Count() != features)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"Expected {features} words at {field.Path}.");
        }

        // No text could match a word in another form, so its slope would have no effect.
        var words = field.Items(item => item.Text() is var word && WordReader.IsFoldedWord(word)
            ? word
            : throw item.Invalid(version == WordCounter.CurrentUnicodeVersion ? "one word in lower case"
                : $"one word in lower case by the rules of Unicode {WordCounter.CurrentUnicodeVersion}, not {version} as in the file,"));
        for (var i = 1; i < words.Length; i++)
        {
            if (string.CompareOrdinal(words[i - 1], words[i]) >= 0)
            {
                throw field.At(i).Invalid("a word that comes after the previous one");
            }
        }

        return new FittedWordCounter(words, version);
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
