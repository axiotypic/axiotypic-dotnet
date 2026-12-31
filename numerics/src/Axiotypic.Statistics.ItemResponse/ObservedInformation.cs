// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The second derivatives of the likelihood with the sign changed, which say how firmly the answers settle the values of the
/// items and of the curves of ability.
/// </summary>
/// <remarks>
/// <para>
/// If each person's ability were known, the second derivatives would be a sum over the items and the curves, with no term
/// that joins two of them. This is the <b>complete</b> information. Not knowing the abilities takes away the spread of each person's first
/// derivatives over the nodes. The rest is the <b>observed</b> information (https://doi.org/10.1111/j.2517-6161.1982.tb01203.x).
/// </para>
/// <para><see cref="ValueLayout"/> gives the order of the rows.</para>
/// </remarks>
internal sealed class ObservedInformation
{
    // Nodes with less of a person's weight than this do not matter for the spread.
    private const double NegligibleWeight = 1e-10;

    // The spread leaves out polynomials that hold less than this share of it.
    private const double NegligibleSpread = 1e-10;
    private const int MostPolynomials = 24;
    private const int MostPolynomialNodes = 512;
    private const int RowsAtOnce = 512;
    private const int ColumnsAtOnce = 240;
    private const int PeopleAtOnce = 128;
    private const int MostTotals = 16;
    private const long BytesForTotals = 1L << 27;

    private readonly double[] _matrix;
    private readonly ItemSums[] _items;
    private readonly CurveSums[] _curves;
    private readonly ValueLayout _layout;

    private ObservedInformation(double[] matrix, ItemSums[] items, CurveSums[] curves, ValueLayout layout)
    {
        _matrix = matrix;
        _items = items;
        _curves = curves;
        _layout = layout;
    }

    internal int Order => _layout.Count;

    /// <summary>The matrix, one row after another.</summary>
    internal ReadOnlySpan<double> Matrix => _matrix;

    /// <summary>
    /// Adds up the observed information. The likelihood must hold the weights and counts of <paramref name="values"/> and
    /// <paramref name="curves"/>.
    /// </summary>
    internal static ObservedInformation Create(FitData data, MarginalLikelihood likelihood, ItemValues values,
        AbilityCurves curves, ItemSums[] itemSums, CurveSums[] curveSums, bool isShared, int workers,
        CancellationToken cancellationToken)
    {
        var layout = new ValueLayout(values.Count, isShared, curveSums.Length);
        var order = layout.Count;
        var length = checked(order * order);
        var source = new Source(data, likelihood, GetChances(likelihood, values, workers, cancellationToken), curves, layout);

        // Each total belongs to a fixed list of people, so that the number of threads cannot change the sums.
        var pieces = Split(data);
        var totals = Share(pieces, data, (int)Math.Clamp(BytesForTotals / (sizeof(double) * (long)length), 1, MostTotals));
        var spreads = new double[totals.Count][];
        ReplicateLoop.Run(totals.Count, workers, () => new Buffers(), (total, buffers) =>
        {
            spreads[total] = new double[length];
            foreach (var (from, to) in totals[total])
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddSpread(source, pieces.People.AsSpan(from, to - from), buffers, spreads[total]);
            }
        }, finish: null, progress: null, cancellationToken);

        var matrix = new double[length];
        ReplicateLoop.Run(order, workers, () => matrix, (row, target) =>
        {
            var part = target.AsSpan(row * order, order);
            foreach (var spread in spreads)
            {
                PinnedPrimitives.Subtract(part, spread.AsSpan(row * order, order), part);
            }
        }, finish: null, progress: null, cancellationToken);
        var information = new ObservedInformation(matrix, itemSums, curveSums, layout);
        information.AddComplete(matrix);
        for (var row = 0; row < order; row++)
        {
            for (var column = row + 1; column < order; column++)
            {
                matrix[row * order + column] = matrix[column * order + row];
            }
        }

