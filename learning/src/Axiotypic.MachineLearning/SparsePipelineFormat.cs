// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads two formats. A file of <c>axiotypic.sparse-pipeline</c> holds one regression model for sparse
/// features, with a column scaler before it or alone. A file of <c>axiotypic.text-pipeline</c> starts with a word counter,
/// and the same steps follow.</summary>
/// <remarks>Each has its own name and version, so a new kind of step does not change the files of the others.</remarks>
internal static class SparsePipelineFormat
{
    public const string WordsKind = "wordCounter";
    public const string PairsKind = "wordAndPairCounter";
    public const string ScalerKind = "sparseScaler";
    private const string RidgeKind = "sparseRidge";

    private static readonly SavedFormat s_format = new("axiotypic.sparse-pipeline", 1, SavedElementType.Float64);
    private static readonly SavedFormat s_textFormat = new("axiotypic.text-pipeline", 1, SavedElementType.Float64);

    // Version 2 counts pairs of words too. A counter without pairs still gives a file of version 1, which older code can read.
    private static readonly SavedFormat s_pairFormat = new("axiotypic.text-pipeline", 2, SavedElementType.Float64);

    public static SavedTrainingData TrainingDataOf(ISparseRegressionModel model) => model is SparseRidgeRegressionModel
        ? SavedTrainingData.None
        : throw SavedFileError.Save(SavedFileError.UnknownStep, $"The model '{model.GetType().Name}' has no saved form.");

    /// <param name="destination">Receives nothing until every check has passed.</param>
    /// <param name="scaler">The step before the model, or null for a model alone.</param>
    /// <param name="model">The model.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    /// <param name="words">The first step, or null for a pipeline that starts from counts.</param>
    /// <param name="weighter">The word weights, which have no saved form, or null.</param>
    public static void Save(Stream destination, FittedSparseScaler? scaler, ISparseRegressionModel model,
        SavedFileLimits limits, FittedWordCounter? words = null, FittedWordWeighter? weighter = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        CheckNoWeights(weighter);
        var trainingData = TrainingDataOf(model);
        if ((scaler is not null && scaler.FeatureCount != model.FeatureCount) ||
            (words is not null && words.FeatureCount != model.FeatureCount))
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        var format = words switch
        {
            null => s_format,
            { IncludesPairs: true } => s_pairFormat,
            _ => s_textFormat,
        };
        PipelineFormat.WriteFile(destination, format, trainingData, limits, model.FeatureCount, null,
            words is null ? null : writer => Write(writer, words), scaler is null ? null : writer => Write(writer, scaler),
            writer => Write(writer, (SparseRidgeRegressionModel)model));
    }

    public static void CheckNoWeights(FittedWordWeighter? weighter)
    {
        if (weighter is not null)
        {
            throw SavedFileError.Save(SavedFileError.UnknownStep, $"The step '{nameof(WordWeighter)}' has no saved form.");
        }
    }

    public static void Write(StepWriter writer, FittedWordCounter words)
    {
        var json = writer.Json;
        json.WriteString("kind", words.IncludesPairs ? PairsKind : WordsKind);
        json.WriteString("unicodeVersion", words.UnicodeVersion.ToString());
        json.WriteStartArray("words");
        foreach (var word in words.Words)
        {
            json.WriteStringValue(word);
        }

        json.WriteEndArray();
    }

    public static FittedSparsePipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseRegressionModel
    {
        var (_, scaler, model) = Load(source, s_format, limits);
        return scaler is null
            ? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a model alone. Load it with {nameof(SparseRidgeRegressionModel)}.Load.")
            : new FittedSparsePipeline<TModel>(scaler, PipelineFormat.As<TModel>(model));
    }

    public static FittedTextPipeline<TModel> LoadTextPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseRegressionModel
    {
        var (words, scaler, model) = Load(source, s_pairFormat, limits);
        return new FittedTextPipeline<TModel>(words!, scaler, PipelineFormat.As<TModel>(model));
    }

