// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Copies a calculation with one value per row, for some of its rows.</summary>
/// <remarks>
/// A model rejects a position if any value in its density is not finite. If a density calculated every row and then
/// ignored some of them, an ignored row could still limit the parameters. The copy therefore leaves out the data and the
/// calculations that only the other rows need. Both share the parameters.
/// </remarks>
internal static class SelectedRows
{
    /// <summary>Returns the values of the given rows, in that order.</summary>
    /// <param name="values">One value per row, or one value for all rows, which stays as it is.</param>
    /// <param name="rows">The positions of the rows, from the smallest and without repeats.</param>
    internal static Expr Take(Expr values, int[] rows)
    {
        if (values.Length == 1)
        {
            return values;
        }

        var result = values.Unnamed;
        var order = CompiledModel.Order([result]);
        var labels = new int[result.Length];
        Array.Fill(labels, ElementDependencies.None);
        foreach (var row in rows)
        {
            labels[row] = 0;
        }

        var users = ElementDependencies.Users(order, result, labels, keepsVectors: true);
        var copy = new Copy();
        foreach (var node in order)
        {
            // The operation that joins the inputs of a distribution has no users of its own.
            if (users.TryGetValue(node, out var used))
            {
                copy.Add(node, [.. Enumerable.Range(0, used.Length).Where(i => used[i] != ElementDependencies.None)]);
            }
        }

        return copy.Read(result, rows);
    }

    internal static T[] Take<T>(T[] values, int[] rows) => Array.ConvertAll(rows, row => values[row]);

    private sealed class Copy
    {
        // The new node with the positions that its elements had in the old one. Null means all of them, in order.
        private readonly Dictionary<Expr, (Expr Value, int[]? Elements)> _kept = new(ReferenceEqualityComparer.Instance);

        internal void Add(Expr node, int[] elements)
        {
            if (elements.Length == 0)
            {
                return;
            }

            var isWhole = elements.Length == node.Length;
            _kept.Add(node, node.Operation switch
            {
                // The effects that no row uses still count in the sum, and the average over a new group must recognize them.
                _ when node.IsZeroSum => (node, null),
                // The sampler sets all elements of a block at once. An operation that mixes its operands needs all of them,
                // whichever results the rows use.
                Operation.Parameter or Operation.Fitted or Operation.PredictiveNormal => (node, null),
                Operation.Sum or Operation.LogSumExp or Operation.GaussianProcess or Operation.SpectralWeights or
                    Operation.ZeroSum or Operation.Custom => (Whole(node), null),
                Operation.Thresholds => Sets(node, elements, node.Left!.Length),
                // Each group has one more share than it has coordinates. The coordinates are a parameter, which stays whole.
                Operation.LogProportions => Sets(node, elements, node.Length - node.Left!.Length),
                Operation.CumulativeSum => Totals(node, [.. Enumerable.Range(0, elements[^1] + 1)]),
                _ when isWhole => (Selected(node, elements), null),
                _ => (Selected(node, elements), elements),
            });
        }

        /// <summary>Returns the given elements of an old node from the new one.</summary>
        internal Expr Read(Expr node, int[] elements)
        {
            var (value, kept) = _kept[node];
            var places = kept is null ? elements : Array.ConvertAll(elements, i => Array.BinarySearch(kept, i));
            for (var i = 0; i < places.Length; i++)
            {
                if (places[i] != i)
                {
                    return Gather(value, places);
                }
            }

            return places.Length == value.Length ? value : Gather(value, places);
        }

        private static Expr Gather(Expr value, int[] places) =>
            new(Operation.Gather, places.Length, value, indices: places);

        private Expr Whole(Expr node)
        {
            var left = _kept[node.Left!].Value;
            var right = node.Right is null ? null : _kept[node.Right].Value;
            return left == node.Left && right == node.Right ? node : new Expr(node.Operation, node.Length, left, right)
            {
                Process = node.Process,
                Weights = node.Weights,
                Function = node.Function?.WithInputs(input => _kept[input].Value),
            };
        }

