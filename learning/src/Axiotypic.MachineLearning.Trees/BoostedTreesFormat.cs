// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Writes and reads the <c>axiotypic.boosted-trees</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class BoostedTreesFormat
{
    private const string KeyType = "int32";
    private const string Comparer = "default";

    private static readonly SavedFormat s_format = CreateFormat(1);

    // Version 2 adds columns of categories. A regression model without one still gives a file of version 1, which older code
    // can read.
    private static readonly SavedFormat s_categoryFormat = CreateFormat(2);

    // Version 3 holds a classifier. It adds the label rule, and its columns of categories are optional.
    private static readonly SavedFormat s_classifierFormat = CreateFormat(3);

    /// <summary>Writes a classifier if there is a label rule, and a regression model otherwise.</summary>
    public static void Save(Stream destination, BoostedEnsemble model, LabelRule? labelRule, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var format = labelRule is not null ? s_classifierFormat : model.Categories.Count > 0 ? s_categoryFormat : s_format;
        var nodes = model.Nodes.ToArray();
        List<SavedArray> arrays = [SavedArray.Create<double>("gains", model.TotalGains.ToArray(), model.FeatureCount)];

        // An array cannot be empty, so a model without trees leaves these out.
        if (nodes.Length > 0)
        {
            arrays.Add(SavedArray.Create<int>("roots", model.Roots.ToArray(), model.Roots.Length));
            arrays.Add(SavedArray.Create<double>("numbers", Array.ConvertAll(nodes, node => node.Number), nodes.Length));
            arrays.Add(SavedArray.Create<int>("children", Array.ConvertAll(nodes, node => node.Left), nodes.Length));
            arrays.Add(SavedArray.Create<int>("columns", Array.ConvertAll(nodes, node => node.Column), nodes.Length));
            arrays.Add(SavedArray.Create<bool>("missingLeft", Array.ConvertAll(nodes, node => node.MissingLeft), nodes.Length));
        }

        if (model.CategorySets.Length > 0)
        {
            var keysLeft = GetKeysLeft(model, limits.MaxFileBytes - arrays.Sum(array => array.ByteLength));
            arrays.Add(SavedArray.Create<bool>("keysLeft", keysLeft, keysLeft.Length));
        }

        SavedFile.Write(destination, format, model.TrainingData, Write, arrays, limits);

        void Write(Utf8JsonWriter json)
        {
            json.WriteStartObject();
            format.Write(json);
            json.WriteNumber("features", model.FeatureCount);
            json.WriteNumber("nodes", nodes.Length);
            json.WriteNumber("trees", model.Roots.Length);
            SavedJson.WriteFiniteNumber(json, "start", model.Start);
            if (labelRule is not null)
            {
                BinaryClassifierFormat.Write(json, labelRule);
            }

            if (model.Categories.Count > 0)
            {
                WriteCategories(json, model.Categories);
            }

            foreach (var array in arrays)
            {
                SavedJson.WriteReference(json, array.Name, array.Name);
            }

            json.WriteEndObject();
        }
    }

    public static BoostedTreesRegressionModel LoadRegression(Stream source, SavedFileLimits limits)
    {
        var (file, version) = Read(source, limits);
        return version != s_classifierFormat.Version
            ? new BoostedTreesRegressionModel(ReadEnsemble(file, version), null)
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds a classifier. Load it with " +
                $"{nameof(BoostedTreesClassificationModel)}.{nameof(BoostedTreesClassificationModel.Load)}.");
    }

    public static BoostedTreesClassificationModel LoadClassifier(Stream source, SavedFileLimits limits)
    {
        var (file, version) = Read(source, limits);
        if (version != s_classifierFormat.Version)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds a regression model. Load it with " +
                $"{nameof(BoostedTreesRegressionModel)}.{nameof(BoostedTreesRegressionModel.Load)}.");
        }

        var labelRule = BinaryClassifierFormat.ReadLabelRule(file.Content.Required("labelRule"));
        return new BoostedTreesClassificationModel(ReadEnsemble(file, version), labelRule, null);
    }

    private static SavedFormat CreateFormat(int version) => new("axiotypic.boosted-trees", version,
        SavedElementType.Float64, SavedElementType.Int32, SavedElementType.Bool);

    private static (SavedFile File, int Version) Read(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_classifierFormat, limits);
        return (file, s_classifierFormat.Check(file.Content));
    }

    // Reads everything but the label rule.
    private static BoostedEnsemble ReadEnsemble(SavedFile file, int version)
    {
        var content = file.Content;
        content.CheckObject(["format", "version", "features", "nodes", "trees", "start", "gains", "roots", "numbers",
            "children", "columns", "missingLeft",
            .. version >= s_categoryFormat.Version ? (ReadOnlySpan<string>)["categories", "keysLeft"] : [],
            .. version == s_classifierFormat.Version ? (ReadOnlySpan<string>)["labelRule"] : []]);
        var features = Count("features", 1);
        var nodeCount = Count("nodes", 0);
        var start = content.Required("start").FiniteNumber();
        var gains = file.Values<double>(content.Required("gains"), features).ToArray();
        if (!Array.TrueForAll(gains, gain => gain >= 0))
        {
            throw content.Required("gains").Invalid("numbers that are not negative");
        }

        // CheckObject has refused the fields of categories in version 1. Version 2 always has a column of categories.
        var columnsOfCategories = version == s_categoryFormat.Version
            ? content.Required("categories") : content.Optional("categories");
        var encoder = new CategoryEncoder(features,
            columnsOfCategories is { } categories ? ReadCategories(categories, features) : []);
        var trees = Count("trees", 0);
        if (nodeCount == 0 && trees == 0)
        {
            foreach (var name in (ReadOnlySpan<string>)["roots", "numbers", "children", "columns", "missingLeft",
                "keysLeft"])
            {
                if (content.Optional(name) is { } extra)
                {
                    throw extra.Invalid("no array, because the model has no trees");
                }
            }

            return Create([], [], []);
        }

        var roots = file.Values<int>(content.Required("roots"), trees).ToArray();
        var numbers = PipelineFormat.Finite(file, content.Required("numbers"), nodeCount);
        var children = file.Values<int>(content.Required("children"), nodeCount).Span;
        var columns = file.Values<int>(content.Required("columns"), nodeCount).Span;
        var missingLeft = file.Values<bool>(content.Required("missingLeft"), nodeCount).Span;
        var nodes = new BoostedNode[nodeCount];
        for (var i = 0; i < nodes.Length; i++)
        {
            nodes[i] = new BoostedNode(numbers[i], children[i], columns[i], missingLeft[i]);
        }

        CheckTrees(content, roots, nodes, features);

        // A model of numbers needs no list of its columns, unless the file has an array that no split uses.
        return Create(roots, nodes,
            encoder.IsEmpty && content.Optional("keysLeft") is null ? [] : ReadSets(file, nodes, encoder));

        BoostedEnsemble Create(int[] roots, BoostedNode[] nodes, CategoryBins[] sets)
        {
            var model = new BoostedEnsemble(start, roots, nodes, gains, sets, encoder);
            PipelineFormat.CheckTrainingData(file, model.TrainingData);
            return model;
        }

        int Count(string name, int least)
        {
            var field = content.Required(name);
            var value = field.Integer<int>();
            return value >= least ? value : throw field.Invalid($"a number of at least {least}");
        }
    }

    private static void WriteCategories(Utf8JsonWriter json, IReadOnlyList<TrainingCategories> categories)
    {
        json.WriteStartArray("categories");
        foreach (var column in categories)
        {
            json.WriteStartObject();
            json.WriteNumber("column", column.Column);
            json.WriteString("type", KeyType);
            json.WriteString("comparer", Comparer);
            WriteNumbers("keys", column.Codes);
            if (column.PooledCodes.Count > 0)
            {
                WriteNumbers("kept", column.KeptPositions);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();

        void WriteNumbers(string name, IReadOnlyList<int> values)
        {
            json.WriteStartArray(name);
            foreach (var value in values)
            {
                json.WriteNumberValue(value);
            }

            json.WriteEndArray();
        }
    }

    // The keys are increasing, so a search finds one without a hash table, whatever numbers the file has.
    private static TrainingCategories[] ReadCategories(SavedField field, int features)
    {
        var last = -1;
        var categories = field.Items(item =>
        {
            item.CheckObject("column", "type", "comparer", "keys", "kept");
            var position = item.Required("column");
            var column = position.Integer<int>();
            if (column <= last || column >= features)
            {
                throw position.Invalid("the position of a feature, after that of the item before");
            }

            last = column;
            var type = item.Required("type");
            if (type.Text() != KeyType)
            {
                throw SavedFileError.Load(SavedFileError.UnknownType, $"Expected '{KeyType}' at {type.Path}.");
            }

            var comparer = item.Required("comparer");
            if (comparer.Text() != Comparer)
            {
                throw SavedFileError.Load(SavedFileError.UnsupportedComparer, $"Expected '{Comparer}' at {comparer.Path}.");
            }

            var keys = ReadIncreasing(item.Required("keys"), int.MaxValue);
            if (keys.Length <= BinnedColumn.Missing)
            {
                return item.Optional("kept") is { } extra
                    ? throw extra.Invalid($"no field, because there are at most {BinnedColumn.Missing} keys")
                    : TrainingCategories.Restore(column, keys, [.. Enumerable.Range(0, keys.Length)]);
            }

            var kept = item.Required("kept");
            var positions = ReadIncreasing(kept, keys.Length - 1);
            return positions.Length == BinnedColumn.Missing
                ? TrainingCategories.Restore(column, keys, positions)
                : throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                    $"Expected {BinnedColumn.Missing} positions at {kept.Path}.");
        });
        return categories.Length > 0 ? categories : throw field.Invalid("at least one column");
    }

    private static int[] ReadIncreasing(SavedField field, int largest)
    {
        var last = -1;
        return field.Items(item =>
        {
            var value = item.Integer<int>();
            if (value >= 0 && value == last)
            {
                throw SavedFileError.Load(SavedFileError.RepeatedKey, $"The number at {item.Path} is the same as the one before.");
            }

            return value > last && value <= largest
                ? last = value
                : throw item.Invalid($"a whole number from 0 to {largest}, in increasing order");
        });
    }

    // One value for each kept key of the column of each split on categories, in the order of the nodes. Each takes a byte, so
    // this checks the bytes that the file has left before it makes the array. SavedFile.Write checks the exact length.
    private static bool[] GetKeysLeft(BoostedEnsemble model, long bytesLeft)
    {
        var counts = CountKept(model.FeatureCount, model.Categories);
        var total = 0L;
        foreach (var node in model.Nodes)
        {
            total += node.Set > 0 ? counts[node.Column] : 0;
        }

        if (total > bytesLeft)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The file is too long.");
        }

        if (total > Array.MaxLength)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The splits on categories need too long an array.");
        }

        var keysLeft = new bool[total];
        var next = 0;
        foreach (var node in model.Nodes)
        {
            for (var bin = 0; node.Set > 0 && bin < counts[node.Column]; bin++)
            {
                keysLeft[next++] = model.CategorySets[node.Set - 1].Contains(bin);
            }
        }

        return keysLeft;
    }

    // Finds the splits on categories by their columns, and gives each its set.
    private static CategoryBins[] ReadSets(SavedFile file, BoostedNode[] nodes, CategoryEncoder encoder)
    {
        var counts = CountKept(encoder.Width, encoder.Categories);
        var splits = 0;
        var total = 0L;
        foreach (var node in nodes)
        {
            if (node.Left == 0 || counts[node.Column] < 0)
            {
                continue;
            }

            if (counts[node.Column] == 0)
            {
                throw file.Content.Required("columns").Invalid("no split on a column of categories without keys");
            }

            if (node.Number != 0)
            {
                throw file.Content.Required("numbers").Invalid("0 for each split on categories");
            }

            splits++;
            total += counts[node.Column];
        }

        if (splits == 0)
        {
            return file.Content.Optional("keysLeft") is { } extra
                ? throw extra.Invalid("no array, because the model has no split on categories")
                : [];
        }

        // No array is as long as int.MaxValue, so a total that does not fit in an int fails too.
        var keysLeft = file.Values<bool>(file.Content.Required("keysLeft"), (int)Math.Min(total, int.MaxValue)).Span;
        var sets = new CategoryBins[splits];
        var set = 0;
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (node.Left == 0 || counts[node.Column] < 0)
            {
                continue;
            }

            // As in a fit, missing, pooled and new categories go the way of missing values.
            if (node.MissingLeft)
            {
                sets[set].IncludeAll();
            }

            for (var bin = 0; bin < counts[node.Column]; bin++)
            {
                sets[set].Set(bin, keysLeft[bin]);
            }

            keysLeft = keysLeft[counts[node.Column]..];
            nodes[i] = node with { Set = ++set };
        }

        return sets;
    }

    // The number of keys that the splits on each feature tell apart, or -1 for a feature of numbers.
    private static int[] CountKept(int features, IReadOnlyList<TrainingCategories> categories)
    {
        var counts = new int[features];
        Array.Fill(counts, -1);
        foreach (var column in categories)
        {
            counts[column.Column] = column.Codes.Count - column.PooledCodes.Count;
        }

        return counts;
    }

    // A child comes after its parent and in the same tree, so every prediction ends. Each node other than a root has exactly
    // one parent, so the nodes of a tree are all in use.
    private static void CheckTrees(SavedField content, int[] roots, BoostedNode[] nodes, int features)
    {
        for (var tree = 0; tree < roots.Length; tree++)
        {
            if (tree == 0 ? roots[0] != 0 : roots[tree] <= roots[tree - 1] || roots[tree] >= nodes.Length)
            {
                throw content.Required("roots").Invalid("the first node of each tree, in increasing order from 0");
            }
        }

        var hasParent = new bool[nodes.Length];
        for (var tree = 0; tree < roots.Length; tree++)
        {
            var end = tree + 1 < roots.Length ? roots[tree + 1] : nodes.Length;
            for (var i = roots[tree]; i < end; i++)
            {
                var (_, left, column, missingLeft, _) = nodes[i];
                if (i != roots[tree] && !hasParent[i])
                {
                    throw content.Required("children").Invalid("one parent for each node that does not start a tree");
                }

                if (left == 0)
                {
                    if (column != 0)
                    {
                        throw content.Required("columns").Invalid("0 for each leaf");
                    }

                    if (missingLeft)
                    {
                        throw content.Required("missingLeft").Invalid("false for each leaf");
                    }

                    continue;
                }

                if (left <= i || left >= end - 1 || hasParent[left] || hasParent[left + 1])
                {
                    throw content.Required("children").Invalid("two later nodes of the same tree, with no other parent");
                }

                if ((uint)column >= (uint)features)
                {
                    throw content.Required("columns").Invalid("the position of a feature");
                }

                hasParent[left] = hasParent[left + 1] = true;
            }
        }
    }
}
