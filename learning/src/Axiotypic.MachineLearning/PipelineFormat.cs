// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads the <c>axiotypic.pipeline</c> format: a standardizer, then one regression model.</summary>
/// <remarks>The steps form a closed list. A file can only name one of them, and never a .NET type.</remarks>
internal static class PipelineFormat
{
    public const string StandardizerKind = "standardizer";
    public const string RidgeKind = "ridge";
    private const string LeastSquaresKind = "ordinaryLeastSquares";
    private const string MeanKind = "mean";
    private const string ElementType = "float64";

    // Powers of two for the units of a column. The library writes values near those of a double, which lie between
    // -1074 and 1023. A wider range could make a prediction build very long integers.
    public const int LargestExponent = 2048;

    // Version 2 added the total weight to the sums of ridge.
    private static readonly SavedFormat s_format = new("axiotypic.pipeline", 2,
        SavedElementType.Float64, SavedElementType.Int64, SavedElementType.Int32, SavedElementType.UInt8);

    public static SavedTrainingData TrainingDataOf(IRegressionModel model) => TryGetTrainingData(model, out var value)
        ? value
        : throw NoSavedForm(model);

    /// <summary>Gets what a file keeps from the training rows, or returns false if the model has no saved form.</summary>
    public static bool TryGetTrainingData(IRegressionModel model, out SavedTrainingData value)
    {
        SavedTrainingData? found = model switch
        {
            RidgeRegressionModel { Coefficients: not null } => SavedTrainingData.Derived,
            RidgeRegressionModel or OrdinaryLeastSquaresRegressionModel or MeanRegressionModel => SavedTrainingData.None,
            _ => null,
        };
        value = found.GetValueOrDefault();
        return found.HasValue;
    }

    /// <summary>Gets the error for a final model that no format with steps can hold.</summary>
    public static NotSupportedException NoSavedForm(object model) =>
        SavedFileError.Save(SavedFileError.UnknownStep, $"The model '{model.GetType().Name}' has no saved form.");

    public static void Save(Stream destination, FittedStandardizer standardizer, IRegressionModel model,
        SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var trainingData = TrainingDataOf(model);
        if (model.FeatureCount != standardizer.FeatureCount)
        {
            // An application's regressor can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        WriteFile(destination, s_format, trainingData, limits, standardizer.FeatureCount, null,
            writer => Write(writer, standardizer), writer => Write(writer, model));
    }

    /// <summary>Writes a file with steps. The destination receives nothing until every check has passed.</summary>
    /// <param name="destination">Receives the file.</param>
    /// <param name="format">The format.</param>
    /// <param name="trainingData">What the file keeps from the training rows.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    /// <param name="features">The number of features of every step.</param>
    /// <param name="writeOthers">Writes the fields that the format has beside those of every format with steps, or null.</param>
    /// <param name="steps">Each writes the fields of one step. A null stands for a step that the file does not have.</param>
    public static void WriteFile(Stream destination, SavedFormat format, SavedTrainingData trainingData,
        SavedFileLimits limits, int features, Action<Utf8JsonWriter>? writeOthers,
        params ReadOnlySpan<Action<StepWriter>?> steps)
    {
        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            var writer = new StepWriter(json, arrays);
            json.WriteStartObject();
            format.Write(json);
            json.WriteNumber("features", features);
            json.WriteString("elementType", ElementType);
            writeOthers?.Invoke(json);
            json.WriteStartArray("steps");
            foreach (var step in steps)
            {
                if (step is not null)
                {
                    json.WriteStartObject();
                    step(writer);
                    json.WriteEndObject();
                }
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        SavedFile.Write(destination, format, trainingData, writer => writer.WriteRawValue(content.WrittenSpan), arrays,
            limits);
    }

    public static FittedPipeline<TModel> Load<TModel>(Stream source, SavedFileLimits limits)
        where TModel : IRegressionModel
    {
        var file = SavedFile.Read(source, s_format, limits);
        var version = s_format.Check(file.Content);
        var (features, steps) = ReadStart(file.Content);
        var kinds = ReadKinds(steps, 2, StandardizerKind, RidgeKind, LeastSquaresKind, MeanKind);
        if (kinds is not [StandardizerKind, not StandardizerKind])
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"This library reads one standardizer and then one model at {steps.Path}.");
        }