        // Each total reads the elements before it, so nothing after the last total has a use.
        private (Expr, int[]?) Totals(Expr node, int[] elements)
        {
            var left = Read(node.Left!, elements);
            return elements.Length < node.Length ? (new Expr(node.Operation, elements.Length, left), elements)
                : (left == node.Left ? node : new Expr(node.Operation, node.Length, left), null);
        }

        // Each set of thresholds or shares reads its own part of each operand. The sets are side by side.
        private (Expr, int[]?) Sets(Expr node, int[] elements, int count)
        {
            var size = node.Length / count;
            int[] sets = [.. elements.Select(i => i / size).Distinct()];
            var left = Read(node.Left!, Positions(node.Left!.Length / count));
            var right = node.Right is null ? null : Read(node.Right, Positions(node.Right.Length / count));
            if (left == node.Left && right == node.Right)
            {
                return (node, null);
            }

            var kept = Positions(size);
            return (new Expr(node.Operation, kept.Length, left, right), kept.Length == node.Length ? null : kept);

            int[] Positions(int each) => [.. sets.SelectMany(set => Enumerable.Range(set * each, each))];
        }

        // Every operation needs its own line here, so that a new one cannot get its data from the wrong rows.
        // SelectedRowsTests checks that none is missing.
        private Expr Selected(Expr node, int[] elements) => node.Operation switch
        {
            Operation.Constant => elements.Length == node.Length ? node
                : new Expr(Operation.Constant, elements.Length, data: Take(node.Data!, elements)),
            Operation.Gather => Lookup(node, elements),
            Operation.Dot => Product(node, elements),
            Operation.Concat => Parts(node, elements),
            Operation.MultivariateNormal => Vectors(node, elements),
            Operation.OrderedLogistic => Answers(node, elements),
            Operation.Categorical => Unordered(node, elements),
            Operation.Multinomial or Operation.MultinomialOfLog => Categories(node, elements),
            Operation.PoissonRange or Operation.NegativeBinomial or Operation.NegativeBinomialLog => Counts(node, elements),
            Operation.BetaLogit or Operation.BetaProbit or Operation.BetaCloglog or Operation.GammaLog or
                Operation.GammaData or Operation.InverseGammaData or Operation.GammaScaleLog or Operation.GammaScaleData =>
                    ByElement(node, elements, joins: 1),
            Operation.StudentT or Operation.HalfStudentTLog => ByElement(node, elements, joins: 2),
            // These data are the bounds or the inputs of a prior, common to all elements.
            Operation.ScaledLogistic or Operation.NormalPrior => ByElement(node, elements, hasCommonData: true),
            Operation.Add or Operation.Subtract or Operation.Multiply or Operation.Divide or Operation.Negate or
                Operation.Exp or Operation.Log or Operation.Logistic or Operation.LogLogistic or
                Operation.PartialCorrelation or Operation.LogSechSquaredHalf or Operation.BetaShapeFromLogit or
                Operation.LogGamma or Operation.LogAddExp or Operation.Max or Operation.Min or Operation.Sqrt or
                Operation.Expm1 or Operation.Log1mExp or Operation.Phi or Operation.LogPhi or Operation.StudentTMean or
                Operation.HalfStudentTMean or Operation.BetaData or Operation.BetaBinomial or Operation.Binomial or
                Operation.BinomialOfLog or Operation.BinomialOfLogit or Operation.BinomialOfProbit or
                Operation.BinomialOfCloglog or Operation.InverseCloglog or Operation.LogInverseCloglog or
                Operation.CloglogSurvival or Operation.LogCloglogSurvival or Operation.BetaShapeFromCloglog or
                Operation.BetaShapeFromCloglogSurvival or Operation.Poisson or Operation.NormalData or Operation.ValueRange or
                Operation.LogProbability =>
                ByElement(node, elements),
            _ => throw new InvalidOperationException("Unknown graph operation."),
        };

