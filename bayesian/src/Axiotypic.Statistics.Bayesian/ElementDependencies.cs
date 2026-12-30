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
    /// <returns>The labels of each node that the result uses.</returns>
    internal static Dictionary<Expr, int[]> Users(List<Expr> order, Expr result, int[] groups)
    {
        var labels = new Dictionary<Expr, int[]>(ReferenceEqualityComparer.Instance) { [result] = groups };
        AddUsers(order, labels, static (_, own) => own);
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
        AddUsers(order, labels, static (node, own) =>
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
            var values = Values(node, operand, left, right);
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
    // its operands.
    private static void AddUsers(List<Expr> order, Dictionary<Expr, int[]> labels, Func<Expr, int[], int[]> pass)
    {
        for (var n = order.Count - 1; n >= 0; n--)
        {
            var node = order[n];
            if (!labels.TryGetValue(node, out var own))
            {
                continue;
            }

            own = pass(node, own);
            foreach (var (operand, reading, start) in Operands(node))
            {
                if (!labels.TryGetValue(operand, out var read))
                {
                    labels.Add(operand, read = new int[operand.Length]);
                    Array.Fill(read, None);
                }

                switch (reading)
                {
                    case Reading.Element:
                        for (var i = 0; i < read.Length; i++)
                        {
                            read[i] = Combine(read[i], own[i]);
                        }

                        break;
                    case Reading.Whole:
                        var all = Combine(own);
                        for (var i = 0; i < read.Length; i++)
                        {
                            read[i] = Combine(read[i], all);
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
    private static IEnumerable<(Expr Operand, Reading Reading, int Start)> Operands(Expr node)
    {
        switch (node.Operation)
        {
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
            case Operation.Sum or Operation.LogSumExp or Operation.GaussianProcess or Operation.SpectralWeights or
                Operation.Custom:
                yield return (node.Left!, Reading.Whole, 0);
                if (node.Right is { } other)
                {
                    yield return (other, Reading.Whole, 0);
                }

                yield break;
            // The right operand joins the inputs of the distribution, each with one value or one per row.
            case Operation.BetaLogit or Operation.GammaLog or Operation.GammaData or Operation.InverseGammaData:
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
                Operation.NormalPrior or Operation.NormalData or Operation.ValueRange:
                yield return Row(node.Left!);
                if (node.Right is { } right)
                {
                    yield return Row(right);
                }

                yield break;
            default:
                throw new InvalidOperationException("Unknown graph operation.");
        }

        (Expr, Reading, int) Row(Expr operand) =>
            (operand, operand.Length == node.Length ? Reading.Element : Reading.Whole, 0);
    }
}
