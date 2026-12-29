// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Writes and reads the <c>axiotypic.boosted-trees</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class BoostedTreesFormat
{
    private static readonly SavedFormat s_format = new("axiotypic.boosted-trees", 1,
        SavedElementType.Float64, SavedElementType.Int32, SavedElementType.Bool);

    public static void Save(Stream destination, BoostedTreesRegressionModel model, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (model.Categories.Count > 0)
        {
            throw new NotSupportedException("A model with a column marked as a category cannot be saved yet.");
        }

        var nodes = model.Nodes.ToArray();
        List<SavedArray> arrays = [SavedArray.Create<double>("gains", model.TotalGains.ToArray(), model.FeatureCount)];

        // An array cannot be empty, so a model without trees leaves these out.
        if (nodes.Length > 0)
        {
            arrays.Add(SavedArray.Create<int>("roots", model.Roots.ToArray(), model.TreeCount));
            arrays.Add(SavedArray.Create<double>("numbers", Array.ConvertAll(nodes, node => node.Number), nodes.Length));
            arrays.Add(SavedArray.Create<int>("children", Array.ConvertAll(nodes, node => node.Left), nodes.Length));
            arrays.Add(SavedArray.Create<int>("columns", Array.ConvertAll(nodes, node => node.Column), nodes.Length));
            arrays.Add(SavedArray.Create<bool>("missingLeft", Array.ConvertAll(nodes, node => node.MissingLeft), nodes.Length));
        }

        SavedFile.Write(destination, s_format, model.TrainingData, Write, arrays, limits);

        void Write(Utf8JsonWriter json)
        {
            json.WriteStartObject();
            s_format.Write(json);
            json.WriteNumber("features", model.FeatureCount);
            json.WriteNumber("nodes", nodes.Length);
            json.WriteNumber("trees", model.TreeCount);
            SavedJson.WriteFiniteNumber(json, "start", model.StartingValue);
            foreach (var array in arrays)
            {
                SavedJson.WriteReference(json, array.Name, array.Name);
            }

            json.WriteEndObject();
        }
    }

    public static BoostedTreesRegressionModel Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var content = file.Content;
        content.CheckObject("format", "version", "features", "nodes", "trees", "start", "gains", "roots", "numbers",
            "children", "columns", "missingLeft");
        var features = Count("features", 1);
        var nodeCount = Count("nodes", 0);
        var start = content.Required("start").FiniteNumber();
        var gains = file.Values<double>(content.Required("gains"), features).ToArray();
        if (!Array.TrueForAll(gains, gain => gain >= 0))
        {
            throw content.Required("gains").Invalid("numbers that are not negative");
        }

        var trees = Count("trees", 0);
        if (nodeCount == 0 && trees == 0)
        {
            foreach (var name in (ReadOnlySpan<string>)["roots", "numbers", "children", "columns", "missingLeft"])
            {
                if (content.Optional(name) is { } extra)
                {
                    throw extra.Invalid("no array, because the model has no trees");
                }
            }

            return Create([], []);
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
        return Create(roots, nodes);

        BoostedTreesRegressionModel Create(int[] roots, BoostedNode[] nodes)
        {
            var model = new BoostedTreesRegressionModel(start, roots, nodes, gains, null);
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
