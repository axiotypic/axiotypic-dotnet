// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// Writes and reads the <c>axiotypic.item-response-fit</c> format. See <c>docs/saved-files.md</c> for its fields.
/// </summary>
internal static class ItemFitFormat
{
    private const string BankPrefix = "bank.";

    private static readonly SavedFormat s_format =
        new("axiotypic.item-response-fit", 1, SavedElementType.Float64, SavedElementType.Int32);

    private static readonly (ItemModel Value, string Word)[] s_models =
        [(ItemModel.Rasch, "rasch"), (ItemModel.TwoParameter, "twoParameter")];

    private static readonly (AbilityShape Value, string Word)[] s_shapes =
        [(AbilityShape.Normal, "normal"), (AbilityShape.Estimated, "estimated")];

    private static readonly (UnresolvedReason Value, string Word)[] s_reasons =
    [
        (UnresolvedReason.TooFewAnswers, "tooFewAnswers"),
        (UnresolvedReason.UnlimitedDiscrimination, "unlimitedDiscrimination"),
        (UnresolvedReason.FlatLikelihood, "flatLikelihood"),
        (UnresolvedReason.NoPositiveDiscrimination, "noPositiveDiscrimination"),
    ];

    public static void Save(Stream destination, ItemFit fit, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var bank = fit.Bank;
        ItemBankFormat.CheckNames(bank);
        for (var group = 0; group < fit.Groups.Count; group++)
        {
            SavedJson.CheckText(fit.Groups[group].Name, FormattableString.Invariant($"The name of the group at place {group}"));
        }

        for (var item = 0; item < fit.Unresolved.Count; item++)
        {
            SavedJson.CheckText(fit.Unresolved[item].Name,
                FormattableString.Invariant($"The name of the item set aside at place {item}"));
        }

        var count = fit.Items.Count;
        List<SavedArray> arrays =
        [
            .. ItemBankFormat.GetArrays(bank, BankPrefix),
            SavedArray.Create<int>("answers", fit.Items.Select(item => item.AnswerCount).ToArray(), count),
            SavedArray.Create<int>("yesAnswers", fit.Items.Select(item => item.YesCount).ToArray(), count),
        ];
        if (fit.HasErrors)
        {
            AddErrors("discriminationErrors", item => item.DiscriminationError);
            AddErrors("difficultyErrors", item => item.DifficultyError);
        }

        SavedFile.Write(destination, s_format, fit.TrainingData, json => Write(json, fit, bank), arrays, limits);

        // The reader rejects an error that is not finite, so do not write a file that nobody can load.
        void AddErrors(string name, Func<FittedItem, double> getError)
        {
            var errors = fit.Items.Select(getError).ToArray();
            if (!Array.TrueForAll(errors, IsError))
            {
                throw SavedFileError.Save(SavedFileError.InvalidValue, $"The numbers in '{name}' must be finite and not negative.");
            }

            arrays.Add(SavedArray.Create<double>(name, errors, count));
        }
    }

    public static ItemFit Load(Stream source, SavedFileLimits limits)
    {
        var file = ItemBankFormat.ReadFile(source, s_format, limits);
        var content = file.Content;
        content.CheckObject("format", "version", "model", "shape", "people", "nodes", "linkedSets", "logLikelihood", "bank",
            "discriminationErrors", "difficultyErrors", "answers", "yesAnswers", "groups", "unresolved");
        var model = ReadWord(content.Required("model"), s_models);
        var shape = ReadWord(content.Required("shape"), s_shapes);
        var people = ReadCount(content.Required("people"), 1, int.MaxValue);
        var bankField = content.Required("bank");
        var bank = ItemBankFormat.Read(file, bankField);
        CheckItems(bankField, bank, model);
        var linkedSets = ReadCount(content.Required("linkedSets"), 1, bank.Items.Count);
        var groups = ReadGroups(content, people);
        CheckPrior(content, bank.Prior, shape, groups);
        var (discriminationErrors, difficultyErrors) = ReadErrors(file, content, bank, model, ItemFit.GivesErrors(shape, groups.Length));
        var items = ReadItems(file, content, bank, people, discriminationErrors, difficultyErrors);
        return new ItemFit(model, shape, items, groups, ReadUnresolved(content, bank), bank.Prior,
            content.Required("logLikelihood").FiniteNumber(), people, ReadCount(content.Required("nodes"), 1, int.MaxValue), linkedSets);
    }