        var standardizer = ReadStandardizer(file, steps.At(0), features);
        IRegressionModel model = kinds[1] switch
        {
            RidgeKind => RidgeFormat.Read(file, steps.At(1), features, version),
            LeastSquaresKind => ReadLeastSquares(file, steps.At(1), features),
            _ => new MeanRegressionModel(features, ReadMean(steps.At(1))),
        };
        CheckTrainingData(file, TrainingDataOf(model));
        return new FittedPipeline<TModel>(standardizer, As<TModel>(model));
    }

    /// <summary>Checks that a file holds the type of model that the caller asked for.</summary>
    public static TModel As<TModel>(object model) => model is TModel typed
        ? typed
        : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{model.GetType().Name}', not a '{typeof(TModel).Name}'.");

    /// <summary>Reads the first fields that <see cref="WriteFile"/> writes, and finds the steps.</summary>
    /// <param name="content">The saved object.</param>
    /// <param name="others">The fields that the format has beside these. The caller reads them.</param>
    public static (int Features, SavedField Steps) ReadStart(SavedField content, params ReadOnlySpan<string> others)
    {
        content.CheckObject(["format", "version", "features", "elementType", "steps", .. others]);
        var features = content.Required("features").Integer<int>();
        if (features < 1)
        {
            throw content.Required("features").Invalid("a positive number");
        }

        var elementType = content.Required("elementType");
        return elementType.Text() == ElementType
            ? (features, content.Required("steps"))
            : throw SavedFileError.Load(SavedFileError.UnknownType, $"Expected '{ElementType}' at {elementType.Path}.");
    }

    public static void CheckTrainingData(SavedFile file, SavedTrainingData expected)
    {
        if (file.TrainingData != expected)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue,
                "The file does not say correctly what it keeps from the training rows.");
        }
    }

    /// <summary>Gets an array of finite numbers.</summary>
    public static double[] Finite(SavedFile file, SavedField field, params ReadOnlySpan<int> shape)
    {
        var values = file.Values<double>(field, shape).ToArray();
        return Array.TrueForAll(values, double.IsFinite) ? values : throw field.Invalid("finite numbers");
    }

    /// <summary>Gets an array of finite numbers, or null if the field is absent.</summary>
    public static double[]? OptionalFinite(SavedFile file, SavedField step, string name, int count) =>
        step.Optional(name) is { } field ? Finite(file, field, count) : null;

    /// <summary>Gets what an iterative fit with a penalty reports about itself.</summary>
    public static (double Penalty, int Iterations, double ErrorBound) ReadFit(SavedField step)
    {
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
        return errorBound.FiniteNumber() >= 0
            ? (penalty.FiniteNumber(), iterations.Integer<int>(), errorBound.FiniteNumber())
            : throw errorBound.Invalid("a number that is not negative");
    }

    public static string KindOf(SavedField step) => step.Required("kind").Text();

    // Report unknown steps even in an unsupported order. An overlong sequence cannot match any
    // supported order, so check its names without retaining them and return an empty sequence.
    public static string[] ReadKinds(SavedField steps, int maxSteps, params ReadOnlySpan<string> supported)
    {
        var count = steps.Count();
        var kinds = count <= maxSteps ? new string[count] : [];
        var position = 0;
        foreach (var element in steps.Value.EnumerateArray())
        {
            var step = steps.At(element, position);
            var kind = KindOf(step);
            if (!supported.Contains(kind))
            {
                throw UnknownStep(step, kind);
            }

            if (position < kinds.Length)
            {
                kinds[position] = kind;
            }

            position++;
        }

        return kinds;
    }

    // Quote only a short, plain name, because the text can come from anyone.
    public static FormatException UnknownStep(SavedField step, string kind) => SavedFileError.Load(
        SavedFileError.UnknownStep, $"This library has no step '{(SavedArray.IsName(kind) ? kind : "?")}'. See {step.Path}.");

    public static void Write(StepWriter writer, FittedStandardizer standardizer)
    {
        var (means, scales, remainders, multipliers) = standardizer.State;
        writer.Json.WriteString("kind", StandardizerKind);
        writer.WriteArray("means", "means", means);
        writer.WriteArray("scales", "scales", scales);
        writer.WriteOptional("meanRemainders", "meanRemainders", remainders);
        writer.WriteOptional("multipliers", "multipliers", multipliers);
    }

    public static FittedStandardizer ReadStandardizer(SavedFile file, SavedField step, int features)
    {
        step.CheckObject("kind", "means", "scales", "meanRemainders", "multipliers");
        return new FittedStandardizer(Finite(file, step.Required("means"), features), Positive("scales")!,
            OptionalFinite(file, step, "meanRemainders", features),
            step.Optional("multipliers") is null ? null : Positive("multipliers"));

        double[] Positive(string name)
        {
            var values = Finite(file, step.Required(name), features);
            return Array.TrueForAll(values, value => value > 0) ? values : throw step.Required(name).Invalid("positive numbers");
        }
    }

    private static void Write(StepWriter writer, IRegressionModel model)
    {
        switch (model)
        {
            case RidgeRegressionModel ridge:
                writer.Json.WriteString("kind", RidgeKind);
                RidgeFormat.Write(writer, ridge);
                break;
            case OrdinaryLeastSquaresRegressionModel leastSquares:
                writer.Json.WriteString("kind", LeastSquaresKind);
                Write(writer, leastSquares.Predictor);
                break;
            case MeanRegressionModel mean:
                writer.Json.WriteString("kind", MeanKind);
                SavedJson.WriteFiniteNumber(writer.Json, "mean", mean.Mean);
                break;
        }
    }

    private static void Write(StepWriter writer, MultipleLinearRegressionPredictor predictor)
    {
        var estimates = predictor.Estimates;
        SavedJson.WriteFiniteNumber(writer.Json, "responseOrigin", estimates.ResponseOrigin);
        writer.Json.WriteNumber("responseExponent", estimates.ResponseExponent);
        writer.WriteArray("coefficients", "coefficients", estimates.Coefficients);
        writer.WriteArray("weights", "weights", estimates.Weights);
        writer.WriteOptional("smallWeights", "smallWeights", estimates.SmallWeights);
        writer.WriteArray("origins", "origins", predictor.Origins);
        writer.WriteArray("exponents", "exponents", predictor.Exponents);
    }

    private static OrdinaryLeastSquaresRegressionModel ReadLeastSquares(SavedFile file, SavedField step, int features)
    {
        step.CheckObject("kind", "responseOrigin", "responseExponent", "coefficients", "weights", "smallWeights",
            "origins", "exponents");
        var count = CoefficientCount(step, features);
        var responseExponent = step.Required("responseExponent");
        var exponents = file.Values<int>(step.Required("exponents"), count).ToArray();
        if (responseExponent.Integer<int>() is < -LargestExponent or > LargestExponent ||
            exponents.AsSpan().ContainsAnyExceptInRange(-LargestExponent, LargestExponent))
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An exponent at {step.Path} is out of range.");
        }

        var estimates = new LeastSquares.Estimates(Finite(file, step.Required("coefficients"), count),
            Finite(file, step.Required("weights"), count), OptionalFinite(file, step, "smallWeights", count),
            step.Required("responseOrigin").FiniteNumber(), responseExponent.Integer<int>());
        return new OrdinaryLeastSquaresRegressionModel(new MultipleLinearRegressionPredictor(estimates, intercept: true,
            Finite(file, step.Required("origins"), count), exponents));
    }

    private static double ReadMean(SavedField step)
    {
        step.CheckObject("kind", "mean");
        return step.Required("mean").FiniteNumber();
    }

    /// <summary>Adds one for the intercept.</summary>
    public static int CoefficientCount(SavedField step, int features) => features < Array.MaxLength
        ? features + 1
        : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The step at {step.Path} has too many features.");
}

