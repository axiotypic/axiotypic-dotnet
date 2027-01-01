// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Finds which elements of a calculation depend on which elements of another.</summary>
/// <remarks>
/// Each element gets one label: an index, <see cref="None"/> or <see cref="Several"/>. An operation that mixes its
/// elements, such as a sum, gives each result every label that goes in. The answer can therefore say
/// <see cref="Several"/> where a zero cancels a dependency, but it never misses one.
/// </remarks>
internal static class ElementDependencies
{
    internal const int None = -1;
    internal const int Several = -2;

    private enum Reading { Element, Whole, Lookup, Product, Part, Set, Earlier, Splits }

    internal static bool IsLogSum(Expr node) => node.Operation is Operation.LogSumExp or Operation.LogAddExp;

    /// <summary>Returns the element of a parameter that each element of each node depends on.</summary>
    /// <param name="order">The nodes, with every operand before the nodes that use it.</param>
    /// <param name="offset">The first coordinate of the parameter.</param>
    /// <returns>The labels of each node that depends on the parameter. Any other node is missing.</returns>
    internal static Dictionary<Expr, int[]> Sources(List<Expr> order, int offset)
    {
        var labels = new Dictionary<Expr, int[]>(ReferenceEqualityComparer.Instance);
        foreach (var node in order)
        {
            if (node.Operation == Operation.Parameter)
            {
                if (node.Offset == offset)
                {
                    labels.Add(node, [.. Enumerable.Range(0, node.Length)]);
                }

                continue;
            }

            int[]? own = null;
            foreach (var (operand, reading, start) in Operands(node))
            {
                if (!labels.TryGetValue(operand, out var read))
                {
                    continue;
                }

                if (own is null)
                {
                    own = new int[node.Length];
                    Array.Fill(own, None);
                }

                switch (reading)
                {
                    case Reading.Element:
                        for (var i = 0; i < own.Length; i++)
                        {
                            own[i] = Combine(own[i], read[i]);
                        }

                        break;
                    case Reading.Whole:
                        var all = Combine(read);
                        for (var i = 0; i < own.Length; i++)
                        {
                            own[i] = Combine(own[i], all);
                        }

                        break;
                    case Reading.Splits:
                        // Each share reads its split and all earlier splits in the same group.
                        for (var set = 0; set < start; set++)
                        {
                            var splits = Part(read, set, start);
                            var shares = Part(own, set, start);
                            var source = None;
                            for (var i = 0; i < splits.Length; i++)
                            {
                                source = Combine(source, splits[i]);
                                shares[i] = source;
                            }

                            shares[^1] = source;
                        }

                        break;
                    case Reading.Lookup:
                        for (var i = 0; i < own.Length; i++)
                        {
                            if (node.Indices![start + i] is >= 0 and var index)
                            {
                                own[i] = Combine(own[i], read[index]);
                            }
                        }

                        break;
                    case Reading.Set:
                        for (var set = 0; set < start; set++)
                        {
                            var used = Combine(Part(read, set, start));
                            foreach (ref var label in Part(own, set, start))
                            {
                                label = Combine(label, used);
                            }
                        }

                        break;
                    case Reading.Product:
                        for (var i = 0; i < own.Length; i++)
                        {
                            var (rowStart, width) = ProductRow(node, i);
                            for (var j = 0; j < width; j++)
                            {
                                if (HasWeight(node, j, i, width))
                                {
                                    own[i] = Combine(own[i], read[rowStart + j]);
                                }
                            }
                        }

                        break;
                    case Reading.Part:
                        for (var i = 0; i < read.Length; i++)
                        {
                            own[start + i] = Combine(own[start + i], read[i]);
                        }

                        break;
                    case Reading.Earlier:
                        var earlier = None;
                        for (var i = 0; i < own.Length; i++)
                        {
                            earlier = Combine(earlier, read[i]);
                            own[i] = Combine(own[i], earlier);
                        }

                        break;
                }
            }

            if (own is not null)
            {
                labels.Add(node, own);
            }
        }

        return labels;
    }

