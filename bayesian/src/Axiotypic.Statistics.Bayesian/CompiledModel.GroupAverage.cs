// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Gets the priors in parameter order, even if the density has factors of the caller's own.</summary>
    internal IReadOnlyList<ParameterPrior> DeclaredPriors { get; init; } = [];

    /// <inheritdoc cref="Model.LogLikelihood(Posterior, string, string, CancellationToken)"/>
#pragma warning disable RS0026 // The type of the third argument separates the overloads. A bare `default` is a token, as before.
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name, string averageOver,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(averageOver);
        cancellationToken.ThrowIfCancellationRequested();
        CheckTrainingData(source);
        CheckDensity(source);
        var observed = FindObserved(name);
        if (observed.Terms.Process is not null || observed.Terms.Multivariate is not null)
        {
            throw new ArgumentException($"The rows of '{name}' have one joint distribution for several values. " +
                "An average over an effect needs one value per row.", nameof(name));
        }

        var (parameter, elements) = FindEffect(observed, averageOver);
        var inputs = Bind(source, cancellationToken);
        var average = new GroupAverage(this, observed, parameter, elements, source, inputs[parameter]);
        var values = average.Evaluate(source, inputs, cancellationToken);
        return PointwiseLogLikelihood.ForGroups(source, observed, values, average.Map, average.Keys);
    }

    // Finds the parameter to average over and the element of it that each row uses. A new group has no answers of its
    // own, so its effect must have the declared prior. Refuse any model where something else depends on the effect.
    private (int Parameter, int[] Elements) FindEffect(ObservedFactor observed, string averageOver)
    {
        var terms = observed.Terms.Unnamed;
        var order = Order([terms]);
        var parameter = FindNormalParameter(averageOver);
        var block = Parameters[parameter];
        if (!ElementDependencies.Sources(order, block.Offset).TryGetValue(terms, out var elements))
        {
            throw new ArgumentException($"No row of '{observed.Name}' depends on '{averageOver}'.", nameof(averageOver));
        }

        for (var row = 0; row < elements.Length; row++)
        {
            if (elements[row] < 0)
            {
                throw new ArgumentException(elements[row] == ElementDependencies.None
                    ? $"Row {row} of '{observed.Name}' does not depend on '{averageOver}', so it belongs to no group."
                    : $"Row {row} of '{observed.Name}' depends on more than one value of '{averageOver}'. Each row needs one group.",
                    nameof(averageOver));
            }
        }

        CheckOtherEffects(ElementDependencies.Users(order, terms, elements), observed, block, averageOver);
        CheckOtherFactors(terms, parameter, observed, averageOver);
        return (parameter, elements);
    }

    // The name can be the parameter itself or a calculation from it, such as a standard deviation times a standard
    // normal value. Averaging over the parameter gives the same result for both.
    private int FindNormalParameter(string averageOver)
    {
        var found = Enumerable.Range(0, Parameters.Count).Where(i => Parameters[i].Name == averageOver).ToArray();
        if (found.Length == 0)
        {
            var output = Outputs.FirstOrDefault(output => output.Name == averageOver)
                ?? throw new ArgumentException($"The model has no parameter or calculation named '{averageOver}'.", nameof(averageOver));
            var expression = output.Expression.Unnamed;
            var order = Order([expression]);
            // Each value of the calculation must have its own element. Other parameters can add the same number to several.
            found = [.. Enumerable.Range(0, Parameters.Count).Where(i => Parameters[i].Length > 1
                && ElementDependencies.Sources(order, Parameters[i].Offset).TryGetValue(expression, out var elements)
                && elements.All(element => element >= 0) && elements.Distinct().Count() == elements.Length)];
            if (found.Length != 1)
            {
                throw new ArgumentException(found.Length == 0
                    ? $"'{averageOver}' does not have a value of its own for each group. Name the parameter to average over."
                    : $"'{averageOver}' has several values for each group: {string.Join(", ", found.Select(i => $"'{Parameters[i].Name}'"))}. " +
                        "The average can use one effect with one value for each group.", nameof(averageOver));
            }
        }

        var parameter = found[0];
        if (Parameters[parameter].Length == 1)
        {
            throw new ArgumentException($"'{averageOver}' is a single value. Name an effect with one value for each group.", nameof(averageOver));
        }

        return DeclaredPriors[parameter].Distribution is Normal ? parameter : throw new ArgumentException(
            $"'{Parameters[parameter].Name}' does not have a normal prior.", nameof(averageOver));
    }

    // If every value of another parameter also belongs to one group, a new group would need new values of that one too.
    private void CheckOtherEffects(Dictionary<Expr, int[]> users, ObservedFactor observed, ModelParameter effect, string averageOver)
    {
        foreach (var (node, groups) in users)
        {
            if (node.Operation == Operation.Parameter && node.Offset != effect.Offset
                && !groups.Contains(ElementDependencies.Several)
                && groups.Where(group => group >= 0).Distinct().Skip(1).Any())
            {
                var other = Parameters.First(block => block.Offset == node.Offset);
                throw new ArgumentException($"'{observed.Name}' also depends on '{other.Name}', which has separate values for the " +
                    $"groups of '{averageOver}'. The average can use one effect with one value for each group.", nameof(averageOver));
            }
        }
    }

    // The density adds up its factors. Only the prior of the effect and this response can depend on the effect.
    private void CheckOtherFactors(Expr terms, int parameter, ObservedFactor observed, string averageOver)
    {
        var root = _steps[^1].Node;
        var order = Order([root]);
        var dependent = Dependent(order, Parameters[parameter].Offset);
        var prior = DeclaredPriors[parameter].Density!.Unnamed;
        var pending = new Stack<Expr>([root]);
        while (pending.TryPop(out var factor))
        {
            if (!dependent.Contains(factor) || factor == prior
                || (factor.Operation == Operation.Sum && factor.Left == terms))
            {
                continue;
            }

            if (factor.Operation != Operation.Add)
            {
                throw new ArgumentException($"Another response, prior or factor of the density also depends on '{averageOver}'. " +
                    $"The average over a new group would leave that out, so it is wrong for '{observed.Name}'.", nameof(averageOver));
            }

            pending.Push(factor.Left!);
            pending.Push(factor.Right!);
        }
    }

    private static HashSet<Expr> Dependent(IEnumerable<Expr> order, int offset)
    {
        var dependent = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        foreach (var node in order)
        {
            if ((node.Operation == Operation.Parameter && node.Offset == offset)
                || (node.Left is { } left && dependent.Contains(left)) || (node.Right is { } right && dependent.Contains(right)))
            {
                dependent.Add(node);
            }
        }

        return dependent;
    }

    /// <summary>Averages the likelihood of all rows of each group over a normal effect, one draw at a time.</summary>
    /// <remarks>
    /// <para>
    /// The integral over the effect becomes a sum at equal steps on both sides of the peak. For a smooth function that
    /// falls to zero on both sides, the error of this sum falls exponentially as the steps get smaller. See Trefethen and
    /// Weideman (2014), https://doi.org/10.1137/130932132. The calculation halves the steps until that changes the
    /// logarithm by no more than <see cref="Tolerance"/>. So it needs no number of points from the caller, and it can say
    /// when it failed.
    /// </para>
    /// <para>
    /// Two more checks catch what the halving cannot see. Each grid holds the points of the one before, so a ripple that
    /// fits the steps would be missed by both. A shifted grid must therefore give the same sum. And under a very narrow
    /// peak, a wide part that is too low to look at can still hold a lot. <see cref="FirstWithWideTail"/> limits that.
    /// </para>
    /// <para>
    /// The search climbs from the draw to one peak. If the likelihood is a mixture, one of its parts can have a much
    /// narrower peak elsewhere. Every point can miss it, and then no comparison of sums shows an error. But the curve of
    /// that part alone falls steeply on both sides, and the points do show that. See <see cref="MixtureParts"/>.
    /// </para>
    /// <para>
    /// No row depends on two groups. One pass over the rows can therefore give every group a point of its own.
    /// </para>
    /// </remarks>
    private sealed class GroupAverage
    {
        // Halve the steps until that changes the logarithm by no more than this.
        private const double Tolerance = 1e-6;

        // The first step, in standard deviations of a normal curve with the same peak. For a normal curve, the sum with
        // steps twice as large already has a relative error of 9e-7, just within the tolerance, and this one of 1e-25.
        private const double FirstStep = 0.58;

        // Stop where the function is below exp(-23), or 1e-10, of its peak.
        private const double Negligible = 23;

        // What lies beyond the last point on each side can be no more than this share of the average.
        private const double LeftOut = Tolerance / 4;

        // How far from its mean a new effect can be, in standard deviations. The probability of a value further away is
        // about 1e-15.
        private const double Farthest = 8;

        // How far to shift the grid that checks a sum, in steps. This is the golden ratio less one. It is irrational, so a
        // ripple cannot fit both grids, and it is far from every simple fraction.
        private const double Shift = 0.6180339887498949;

        // The number of looks at the peak that ask for a close fit.
        private const int CloseSearches = 5;

        private const int MaximumSearches = 100;

        // Enough steps on each side for a peak a thousand times as narrow as the one below it.
        private const int MaximumSteps = 16_000;
        private const int MaximumHalvings = 12;

        // Do not halve the steps of a sum with more points than this. A usual sum reaches the last halving first.
        private const int MaximumPoints = 200_000;

        private static readonly double s_logRootTwoPi = 0.5 * Math.Log(2 * Math.PI);

        private readonly CompiledModel _model;
        private readonly string _name;
        private readonly ObservedFactor _observed;
        private readonly int _offset;
        private readonly Step[] _plan;
        private readonly Step[] _dependent;
        private readonly int[] _offsets;
        private readonly int _meanLength;
        private readonly int _scaleLength;
        private readonly double[] _workspace;
        private readonly double[] _firstWidths;

        private readonly double[] _means;
        private readonly double[] _scales;
        private readonly double[] _constants;
        private readonly double[] _centers;
        private readonly double[] _widths;
        private readonly double[] _steps;
        private readonly double[] _peaks;
        private readonly double[] _starts;
        private readonly double[] _reaches;
        private readonly double[] _tried;
        private readonly double[] _points;
        private readonly double[] _left;
        private readonly double[] _right;
        private readonly double[] _sums;
        private readonly double[] _coarse;
        private readonly bool[] _found;
        private readonly MixtureParts? _parts;
        private readonly double[] _sumCenters;
        private readonly double[] _sumWidths;
        private readonly List<(int Group, double Center, double Width, double LogArea)> _missed = [];
        private readonly double[] _lowest;
        private readonly double[] _highest;

        internal GroupAverage(CompiledModel model, ObservedFactor observed, int parameter, int[] elements, Posterior source,
            VariableDraws draws)
        {
            (Map, Keys) = PointwiseLogLikelihood.Partition(elements);
            var block = model.Parameters[parameter];
            var prior = (Normal)model.DeclaredPriors[parameter].Distribution!;
            _name = block.Name;
            _observed = observed;
            _model = model;
            _offset = block.Offset;
            _meanLength = prior.Mean.Length;
            _scaleLength = prior.StandardDeviation.Length;
            _plan = CompileSteps([observed.Terms, prior.Mean, prior.StandardDeviation], out var size, out _, out _offsets);
            var dependent = Dependent(_plan.Select(step => step.Node), block.Offset);
            _dependent = [.. _plan.Where(step => dependent.Contains(step.Node))];
            _workspace = new double[size];
            _firstWidths = Spread(source, draws, block.Length, Keys);
            var groups = Keys.Length;
            _means = new double[groups];
            _scales = new double[groups];
            _constants = new double[groups];
            _centers = new double[groups];
            _widths = new double[groups];
            _steps = new double[groups];
            _peaks = new double[groups];
            _starts = new double[groups];
            _reaches = new double[groups];
            _tried = new double[groups];
            _points = new double[groups];
            _left = new double[groups];
            _right = new double[groups];
            _sums = new double[groups];
            _coarse = new double[groups];
            _found = new bool[groups];
            _parts = MixtureParts.Find(_plan, _dependent, block.Offset, Keys, _workspace);
            _sumCenters = new double[groups];
            _sumWidths = new double[groups];
            _lowest = new double[groups];
            _highest = new double[groups];
        }

        /// <summary>Gets the position of the group of each row in <see cref="Keys"/>.</summary>
        internal int[] Map { get; }

        /// <summary>Gets the element of the effect for each group with rows, in the order of their first rows.</summary>
        internal int[] Keys { get; }

        internal double[] Evaluate(Posterior source, VariableDraws[] inputs, CancellationToken token)
        {
            var groups = Keys.Length;
            var values = new double[checked(source.Chains * source.Draws * groups)];
            var position = new double[_model.CoordinateCount];
            var index = 0;
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    token.ThrowIfCancellationRequested();
                    _model.RestorePosition(inputs, position, chain, draw);
                    var failed = Average(position, values.AsSpan(index, groups));
                    if (failed >= 0)
                    {
                        throw new ArithmeticException($"The average of '{_observed.Name}' over '{_name}[{Keys[failed]}]' did not " +
                            $"settle at chain {chain}, draw {draw}. Its likelihood can have a jump, several separate peaks, or a " +
                            "narrow peak on top of a much wider one.");
                    }

                    index += groups;
                }
            }

            return values;
        }

        // Writes the logarithm of each average. Returns the first group without an accurate result, or -1.
        private int Average(double[] position, Span<double> result)
        {
            // The draw itself is a value that the answers of the group make plausible, so the search starts there.
            Run(_plan, position, _workspace);
            var means = _workspace.AsSpan(_offsets[1], _meanLength);
            var scales = _workspace.AsSpan(_offsets[2], _scaleLength);
            for (var g = 0; g < Keys.Length; g++)
            {
                _means[g] = means[_meanLength == 1 ? 0 : Keys[g]];
                _scales[g] = scales[_scaleLength == 1 ? 0 : Keys[g]];
                _constants[g] = Math.Log(_scales[g]) + s_logRootTwoPi;
                _centers[g] = position[_offset + Keys[g]];
                _widths[g] = _firstWidths[g] > 0 ? _firstWidths[g] : _scales[g];
            }

            AddRows(_centers, _peaks);
            _found.AsSpan().Clear();
            var failed = FindPeaks(position);
            return failed >= 0 ? failed : Sum(position, result);
        }

        // Looks for a center near the peak of each group and a width that fits the curve there. Neither has to be exact,
        // because the sum does not depend on where the points start. Skips the groups that are already found. It can climb
        // the chosen part of a mixture instead of the whole curve.
        private int FindPeaks(double[] position, bool ofParts = false)
        {
            for (var search = 0; search < MaximumSearches; search++)
            {
                Look(-1, _left);
                Look(1, _right);
                for (var g = 0; g < Keys.Length; g++)
                {
                    (_starts[g], _reaches[g]) = (_centers[g], _widths[g]);
                    if (!_found[g])
                    {
                        Propose(g);
                    }
                }

                Look(0, _tried);
                var all = true;
                for (var g = 0; g < Keys.Length; g++)
                {
                    all &= _found[g] || (_found[g] = Accept(g, search < CloseSearches));
                }

                if (all)
                {
                    return FirstInvalid(_peaks);
                }
            }

            return Array.IndexOf(_found, false);

            void Look(double steps, double[] result)
            {
                Score(position, steps, result);
                if (ofParts)
                {
                    _parts!.ReadChosen(result);
                }
            }
        }

        // Fits a parabola through three points. Its top becomes the center and its curvature gives the width.
        private void Propose(int g)
        {
            var (left, peak, right, width) = (_left[g], _peaks[g], _right[g], _widths[g]);
            var drop = peak - left + (peak - right);
            if (drop > 0 && double.IsFinite(drop))
            {
                _widths[g] = width / Math.Sqrt(drop);
                _centers[g] += Math.Clamp(width * (right - left) / (2 * drop), -4 * width, 4 * width);
            }
            else if (left > peak || right > peak)
            {
                // The curve bends upward here. Climb with longer steps.
                _centers[g] += left > right ? -width : width;
                _widths[g] = 2 * width;
            }
            else
            {
                // A point outside the possible values, or with a likelihood of NaN, says nothing about the curve near the
                // center, so look closer. A flat curve needs a wider look.
                _widths[g] = drop == 0 ? 2 * width : width / 4;
            }
        }

        // Moves to the proposed center unless one of the three points is higher. So every move climbs, and the search
        // cannot go back and forth where the curve is far from a parabola. Returns whether the fit is good enough.
        private bool Accept(int g, bool close)
        {
            var (left, peak, right, start, reach) = (_left[g], _peaks[g], _right[g], _starts[g], _reaches[g]);
            _peaks[g] = _tried[g];
            if (!(_tried[g] >= peak))
            {
                (_peaks[g], _centers[g]) = (peak, start);
            }

            if (left > _peaks[g])
            {
                (_peaks[g], _centers[g]) = (left, start - reach);
            }

            if (right > _peaks[g])
            {
                (_peaks[g], _centers[g]) = (right, start + reach);
            }

            // Points far from the peak of a skewed curve give a width that is too large, and long steps then need a halving,
            // which costs more than another look. At a corner the fit may never come this close, so after a few looks accept
            // a rougher one.
            var (ratio, distance) = close ? (1.5, 0.5) : (4, 3);
            return peak - left + (peak - right) > 0 && _widths[g] >= reach / ratio && _widths[g] <= reach * ratio
                && Math.Abs(_centers[g] - start) <= distance * reach;
        }

        private int Sum(double[] position, Span<double> result)
        {
            // Point k is k steps from the center. Every second point gives the sum with steps twice as long.
            for (var g = 0; g < Keys.Length; g++)
            {
                _steps[g] = _widths[g] *= FirstStep;
                _lowest[g] = _highest[g] = _centers[g];
            }

            int first, last, failed;
            bool again;
            do
            {
                if (_parts is not null)
                {
                    Score(position, 0, _peaks);
                    _parts.Start();
                }

                _peaks.CopyTo(_sums, 0);
                _peaks.CopyTo(_coarse, 0);
                (first, failed) = Extend(position, -1);
                if (failed >= 0)
                {
                    return failed;
                }

                (last, failed) = Extend(position, 1);
                if (failed >= 0)
                {
                    return failed;
                }

                (again, failed) = FindMissedPeaks(position);
                if (failed >= 0)
                {
                    return failed;
                }
            }
            while (again);

            for (var g = 0; g < Keys.Length; g++)
            {
                _coarse[g] += Math.Log(2);
            }

            for (var halving = 0; (failed = FirstInaccurate(_coarse)) >= 0
                || (failed = FirstInaccurateAfterShift(position, first, last, halving)) >= 0; halving++)
            {
                if (halving == MaximumHalvings || last - first > MaximumPoints)
                {
                    return failed;
                }

                // Add the points halfway between the others. Every point then stands for half as much as before. The sums
                // already count each older point in units of the first step, so scale the new ones to match.
                _sums.CopyTo(_coarse, 0);
                for (var k = first; k < last; k++)
                {
                    Score(position, k + 0.5, _right);
                    for (var g = 0; g < Keys.Length; g++)
                    {
                        _right[g] -= halving * Math.Log(2);
                    }

                    LogSumKernels.LogAddExp(_sums, _right, _sums);
                }

                for (var g = 0; g < Keys.Length; g++)
                {
                    _sums[g] -= Math.Log(2);
                    // Keep the centers on the finer grid: point k moves to 2k.
                    _widths[g] /= 2;
                }

                first *= 2;
                last *= 2;
            }

            for (var g = 0; g < Keys.Length; g++)
            {
                // The sums are in units of the first step, whatever the number of halvings.
                var value = _sums[g] + Math.Log(_steps[g]);
                // Rounding can put the average of probabilities just above one.
                result[g] = _observed.Kind == LikelihoodKind.Probability ? Math.Min(value, 0) : value;
            }

            return FirstInvalid(result);
        }

        // Looks for the peaks of narrow parts between the points or beyond them. If any of them hold too much to leave out,
        // the group needs a new sum with steps that fit the narrowest and points that reach them all. Each new sum at least
        // halves the steps, so this cannot go on: in the end the points are close enough, or there are too many of them.
        private (bool Again, int Failed) FindMissedPeaks(double[] position)
        {
            if (_parts is null)
            {
                return (false, -1);
            }

            _missed.Clear();
            _centers.CopyTo(_sumCenters, 0);
            _widths.CopyTo(_sumWidths, 0);
            while (_parts.ChooseNarrowest())
            {
                for (var g = 0; g < Keys.Length; g++)
                {
                    if (_parts.IsChosen(g))
                    {
                        _centers[g] = _sumCenters[g] + (_parts.Tops[g] * _sumWidths[g]);
                        _widths[g] = _parts.Widths[g] * _sumWidths[g];
                    }
                }

                Score(position, 0, _right);
                _right.CopyTo(_peaks, 0);
                _parts.ReadChosen(_peaks);
                for (var g = 0; g < Keys.Length; g++)
                {
                    _found[g] = !_parts.IsChosen(g) || _parts.IsParabola(g);
                }

                // Only a part of another shape needs a search.
                if (_found.Contains(false))
                {
                    var failed = FindPeaks(position, ofParts: true);
                    if (failed >= 0)
                    {
                        return (false, failed);
                    }

                    Score(position, 0, _right);
                }

                for (var g = 0; g < Keys.Length; g++)
                {
                    if (_parts.IsChosen(g))
                    {
                        // The area under a normal curve with this top and width, relative to the sum. Only the part's own
                        // share of the height counts, because the points can see the rest.
                        var logArea = _right[g] - _sums[g] + _parts.LogShare(g) + s_logRootTwoPi + Math.Log(_widths[g] / _sumWidths[g]);
                        _missed.Add((g, _centers[g], _widths[g], logArea));
                    }
                }
            }

            _sumCenters.CopyTo(_centers, 0);
            _sumWidths.CopyTo(_widths, 0);
            var again = false;
            foreach (var peaks in _missed.GroupBy(peak => peak.Group))
            {
                again |= ReachPeaks(peaks.Key, [.. peaks.OrderBy(peak => peak.LogArea)]);
            }

            return (again, -1);
        }

        // Sets the points of a group for a sum that reaches the given peaks. Leaves out the smallest ones while they hold
        // too little to matter together. Returns whether any is left.
        private bool ReachPeaks(int g, (int Group, double Center, double Width, double LogArea)[] peaks)
        {
            // If many rows agree, an area can be too large for a double. The logarithm of the last sum is zero here.
            var logTotal = LogSumKernels.LogSumExp([0, .. peaks.Select(peak => peak.LogArea)]);
            var (small, leftOut) = (0, 0.0);
            while (small < peaks.Length && (leftOut += Math.Exp(peaks[small].LogArea - logTotal)) <= LeftOut)
            {
                small++;
            }

            if (small == peaks.Length)
            {
                return false;
            }

            if (Math.Exp(-logTotal) <= LeftOut)
            {
                // Everything that the last sum reached is too small to matter.
                (_lowest[g], _highest[g]) = (double.PositiveInfinity, double.NegativeInfinity);
            }

            var narrowest = peaks[small];
            foreach (var peak in peaks.AsSpan(small))
            {
                _lowest[g] = Math.Min(_lowest[g], peak.Center);
                _highest[g] = Math.Max(_highest[g], peak.Center);
                narrowest = peak.Width < narrowest.Width ? peak : narrowest;
            }

            _centers[g] = narrowest.Center;
            _steps[g] = _widths[g] = Math.Min(FirstStep * narrowest.Width, _widths[g] / 2);
            return true;
        }

        // The change from halving the steps is about the error of the longer steps, so it is a cautious limit for the
        // shorter ones. An estimate from two changes needs fewer points, but where the curve has corners, one change can be
        // small by luck, and that estimate then stops too early.
        private int FirstInaccurate(double[] other)
        {
            for (var g = 0; g < Keys.Length; g++)
            {
                if (!(Math.Abs(_sums[g] - other[g]) <= Tolerance))
                {
                    return g;
                }
            }

            return -1;
        }

        // Shifts the grid with steps twice as long, which has the fewest points, and compares its sum with the last one.
        private int FirstInaccurateAfterShift(double[] position, int first, int last, int halving)
        {
            Array.Fill(_left, double.NegativeInfinity);
            for (var k = first; k < last; k += 2)
            {
                Score(position, k + (2 * Shift), _right);
                LogSumKernels.LogAddExp(_left, _right, _left);
            }

            for (var g = 0; g < Keys.Length; g++)
            {
                // Like the other sums, in units of the first step.
                _left[g] += (1 - halving) * Math.Log(2);
            }

            return FirstInaccurate(_left);
        }

        // Adds points on one side until each group has passed its peaks and become negligible. If what lies beyond can still
        // matter, it is nearly always too wide to add up with these steps, so report a failure.
        private (int Last, int Failed) Extend(double[] position, int direction)
        {
            var pending = 0;
            for (var k = 1; k <= MaximumSteps; k++)
            {
                Score(position, direction * k, _right);
                _parts?.Add(direction * k);
                LogSumKernels.LogAddExp(_sums, _right, _sums);
                if (k % 2 == 0)
                {
                    LogSumKernels.LogAddExp(_coarse, _right, _coarse);
                }

                pending = -1;
                for (var g = 0; g < Keys.Length; g++)
                {
                    _peaks[g] = Math.Max(_peaks[g], _right[g]);
                    var passed = direction < 0 ? _points[g] <= _lowest[g] : _points[g] >= _highest[g];
                    if (pending < 0 && !(passed && _right[g] <= _peaks[g] - Negligible))
                    {
                        pending = g;
                    }
                }

                if (pending < 0)
                {
                    return (direction * k, FirstWithWideTail(position, direction * k));
                }
            }

            return (0, pending);
        }

        // Returns the first group where the part beyond the last point can matter, or -1. If the curve only falls there,
        // it fits under rectangles that start at the last point and are as high as the curve is at their near side.
        private int FirstWithWideTail(double[] position, int last)
        {
            for (var g = 0; g < Keys.Length; g++)
            {
                var reach = ((Farthest * _scales[g]) + Math.Abs(_centers[g] - _means[g])) / _widths[g];
                // One rectangle is enough, unless the peak is very narrow.
                _reaches[g] = Share(g, reach) <= LeftOut ? 0 : reach;
                _left[g] = 0;
            }

            // Each further rectangle is twice as wide as the one before, so even a very long tail needs few of them.
            for (double steps = last; _reaches.Max() > Math.Abs(steps); steps *= 2)
            {
                if (steps != last)
                {
                    Score(position, steps, _right);
                }

                for (var g = 0; g < Keys.Length; g++)
                {
                    // Beyond the reach of a group, the likelihood can be impossible to calculate.
                    if (_reaches[g] > Math.Abs(steps))
                    {
                        _left[g] += Share(g, Math.Abs(steps));
                    }
                }
            }

            return Array.FindIndex(_left, share => !(share <= LeftOut));

            // A rectangle as high as the last score and this many steps wide, as a share of the sum so far.
            double Share(int g, double width) => Math.Exp(_right[g] - _sums[g]) * width;
        }

        // Evaluates every group at its own point, the given number of widths from its center.
        private void Score(double[] position, double steps, double[] result)
        {
            for (var g = 0; g < Keys.Length; g++)
            {
                _points[g] = _centers[g] + (steps * _widths[g]);
                position[_offset + Keys[g]] = _points[g];
            }

            Run(_dependent, position, _workspace);
            AddRows(_points, result);
        }

        // Adds the log likelihoods of the rows of each group and the log density of the prior at the given points.
        private void AddRows(ReadOnlySpan<double> points, Span<double> result)
        {
            for (var g = 0; g < result.Length; g++)
            {
                var z = (points[g] - _means[g]) / _scales[g];
                // Halve before squaring, because a density that fits can have a square that overflows.
                result[g] = (-0.5 * z * z) - _constants[g];
            }

            var terms = _workspace.AsSpan(_offsets[0], Map.Length);
            for (var row = 0; row < terms.Length; row++)
            {
                result[Map[row]] += terms[row];
            }
        }

        private static int FirstInvalid(ReadOnlySpan<double> values)
        {
            for (var g = 0; g < values.Length; g++)
            {
                if (!double.IsFinite(values[g]))
                {
                    return g;
                }
            }

            return -1;
        }

        // The standard deviation of the draws of each group, as a first guess of how far its values spread.
        private static double[] Spread(Posterior source, VariableDraws draws, int length, int[] keys)
        {
            var values = new double[length];
            var means = new double[keys.Length];
            var squares = new double[keys.Length];
            var count = 0;
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    draws.RestorePosition(chain, draw, values);
                    count++;
                    for (var g = 0; g < keys.Length; g++)
                    {
                        var difference = values[keys[g]] - means[g];
                        means[g] += difference / count;
                        squares[g] += difference * (values[keys[g]] - means[g]);
                    }
                }
            }

            return Array.ConvertAll(squares, sum => Math.Sqrt(sum / count));
        }
    }
}
