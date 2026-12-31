// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The second derivatives of the likelihood with the sign changed, which say how firmly the answers settle the values of the
/// items.
/// </summary>
/// <remarks>
/// <para>
/// If each person's ability were known, the second derivatives would be a sum over the items, with no term that joins two
/// items. This is the <b>complete</b> information. Not knowing the abilities takes away the spread of each person's first
/// derivatives over the nodes. The rest is the <b>observed</b> information (https://doi.org/10.1111/j.2517-6161.1982.tb01203.x).
/// </para>
/// <para>
/// In a two-parameter fit, item <c>i</c> has its slope at row <c>2i</c> and its intercept at row <c>2i + 1</c>. In a Rasch
/// fit, item <c>i</c> has its intercept at row <c>i</c>, and the shared slope comes last.
/// </para>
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
    private readonly ItemSums[] _sums;
    private readonly bool _isShared;

    private ObservedInformation(double[] matrix, ItemSums[] sums, bool isShared)
    {
        _matrix = matrix;
        _sums = sums;
        _isShared = isShared;
        Order = GetOrder(sums.Length, isShared);
    }

    internal int Order { get; }

    /// <summary>The matrix, one row after another.</summary>
    internal ReadOnlySpan<double> Matrix => _matrix;

    /// <summary>
    /// Adds up the observed information. The likelihood must hold the weights and counts of <paramref name="values"/>.
    /// </summary>
    internal static ObservedInformation Create(FitData data, MarginalLikelihood likelihood, ItemValues values,
        ItemSums[] sums, bool isShared, int workers, CancellationToken cancellationToken)
    {
        var order = GetOrder(values.Count, isShared);
        var length = checked(order * order);
        var chances = GetChances(likelihood, values, workers, cancellationToken);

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
                AddSpread(data, likelihood, chances, pieces.People.AsSpan(from, to - from), isShared, buffers, spreads[total]);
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
        AddComplete(matrix, sums, isShared, order);
        for (var row = 0; row < order; row++)
        {
            for (var column = row + 1; column < order; column++)
            {
                matrix[row * order + column] = matrix[column * order + row];
            }
        }

        return new ObservedInformation(matrix, sums, isShared);
    }

    /// <summary>Gets the first derivatives of the likelihood, in the order of the rows.</summary>
    internal static double[] GetGradient(ItemSums[] sums, bool isShared)
    {
        var gradient = new double[GetOrder(sums.Length, isShared)];
        for (var item = 0; item < sums.Length; item++)
        {
            var (slope, intercept) = isShared ? (gradient.Length - 1, item) : (2 * item, 2 * item + 1);
            gradient[slope] += sums[item].SlopeGradient;
            gradient[intercept] = sums[item].InterceptGradient;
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
            AddComplete(matrix, _sums, _isShared, Order);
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
    /// <returns>The share, and how much of the direction belongs to each item. In a Rasch fit the shared slope comes last.</returns>
    internal (double Share, double[] Parts) GetFlattestDirection()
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

        var size = PinnedPrimitives.SumOfSquares(direction);
        var parts = new double[_isShared ? _sums.Length + 1 : _sums.Length];
        for (var row = 0; row < Order; row++)
        {
            parts[_isShared ? row : row / 2] += direction[row] * direction[row] / size;
        }

        return (value - shift, parts);
    }

    private static int GetOrder(int items, bool isShared) => isShared ? items + 1 : checked(2 * items);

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
    /// Puts people who answered the same items next to each other, and cuts the list into pieces that are small enough to
    /// handle at once.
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
            var order = GetItems(data, left).SequenceCompareTo(GetItems(data, right));
            return order != 0 ? order : left.CompareTo(right);
        });
        var ranges = new List<(int From, int To)>();
        var start = 0;
        for (var i = 1; i < people.Length; i++)
        {
            if (i - start == PeopleAtOnce || !GetItems(data, people[i]).SequenceEqual(GetItems(data, people[i - 1])))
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

    /// <summary>Adds the spread of the first derivatives of some people who answered the same items.</summary>
    private static void AddSpread(FitData data, MarginalLikelihood likelihood, double[] chances, ReadOnlySpan<int> people,
        bool isShared, Buffers buffers, double[] total)
    {
        var items = GetItems(data, people[0]);
        var columns = GetOrder(items.Length, isShared);
        var rows = 0;
        foreach (var person in people)
        {
            // A person adds at most one row for each node.
            var most = rows + likelihood.GetWeights(person).Length;
            Buffers.Grow(ref buffers.Rows, checked(most * columns), rows * columns);
            rows += WriteSpread(data, likelihood, chances, person, items, isShared, buffers,
                buffers.Rows.AsSpan(rows * columns, (most - rows) * columns));
            if (rows >= RowsAtOnce)
            {
                AddProducts(buffers, items, rows, columns, isShared, total);
                rows = 0;
            }
        }

        if (rows > 0)
        {
            AddProducts(buffers, items, rows, columns, isShared, total);
        }
    }

    /// <summary>Writes rows whose products add up to the spread of one person's first derivatives.</summary>
    /// <remarks>
    /// One row for each node would do, but the nodes of a person are close together and their rows are almost the same. This
    /// writes the derivatives as a sum of polynomials in ability instead. The polynomials are orthogonal under the person's
    /// weights, so the spread is the sum of the products of their coefficients. Those fall fast, and a few are enough.
    /// </remarks>
    /// <returns>The number of rows.</returns>
    private static int WriteSpread(FitData data, MarginalLikelihood likelihood, double[] chances, int person,
        ReadOnlySpan<int> items, bool isShared, Buffers buffers, Span<double> rows)
    {
        var columns = GetOrder(items.Length, isShared);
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
            Differentiate(items, answers, chances, likelihood, firstNode + i, isShared,
                buffers.Derivatives.AsSpan(i * columns, columns));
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
    private static void AddProducts(Buffers buffers, ReadOnlySpan<int> items, int rows, int columns, bool isShared,
        double[] total)
    {
        var order = (int)Math.Sqrt(total.Length);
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
        Buffers.Grow(ref buffers.Places, columns);
        for (var column = 0; column < columns; column++)
        {
            buffers.Places[column] = GetPlace(items, column, isShared, order);
        }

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
    private static void Differentiate(ReadOnlySpan<int> items, ReadOnlySpan<bool> answers, double[] chances,
        MarginalLikelihood likelihood, int node, bool isShared, Span<double> row)
    {
        var ability = likelihood.Abilities[node];
        var sum = 0.0;
        for (var i = 0; i < items.Length; i++)
        {
            var surprise = (answers[i] ? 1 : 0) - chances[items[i] * likelihood.NodeCount + node];
            if (isShared)
            {
                row[i] = surprise;
                sum += surprise;
            }
            else
            {
                row[2 * i] = surprise * ability;
                row[2 * i + 1] = surprise;
            }
        }

        if (isShared)
        {
            row[items.Length] = sum * ability;
        }
    }

    private static int GetPlace(ReadOnlySpan<int> items, int column, bool isShared, int order) => isShared
        ? column == items.Length ? order - 1 : items[column]
        : 2 * items[column / 2] + column % 2;

    private static ReadOnlySpan<int> GetItems(FitData data, int person) =>
        data.PersonItems.AsSpan(data.PersonStarts[person]..data.PersonStarts[person + 1]);

    private static void AddComplete(double[] matrix, ItemSums[] sums, bool isShared, int order)
    {
        for (var item = 0; item < sums.Length; item++)
        {
            var (slope, intercept) = isShared ? (order - 1, item) : (2 * item, 2 * item + 1);
            matrix[slope * order + slope] += sums[item].SlopeInformation;
            matrix[intercept * order + intercept] += sums[item].InterceptInformation;
            matrix[slope * order + intercept] += sums[item].CrossInformation;
            matrix[intercept * order + slope] += sums[item].CrossInformation;
        }
    }

    /// <summary>
    /// Gets L⁻¹ M L⁻ᵀ, where M is this matrix and LLᵀ is the complete information. L holds only a few values outside its
    /// diagonal, because the complete information joins no two items.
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
        if (!_isShared)
        {
            for (var item = 0; item < _sums.Length; item++)
            {
                var slope = matrix.AsSpan(2 * item * Order, Order);
                var intercept = matrix.AsSpan((2 * item + 1) * Order, Order);
                var root = Math.Sqrt(_sums[item].SlopeInformation);
                var cross = _sums[item].CrossInformation / root;
                PinnedPrimitives.Divide(slope, root, slope);
                PinnedPrimitives.MultiplyAdd(slope, -cross, intercept, intercept);
                PinnedPrimitives.Divide(intercept, GetRoot(_sums[item].InterceptInformation, cross), intercept);
            }

            return;
        }

        var last = matrix.AsSpan((Order - 1) * Order, Order);
        var left = _sums.Sum(item => item.SlopeInformation);
        var used = 0.0;
        for (var item = 0; item < _sums.Length; item++)
        {
            var intercept = matrix.AsSpan(item * Order, Order);
            var root = Math.Sqrt(_sums[item].InterceptInformation);
            var cross = _sums[item].CrossInformation / root;
            PinnedPrimitives.Divide(intercept, root, intercept);
            PinnedPrimitives.MultiplyAdd(intercept, -cross, last, last);
            used += cross * cross;
        }

        PinnedPrimitives.Divide(last, GetRoot(left, Math.Sqrt(used)), last);

        static double GetRoot(double value, double cross) =>
            Math.Sqrt(Math.Max(value - cross * cross, 1e-14 * value));
    }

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