        private Expr ByElement(Expr node, int[] elements, int joins = 0, bool hasCommonData = false)
        {
            var left = Operand(node.Left!);
            var right = node.Right is null ? null : Joined(node.Right, joins);
            if (elements.Length == node.Length && left == node.Left && right == node.Right)
            {
                return node;
            }

            var data = node.Data is null || hasCommonData ? node.Data : Columns(node.Data, node.Length, elements);
            return new Expr(node.Operation, elements.Length, left, right, data,
                node.Indices is null ? null : Take(node.Indices, elements))
            {
                Ranges = node.Ranges?.SelectRows(elements),
                Check = node.Check?.SelectRows(elements),
            };

            Expr Operand(Expr operand) => operand.Length == node.Length ? Read(operand, elements) : _kept[operand].Value;

            // The inputs of some distributions share one operand, which only puts them side by side.
            Expr Joined(Expr operand, int count)
            {
                if (count == 0)
                {
                    return Operand(operand);
                }

                var first = Operand(operand.Left!);
                var rest = Joined(operand.Right!, count - 1);
                return first == operand.Left && rest == operand.Right ? operand : Expr.Join(first, rest);
            }
        }

        // The counts decide which formula a model uses, and the formulas round differently. Choose it from the rows that
        // stay, as a model of those rows alone does. Otherwise a held-out count could change the draws.
        private Expr Counts(Expr node, int[] elements)
        {
            var copy = ByElement(node, elements);
            if (copy == node)
            {
                return node;
            }

            var rows = copy.Length;
            var data = copy.Data!;
            if (node.Operation == Operation.PoissonRange)
            {
                // The data are the lower limits, the factorial terms and the upper limits.
                return data.AsSpan(0, rows).SequenceEqual(data.AsSpan(2 * rows))
                    ? new Expr(Operation.Poisson, rows, copy.Left, copy.Right, data[..(2 * rows)]) : copy;
            }

            var upper = copy.Indices;
            var isExact = upper is null || upper.Select(count => (double)count).SequenceEqual(data[..rows]);
            return NegativeBinomial.LogTerms(node.Operation, copy.Left!, copy.Right!, data, isExact ? null : upper);
        }

        // The right operand has the thresholds and then the gaps. Each row has three positions in it, or -1 for none.
        private Expr Answers(Expr node, int[] elements)
        {
            var predictor = node.Left!.Length == node.Length ? Read(node.Left, elements) : _kept[node.Left].Value;
            var (bounds, kept) = _kept[node.Right!];
            if (elements.Length == node.Length && predictor == node.Left && bounds == node.Right)
            {
                return node;
            }

            var indices = Columns(node.Indices!, node.Length, elements);
            return new Expr(node.Operation, elements.Length, predictor, bounds, indices: kept is null ? indices
                : Array.ConvertAll(indices, i => i < 0 ? i : Array.BinarySearch(kept, i)));
        }

        // Each predictor is shared or has one value per row. Keep the original order of the answer labels.
        private Expr Unordered(Expr node, int[] elements)
        {
            var predictors = Array.ConvertAll(node.Categorical!.Inputs, input => DistributionInput.FromExpr(
                input.Length == 1 ? _kept[input.Unnamed].Value : Read(input.Unnamed, elements)));
            var law = new Categorical(predictors);
            if (node.Data is null)
            {
                return law.LogTerms(Take(node.Indices!, elements));
            }

            // A grouped row has one constant and one count per answer, including the reference.
            var size = predictors.Length + 1;
            int[] cells = [.. elements.SelectMany(row => Enumerable.Range(row * size, size))];
            return new Expr(node.Operation, elements.Length, Functions.Concat(law.Inputs),
                data: Take(node.Data, elements), indices: Take(node.Indices!, cells))
            { Categorical = law };
        }

