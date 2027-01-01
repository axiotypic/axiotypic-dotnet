// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds how much of the evidence against the curve of an item the other values of a fit take up.</summary>
/// <remarks>
/// <para>
/// The test of an item allows for the values of that item, which come from the same answers. The values of the other items and
/// of the curves of ability come from them too. In a short test they can take up most of what is left. With three items and no
/// allowance for this, one of them had a p-value below 5% in only 0.7% of 1,000 sets from a right model.
/// </para>
/// <para>
/// This needs the expected products of the derivatives of the likelihood for all the values at once. If people answered few
/// items, go through every pattern of answers that they could have given. The number of patterns doubles with each item, so
/// otherwise draw answers from the fit. The draws are the same each time. This finds a share, and the test applies it to its own
/// variance.
/// </para>
/// <para>
/// Every product comes from the same answers. So the shares do not depend on which group sets the scale of ability.
/// </para>
/// </remarks>
internal sealed class JointInformation
{
    /// <summary>If everyone has more answers than this, the other values take up next to nothing.</summary>
    internal const int MostItems = 64;

    /// <summary>The most answers for which to go through every pattern.</summary>
    internal const int MostListedItems = 12;

    // Go through the patterns of this many answers even if there are fewer people than patterns.
    private const int AlwaysListedItems = 8;

    // With too few draws, the values of the fit seem to take up a share even if they take up nothing. It is about their number
    // over the number of draws. PairShares takes that out, so the pairs need only half as many.
    private const int FewestDraws = 4_096;
    private const int DrawsPerValue = 32;

    // The values of the curve of a group matter only through the items.
    private const int FewestDrawsPerCurve = 512;

    private const int Functions = ItemCurveSearch.Functions;

    // Less than this share of a variance is the rounding of the sums.
    private const double SmallestShare = 1e-6;

    // Go through the patterns of this many sets at a time. The sums then do not depend on the number of threads.
    private const int BatchSize = 256;

    // The products of the derivatives for the values of the fit fill a matrix. Those with the functions of the items fill one and a
    // half, because each item has three functions and two values.
    private const int MatricesForItems = 3;

    private readonly FittedAnswers _answers;
    private readonly ValueLayout _layout;
    private readonly bool _hasPairs;

    // The information about the values of the fit, in the rows of the layout.
    private readonly double[] _fitted;

    // For each value that a test adds, its products with the values of the fit.
    private readonly double[] _cross;

    // For each item, the information about the three functions of ability.
    private readonly double[] _own;

    private JointInformation(FittedAnswers answers, bool isShared, bool hasPairs)
    {
        _hasPairs = hasPairs;
        _answers = answers;
        _layout = new ValueLayout(answers.Data.ItemCount, isShared, answers.Curves.FreeCount);
        _fitted = new double[checked(_layout.Count * _layout.Count)];
        _cross = new double[hasPairs ? 0 : checked(answers.Data.ItemCount * ExtraCount * _layout.Count)];
        _own = new double[hasPairs ? 0 : answers.Data.ItemCount * Functions * Functions];
    }

    /// <summary>The values that the test adds for an item: the square, and in a Rasch fit a slope of its own before it.</summary>
    private int ExtraCount => _layout.IsShared ? 2 : 1;

    /// <summary>Whether a person has so few answers that the values of other items can matter.</summary>
    internal static bool IsShort(FitData data, int person) => data.PersonStarts[person + 1] - data.PersonStarts[person] <= MostItems;

    /// <summary>Finds what the other values leave for the test of each item.</summary>
    /// <param name="answers">The answers at the values of the fit.</param>
    /// <param name="isShared">Whether the items share a slope.</param>
    /// <param name="workers">The most threads.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="mostListed">
    /// For a test, the most answers for which to go through every pattern, whatever the number of people.
    /// </param>
    /// <returns>The shares for each item, or null if everyone has many answers.</returns>
    internal static Share[]? FindShares(FittedAnswers answers, bool isShared, int workers, CancellationToken cancellationToken,
        int? mostListed = null)
    {
        if (!HasShort(answers.Data))
        {
            return null;
        }

        var joint = new JointInformation(answers, isShared, hasPairs: false);
        joint.AddEveryone(null, null, mostListed, workers, cancellationToken);
        return joint.Solve();
    }

