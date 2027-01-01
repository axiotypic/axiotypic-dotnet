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
/// For a person with few answers, go through every pattern of answers that they could have given. The expected product of the
/// derivatives of the likelihood for two values then follows without any sampling. This finds a share, and the test applies it
/// to its own variance.
/// </para>
/// <para>
/// The number of patterns doubles with each item, and the share shrinks quickly. So people with more than
/// <see cref="MostItems"/> answers count only toward what is known about each item on its own.
/// </para>
/// </remarks>
internal sealed class JointInformation
{
    /// <summary>The most answers for which to go through every pattern.</summary>
    internal const int MostItems = 8;

    private const int Functions = ItemCurveSearch.Functions;

    // Less than this share of a variance is the rounding of the sums.
    private const double SmallestShare = 1e-6;

    // Work on this many sets at a time, so that the sum does not depend on the number of threads.
    private const int BatchSize = 256;

    private readonly FittedAnswers _answers;
    private readonly ValueLayout _layout;

    // The information about the values of the fit, in the rows of the layout.
    private readonly double[] _fitted;

    // For each value that a test adds, its products with the values of the fit.
    private readonly double[] _cross;

    // For each item, the information about the three functions of ability.
    private readonly double[] _own;

    private JointInformation(FittedAnswers answers, bool isShared)
    {
        _answers = answers;
        _layout = new ValueLayout(answers.Data.ItemCount, isShared, answers.Curves.FreeCount);
        _fitted = new double[checked(_layout.Count * _layout.Count)];
        _cross = new double[checked(answers.Data.ItemCount * ExtraCount * _layout.Count)];
        _own = new double[answers.Data.ItemCount * Functions * Functions];
    }

    /// <summary>The values that the test adds for an item: the square, and in a Rasch fit a slope of its own before it.</summary>
    private int ExtraCount => _layout.IsShared ? 2 : 1;

    /// <summary>Whether a person has so few answers that the values of other items matter.</summary>
    internal static bool IsShort(FitData data, int person) => data.PersonStarts[person + 1] - data.PersonStarts[person] <= MostItems;

    /// <summary>Adds up the information.</summary>
    /// <param name="answers">The answers at the values of the fit.</param>
    /// <param name="isShared">Whether the items share a slope.</param>
    /// <param name="longInformation">
    /// For each item, the information about the three functions from the people for whom <see cref="IsShort"/> is false.
    /// </param>
    /// <param name="workers">The most threads.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The shares for each item, or null if nobody has few answers.</returns>
    internal static Share[]? FindShares(FittedAnswers answers, bool isShared, IReadOnlyList<double[]> longInformation, int workers,
        CancellationToken cancellationToken)
    {
        var sets = FindSets(answers.Data);
        if (sets.Count == 0)
        {
            return null;
        }

        var joint = new JointInformation(answers, isShared);
        joint.AddPatterns(sets, workers, cancellationToken);
        joint.AddLong(longInformation);
        return joint.Solve();
    }

    /// <summary>Counts the people with few answers by their items and their curve of ability.</summary>
    private static List<AnsweredSet> FindSets(FitData data)
    {
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var sets = new List<AnsweredSet>();
        for (var person = 0; person < data.PersonCount; person++)
        {
            if (!IsShort(data, person))
            {
                continue;
            }

            var items = data.PersonItems[data.PersonStarts[person]..data.PersonStarts[person + 1]];
            Array.Sort(items);
            var key = string.Join(' ', items) + "/" + data.Groups[person];
            if (!places.TryGetValue(key, out var place))
            {
                place = sets.Count;
                places.Add(key, place);
                sets.Add(new AnsweredSet(items, data.Groups[person], 0));
            }

            sets[place] = sets[place] with { People = sets[place].People + 1 };
        }

        return sets;
    }

    private void AddPatterns(List<AnsweredSet> sets, int workers, CancellationToken cancellationToken)
    {
        var results = new double[BatchSize][];
        for (var start = 0; start < sets.Count; start += BatchSize)
        {
            var count = Math.Min(BatchSize, sets.Count - start);
            ReplicateLoop.Run(count, workers, () => new PatternWalk(_answers), (i, walk) => results[i] = walk.Add(sets[start + i]),
                finish: null, progress: null, cancellationToken);
            for (var i = 0; i < count; i++)
            {
                AddSet(sets[start + i], results[i]);
            }
        }
    }