    /// <summary>Returns the label of the results that use each element of each node.</summary>
    /// <param name="order">The nodes, with every operand before the nodes that use it.</param>
    /// <param name="result">The node whose elements have labels.</param>
    /// <param name="groups">The label of each element of the result.</param>
    /// <param name="skipsFlatUses">
    /// Whether to skip an operation that reads an element but gives the same result for each of its values. Examples are
    /// a product with a constant zero and the likelihood of a row with no trials.
    /// </param>
    /// <param name="keepsVectors">
    /// Whether a row uses the whole vector that belongs to it. A copy of the row needs a probability for each category and a
    /// mean for each measurement, even for a count of zero or a missing measurement.
    /// </param>
    /// <returns>The labels of each node that the result uses.</returns>
    internal static Dictionary<Expr, int[]> Users(List<Expr> order, Expr result, int[] groups,
        bool skipsFlatUses = false, bool keepsVectors = false)
    {
        var zeros = skipsFlatUses ? Zeros(order) : null;
        var labels = new Dictionary<Expr, int[]>(ReferenceEqualityComparer.Instance) { [result] = groups };
        AddUsers(order, labels, (node, operand, own) => zeros is null ? own : WithoutFlatUses(node, operand, own, zeros),
            keepsVectors);
        return labels;
    }

    /// <summary>Finds the elements that the results depend on through a log-sum.</summary>
    /// <param name="order">The nodes, with every operand before the nodes that use it.</param>
    /// <param name="results">The nodes with the results.</param>
    /// <returns>
    /// Whether each element of a node reaches a result through a log-sum. A node without such an element is missing.
    /// </returns>
    internal static Dictionary<Expr, bool[]> LogSumInputs(List<Expr> order, Expr[] results)
    {
        const int Direct = 0;
        const int LogSum = 1;
        var inputs = new Dictionary<Expr, bool[]>(ReferenceEqualityComparer.Instance);
        if (!order.Exists(IsLogSum))
        {
            return inputs;
        }

        var labels = new Dictionary<Expr, int[]>(ReferenceEqualityComparer.Instance);
        foreach (var result in results)
        {
            labels.TryAdd(result, [.. Enumerable.Repeat(Direct, result.Length)]);
        }

        // An element of a log-sum that no result uses passes nothing on.
        AddUsers(order, labels, static (node, _, own) =>
            IsLogSum(node) ? Array.ConvertAll(own, label => label == None ? None : LogSum) : own);
        foreach (var (node, own) in labels)
        {
            var isInput = Array.ConvertAll(own, label => label is LogSum or Several);
            if (isInput.Contains(true))
            {
                inputs.Add(node, isInput);
            }
        }

        return inputs;
    }