    /// <summary>Adds up the information for the pairs of items.</summary>
    /// <param name="answers">The answers at the values of the fit.</param>
    /// <param name="isShared">Whether the items share a slope.</param>
    /// <param name="workers">The most threads.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="mostListed">
    /// For a test, the most answers for which to go through every pattern, whatever the number of people.
    /// </param>
    /// <returns>What finds the share for a pair, or null if everyone has many answers.</returns>
    internal static PairShares? CreatePairShares(FittedAnswers answers, bool isShared, int workers, CancellationToken cancellationToken,
        int? mostListed = null)
    {
        if (!HasShort(answers.Data))
        {
            return null;
        }

        var joint = new JointInformation(answers, isShared, hasPairs: true);
        var (pairs, draws) = (new List<PairShares.SetPairs>(), new List<AnswerDraws>());
        var simulator = joint.AddEveryone(pairs, draws, mostListed, workers, cancellationToken);
        return new PairShares(joint._layout, joint._fitted, pairs, draws, simulator, workers, cancellationToken);
    }

    private static bool HasShort(FitData data) => Enumerable.Range(0, data.PersonCount).Any(person => IsShort(data, person));

    private AnswerSimulator AddEveryone(List<PairShares.SetPairs>? pairs, List<AnswerDraws>? kept, int? mostListed, int workers,
        CancellationToken cancellationToken)
    {
        var halves = _hasPairs ? 2 : 1;
        var sets = AnsweredSet.Find(_answers.Data);
        var shares = DrawPlan.Create(sets, _layout, _answers.Curves, FewestDraws / halves, FewestDrawsPerCurve, DrawsPerValue / halves);
        var (listed, drawn) = (new List<AnsweredSet>(), new List<DrawPlan.Part>());
        foreach (var (set, share) in sets.Zip(shares))
        {
            var most = mostListed ?? (1 << Math.Min(set.Items.Length, MostListedItems) <= share.Draws ? MostListedItems : AlwaysListedItems);
            if (set.Items.Length <= most)
            {
                listed.Add(set);
            }
            else
            {
                drawn.AddRange(DrawPlan.Split(set, share.Draws));
            }
        }

        AddPatterns(listed, workers, pairs, cancellationToken);
        var simulator = new AnswerSimulator(_answers, _layout);
        foreach (var range in DrawPlan.GetBatches(drawn, _answers.Likelihood.NodeCount, _hasPairs ? 1 : MatricesForItems))
        {
            var parts = drawn[range];
            var batch = new AnswerDraws[parts.Count];
            ReplicateLoop.Run(batch.Length, workers, () => simulator,
                (i, source) => batch[i] = source.Draw(parts[i], keepsFunctions: !_hasPairs), finish: null, progress: null,
                cancellationToken);
            AddDraws(batch, workers, cancellationToken);
            kept?.AddRange(batch.Where(part => part.Set.Items.Length <= MostItems));
        }

        return simulator;
    }