        return information;
    }

    /// <summary>Gets the first derivatives of the likelihood, in the order of the rows.</summary>
    internal static double[] GetGradient(ItemSums[] items, CurveSums[] curves, bool isShared)
    {
        var layout = new ValueLayout(items.Length, isShared, curves.Length);
        var gradient = new double[layout.Count];
        for (var item = 0; item < items.Length; item++)
        {
            gradient[layout.GetSlope(item)] += items[item].SlopeGradient;
            gradient[layout.GetIntercept(item)] = items[item].InterceptGradient;
        }

        for (var place = 0; place < curves.Length; place++)
        {
            gradient[layout.GetCurve(place)] = curves[place].FirstGradient;
            gradient[layout.GetCurve(place) + 1] = curves[place].SecondGradient;
        }

        return gradient;
    }

    /// <summary>
    /// Factors the matrix after adding <paramref name="damping"/> times the complete information, or returns null if the
    /// likelihood would not curve downward in every direction.
    /// </summary>
    internal CholeskyFactorization? Factor(double damping = 0)
    {
        var matrix = _matrix;
        if (damping > 0)
        {
            matrix = new double[_matrix.Length];
            AddComplete(matrix);
            PinnedPrimitives.MultiplyAdd(matrix, damping, _matrix, matrix);
        }

        return CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(matrix, [Order, Order], []), Triangle.Lower,
            out var factor) ? factor : null;
    }

    /// <summary>
    /// Finds the direction in which the observed information is the smallest share of the complete information.
    /// </summary>
    /// <remarks>
    /// The share is 1 if the answers say as much as they would with known abilities, and 0 if they say nothing about that
    /// direction. It does not depend on the unit or the zero of ability.
    /// </remarks>
    /// <returns>
    /// The share, and how much of the direction belongs to each item, to the slope that the items share in a Rasch fit, and to
    /// each free curve.
    /// </returns>
    internal (double Share, double[] Items, double SharedSlope, double[] Curves) GetFlattestDirection()
    {
        const int MaximumRounds = 200;
        const double Settled = 1e-4;

        // Scale by the complete information, so that a value of 1 means that nothing is missing. Then find the smallest
        // eigenvalue by solving with the matrix again and again. A shift makes that possible if the matrix has a value
        // below zero.
        var scaled = Scale();
        CholeskyFactorization? factor;
        var shift = 0.0;
        while (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(scaled, [Order, Order], []), Triangle.Lower, out factor))
        {
            var next = shift == 0 ? 1e-12 : 10 * shift;
            for (var row = 0; row < Order; row++)
            {
                scaled[row * Order + row] += next - shift;
            }

            shift = next;
        }

        var direction = new double[Order];
        for (var row = 0; row < Order; row++)
        {
            // Any start works unless it is at right angles to the answer, and these uneven values make that unlikely.
            direction[row] = 1 + 0.5 * Math.Sin(1 + 7.0 * row);
        }

        var value = double.PositiveInfinity;
        var solution = new double[Order];
        for (var round = 0; round < MaximumRounds; round++)
        {
            PinnedPrimitives.Divide(direction, PinnedPrimitives.Norm(direction), direction);
            factor.Solve(direction, solution);
            var latest = 1 / PinnedPrimitives.Dot(direction, solution);
            (direction, solution) = (solution, direction);
            var isSettled = Math.Abs(latest - value) <= Settled * Math.Abs(latest);
            value = latest;
            if (isSettled)
            {
                break;
            }
        }

        PinnedPrimitives.Multiply(direction, direction, direction);
        PinnedPrimitives.Divide(direction, PinnedPrimitives.Sum(direction), direction);
        var items = new double[_items.Length];
        for (var item = 0; item < items.Length; item++)
        {
            items[item] = direction[_layout.GetIntercept(item)] + (_layout.IsShared ? 0 : direction[_layout.GetSlope(item)]);
        }

        var curves = new double[_curves.Length];
        for (var place = 0; place < curves.Length; place++)
        {
            curves[place] = direction[_layout.GetCurve(place)] + direction[_layout.GetCurve(place) + 1];
        }

        return (value - shift, items, _layout.IsShared ? direction[_layout.GetSlope(0)] : 0, curves);
    }

    /// <summary>Gets the chance of a yes for each item and node.</summary>
    private static double[] GetChances(MarginalLikelihood likelihood, ItemValues values, int workers,
        CancellationToken cancellationToken)
    {
        var nodes = likelihood.NodeCount;
        var chances = new double[values.Count * nodes];
        ReplicateLoop.Run(values.Count, workers, () => likelihood, (item, source) =>
        {
            var abilities = source.Abilities;
            for (var node = 0; node < nodes; node++)
            {
                chances[item * nodes + node] =
                    1 / (1 + Math.Exp(-(values.Slopes[item] * abilities[node] + values.Intercepts[item])));
            }
        }, finish: null, progress: null, cancellationToken);
        return chances;
    }

    /// <summary>
    /// Puts people of one group who answered the same items next to each other, and cuts the list into pieces that are small
    /// enough to handle at once.
    /// </summary>
    private static Pieces Split(FitData data)
    {
        var people = new int[data.PersonCount];
        for (var person = 0; person < people.Length; person++)
        {
            people[person] = person;
        }

        Array.Sort(people, (left, right) =>
        {
            var order = data.Groups[left].CompareTo(data.Groups[right]);
            order = order != 0 ? order : GetItems(data, left).SequenceCompareTo(GetItems(data, right));
            return order != 0 ? order : left.CompareTo(right);
        });
        var ranges = new List<(int From, int To)>();
        var start = 0;
        for (var i = 1; i < people.Length; i++)
        {
            if (i - start == PeopleAtOnce || data.Groups[people[i]] != data.Groups[people[i - 1]] ||
                !GetItems(data, people[i]).SequenceEqual(GetItems(data, people[i - 1])))
            {
                ranges.Add((start, i));
                start = i;
            }
        }

        ranges.Add((start, people.Length));
        return new Pieces(people, ranges);
    }

    /// <summary>Gives each piece to the total that has the least work so far.</summary>
    private static List<List<(int From, int To)>> Share(Pieces pieces, FitData data, int count)
    {
        var shares = new List<List<(int From, int To)>>();
        var work = new PriorityQueue<int, (double Work, int Total)>();
        for (var total = 0; total < Math.Min(count, pieces.Ranges.Count); total++)
        {
            shares.Add([]);
            work.Enqueue(total, (0, total));
        }

        foreach (var (from, to) in pieces.Ranges)
        {
            _ = work.TryDequeue(out var total, out var before);
            shares[total].Add((from, to));
            var items = (double)GetItems(data, pieces.People[from]).Length;
            work.Enqueue(total, (before.Work + (to - from) * items * items, total));
        }

        return shares;
    }

    /// <summary>Adds the spread of the first derivatives of some people of one group who answered the same items.</summary>
    private static void AddSpread(Source source, ReadOnlySpan<int> people, Buffers buffers, double[] total)
    {
        // The rows of the values that matter to these people. They increase.
        var (data, likelihood, layout) = (source.Data, source.Likelihood, source.Layout);
        var items = GetItems(data, people[0]);
        var curve = source.Curves.GetFreePlace(data.Groups[people[0]]);
        var columns = layout with { ItemCount = items.Length, FreeCurveCount = curve < 0 ? 0 : 1 };
        Buffers.Grow(ref buffers.Places, columns.Count);
        for (var i = 0; i < items.Length; i++)
        {
            buffers.Places[columns.GetSlope(i)] = layout.GetSlope(items[i]);
            buffers.Places[columns.GetIntercept(i)] = layout.GetIntercept(items[i]);
        }

        if (curve >= 0)
        {
            buffers.Places[columns.GetCurve(0)] = layout.GetCurve(curve);
            buffers.Places[columns.GetCurve(0) + 1] = layout.GetCurve(curve) + 1;
        }

        var rows = 0;
        foreach (var person in people)
        {
            // A person adds at most one row for each node.
            var most = rows + likelihood.GetWeights(person).Length;
            Buffers.Grow(ref buffers.Rows, checked(most * columns.Count), rows * columns.Count);
            rows += WriteSpread(source, person, items, curve, columns, buffers,
                buffers.Rows.AsSpan(rows * columns.Count, (most - rows) * columns.Count));
            if (rows >= RowsAtOnce)
            {
                AddProducts(buffers, rows, columns.Count, layout.Count, total);
                rows = 0;
            }
        }

        if (rows > 0)
        {
            AddProducts(buffers, rows, columns.Count, layout.Count, total);
        }
    }

    /// <summary>Writes rows whose products add up to the spread of one person's first derivatives.</summary>
    /// <remarks>
    /// One row for each node would do, but the nodes of a person are close together and their rows are almost the same. This
    /// writes the derivatives as a sum of polynomials in ability instead. The polynomials are orthogonal under the person's
    /// weights, so the spread is the sum of the products of their coefficients. Those fall fast, and a few are enough.
    /// </remarks>
    /// <returns>The number of rows.</returns>
    private static int WriteSpread(Source source, int person, ReadOnlySpan<int> items, int curve, ValueLayout layout,
        Buffers buffers, Span<double> rows)
    {
        var (data, likelihood, columns) = (source.Data, source.Likelihood, layout.Count);
        var answers = data.PersonAnswers.AsSpan(data.PersonStarts[person], items.Length);
        var weights = likelihood.GetWeights(person);
        var from = 0;
        var to = weights.Length;
        while (weights[from] < NegligibleWeight)
        {
            from++;
        }

        while (weights[to - 1] < NegligibleWeight)
        {
            to--;
        }

        weights = weights[from..to];
        var firstNode = likelihood.GetFirstNode(person) + from;
        var abilities = likelihood.Abilities.Slice(firstNode, weights.Length);
        Buffers.Grow(ref buffers.Derivatives, weights.Length * columns);
        for (var i = 0; i < weights.Length; i++)
        {
            Differentiate(source, items, answers, curve, firstNode + i, layout, buffers.Derivatives.AsSpan(i * columns, columns));
        }

        // Each polynomial comes from the two before it, by Stieltjes' procedure (https://doi.org/10.1137/0903018).
        Span<double> before = stackalloc double[MostPolynomialNodes];
        Span<double> current = stackalloc double[MostPolynomialNodes];
        Span<double> next = stackalloc double[MostPolynomialNodes];
        if (weights.Length > MostPolynomialNodes)
        {
            return WriteNodes(weights, buffers, columns, rows);
        }

        before = before[..weights.Length];
        current = current[..weights.Length];
        next = next[..weights.Length];
        before.Clear();
        current.Fill(1);
        var size = 0.0;
        var spread = 0.0;
        var isSmall = false;
        for (var degree = 1; degree < Math.Min(MostPolynomials, weights.Length); degree++)
        {
            var center = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                center += weights[i] * current[i] * current[i] * abilities[i];
            }

            var squares = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                next[i] = (abilities[i] - center) * current[i] - size * before[i];
                squares += weights[i] * next[i] * next[i];
            }

            size = Math.Sqrt(squares);
            var row = rows.Slice((degree - 1) * columns, columns);
            row.Clear();
            for (var i = 0; i < weights.Length; i++)
            {
                next[i] /= size;
                PinnedPrimitives.MultiplyAdd(buffers.Derivatives.AsSpan(i * columns, columns), weights[i] * next[i], row, row);
            }

            // One coefficient can be small by symmetry, so wait for two.
            var part = PinnedPrimitives.SumOfSquares((ReadOnlySpan<double>)row);
            spread += part;
            if (part <= NegligibleSpread * spread)
            {
                if (isSmall)
                {
                    return degree;
                }

                isSmall = true;
            }
            else
            {
                isSmall = false;
            }

            var spare = before;
            before = current;
            current = next;
            next = spare;
        }

        return WriteNodes(weights, buffers, columns, rows);
    }

    /// <summary>Writes one row for each node, for a person whose derivatives need many polynomials.</summary>
    private static int WriteNodes(ReadOnlySpan<double> weights, Buffers buffers, int columns, Span<double> rows)
    {
        Buffers.Grow(ref buffers.Means, columns);
        var means = buffers.Means.AsSpan(0, columns);
        means.Clear();
        for (var i = 0; i < weights.Length; i++)
        {
            PinnedPrimitives.MultiplyAdd(buffers.Derivatives.AsSpan(i * columns, columns), weights[i], means, means);
        }

        for (var i = 0; i < weights.Length; i++)
        {
            var row = rows.Slice(i * columns, columns);
            PinnedPrimitives.Subtract(buffers.Derivatives.AsSpan(i * columns, columns), means, row);
            PinnedPrimitives.Multiply(row, Math.Sqrt(weights[i]), row);
        }

        return weights.Length;
    }

    /// <summary>Adds the products of the columns of the rows to the lower triangle of the total.</summary>
    private static void AddProducts(Buffers buffers, int rows, int columns, int order, double[] total)
    {
        var source = new ReadOnlyTensorSpan<double>(buffers.Rows.AsSpan(0, rows * columns), [rows, columns], []);
        if (columns == order)
        {
            AddLowerProducts(source, new TensorSpan<double>(total, [order, order], []));
            return;
        }

        Buffers.Grow(ref buffers.Part, columns * columns);
        var part = buffers.Part.AsSpan(0, columns * columns);
        part.Clear();
        AddLowerProducts(source, new TensorSpan<double>(part, [columns, columns], []));
        // The places increase, so the lower triangle stays below the diagonal.
        var places = buffers.Places.AsSpan(0, columns);
        for (var row = 0; row < columns; row++)
        {
            var target = total.AsSpan(places[row] * order, order);
            var values = part.Slice(row * columns, row + 1);
            for (var column = 0; column < values.Length; column++)
            {
                target[places[column]] += values[column];
            }
        }
    }

    /// <summary>Multiplies a few columns at a time by those from the same place on, which leaves out most of the upper half.</summary>
    private static void AddLowerProducts(in ReadOnlyTensorSpan<double> source, in TensorSpan<double> total)
    {
        var columns = (int)source.Lengths[1];
        for (var first = 0; first < columns; first += ColumnsAtOnce)
        {
            var last = Math.Min(first + ColumnsAtOnce, columns);
            Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(source[.., first..], source[.., first..last],
                total[first.., first..last], 1.0, 1.0, transposeLeft: true);
        }
    }

    /// <summary>Writes the first derivatives of a person's log likelihood as if the person were at one node.</summary>
    private static void Differentiate(Source source, ReadOnlySpan<int> items, ReadOnlySpan<bool> answers, int curve, int node,
        ValueLayout layout, Span<double> row)
    {
        var (likelihood, chances) = (source.Likelihood, source.Chances);
        var ability = likelihood.Abilities[node];
        var sum = 0.0;
        for (var i = 0; i < items.Length; i++)
        {
            var surprise = (answers[i] ? 1 : 0) - chances[items[i] * likelihood.NodeCount + node];
            row[layout.GetIntercept(i)] = surprise;
            if (layout.IsShared)
            {
                sum += surprise;
            }
            else
            {
                row[layout.GetSlope(i)] = surprise * ability;
            }
        }

        if (layout.IsShared)
        {
            row[layout.GetSlope(0)] = sum * ability;
        }

        if (curve >= 0)
        {
            row[layout.GetCurve(0)] = likelihood.GetCurveDerivative(2 * curve)[node];
            row[layout.GetCurve(0) + 1] = likelihood.GetCurveDerivative(2 * curve + 1)[node];
        }
    }

    private static ReadOnlySpan<int> GetItems(FitData data, int person) =>
        data.PersonItems.AsSpan(data.PersonStarts[person]..data.PersonStarts[person + 1]);

    private void AddComplete(double[] matrix)
    {
        for (var item = 0; item < _items.Length; item++)
        {
            Add(_layout.GetSlope(item), _layout.GetIntercept(item), _items[item].SlopeInformation,
                _items[item].CrossInformation, _items[item].InterceptInformation);
        }

        for (var place = 0; place < _curves.Length; place++)
        {
            Add(_layout.GetCurve(place), _layout.GetCurve(place) + 1, _curves[place].FirstInformation,
                _curves[place].CrossInformation, _curves[place].SecondInformation);
        }

        void Add(int first, int second, double firstInformation, double cross, double secondInformation)
        {
            matrix[first * Order + first] += firstInformation;
            matrix[second * Order + second] += secondInformation;
            matrix[first * Order + second] += cross;
            matrix[second * Order + first] += cross;
        }
    }

    /// <summary>
    /// Gets L⁻¹ M L⁻ᵀ, where M is this matrix and LLᵀ is the complete information. L holds only a few values outside its
    /// diagonal, because the complete information joins no two items or curves.
    /// </summary>
    private double[] Scale()
    {
        var scaled = (double[])_matrix.Clone();
        var transposed = new double[scaled.Length];
        for (var pass = 0; pass < 2; pass++)
        {
            SolveRows(scaled);
            for (var row = 0; row < Order; row++)
            {
                for (var column = 0; column < Order; column++)
                {
                    transposed[column * Order + row] = scaled[row * Order + column];
                }
            }

            (scaled, transposed) = (transposed, scaled);
        }

        return scaled;
    }

    /// <summary>Solves with L, whose rows combine the rows of the matrix.</summary>
    private void SolveRows(double[] matrix)
    {
        for (var place = 0; place < _curves.Length; place++)
        {
            SolvePair(_layout.GetCurve(place), _layout.GetCurve(place) + 1, _curves[place].FirstInformation,
                _curves[place].CrossInformation, _curves[place].SecondInformation);
        }

        if (!_layout.IsShared)
        {
            for (var item = 0; item < _items.Length; item++)
            {
                SolvePair(_layout.GetSlope(item), _layout.GetIntercept(item), _items[item].SlopeInformation,
                    _items[item].CrossInformation, _items[item].InterceptInformation);
            }

            return;
        }

        var last = GetRow(_layout.GetSlope(0));
        var left = _items.Sum(item => item.SlopeInformation);
        var used = 0.0;
        for (var item = 0; item < _items.Length; item++)
        {
            var intercept = GetRow(_layout.GetIntercept(item));
            var root = Math.Sqrt(_items[item].InterceptInformation);
            var cross = _items[item].CrossInformation / root;
            PinnedPrimitives.Divide(intercept, root, intercept);
            PinnedPrimitives.MultiplyAdd(intercept, -cross, last, last);
            used += cross * cross;
        }

        PinnedPrimitives.Divide(last, GetRoot(left, Math.Sqrt(used)), last);

        void SolvePair(int first, int second, double firstInformation, double crossInformation, double secondInformation)
        {
            var firstRow = GetRow(first);
            var secondRow = GetRow(second);
            var root = Math.Sqrt(firstInformation);
            var cross = crossInformation / root;
            PinnedPrimitives.Divide(firstRow, root, firstRow);
            PinnedPrimitives.MultiplyAdd(firstRow, -cross, secondRow, secondRow);
            PinnedPrimitives.Divide(secondRow, GetRoot(secondInformation, cross), secondRow);
        }

        Span<double> GetRow(int row) => matrix.AsSpan(row * Order, Order);

        static double GetRoot(double value, double cross) =>
            Math.Sqrt(Math.Max(value - cross * cross, 1e-14 * value));
    }

    private sealed record Source(FitData Data, MarginalLikelihood Likelihood, double[] Chances, AbilityCurves Curves,
        ValueLayout Layout);

    private sealed record Pieces(int[] People, List<(int From, int To)> Ranges);

    private sealed class Buffers
    {
        internal double[] Rows = [];
        internal double[] Derivatives = [];
        internal double[] Means = [];
        internal double[] Part = [];
        internal int[] Places = [];

        /// <summary>Makes room for a number of values, and keeps the first ones.</summary>
        internal static void Grow<T>(ref T[] buffer, int length, int kept = 0)
        {
            if (buffer.Length < length)
            {
                var larger = new T[Math.Max(length, (int)Math.Min(Array.MaxLength, 2L * buffer.Length))];
                buffer.AsSpan(0, kept).CopyTo(larger);
                buffer = larger;
            }
        }
    }
}