    /// <summary>Returns whether an element of a node depends on an infinite element of an operand.</summary>
    /// <param name="node">The node.</param>
    /// <param name="element">The position of the element.</param>
    /// <param name="left">All values of the left operand.</param>
    /// <param name="right">All values of the right operand, which can join several inputs.</param>
    internal static bool ReadsInfinity(Expr node, int element, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        foreach (var (operand, reading, start) in Operands(node))
        {
            var values = node.Operation == Operation.Categorical
                ? left.Slice(start, operand.Length)
                : Values(node, operand, left, right);
            var found = reading switch
            {
                Reading.Element => double.IsInfinity(values[element]),
                Reading.Whole => HasInfinity(values),
                Reading.Lookup => node.Indices![start + element] is >= 0 and var index && double.IsInfinity(values[index]),
                Reading.Product => HasInfinityInProduct(node, element, values),
                Reading.Part => element >= start && element - start < values.Length
                    && double.IsInfinity(values[element - start]),
                Reading.Set => HasInfinity(Part(values, element / (node.Length / start), start)),
                Reading.Earlier => HasInfinity(values[..(element + 1)]),
                Reading.Splits => HasInfiniteSplit(element, start, values),
                _ => throw new InvalidOperationException("Unknown reading of an operand."),
            };
            if (found)
            {
                return true;
            }
        }

        return false;

        static bool HasInfinity(ReadOnlySpan<double> values) =>
            values.ContainsAny(double.NegativeInfinity, double.PositiveInfinity);

        static bool HasInfiniteSplit(int element, int groups, ReadOnlySpan<double> values)
        {
            var width = values.Length / groups;
            var (group, category) = Math.DivRem(element, width + 1);
            // The final share takes the remainder, so it reads every split in its group.
            return HasInfinity(Part(values, group, groups)[..Math.Min(category + 1, width)]);
        }

        static bool HasInfinityInProduct(Expr node, int element, ReadOnlySpan<double> values)
        {
            var (rowStart, width) = ProductRow(node, element);
            for (var j = 0; j < width; j++)
            {
                if (HasWeight(node, j, element, width) && double.IsInfinity(values[rowStart + j]))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Finds the values of an operand. Some operations join their inputs in the right operand, one inside the next.
    private static ReadOnlySpan<double> Values(Expr node, Expr operand, ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        if (ReferenceEquals(operand, node.Left))
        {
            return left;
        }

        for (var joined = node.Right!; !ReferenceEquals(operand, joined); joined = joined.Right!)
        {
            if (ReferenceEquals(operand, joined.Left))
            {
                return right[..operand.Length];
            }

            right = right[joined.Left!.Length..];
        }

        return right;
    }

    // Adds the labels of the elements that each node with labels uses. The function gives the labels that a node passes to
    // one of its operands.
    private static void AddUsers(List<Expr> order, Dictionary<Expr, int[]> labels, Func<Expr, Expr, int[], int[]> pass,
        bool keepsVectors = false)
    {
        for (var n = order.Count - 1; n >= 0; n--)
        {
            var node = order[n];
            if (!labels.TryGetValue(node, out var all))
            {
                continue;
            }

            foreach (var (operand, reading, start) in Operands(node, keepsVectors))
            {
                if (!labels.TryGetValue(operand, out var read))
                {
                    labels.Add(operand, read = new int[operand.Length]);
                    Array.Fill(read, None);
                }

                var own = pass(node, operand, all);
                switch (reading)
                {
                    case Reading.Element:
                        for (var i = 0; i < read.Length; i++)
                        {
                            read[i] = Combine(read[i], own[i]);
                        }

                        break;
                    case Reading.Whole:
                        var any = Combine(own);
                        for (var i = 0; i < read.Length; i++)
                        {
                            read[i] = Combine(read[i], any);
                        }

                        break;
                    case Reading.Splits:
                        // A split affects its share, the later shares and the remainder in its group.
                        for (var set = 0; set < start; set++)
                        {
                            var splits = Part(read, set, start);
                            var shares = Part(own, set, start);
                            var user = shares[^1];
                            for (var i = splits.Length - 1; i >= 0; i--)
                            {
                                user = Combine(user, shares[i]);
                                splits[i] = Combine(splits[i], user);
                            }
                        }

                        break;
                    case Reading.Lookup:
                        for (var i = 0; i < own.Length; i++)
                        {
                            if (node.Indices![start + i] is >= 0 and var index)
                            {
                                read[index] = Combine(read[index], own[i]);
                            }
                        }

                        break;
                    case Reading.Set:
                        for (var set = 0; set < start; set++)
                        {
                            var users = Combine(Part(own, set, start));
                            foreach (ref var label in Part(read, set, start))
                            {
                                label = Combine(label, users);
                            }
                        }

                        break;
                    case Reading.Product:
                        for (var i = 0; i < own.Length; i++)
                        {
                            var (rowStart, width) = ProductRow(node, i);
                            for (var j = 0; j < width; j++)
                            {
                                if (HasWeight(node, j, i, width))
                                {
                                    read[rowStart + j] = Combine(read[rowStart + j], own[i]);
                                }
                            }
                        }

                        break;
                    case Reading.Part:
                        for (var i = 0; i < read.Length; i++)
                        {
                            read[i] = Combine(read[i], own[start + i]);
                        }

                        break;
                    case Reading.Earlier:
                        var later = None;
                        for (var i = read.Length - 1; i >= 0; i--)
                        {
                            later = Combine(later, own[i]);
                            read[i] = Combine(read[i], later);
                        }

                        break;
                }
            }
        }
    }

    // Drops the label of each result that is the same for every value of the operand.
    private static int[] WithoutFlatUses(Expr node, Expr operand, int[] labels, Dictionary<Expr, bool[]> zeros)
    {
        Func<int, bool>? isFlat = node.Operation switch
        {
            Operation.Multiply => i => IsZero(operand == node.Left ? node.Right! : node.Left!, i, zeros),
            Operation.Divide when operand == node.Right => i => IsZero(node.Left!, i, zeros),
            // The data are the successes of each row and then the failures, or the reverse. Without either, the probability
            // is 1.
            Operation.Binomial or Operation.BinomialOfLog or Operation.BinomialOfLogit or Operation.BinomialOfProbit or
                Operation.BinomialOfCloglog or Operation.BetaBinomial => i => node.Data![i] == 0 && node.Data[node.Length + i] == 0,
            Operation.ValueRange => node.Ranges!.IsCertain,
            // A truncated distribution divides by the probability of its limits. A report of the same range gives 1.
            Operation.Subtract when node.Left!.Ranges is { } report && node.Right!.Ranges is { } limits
                && HasSameValues(node.Left.Left!, node.Right.Left!) && HasSameValues(node.Left.Right, node.Right.Right) =>
                i => report.HasSameLimits(limits, i),
            _ => null,
        };
        return isFlat is null ? labels : [.. labels.Select((label, i) => isFlat(i) ? None : label)];
    }

    // Each operand can have its own lookup of the same elements.
    private static bool HasSameValues(Expr? first, Expr? second) => first == second ||
        (first is { Operation: Operation.Gather } && second is { Operation: Operation.Gather } && first.Left == second.Left
            && first.Indices.AsSpan().SequenceEqual(second.Indices));

    // Finds the elements that are zero for every value of the parameters. A constant can reach a product through a lookup,
    // a join or another product. Any other operation counts as nonzero.
    private static Dictionary<Expr, bool[]> Zeros(List<Expr> order)
    {
        var zeros = new Dictionary<Expr, bool[]>(ReferenceEqualityComparer.Instance);
        foreach (var node in order)
        {
            Func<int, bool>? isZero = node.Operation switch
            {
                Operation.Constant => i => node.Data![i] == 0,
                Operation.Gather => i => IsZero(node.Left!, node.Indices![i], zeros),
                Operation.Concat => i => i < node.Left!.Length ? IsZero(node.Left, i, zeros)
                    : IsZero(node.Right!, i - node.Left.Length, zeros),
                Operation.Multiply => i => IsZero(node.Left!, i, zeros) || IsZero(node.Right!, i, zeros),
                Operation.Negate or Operation.Divide => i => IsZero(node.Left!, i, zeros),
                _ => null,
            };
            if (isZero is null)
            {
                continue;
            }

            bool[] own = [.. Enumerable.Range(0, node.Length).Select(isZero)];
            if (own.Contains(true))
            {
                zeros.Add(node, own);
            }
        }

        return zeros;
    }

    // One value can serve every element of the result.
    private static bool IsZero(Expr operand, int element, Dictionary<Expr, bool[]> zeros) =>
        zeros.TryGetValue(operand, out var own) && own[own.Length == 1 ? 0 : element];

    // A matrix multiplies one vector. Multinomial rows can share a vector or each have their own.
    private static (int Start, int Width) ProductRow(Expr node, int row)
    {
        var length = node.Left!.Length;
        var width = node.Operation == Operation.Dot ? length : node.Indices!.Length / node.Length;
        return (width == length ? 0 : row * width, width);
    }

    // A matrix is stored by columns, and a table of counts by rows.
    private static bool HasWeight(Expr node, int column, int row, int width) => node.Operation == Operation.Dot
        ? node.Data![(column * node.Length) + row] != 0
        : node.Indices![(row * width) + column] != 0;

    private static int Combine(int first, int second) =>
        first == None || first == second ? second : second == None ? first : Several;

    private static int Combine(ReadOnlySpan<int> labels)
    {
        var all = None;
        foreach (var label in labels)
        {
            all = Combine(all, label);
        }

        return all;
    }

    // Several sets of equal size are side by side.
    private static Span<int> Part(int[] labels, int set, int sets) =>
        labels.AsSpan(set * (labels.Length / sets), labels.Length / sets);

    private static ReadOnlySpan<double> Part(ReadOnlySpan<double> values, int set, int sets) =>
        values.Slice(set * (values.Length / sets), values.Length / sets);

    // Lists the operands with the way in which the operation reads them. The number is the first element that a part
    // fills, the first index of a lookup or the number of sets. Name every operation here, so that a new one
    // cannot get a default that is wrong for it. GroupAverageTests checks that none is missing.
    private static IEnumerable<(Expr Operand, Reading Reading, int Start)> Operands(Expr node, bool keepsVectors = false)
    {
        switch (node.Operation)
        {
            case Operation.MultivariateNormal when keepsVectors:
                // One vector can serve every row.
                yield return (node.Left!, Reading.Set,
                    node.Left!.Length == checked(node.Length * node.Multivariate!.Columns) ? node.Length : 1);
                yield return (node.Right!, Reading.Whole, 0);
                yield break;
            case Operation.Multinomial or Operation.MultinomialOfLog when keepsVectors:
                yield return (node.Left!, Reading.Set,
                    node.Left!.Length == node.Indices!.Length ? node.Length : 1);
                yield break;
            case Operation.Parameter or Operation.Fitted or Operation.Constant or Operation.PredictiveNormal:
                yield break;
            case Operation.Gather:
                yield return (node.Left!, Reading.Lookup, 0);
                yield break;
            case Operation.Dot:
                yield return (node.Left!, Reading.Product, 0);
                yield break;
            // Each set of thresholds has one first threshold and its own gaps.
            case Operation.Thresholds:
                yield return (node.Left!, Reading.Set, node.Left!.Length);
                yield return (node.Right!, Reading.Set, node.Left.Length);
                yield break;
            // Each answer reads the threshold below it, the one above it and the gap between them.
            case Operation.OrderedLogistic:
                yield return Row(node.Left!);
                yield return (node.Right!, Reading.Lookup, 0);
                yield return (node.Right!, Reading.Lookup, node.Length);
                yield return (node.Right!, Reading.Lookup, 2 * node.Length);
                yield break;
            case Operation.Categorical:
                // The left operand joins predictors of different lengths. Each one supplies a scalar or a row.
                var offset = 0;
                foreach (var predictor in node.Categorical!.Inputs)
                {
                    yield return Row(predictor.Unnamed, offset);
                    offset += predictor.Length;
                }

                yield break;
            case Operation.Concat:
                yield return (node.Left!, Reading.Part, 0);
                yield return (node.Right!, Reading.Part, node.Left!.Length);
                yield break;
            case Operation.LogProportions:
                // Each group has one more share than it has splits.
                yield return (node.Left!, Reading.Splits, node.Length - node.Left!.Length);
                yield break;
            case Operation.CumulativeSum:
                yield return (node.Left!, Reading.Earlier, 0);
                yield break;
            // Each row reads the means of its own measurements. All rows share the covariance.
            case Operation.MultivariateNormal:
                for (var start = 0; start < node.Indices!.Length; start += node.Length)
                {
                    yield return (node.Left!, Reading.Lookup, start);
                }

                yield return (node.Right!, Reading.Whole, 0);
                yield break;
            // Each row multiplies the logarithms by its counts. An invalid probability in any category gives NaN.
            case Operation.Multinomial or Operation.MultinomialOfLog:
                yield return (node.Left!, Reading.Product, 0);
                yield break;
            // The first of the two steps for a table reads one row at a time. Each result of the second still depends on all
            // the values, so the answer for the table is exact.
            case Operation.Sum or Operation.LogSumExp or Operation.GaussianProcess or Operation.SpectralWeights or
                Operation.ZeroSum or Operation.Custom:
                yield return (node.Left!, Reading.Whole, 0);
                if (node.Right is { } other)
                {
                    yield return (other, Reading.Whole, 0);
                }

                yield break;
            // The right operand joins the inputs of the distribution, each with one value or one per row.
            case Operation.BetaLogit or Operation.BetaProbit or Operation.BetaCloglog or Operation.GammaLog or
                Operation.GammaData or Operation.InverseGammaData or Operation.GammaScaleLog or Operation.GammaScaleData:
                yield return Row(node.Left!);
                yield return Row(node.Right!.Left!);
                yield return Row(node.Right.Right!);
                yield break;
            case Operation.StudentT or Operation.HalfStudentTLog:
                yield return Row(node.Left!);
                yield return Row(node.Right!.Left!);
                yield return Row(node.Right.Right!.Left!);
                yield return Row(node.Right.Right.Right!);
                yield break;
            case Operation.Add or Operation.Subtract or Operation.Multiply or Operation.Divide or Operation.Negate or
                Operation.Exp or Operation.Log or Operation.Logistic or Operation.ScaledLogistic or
                Operation.LogLogistic or Operation.PartialCorrelation or Operation.LogSechSquaredHalf or
                Operation.BetaShapeFromLogit or Operation.LogGamma or Operation.BetaData or Operation.BetaBinomial or
                Operation.Binomial or Operation.BinomialOfLog or Operation.BinomialOfLogit or Operation.Poisson or
                Operation.PoissonRange or Operation.LogAddExp or Operation.Max or Operation.Min or Operation.Sqrt or
                Operation.Expm1 or Operation.Log1mExp or Operation.StudentTMean or Operation.HalfStudentTMean or
                Operation.NegativeBinomial or Operation.NegativeBinomialLog or Operation.Phi or Operation.LogPhi or
                Operation.BinomialOfProbit or Operation.InverseCloglog or Operation.LogInverseCloglog or
                Operation.CloglogSurvival or Operation.LogCloglogSurvival or Operation.BinomialOfCloglog or
                Operation.BetaShapeFromCloglog or Operation.BetaShapeFromCloglogSurvival or
                Operation.NormalPrior or Operation.NormalData or Operation.ValueRange or Operation.LogProbability:
                yield return Row(node.Left!);
                if (node.Right is { } right)
                {
                    yield return Row(right);
                }

                yield break;
            default:
                throw new InvalidOperationException("Unknown graph operation.");
        }

        (Expr, Reading, int) Row(Expr operand, int start = 0) =>
            (operand, operand.Length == node.Length ? Reading.Element : Reading.Whole, start);
    }
}