    /// <summary>Adds the products of the derivatives of some draws.</summary>
    private void AddDraws(AnswerDraws[] batch, int workers, CancellationToken cancellationToken)
    {
        // Add the products in order, so that the sums do not depend on the number of threads.
        var products = new (double[] Fitted, double[] Functions, double[] Own)[batch.Length];
        ReplicateLoop.Run(batch.Length, workers, () => batch, (part, all) => products[part] = Multiply(all[part], _hasPairs),
            finish: null, progress: null, cancellationToken);
        for (var part = 0; part < batch.Length; part++)
        {
            var (items, rows) = (batch[part].Set.Items, batch[part].Rows);
            for (var i = 0; i < rows.Length; i++)
            {
                AddTo(_fitted.AsSpan(rows[i] * _layout.Count, _layout.Count), rows, products[part].Fitted.AsSpan(i * rows.Length));
            }

            if (_hasPairs)
            {
                continue;
            }

            for (var place = 0; place < items.Length; place++)
            {
                for (var extra = 0; extra < ExtraCount; extra++)
                {
                    AddTo(_cross.AsSpan((items[place] * ExtraCount + extra) * _layout.Count, _layout.Count), rows,
                        products[part].Functions.AsSpan((place * Functions + Functions - ExtraCount + extra) * rows.Length));
                }

                const int Squares = Functions * Functions;
                var own = _own.AsSpan(items[place] * Squares, Squares);
                PinnedPrimitives.Add(own, products[part].Own.AsSpan(place * Squares, Squares), own);
            }
        }

        static void AddTo(Span<double> target, int[] rows, ReadOnlySpan<double> values)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                target[rows[i]] += values[i];
            }
        }
    }

    /// <summary>Multiplies the derivatives of some draws by each other, and those for the functions of every item by them.</summary>
    /// <returns>Those products, and for each item the products of its own three functions.</returns>
    private static (double[] Fitted, double[] Functions, double[] Own) Multiply(AnswerDraws draws, bool hasPairs)
    {
        var (items, rows) = (draws.Set.Items.Length, draws.Rows.Length);
        var fitted = new double[rows * rows];
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(draws.AllDerivatives, draws.AllDerivatives,
            new TensorSpan<double>(fitted, [rows, rows], []), draws.People, 0, transposeLeft: true);
        if (hasPairs)
        {
            return (fitted, [], []);
        }

        var functions = new double[items * Functions * rows];
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(draws.AllFunctions, draws.AllDerivatives,
            new TensorSpan<double>(functions, [items * Functions, rows], []), draws.People, 0, transposeLeft: true);
        var own = new double[items * Functions * Functions];
        for (var draw = 0; draw < draws.Count; draw++)
        {
            var values = draws.GetFunctions(draw);
            for (var i = 0; i < own.Length; i++)
            {
                var (place, one, other) = (i / (Functions * Functions), i / Functions % Functions, i % Functions);
                own[i] += draws.People * values[place * Functions + one] * values[place * Functions + other];
            }
        }

        return (fitted, functions, own);
    }

    private void AddPatterns(List<AnsweredSet> sets, int workers, List<PairShares.SetPairs>? pairs,
        CancellationToken cancellationToken)
    {
        var results = new double[BatchSize][];
        for (var start = 0; start < sets.Count; start += BatchSize)
        {
            var count = Math.Min(BatchSize, sets.Count - start);
            ReplicateLoop.Run(count, workers, () => new PatternWalk(_answers, _hasPairs),
                (i, walk) => results[i] = walk.Add(sets[start + i]), finish: null, progress: null, cancellationToken);
            for (var i = 0; i < count; i++)
            {
                AddSet(sets[start + i], results[i]);
                pairs?.Add(KeepPairs(sets[start + i], results[i]));
            }
        }
    }

    private void AddSet(AnsweredSet set, double[] products)
    {
        var stride = PatternWalk.CountRows(set.Items.Length, _hasPairs);
        var rows = CountUsedRows(set);
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < rows; column++)
            {
                Add(Describe(set, row), Describe(set, column), set.People * products[row * stride + column]);
            }
        }
    }

    /// <summary>Keeps the products of the pairs with the values of the fit.</summary>
    private PairShares.SetPairs KeepPairs(AnsweredSet set, double[] products)
    {
        var stride = PatternWalk.CountRows(set.Items.Length, hasPairs: true);
        var rows = PatternWalk.CountRows(set.Items.Length, hasPairs: false);
        var used = Enumerable.Range(0, CountUsedRows(set)).Where(row => GetRow(Describe(set, row)) >= 0).ToArray();
        var squares = new double[stride - rows];
        var cross = new double[squares.Length * used.Length];
        for (var pair = 0; pair < squares.Length; pair++)
        {
            var from = products.AsSpan((rows + pair) * stride, stride);
            squares[pair] = set.People * from[rows + pair];
            for (var i = 0; i < used.Length; i++)
            {
                cross[pair * used.Length + i] = set.People * from[used[i]];
            }
        }

        return new PairShares.SetPairs(set.Items, [.. used.Select(row => GetRow(Describe(set, row)))], squares, cross);
    }

    /// <summary>Gets the item and the function of a row of the walk. An item of −1 stands for the curves.</summary>
    private (int Item, int Function) Describe(AnsweredSet set, int row)
    {
        var curve = row - Functions * set.Items.Length;
        return curve < 0
            ? (set.Items[row / Functions], row % Functions)
            : (-1, 2 * _answers.Curves.GetFreePlace(set.Curve) + curve);
    }

    /// <summary>Counts the first rows of the walk that can have a product. A curve that the fit keeps has none.</summary>
    private int CountUsedRows(AnsweredSet set) =>
        Functions * set.Items.Length + (_answers.Curves.GetFreePlace(set.Curve) >= 0 ? 2 : 0);

    /// <summary>Adds the product of two derivatives. An item of −1 stands for the curves.</summary>
    private void Add((int Item, int Function) one, (int Item, int Function) other, double product)
    {
        var column = GetRow(other);
        if (GetRow(one) is >= 0 and var row && column >= 0)
        {
            _fitted[row * _layout.Count + column] += product;
        }

        if (one.Item < 0 || _hasPairs)
        {
            return;
        }

        // A slope of an item's own is an extra value if the fit shares one.
        var extra = one.Function - (Functions - ExtraCount);
        if (extra >= 0 && column >= 0)
        {
            _cross[(one.Item * ExtraCount + extra) * _layout.Count + column] += product;
        }

        if (one.Item == other.Item)
        {
            _own[(one.Item * Functions + one.Function) * Functions + other.Function] += product;
        }
    }

    /// <summary>Gets the row of a value of the fit, or −1 for the square of ability, which the fit does not have.</summary>
    private int GetRow((int Item, int Function) value) => value switch
    {
        ( < 0, var function) => _layout.ItemRows + function,
        (var item, 0) => _layout.GetIntercept(item),
        (var item, 1) => _layout.GetSlope(item),
        _ => -1,
    };

    private Share[] Solve()
    {
        var shares = new Share[_answers.Data.ItemCount];
        Array.Fill(shares, Share.None);
        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(_fitted, [_layout.Count, _layout.Count], []),
            Triangle.Lower, out var factor))
        {
            return shares;
        }

        var shared = 0.0;
        var alone = new double[shares.Length][];
        for (var item = 0; item < shares.Length; item++)
        {
            alone[item] = _own[(item * Functions * Functions)..((item + 1) * Functions * Functions)];
            if (!ItemCurveSearch.TryTakeOut(alone[item], 0, alone[item][0], new double[Functions]))
            {
                return shares;
            }

            shared += alone[item][4];
        }

        var parts = new double[ExtraCount * _layout.Count];
        for (var item = 0; item < shares.Length; item++)
        {
            for (var extra = 0; extra < ExtraCount; extra++)
            {
                factor.SolveLower(_cross.AsSpan((item * ExtraCount + extra) * _layout.Count, _layout.Count),
                    parts.AsSpan(extra * _layout.Count, _layout.Count));
            }

            var own = _own.AsSpan(item * Functions * Functions, Functions * Functions);
            var last = parts.AsSpan((ExtraCount - 1) * _layout.Count);
            var square = own[8] - PinnedPrimitives.SumOfSquares((ReadOnlySpan<double>)last);
            if (!_layout.IsShared)
            {
                shares[item] = Share.Create(Variance.Create(alone[item], double.NaN), new Variance(0, 0, square));
                continue;
            }

            var first = parts.AsSpan(0, _layout.Count);
            shares[item] = Share.Create(Variance.Create(alone[item], shared), new Variance(
                own[4] - PinnedPrimitives.SumOfSquares((ReadOnlySpan<double>)first),
                own[5] - PinnedPrimitives.Dot<double>(first, last), square));
        }

        return shares;
    }

    /// <summary>
    /// The variances and the covariance of the two derivatives of a test, for a slope of the item's own and for the square of
    /// ability. A two-parameter fit needs only the last one, and then the others are 0.
    /// </summary>
    internal readonly record struct Variance(double Slope, double Both, double Square)
    {
        /// <summary>Takes out what the slope of the fit explains, if the other items are left out.</summary>
        /// <param name="information">The information about the three functions, after the part that the intercept explains.</param>
        /// <param name="shared">The sum of the information about the slope over the items that share it, or NaN if none do.</param>
        internal static Variance Create(double[] information, double shared)
        {
            var (first, cross, second) = (information[4], information[5], information[8]);
            return double.IsNaN(shared)
                ? new(0, 0, second - cross * cross / first)
                : new(first - first * first / shared, cross - first * cross / shared, second - cross * cross / shared);
        }
    }

    /// <summary>What is left of a variance after the other values of the fit take up their part.</summary>
    /// <remarks>
    /// With <c>L · Lᵀ</c> as the variance without that part, the variance with it is <c>L · Q · Lᵀ</c>. This holds <c>Q</c>, which
    /// is 1 if the other values take up nothing.
    /// </remarks>
    internal readonly record struct Share(double Slope, double Both, double Square)
    {
        /// <summary>The share if the answers cannot tell.</summary>
        internal static Share None => new(double.NaN, double.NaN, double.NaN);

        /// <summary>The share if every person has many answers.</summary>
        internal static Share All => new(1, 0, 1);

        internal static Share Create(Variance before, Variance after)
        {
            var isSingle = before is { Slope: 0, Both: 0 };
            var corner = isSingle ? 1 : Math.Sqrt(before.Slope);
            var side = before.Both / corner;
            var end = Math.Sqrt(before.Square - side * side);
            var slope = isSingle ? 1 : after.Slope / before.Slope;
            var both = (after.Both / corner - slope * side) / end;
            var square = (after.Square - side * (2 * both * end + slope * side)) / (end * end);
            return slope > SmallestShare && slope * square - both * both > SmallestShare * slope ? new(slope, both, square) : None;
        }

        internal Variance Apply(Variance before)
        {
            var isSingle = before is { Slope: 0, Both: 0 };
            var corner = isSingle ? 1 : Math.Sqrt(before.Slope);
            var side = before.Both / corner;
            var end = Math.Sqrt(before.Square - side * side);
            return new(isSingle ? 0 : Slope * before.Slope, corner * (Slope * side + Both * end),
                Slope * side * side + 2 * Both * side * end + Square * end * end);
        }
    }
}
