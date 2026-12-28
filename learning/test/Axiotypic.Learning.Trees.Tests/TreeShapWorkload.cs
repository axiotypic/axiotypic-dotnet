// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.Trees;

// Build complete trees directly. This fixes the actual path length and keeps fitting out
// of both the timer and the process memory measurement. Only the tree tests see the nodes.
internal sealed record TreeShapWorkload(IRegressionModel Model, Tensor<double> Reference, Tensor<double> Queries)
{
    internal static TreeShapWorkload Create(int width, int depth, int trees, int references)
    {
        var random = new Philox(41);
        var leaves = 1 << depth;
        var size = 2 * leaves - 1;
        var roots = new int[trees];
        var nodes = new BoostedNode[trees * size];
        for (var tree = 0; tree < trees; tree++)
        {
            var root = tree * size;
            roots[tree] = root;
            for (var i = 0; i < leaves - 1; i++)
            {
                var level = int.Log2(i + 1);
                var column = (5 * tree + level) % width;
                nodes[root + i] = new BoostedNode(0.25 + 0.5 * random.NextDouble(), root + 2 * i + 1,
                    column, random.NextDouble() < 0.5);
            }

            for (var i = leaves - 1; i < size; i++)
            {
                nodes[root + i] = new BoostedNode(2 * random.NextDouble() - 1, 0, 0, false);
            }
        }

        const double start = 5;
        IRegressionModel model;
        if (trees == 1)
        {
            var single = new TreeNode[size];
            for (var i = 0; i < size; i++)
            {
                var node = nodes[i];
                single[i] = node.Left == 0
                    ? new TreeNode(1, start + node.Number)
                    : new TreeNode(leaves >> int.Log2(i + 1), 0, node.Left, node.Column, node.Number, node.MissingLeft);
            }

            model = new RegressionTreeModel(width, single);
        }
        else
        {
            model = new BoostedTreesRegressionModel(start, roots, nodes, new double[width], report: null);
        }

        return new TreeShapWorkload(model, Matrix(references, 42), Matrix(4, 43));

        // Narrower matrices and smaller references take prefixes of the same 64-column data.
        Tensor<double> Matrix(int rows, ulong seed)
        {
            var generator = new Philox(seed);
            var data = new double[rows * width];
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < 64; column++)
                {
                    var value = generator.NextDouble();
                    if (column < width)
                    {
                        data[row * width + column] = value < 1.0 / 16 ? double.NaN : value;
                    }
                }
            }

            return Tensor.Create(data, [rows, width]);
        }
    }
}