/// <summary>Writes the fields of a step and collects its arrays.</summary>
internal readonly struct StepWriter(Utf8JsonWriter json, List<SavedArray> arrays, string prefix = "")
{
    public Utf8JsonWriter Json { get; } = json;

    /// <summary>Returns a writer for the same file that puts a prefix before the name of each array.</summary>
    public StepWriter WithPrefix(string prefix) => new(Json, arrays, prefix);

    /// <summary>Writes a reference to an array with one dimension.</summary>
    public void WriteArray<T>(string field, string name, T[] values) where T : unmanaged =>
        WriteArray(field, name, values, values.Length);

    /// <summary>Writes a reference to an array. The last dimension varies fastest.</summary>
    public void WriteArray<T>(string field, string name, T[] values, params ReadOnlySpan<int> shape) where T : unmanaged
    {
        name = prefix + name;
        SavedJson.WriteReference(Json, field, name);
        arrays.Add(SavedArray.Create<T>(name, values, shape));
    }

    /// <summary>Writes a reference to an array with two dimensions, which holds one complete row after another.</summary>
    public void WriteMatrix(string field, string name, double[] values, int columns)
    {
        name = prefix + name;
        SavedJson.WriteReference(Json, field, name);
        arrays.Add(SavedArray.Create<double>(name, values, values.Length / columns, columns));
    }

    public void WriteOptional(string field, string name, double[]? values)
    {
        if (values is not null)
        {
            WriteArray(field, name, values);
        }
    }
}