        private Expr Lookup(Expr node, int[] elements)
        {
            var indices = Take(node.Indices!, elements);
            return _kept[node.Left!].Value == node.Left && elements.Length == node.Length ? node : Read(node.Left!, indices);
        }

        private Expr Product(Expr node, int[] elements)
        {
            // No row of the matrix has a coefficient other than zero.
            if (!_kept.TryGetValue(node.Left!, out var kept))
            {
                return new Expr(Operation.Constant, elements.Length, data: new double[elements.Length]);
            }

            if (elements.Length == node.Length && kept.Value == node.Left)
            {
                return node;
            }

            var columns = kept.Elements ?? [.. Enumerable.Range(0, node.Left!.Length)];
            var data = new double[checked(columns.Length * elements.Length)];
            for (var j = 0; j < columns.Length; j++)
            {
                for (var i = 0; i < elements.Length; i++)
                {
                    data[(j * elements.Length) + i] = node.Data![(columns[j] * node.Length) + elements[i]];
                }
            }

            return new Expr(Operation.Dot, elements.Length, kept.Value, data: data);
        }

        private Expr Parts(Expr node, int[] elements)
        {
            var split = node.Left!.Length;
            var first = Array.FindAll(elements, i => i < split);
            if (first.Length == elements.Length)
            {
                return Read(node.Left, elements);
            }

            var second = Array.ConvertAll(elements[first.Length..], i => i - split);
            if (first.Length == 0)
            {
                return Read(node.Right!, second);
            }

            var left = Read(node.Left, first);
            var right = Read(node.Right!, second);
            return left == node.Left && right == node.Right ? node : Expr.Join(left, right);
        }

        // Each result is the joint density of one row of measurements.
        private Expr Vectors(Expr node, int[] elements)
        {
            var normal = node.Multivariate!;
            var parameters = _kept[node.Right!].Value;
            // Otherwise the mean has one value per column, or one for all of them.
            var hasOwnMeans = node.Left!.Length == checked(node.Length * normal.Columns);
            var mean = hasOwnMeans
                ? Read(node.Left, [.. elements.SelectMany(row => Enumerable.Range(row * normal.Columns, normal.Columns))])
                : _kept[node.Left].Value;
            if (elements.Length == node.Length)
            {
                return mean == node.Left && parameters == node.Right ? node
                    : new Expr(node.Operation, node.Length, mean, parameters, indices: node.Indices) { Multivariate = normal };
            }

            // The positions of the means are side by side for each column, with -1 for a missing measurement.
            var means = Columns(node.Indices!, node.Length, elements);
            for (var i = 0; hasOwnMeans && i < means.Length; i++)
            {
                if (means[i] >= 0)
                {
                    var (column, row) = Math.DivRem(i, elements.Length);
                    means[i] = (row * normal.Columns) + column;
                }
            }

            return new Expr(node.Operation, elements.Length, mean, parameters, indices: means)
            {
                Multivariate = normal.SelectRows(elements),
            };
        }

        // The counts of a row are side by side. All rows share one set of probabilities, or each row has its own.
        private Expr Categories(Expr node, int[] elements)
        {
            var size = node.Indices!.Length / node.Length;
            int[] cells = [.. elements.SelectMany(row => Enumerable.Range(row * size, size))];
            var probabilities = node.Left!.Length == size ? _kept[node.Left].Value : Read(node.Left, cells);
            return elements.Length == node.Length && probabilities == node.Left ? node
                : new Expr(node.Operation, elements.Length, probabilities, data: Take(node.Data!, elements),
                    indices: Take(node.Indices, cells));
        }

        private static T[] Columns<T>(T[] data, int rows, int[] elements)
        {
            var result = new T[checked(data.Length / rows * elements.Length)];
            for (var i = 0; i < result.Length; i++)
            {
                var (column, row) = Math.DivRem(i, elements.Length);
                result[i] = data[(column * rows) + elements[row]];
            }

            return result;
        }
    }
}