    public static SparseRidgeRegressionModel LoadModel(Stream source, SavedFileLimits limits)
    {
        var (_, scaler, model) = Load(source, s_format, limits);
        return scaler is null
            ? model
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"The file holds a pipeline with a scaler. Load it with {nameof(SparsePipeline)}.Load.");
    }

    // The words are null in a sparse pipeline, and never in a text pipeline.
    private static (FittedWordCounter? Words, FittedSparseScaler? Scaler, SparseRidgeRegressionModel Model) Load(
        Stream source, SavedFormat format, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, format, limits);
        var hasWords = format == s_pairFormat;
        var wordsKind = hasWords ? WordsKindOf(format.Check(file.Content)) : null;
        var (features, steps) = PipelineFormat.ReadStart(file.Content);
        var kinds = hasWords
            ? PipelineFormat.ReadKinds(steps, 3, WordsKind, PairsKind, ScalerKind, RidgeKind)
            : PipelineFormat.ReadKinds(steps, 2, ScalerKind, RidgeKind);
        var first = hasWords ? 1 : 0;
        if (hasWords && (kinds.Length == 0 || kinds[0] != wordsKind))
        {
            throw Unsupported();
        }

        var hasScaler = kinds.AsSpan(first) switch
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
            ? $"This library reads one '{wordsKind}', then perhaps one scaler, and then one model at {steps.Path}."
            : $"This library reads one model, or one scaler and then one model, at {steps.Path}.");
    }

    /// <summary>Gets the only first step that a version of a text format has.</summary>
    public static string WordsKindOf(int version) => version == 1 ? WordsKind : PairsKind;

    public static FittedWordCounter ReadWords(SavedField step, int features)
    {
        var includesPairs = PipelineFormat.KindOf(step) == PairsKind;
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

        // No text could match a word in another form, so its slope would have no effect. The pairs come last, because their
        // check needs the whole list.
        var words = field.Items(item => item.Text() is var word &&
            ((includesPairs && IsPair(word)) || WordReader.IsFoldedWord(word))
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

        if (includesPairs)
        {
            CheckPairs(field, words);
        }

        return new FittedWordCounter(words, version, includesPairs);
    }

    private static bool IsPair(string text) => text.Contains(FittedWordCounter.PairSeparator, StringComparison.Ordinal);

    // A fit keeps a pair only with both of its words, and the counter finds it through their columns.
    private static void CheckPairs(SavedField field, string[] words)
    {
        var singleWords = words.Where(word => !IsPair(word)).ToHashSet(StringComparer.Ordinal)
            .GetAlternateLookup<ReadOnlySpan<char>>();
        for (var i = 0; i < words.Length; i++)
        {
            var separator = words[i].IndexOf(FittedWordCounter.PairSeparator, StringComparison.Ordinal);
            if (separator >= 0 && !(singleWords.Contains(words[i].AsSpan(0, separator)) &&
                singleWords.Contains(words[i].AsSpan(separator + 1))))
            {
                throw field.At(i).Invalid("two words of this list with one space between them");
            }
        }
    }

    public static void Write(StepWriter writer, FittedSparseScaler scaler)
    {
        writer.Json.WriteString("kind", ScalerKind);
        writer.WriteArray("scales", "scales", scaler.State);
    }

    public static FittedSparseScaler ReadScaler(SavedFile file, SavedField step, int features)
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
        var (penalty, iterations, errorBound) = PipelineFormat.ReadFit(step);
        var intercept = step.Required("intercept").FiniteNumber();
        var slopes = PipelineFormat.Finite(file, step.Required("slopes"), features);
        var (interceptExponent, slopeExponent) = (Exponent("interceptExponent"), Exponent("slopeExponent"));
        try
        {
            return new SparseRidgeRegressionModel(intercept, interceptExponent, slopes, slopeExponent, penalty, iterations,
                errorBound);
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