    private void AddSet(AnsweredSet set, double[] products)
    {
        var rows = set.RowCount;
        var place = _answers.Curves.GetFreePlace(set.Curve);
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < rows; column++)
            {
                Add(Describe(row), Describe(column), set.People * products[row * rows + column]);
            }
        }

        (int Item, int Function) Describe(int row) => row < Functions * set.Items.Length
            ? (set.Items[row / Functions], row % Functions)
            : (-1, 2 * place + row - Functions * set.Items.Length);
    }

    /// <summary>Adds the people with many answers, as if they said nothing about two values together.</summary>
    private void AddLong(IReadOnlyList<double[]> information)
    {
        for (var item = 0; item < information.Count; item++)
        {
            for (var entry = 0; entry < Functions * Functions; entry++)
            {
                Add((item, entry / Functions), (item, entry % Functions), information[item][entry]);
            }
        }

        if (_answers.Curves.FreeCount == 0)
        {
            return;
        }

        var (data, likelihood) = (_answers.Data, _answers.Likelihood);
        for (var person = 0; person < data.PersonCount; person++)
        {
            var place = _answers.Curves.GetFreePlace(data.Groups[person]);
            if (place < 0 || IsShort(data, person))
            {
                continue;
            }

            var first = GetMean(2 * place);
            var second = GetMean(2 * place + 1);
            Add((-1, 2 * place), (-1, 2 * place), first * first);
            Add((-1, 2 * place), (-1, 2 * place + 1), first * second);
            Add((-1, 2 * place + 1), (-1, 2 * place), first * second);
            Add((-1, 2 * place + 1), (-1, 2 * place + 1), second * second);

            double GetMean(int function)
            {
                var weights = likelihood.GetWeights(person);
                return PinnedPrimitives.Dot(weights,
                    likelihood.GetCurveDerivative(function).Slice(likelihood.GetFirstNode(person), weights.Length));
            }
        }
    }

    /// <summary>Adds the product of two derivatives. An item of −1 stands for the curves.</summary>
    private void Add((int Item, int Function) one, (int Item, int Function) other, double product)
    {
        var column = GetRow(other);
        if (GetRow(one) is >= 0 and var row && column >= 0)
        {
            _fitted[row * _layout.Count + column] += product;
        }

        if (one.Item < 0)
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

    /// <summary>People who answered the same items, and whose ability has the same curve.</summary>
    private readonly record struct AnsweredSet(int[] Items, int Curve, int People)
    {
        /// <summary>Three functions for each item and two for the curve.</summary>
        internal int RowCount => Functions * Items.Length + 2;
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

    /// <summary>Goes through every pattern of answers to a few items. Each thread needs an object of its own.</summary>
    private sealed class PatternWalk
    {
        private readonly FittedAnswers _answers;
        private readonly int _nodeCount;

        // The weights of the nodes after each answer so far, one row for each number of answers.
        private readonly double[] _weights;

        // For each item of the set, the chance of a yes and that of a no, and the chance of a yes times each function.
        private readonly double[] _yes;
        private readonly double[] _no;
        private readonly double[] _parts;
        private readonly double[] _powers;
        private readonly double[] _curve;
        private readonly double[] _derivatives = new double[Functions * MostItems + 2];
        private double[] _products = [];

        internal PatternWalk(FittedAnswers answers)
        {
            _answers = answers;
            _nodeCount = answers.Likelihood.NodeCount;
            _weights = new double[(MostItems + 1) * _nodeCount];
            _yes = new double[MostItems * _nodeCount];
            _no = new double[MostItems * _nodeCount];
            _parts = new double[MostItems * Functions * _nodeCount];
            _powers = new double[Functions * _nodeCount];
            _curve = new double[2 * _nodeCount];
            var abilities = answers.Likelihood.Abilities;
            for (var node = 0; node < _nodeCount; node++)
            {
                _powers[node] = 1;
                _powers[_nodeCount + node] = abilities[node];
                _powers[2 * _nodeCount + node] = abilities[node] * abilities[node];
            }
        }

        /// <summary>Gets the expected products of the derivatives for one person, in rows.</summary>
        internal double[] Add(AnsweredSet set)
        {
            var abilities = _answers.Likelihood.Abilities;
            for (var place = 0; place < set.Items.Length; place++)
            {
                var (slope, intercept) = (_answers.Values.Slopes[set.Items[place]], _answers.Values.Intercepts[set.Items[place]]);
                var yes = _yes.AsSpan(place * _nodeCount, _nodeCount);
                for (var node = 0; node < _nodeCount; node++)
                {
                    yes[node] = 1 / (1 + Math.Exp(-(slope * abilities[node] + intercept)));
                    _no[place * _nodeCount + node] = 1 / (1 + Math.Exp(slope * abilities[node] + intercept));
                }

                for (var function = 0; function < Functions; function++)
                {
                    PinnedPrimitives.Multiply(yes, _powers.AsSpan(function * _nodeCount, _nodeCount), GetPart(place, function));
                }
            }

            var density = _weights.AsSpan(0, _nodeCount);
            _answers.Curves.WriteLogDensity(set.Curve, abilities, density);
            PinnedPrimitives.Exp(density, density);
            PinnedPrimitives.Divide(density, PinnedPrimitives.Sum((ReadOnlySpan<double>)density), density);
            var isFree = _answers.Curves.GetFreePlace(set.Curve) >= 0;
            if (isFree)
            {
                _answers.Curves.WriteDerivatives(set.Curve, abilities, _curve.AsSpan(0, _nodeCount), _curve.AsSpan(_nodeCount));
            }

            _products = new double[set.RowCount * set.RowCount];
            Walk(set.Items.Length, 0, 0, isFree);
            return _products;
        }

        private Span<double> GetPart(int place, int function) =>
            _parts.AsSpan((place * Functions + function) * _nodeCount, _nodeCount);

        private void Walk(int count, int place, int pattern, bool isFree)
        {
            var weights = _weights.AsSpan(place * _nodeCount, _nodeCount);
            if (place == count)
            {
                AddPattern(count, pattern, weights, isFree);
                return;
            }

            var next = _weights.AsSpan((place + 1) * _nodeCount, _nodeCount);
            PinnedPrimitives.Multiply(weights, _yes.AsSpan(place * _nodeCount, _nodeCount), next);
            Walk(count, place + 1, pattern | 1 << place, isFree);
            PinnedPrimitives.Multiply(weights, _no.AsSpan(place * _nodeCount, _nodeCount), next);
            Walk(count, place + 1, pattern, isFree);
        }

        private void AddPattern(int count, int pattern, ReadOnlySpan<double> weights, bool isFree)
        {
            var chance = PinnedPrimitives.Sum(weights);
            if (!(chance > 0))
            {
                return;
            }

            // Each derivative is the mean of a function over the abilities of the people with this pattern, times the chance.
            var rows = Functions * count + 2;
            var derivatives = _derivatives.AsSpan(0, rows);
            for (var function = 0; function < Functions; function++)
            {
                var sum = PinnedPrimitives.Dot(weights, _powers.AsSpan(function * _nodeCount, _nodeCount));
                for (var place = 0; place < count; place++)
                {
                    derivatives[Functions * place + function] =
                        ((pattern >> place & 1) == 1 ? sum : 0) - PinnedPrimitives.Dot(weights, GetPart(place, function));
                }
            }

            derivatives[^2] = isFree ? PinnedPrimitives.Dot(weights, _curve.AsSpan(0, _nodeCount)) : 0;
            derivatives[^1] = isFree ? PinnedPrimitives.Dot(weights, _curve.AsSpan(_nodeCount)) : 0;
            for (var row = 0; row < rows; row++)
            {
                var products = _products.AsSpan(row * rows, rows);
                PinnedPrimitives.MultiplyAdd(derivatives, derivatives[row] / chance, products, products);
            }
        }
    }
}
