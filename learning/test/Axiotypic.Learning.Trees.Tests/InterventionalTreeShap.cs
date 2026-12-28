// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Trees;

// A test-only implementation for shallow trees with one input per column.
// Laberge and Pequignot, https://arxiv.org/abs/2209.15123
internal sealed record InterventionalTreeShap(double BaseValue, double[] Predictions, double[] Values, long NodeVisits)
{
    internal static InterventionalTreeShap Explain(IRegressionModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var baseline = model.Predict(reference).Average();
        var predictions = model.Predict(rows);
        var width = model.FeatureCount;
        var values = new double[predictions.Length * width];
        var count = (int)reference.Lengths[0];
        var walk = new Walk(model, reference.AsReadOnlyTensorSpan(), rows.AsReadOnlyTensorSpan());
        for (var row = 0; row < predictions.Length; row++)
        {
            var totals = values.AsSpan(row * width, width);
            for (var other = 0; other < count; other++)
            {
                walk.AddPair(row, other, totals);
            }

            for (var column = 0; column < width; column++)
            {
                totals[column] /= count;
            }
        }

        return new InterventionalTreeShap(baseline, predictions, values, walk.Visits);
    }

    // A leaf gives the same share to every column that must come from the query, and a
    // second (negative) share to every column that must still come from the reference.
    private readonly record struct Shares(double Query, double Reference);

    private ref struct Walk
    {
        private readonly ReadOnlySpan<TreeNode> _tree;
        private readonly ReadOnlySpan<BoostedNode> _forest;
        private readonly ReadOnlySpan<int> _roots;
        private readonly ReadOnlyTensorSpan<double> _reference;
        private readonly ReadOnlyTensorSpan<double> _rows;
        private readonly sbyte[] _source;
        private int _row;
        private int _other;
        private Span<double> _totals;

        internal Walk(IRegressionModel model, ReadOnlyTensorSpan<double> reference, ReadOnlyTensorSpan<double> rows)
        {
            _reference = reference;
            _rows = rows;
            _source = new sbyte[model.FeatureCount];
            if (model is RegressionTreeModel tree)
            {
                _tree = tree.Nodes;
            }
            else if (model is BoostedTreesRegressionModel forest)
            {
                _forest = forest.Nodes;
                _roots = forest.Roots;
            }
            else
            {
                throw new ArgumentException("Expected a regression tree or boosted trees.", nameof(model));
            }
        }

        internal long Visits { get; private set; }

        internal void AddPair(int row, int other, Span<double> totals)
        {
            _row = row;
            _other = other;
            _totals = totals;
            if (!_tree.IsEmpty)
            {
                Visit(0, 0, 0, 1);
            }

            // The boosting start is already in the predictions. It never changes with a split.
            foreach (var root in _roots)
            {
                Visit(root, 0, 0, 1);
            }
        }

        private Shares Visit(int index, int queryCount, int referenceCount, double probability)
        {
            Visits++;
            var node = ReadNode(index);
            if (node.Left == 0)
            {
                var weighted = probability * node.Number;
                return new Shares(queryCount == 0 ? 0 : weighted / queryCount,
                    referenceCount == 0 ? 0 : -weighted / referenceCount);
            }

            var column = node.Column;
            var query = Child(node, _rows[_row, column]);
            var reference = Child(node, _reference[_other, column]);
            if (query == reference)
            {
                return Visit(query, queryCount, referenceCount, probability);
            }

            // A repeated split must respect the earlier choice of source for this column.
            if (_source[column] != 0)
            {
                return Visit(_source[column] > 0 ? query : reference, queryCount, referenceCount, probability);
            }

            // Among the constrained columns, all query columns must precede all reference columns.
            // The probability is 1 / choose(q + r, q). Update that fraction without factorials.
            var next = queryCount + referenceCount + 1;
            _source[column] = 1;
            var included = Visit(query, queryCount + 1, referenceCount, probability * (queryCount + 1) / next);
            _source[column] = -1;
            var excluded = Visit(reference, queryCount, referenceCount + 1, probability * (referenceCount + 1) / next);
            _source[column] = 0;
            _totals[column] += included.Query + excluded.Reference;
            return new Shares(included.Query + excluded.Query, included.Reference + excluded.Reference);
        }

        private readonly BoostedNode ReadNode(int index)
        {
            if (_tree.IsEmpty)
            {
                return _forest[index];
            }

            ref readonly var node = ref _tree[index];
            return new BoostedNode(node.Left == 0 ? node.Value : node.Threshold, node.Left, node.Column, node.MissingLeft);
        }

        private static int Child(BoostedNode node, double value) =>
            (double.IsNaN(value) ? node.MissingLeft : value <= node.Number) ? node.Left : node.Left + 1;
    }
}