    private static void Write(Utf8JsonWriter json, ItemFit fit, ItemBank bank)
    {
        json.WriteStartObject();
        s_format.Write(json);
        json.WriteString("model", GetWord(fit.Model, s_models));
        json.WriteString("shape", GetWord(fit.Shape, s_shapes));
        json.WriteNumber("people", fit.PersonCount);
        json.WriteNumber("nodes", fit.NodeCount);
        json.WriteNumber("linkedSets", fit.LinkedSetCount);
        SavedJson.WriteFiniteNumber(json, "logLikelihood", fit.LogLikelihood);
        json.WritePropertyName("bank");
        ItemBankFormat.Write(json, bank, BankPrefix);
        if (fit.HasErrors)
        {
            SavedJson.WriteReference(json, "discriminationErrors", "discriminationErrors");
            SavedJson.WriteReference(json, "difficultyErrors", "difficultyErrors");
        }

        SavedJson.WriteReference(json, "answers", "answers");
        SavedJson.WriteReference(json, "yesAnswers", "yesAnswers");
        if (fit.Groups.Count > 0)
        {
            json.WriteStartArray("groups");
            foreach (var group in fit.Groups)
            {
                json.WriteStartObject();
                json.WriteString("name", group.Name);
                json.WriteNumber("people", group.PersonCount);
                json.WriteNumber("mean", group.Mean);
                json.WriteNumber("standardDeviation", group.StandardDeviation);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        if (fit.Unresolved.Count > 0)
        {
            json.WriteStartArray("unresolved");
            foreach (var item in fit.Unresolved)
            {
                json.WriteStartObject();
                json.WriteString("name", item.Name);
                json.WriteString("reason", GetWord(item.Reason, s_reasons));
                json.WriteNumber("answers", item.AnswerCount);
                json.WriteNumber("yesAnswers", item.YesCount);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        json.WriteEndObject();
    }

    private static void CheckItems(SavedField field, ItemBank bank, ItemModel model)
    {
        var fewest = ItemResponseModel.GetFewestItems(model);
        if (bank.Items.Count < fewest)
        {
            throw field.Required("items").Invalid($"at least {fewest} items");
        }

        if (model == ItemModel.Rasch && bank.Items.Any(item => item.Discrimination != bank.Items[0].Discrimination))
        {
            throw field.Required("discrimination").Invalid("one value for all items of a Rasch fit");
        }
    }

    /// <summary>Checks that the prior of the bank is the one that a fit with this shape and these groups gives.</summary>
    private static void CheckPrior(SavedField content, AbilityPrior prior, AbilityShape shape, ImmutableArray<AbilityGroup> groups)
    {
        if (shape == AbilityShape.Estimated && !groups.IsEmpty)
        {
            throw content.Required("groups").Invalid("no groups, because the fit estimated the shape of ability");
        }

        // One group has the mean and the spread of everyone.
        if (groups is [var only] && !(ItemBankFormat.AreClose(only.Mean, 0) && ItemBankFormat.AreClose(only.StandardDeviation, 1)))
        {
            throw content.Required("groups").Invalid("a mean of 0 and a standard deviation of 1 for the only group");
        }

        var expected = groups.Length > 1
            ? AbilityPrior.Mixture(groups.Select(group => (double)group.PersonCount), groups.Select(group => group.Mean),
                groups.Select(group => group.StandardDeviation))
            : AbilityPrior.StandardNormal;
        if (shape == AbilityShape.Estimated ? prior.Bend is null : !AreSameCurves(prior, expected))
        {
            throw content.Required("bank").Required("prior").Invalid("the curve that the shape and the groups of the fit give");
        }

        if (groups.Length > 1 && !HaveTheScaleOfAFit(groups))
        {
            throw content.Required("groups").Invalid("a mean of 0 and a standard deviation of 1 over everyone");
        }

        static bool HaveTheScaleOfAFit(ImmutableArray<AbilityGroup> groups)
        {
            var people = groups.Sum(group => (double)group.PersonCount);
            var mean = groups.Sum(group => group.PersonCount * group.Mean) / people;
            var variance = groups.Sum(group => group.PersonCount * (group.StandardDeviation * group.StandardDeviation +
                (group.Mean - mean) * (group.Mean - mean))) / people;
            return ItemBankFormat.AreClose(mean, 0) && ItemBankFormat.AreClose(Math.Sqrt(variance), 1);
        }

        static bool AreSameCurves(AbilityPrior first, AbilityPrior second)
        {
            if (first.Bend is not null || !first.Means.SequenceEqual(second.Means) || !first.Deviations.SequenceEqual(second.Deviations))
            {
                return false;
            }

            // The logarithms of small weights show a difference that the weights do not.
            for (var curve = 0; curve < first.LogWeights.Length; curve++)
            {
                if (!ItemBankFormat.AreClose(first.LogWeights[curve], second.LogWeights[curve]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private static ImmutableArray<AbilityGroup> ReadGroups(SavedField content, int people)
    {
        if (content.Optional("groups") is not { } field)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var groups = field.Items(item =>
        {
            item.CheckObject("name", "people", "mean", "standardDeviation");
            return new AbilityGroup(ItemBankFormat.ReadName(item.Required("name"), seen),
                ReadCount(item.Required("people"), 1, people), ItemBankFormat.ReadMean(item.Required("mean")),
                ItemBankFormat.ReadDeviation(item.Required("standardDeviation")));
        });

        // The sum of an empty list is zero, and a fit has at least one person.
        if (groups.Sum(group => (long)group.PersonCount) != people)
        {
            throw field.Invalid("groups that together have all the people");
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(groups);
    }

    private static ImmutableArray<FittedItem> ReadItems(SavedFile file, SavedField content, ItemBank bank, int people,
        double[]? discriminationErrors, double[]? difficultyErrors)
    {
        var count = bank.Items.Count;
        var answersField = content.Required("answers");
        var answers = file.Values<int>(answersField, count).Span;
        var yesField = content.Required("yesAnswers");
        var yes = file.Values<int>(yesField, count).Span;
        var items = new FittedItem[count];
        var total = 0L;
        for (var i = 0; i < items.Length; i++)
        {
            if (answers[i] < 1 || answers[i] > people)
            {
                throw answersField.Invalid("from one answer to an item to one from each person");
            }

            if (yes[i] < 0 || yes[i] > answers[i])
            {
                throw yesField.Invalid("no more yes answers to an item than answers");
            }

            total += answers[i];
            var item = bank.Items[i];
            items[i] = new FittedItem(item.Name, item.Discrimination, item.Difficulty, discriminationErrors?[i] ?? double.NaN,
                difficultyErrors?[i] ?? double.NaN, answers[i], yes[i]);
        }

        return total >= people
            ? ImmutableCollectionsMarshal.AsImmutableArray(items)
            : throw answersField.Invalid("at least one answer from each person");
    }

    /// <summary>Reads the standard errors, and checks that they are there only if the fit gives them.</summary>
    private static (double[]? Discrimination, double[]? Difficulty) ReadErrors(SavedFile file, SavedField content, ItemBank bank,
        ItemModel model, bool givesErrors)
    {
        const string Discrimination = "discriminationErrors";
        const string Difficulty = "difficultyErrors";
        if (!givesErrors)
        {
            return (content.Optional(Discrimination) ?? content.Optional(Difficulty)) is { } field
                ? throw field.Invalid("no errors, because the fit has several groups or an estimated shape of ability")
                : (null, null);
        }

        var (discrimination, difficulty) = (Read(Discrimination), Read(Difficulty));

        // The items of a Rasch fit share one discrimination, so they share its error too.
        return model != ItemModel.Rasch || Array.TrueForAll(discrimination, error => error == discrimination[0])
            ? (discrimination, difficulty)
            : throw content.Required(Discrimination).Invalid("one value for all items of a Rasch fit");

        double[] Read(string name) => ItemBankFormat.ReadNumbers(file, content.Required(name), bank.Items.Count, IsError,
            "finite numbers that are not negative");
    }

    private static bool IsError(double error) => error >= 0 && double.IsFinite(error);

    private static ImmutableArray<UnresolvedItem> ReadUnresolved(SavedField content, ItemBank bank)
    {
        if (content.Optional("unresolved") is not { } field)
        {
            return [];
        }

        var seen = bank.Items.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        var items = field.Items(item =>
        {
            item.CheckObject("name", "reason", "answers", "yesAnswers");
            var answers = ReadCount(item.Required("answers"), 0, int.MaxValue);
            return new UnresolvedItem(ItemBankFormat.ReadName(item.Required("name"), seen), ReadWord(item.Required("reason"), s_reasons),
                answers, ReadCount(item.Required("yesAnswers"), 0, answers));
        });
        return items.Length > 0 ? ImmutableCollectionsMarshal.AsImmutableArray(items) : throw field.Invalid("at least one item");
    }

    private static int ReadCount(SavedField field, int smallest, int largest) => field.Integer<int>() is var count &&
        count >= smallest && count <= largest
            ? count
            : throw field.Invalid(FormattableString.Invariant($"a whole number from {smallest} to {largest}"));

    private static string GetWord<T>(T value, (T Value, string Word)[] words) where T : struct, Enum =>
        words.Single(item => item.Value.Equals(value)).Word;

    private static T ReadWord<T>(SavedField field, (T Value, string Word)[] words) where T : struct, Enum
    {
        var text = field.Text();
        foreach (var (value, word) in words)
        {
            if (word == text)
            {
                return value;
            }
        }

        throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {field.Path} is unknown.");
    }
}
