// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Writes and reads the <c>axiotypic.item-bank</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class ItemBankFormat
{
    // How the values of an item give the chance of a yes. A bank from a Rasch fit uses it too, with equal discriminations.
    private const string TwoParameterLogistic = "twoParameterLogistic";

    private const string Normal = "normal";
    private const string Mixture = "mixture";
    private const string BentNormal = "bentNormal";

    // How far a number may be from another way to work it out. Rounding stays far below this.
    private const double Rounding = 1e-9;

    private static readonly SavedFormat s_format = new("axiotypic.item-bank", 1, SavedElementType.Float64);

    public static void Save(Stream destination, ItemBank bank, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        CheckNames(bank);
        SavedFile.Write(destination, s_format, bank.TrainingData, json => Write(json, bank, prefix: ""), GetArrays(bank, prefix: ""),
            limits);
    }

    public static ItemBank Load(Stream source, SavedFileLimits limits)
    {
        var file = ReadFile(source, s_format, limits);
        return Read(file, file.Content);
    }

    /// <summary>Reads a file that cannot hold training data.</summary>
    public static SavedFile ReadFile(Stream source, SavedFormat format, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, format, limits);
        return file.TrainingData == SavedTrainingData.None ? file : throw SavedFileError.Load(SavedFileError.InvalidValue,
            "The file says that it holds training data, but this format holds none.");
    }

    /// <summary>Rejects a name that a file cannot hold, before anything is written.</summary>
    public static void CheckNames(ItemBank bank)
    {
        for (var item = 0; item < bank.Items.Count; item++)
        {
            SavedJson.CheckText(bank.Items[item].Name, FormattableString.Invariant($"The name of the item at place {item}"));
        }
    }

    /// <summary>Gets the arrays that <see cref="Write"/> refers to.</summary>
    public static SavedArray[] GetArrays(ItemBank bank, string prefix) =>
    [
        SavedArray.Create<double>(prefix + "discrimination", bank.Items.Select(item => item.Discrimination).ToArray(), bank.Items.Count),
        SavedArray.Create<double>(prefix + "difficulty", bank.Items.Select(item => item.Difficulty).ToArray(), bank.Items.Count),
    ];

    /// <summary>Writes a bank as one JSON object.</summary>
    /// <param name="json">The writer.</param>
    /// <param name="bank">The bank.</param>
    /// <param name="prefix">The start of the name of each array.</param>
    public static void Write(Utf8JsonWriter json, ItemBank bank, string prefix)
    {
        json.WriteStartObject();
        s_format.Write(json);
        json.WriteString("model", TwoParameterLogistic);
        json.WriteStartArray("items");
        foreach (var item in bank.Items)
        {
            json.WriteStringValue(item.Name);
        }

        json.WriteEndArray();
        SavedJson.WriteReference(json, "discrimination", prefix + "discrimination");
        SavedJson.WriteReference(json, "difficulty", prefix + "difficulty");
        json.WriteStartObject("prior");
        WritePrior(json, bank.Prior);
        json.WriteEndObject();
        json.WriteEndObject();
    }

    /// <summary>Reads a bank from its JSON object and the arrays of its file.</summary>
    public static ItemBank Read(SavedFile file, SavedField content)
    {
        _ = s_format.Check(content);
        content.CheckObject("format", "version", "model", "items", "discrimination", "difficulty", "prior");
        var model = content.Required("model");
        if (model.Text() != TwoParameterLogistic)
        {
            throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {model.Path} is unknown.");
        }

        var items = content.Required("items");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var names = items.Items(item => ReadName(item, seen));
        if (names.Length == 0)
        {
            throw items.Invalid("at least one item");
        }

        var discrimination = ReadNumbers(file, content.Required("discrimination"), names.Length, ItemBank.IsDiscrimination,
            "numbers " + ItemBank.DiscriminationLimits);
        var difficulty = ReadNumbers(file, content.Required("difficulty"), names.Length, ItemBank.IsDifficulty,
            "numbers " + ItemBank.DifficultyLimits);
        return ItemBank.FromDifficulty(names, discrimination, difficulty).WithPrior(ReadPrior(content.Required("prior")));
    }

    /// <summary>Reads a name that is not empty and that no earlier field has.</summary>
    public static string ReadName(SavedField field, HashSet<string> seen)
    {
        var name = field.Text();
        if (name.Length == 0)
        {
            throw field.Invalid("a name");
        }

        return seen.Add(name) ? name : throw SavedFileError.Load(SavedFileError.RepeatedKey,
            $"The name at {field.Path} is already in use.");
    }

    /// <summary>Reads an array with one number for each item.</summary>
    public static double[] ReadNumbers(SavedFile file, SavedField field, int count, Predicate<double> isValid, string expected)
    {
        var numbers = file.Values<double>(field, count).ToArray();
        return Array.TrueForAll(numbers, isValid) ? numbers : throw field.Invalid(expected);
    }

    /// <summary>Reads the mean of a normal curve.</summary>
    public static double ReadMean(SavedField field) => field.FiniteNumber() is var mean && AbilityPrior.IsMean(mean)
        ? mean
        : throw field.Invalid("a mean from -1,000 to 1,000");

    /// <summary>Reads the standard deviation of a normal curve.</summary>
    public static double ReadDeviation(SavedField field) => field.FiniteNumber() is var deviation && AbilityPrior.IsDeviation(deviation)
        ? deviation
        : throw field.Invalid("a standard deviation from 0.01 to 10");

    /// <summary>Checks that two numbers differ by no more than rounding can explain.</summary>
    public static bool AreClose(double first, double second) => Math.Abs(first - second) <= Rounding;

    /// <summary>Checks that a number is the natural logarithm of a weight.</summary>
    /// <remarks>
    /// A score uses only the logarithm, so the difference must be small beside the weight, however small that is. Below about
    /// 2e-308 a double has fewer digits. There the weight can also be a few of the smallest steps away.
    /// </remarks>
    private static bool IsLogarithm(double log, double weight)
    {
        const double Steps = 4 * double.Epsilon;
        return Math.Abs(Math.Exp(log) - weight) <= Rounding * weight + Steps;
    }

    private static void WritePrior(Utf8JsonWriter json, AbilityPrior prior)
    {
        if (prior.Bend is { } bend)
        {
            json.WriteString("kind", BentNormal);
            json.WriteNumber("tilt", bend.Tilt);
            json.WriteNumber("split", bend.Split);
            json.WriteNumber("center", prior.Means[0]);
            json.WriteNumber("scale", prior.Deviations[0]);
            return;
        }

        if (prior.Weights.Length == 1)
        {
            json.WriteString("kind", Normal);
            json.WriteNumber("mean", prior.Means[0]);
            json.WriteNumber("standardDeviation", prior.Deviations[0]);
            return;
        }

        json.WriteString("kind", Mixture);
        json.WriteStartArray("curves");
        for (var curve = 0; curve < prior.Weights.Length; curve++)
        {
            json.WriteStartObject();
            json.WriteNumber("weight", prior.Weights[curve]);
            json.WriteNumber("logWeight", prior.LogWeights[curve]);
            json.WriteNumber("mean", prior.Means[curve]);
            json.WriteNumber("standardDeviation", prior.Deviations[curve]);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static AbilityPrior ReadPrior(SavedField field)
    {
        var kind = field.Required("kind");
        switch (kind.Text())
        {
            case Normal:
                field.CheckObject("kind", "mean", "standardDeviation");
                return AbilityPrior.Normal(ReadMean(field.Required("mean")), ReadDeviation(field.Required("standardDeviation")));
            case Mixture:
                field.CheckObject("kind", "curves");
                return ReadMixture(field.Required("curves"));
            case BentNormal:
                field.CheckObject("kind", "tilt", "split", "center", "scale");
                return ReadBentNormal(field);
            default:
                throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {kind.Path} is unknown.");
        }
    }

    private static AbilityPrior ReadMixture(SavedField field)
    {
        var curves = field.Items(item =>
        {
            item.CheckObject("weight", "logWeight", "mean", "standardDeviation");
            var weightField = item.Required("weight");
            var weight = weightField.FiniteNumber() is >= 0 and <= 1 and var share
                ? share
                : throw weightField.Invalid("a number from 0 to 1");
            var logField = item.Required("logWeight");
            var log = logField.FiniteNumber();
            return IsLogarithm(log, weight)
                ? (Weight: weight, Log: log, Mean: ReadMean(item.Required("mean")), Deviation: ReadDeviation(item.Required("standardDeviation")))
                : throw logField.Invalid("the natural logarithm of the weight");
        });
        if (curves.Length < 2)
        {
            throw field.Invalid("at least two curves");
        }

        return AreClose(curves.Sum(curve => curve.Weight), 1)
            ? new AbilityPrior([.. curves.Select(curve => curve.Weight)], [.. curves.Select(curve => curve.Log)],
                [.. curves.Select(curve => curve.Mean)], [.. curves.Select(curve => curve.Deviation)])
            : throw field.Invalid("weights that add up to 1");
    }

    private static AbilityPrior ReadBentNormal(SavedField field)
    {
        var (tilt, split) = (field.Required("tilt").FiniteNumber(), field.Required("split").FiniteNumber());

        // The split sets how many steps it takes to add up the curve, so check it first.
        if (!BentCurve.IsWithinLimits(tilt, split))
        {
            throw field.Invalid("a tilt from -10 to 10 and a split from -10 to 6");
        }

        var shape = new BentNormal(tilt, split);
        var expected = AbilityPrior.Bent(shape);
        var (center, scale) = (field.Required("center").FiniteNumber(), field.Required("scale").FiniteNumber());
        return AreClose(center, expected.Means[0]) && AreClose(scale, expected.Deviations[0])
            ? new AbilityPrior(shape, center, scale)
            : throw field.Invalid("the center and scale that give a mean of 0 and a standard deviation of 1");
    }
}
