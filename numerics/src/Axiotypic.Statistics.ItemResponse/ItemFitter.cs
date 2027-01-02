// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the values of the items that make the answers most likely, for one list of items.</summary>
/// <remarks>
/// <para>
/// Each round weighs the nodes for each person, and then updates each item as if those weights were counts of people
/// (https://doi.org/10.1007/BF02293801). It then resets ability to a mean of 0 and a standard deviation of 1 and adjusts the
/// items to match, which never makes the fit worse and saves many rounds (https://doi.org/10.1093/biomet/85.4.755).
/// </para>
/// <para>
/// The likelihood becomes flat before the items stop moving. Newton steps on all the values together finish the fit, and it
/// ends when the first derivatives are close enough to zero.
/// </para>
/// </remarks>
internal sealed class ItemFitter
{
    /// <summary>The largest slope that the bank can hold.</summary>
    internal const double LargestSlope = 100;

    // The smallest slope and the largest difficulty that the bank can hold.
    private const double SmallestSlope = 0.001;
    private const double LargestDifficulty = 1_000;

    // The first rounds stop when no value changes by more than this share, or after this many rounds. If the Newton steps do
    // not finish the fit from there, the next rounds go on to a tenth of the change, and there can be twice as many.
    private const double RoughChange = 0.02;
    private const int FewestRounds = 20;
    private const int MostAttempts = 5;
    private const int MostNewtonSteps = 100;
    private const int MostHalvings = 20;

    // A Newton step ends the fit if it is shorter than this many standard errors.
    private const double Precision = 1e-8;

    // A flat direction belongs to an item that holds at least this much of it.
    private const double LeastPart = 0.2;

    // The answers do not settle the curve of a group if they hold less than this share of the information that they would hold
    // with known abilities, even if the values of the items were known. In a trial, the groups that nothing could settle held at
    // most 1e-4 and all others at least 0.08.
    private const double LeastSettled = 0.001;

    // The most that an item can add to the choice of the direction of the scale, in standard errors of its slope.
    private const double LargestVote = 2;

    // Keep the second derivatives for the next step if the last one made the steps this much shorter.
    private const double GoodProgress = 0.1;

    private readonly FitData _data;
    private readonly bool _isShared;
    private readonly ItemFitSettings _settings;
    private readonly int _workers;
    private readonly CancellationToken _cancellationToken;
    private AbilityCurves _curves;
    private MarginalLikelihood _likelihood;

    // The factor of the second derivatives at the values, after a fit that worked.
    private CholeskyFactorization? _factor;
    private ItemFitError? _error;

    internal ItemFitter(FitData data, ItemModel model, ItemValues? start, AbilityCurves curves, ItemFitSettings settings,
        int workers, CancellationToken cancellationToken)
    {
        _data = data;
        _isShared = model == ItemModel.Rasch;
        _settings = settings;
        _workers = workers;
        _cancellationToken = cancellationToken;
        _curves = curves;
        _likelihood = new MarginalLikelihood(data, settings.Half, curves.Range, workers);
        Values = start ?? Start(data);
    }

    /// <summary>The values of the items, on the scale of <see cref="Curves"/>.</summary>
    internal ItemValues Values { get; private set; }

    internal AbilityCurves Curves => _curves;

    /// <summary>Gets the values on a scale where ability has a mean of 0 and a standard deviation of 1 over everyone.</summary>
    internal ItemValues GetStandardValues() => _curves.Standardize(Values);

    internal double LogLikelihood { get; private set; }

    internal int NodeCount => _likelihood.NodeCount;

    /// <summary>The weights of the people at <see cref="Values"/>.</summary>
    internal MarginalLikelihood Likelihood => _likelihood;

    /// <summary>The item to set aside, if the fit ended with one.</summary>
    internal int ItemToSetAside { get; private set; } = -1;

    internal UnresolvedReason Reason { get; private set; }

    /// <summary>The curve that the answers do not settle, if the fit failed because of one.</summary>
    internal int FailedCurve { get; private set; } = -1;

    /// <summary>Runs the fit until the values settle or an item has to be set aside.</summary>
    /// <returns>Why there is no fit, or null.</returns>
    internal ItemFitError? Run()
    {
        Weigh();
        AddNodes();
        var (limit, rounds) = (RoughChange, FewestRounds);
        for (var attempt = 0; attempt < MostAttempts; attempt++, limit /= 10, rounds *= 2)
        {
            var change = double.PositiveInfinity;
            for (var round = 0; round < rounds && change > limit; round++)
            {
                change = Improve();
                _settings.RoundFinished?.Invoke();
                if (FindExtremeCurve())
                {
                    return _error;
                }

                AddNodes();
                if (FindSteepItem())
                {
                    return _error;
                }
            }

            if (TakeNewtonSteps())
            {
                return _error;
            }
        }

        return ItemFitError.NotConverged;
    }

    /// <summary>
    /// Gets the standard errors of the discrimination and difficulty of each item, after a fit that worked with one normal
    /// curve.
    /// </summary>
    internal (double Discrimination, double Difficulty)[] GetErrors()
    {
        var covariance = _factor!.GetInverse();
        var layout = new ValueLayout(Values.Count, _isShared, 0);
        var errors = new (double, double)[Values.Count];
        for (var item = 0; item < errors.Length; item++)
        {
            var (slope, intercept) = (layout.GetSlope(item), layout.GetIntercept(item));
            var discrimination = Values.Slopes[item];
            var difficulty = -Values.Intercepts[item] / discrimination;

            // The difficulty is −intercept / slope. Near the values it changes by −(difficulty · slope change + intercept
            // change) / slope, and the variance follows from that.
            var variance = difficulty * difficulty * covariance[slope, slope] + 2 * difficulty * covariance[slope, intercept] +
                covariance[intercept, intercept];
            errors[item] = (Math.Sqrt(covariance[slope, slope]), Math.Sqrt(variance) / discrimination);
        }

        return errors;
    }

    /// <summary>
    /// Gets the standard errors of the differences in discrimination and difficulty between two items, after a fit that worked
    /// with normal curves.
    /// </summary>
    /// <remarks>
    /// The covariances hold while the largest group stays where it is. Over everyone, ability has a standard deviation of 1. When
    /// another group moves, that unit changes, and every slope and difficulty with it.
    /// </remarks>
    internal (double Discrimination, double Difficulty) GetDifferenceErrors(int first, int second)
    {
        var layout = new ValueLayout(Values.Count, _isShared, _curves.FreeCount);
        var (firstDifficulty, secondDifficulty) = (GetDifficulty(first), GetDifficulty(second));
        var discrimination = new double[layout.Count];
        discrimination[layout.GetSlope(second)] += 1;
        discrimination[layout.GetSlope(first)] -= 1;
        AddUnit(discrimination, Values.Slopes[second] - Values.Slopes[first]);

        var difficulty = new double[layout.Count];
        AddDifficulty(second, secondDifficulty, 1);
        AddDifficulty(first, firstDifficulty, -1);
        AddUnit(difficulty, firstDifficulty - secondDifficulty);
        return (GetError(discrimination), GetError(difficulty));

        double GetDifficulty(int item) => -Values.Intercepts[item] / Values.Slopes[item];

        void AddDifficulty(int item, double value, int sign)
        {
            difficulty[layout.GetSlope(item)] -= sign * value / Values.Slopes[item];
            difficulty[layout.GetIntercept(item)] -= sign / Values.Slopes[item];
        }

        void AddUnit(double[] changes, double difference)
        {
            var curves = (NormalCurves)_curves;
            for (var place = 0; place < curves.FreeCount; place++)
            {
                var curve = curves.GetFreeCurve(place);
                var (mean, deviation) = (curves.Means[curve], curves.Deviations[curve]);
                var share = (double)_data.GroupCounts[curve] / _data.PersonCount;
                changes[layout.GetCurve(place)] += difference * share * mean * deviation;
                changes[layout.GetCurve(place) + 1] += difference * share * deviation * deviation / Math.Sqrt(2);
            }
        }

        double GetError(double[] changes)
        {
            var solution = _factor!.Solve(changes);
            var variance = 0.0;
            for (var i = 0; i < changes.Length; i++)
            {
                variance += solution[i] * changes[i];
            }

            return Math.Sqrt(variance);
        }
    }

    /// <summary>Whether a bank can hold the discrimination and the difficulty of an item.</summary>
    internal static bool HasDifficulty(double slope, double intercept) =>
        slope >= SmallestSlope && Math.Abs(intercept / slope) <= LargestDifficulty;

    private void Weigh()
    {
        if (_curves.Range > _likelihood.LargestAbility)
        {
            // Leave room to spare, because the curves can go on moving.
            const double Room = 1.25;
            _likelihood = new MarginalLikelihood(_data, _likelihood.Density, Room * _curves.Range, _workers, _likelihood);
        }

        LogLikelihood = _likelihood.Evaluate(Values, _curves, _cancellationToken);
        _likelihood.CountAnswers(_cancellationToken);
    }

    /// <summary>Updates the items and the curves from the weights, and weighs the nodes again.</summary>
    /// <returns>The largest change in a value. For an item, it is a share of the slope if that is more than 1.</returns>
    private double Improve()
    {
        var updated = _isShared
            ? ItemUpdate.UpdateShared(_data, _likelihood, Values, _workers, _cancellationToken)
            : ItemUpdate.UpdateEach(_data, _likelihood, Values, _workers, _cancellationToken);
        (_curves, updated, var change) = _curves.Improve(_data, _likelihood, updated);
        for (var item = 0; item < updated.Count; item++)
        {
            var size = Math.Max(1, Math.Abs(Values.Slopes[item]));
            change = Math.Max(change, Math.Abs(updated.Slopes[item] - Values.Slopes[item]) / size);
            change = Math.Max(change, Math.Abs(updated.Intercepts[item] - Values.Intercepts[item]) / size);
        }

        Values = updated;
        Weigh();
        return change;
    }

    /// <summary>Halves the distance between the nodes until they are close enough for the length of the test.</summary>
    /// <returns>Whether there are more nodes than before.</returns>
    private bool AddNodes()
    {
        var before = NodeCount;
        while (_settings.AddsNodes && _likelihood.IsTooCoarse(Values.LargestSlope))
        {
            _likelihood = new MarginalLikelihood(_data, 2 * _likelihood.Density, _likelihood.LargestAbility, _workers, _likelihood);
            Weigh();
        }

        return NodeCount > before;
    }

    /// <summary>Takes Newton steps until they are too short to matter.</summary>
    /// <returns>Whether the fit ended.</returns>
    private bool TakeNewtonSteps()
    {
        CholeskyFactorization? factor = null;
        var isDamped = false;
        var previous = double.PositiveInfinity;
        for (var step = 0; step < MostNewtonSteps; step++)
        {
            var sums = ItemUpdate.AddAll(_data, _likelihood, Values, _workers, _cancellationToken);
            var curveSums = _curves.AddAll(_data, _likelihood);
            var isFresh = factor is null;
            if (factor is null)
            {
                var information = ObservedInformation.Create(_data, _likelihood, Values, _curves, sums, curveSums, _isShared,
                    _workers, _cancellationToken);
                var (flattest, itemParts, _, curveParts) = information.GetFlattestDirection();
                if (Math.Abs(flattest) < _settings.FlatShare)
                {
                    return HandleFlatDirection(itemParts, curveParts);
                }

                // If the likelihood curves upward in some direction, a plain Newton step can lead away from the best values.
                // This amount of damping turns that curve over and keeps its size.
                isDamped = flattest < 0;
                factor = information.Factor(isDamped ? -2 * flattest : 0);
                if (factor is null)
                {
                    return false;
                }
            }

            // The length of the step in standard errors.
            var gradient = ObservedInformation.GetGradient(sums, curveSums, _isShared);
            var move = factor.Solve(gradient);
            var squares = 0.0;
            for (var i = 0; i < move.Length; i++)
            {
                squares += move[i] * gradient[i];
            }

            var length = Math.Sqrt(Math.Max(squares, 0));
            if (isDamped && length <= Precision)
            {
                return false;
            }

            if (isFresh && length <= Precision)
            {
                if (TurnReversedScales(factor))
                {
                    Weigh();
                    factor = null;
                    continue;
                }

                var layout = new ValueLayout(Values.Count, _isShared, _curves.FreeCount);
                if (_curves is BentCurve bent &&
                    bent.CountPeopleBehind(factor, layout.ItemRows) < _settings.FewestPeopleBehindShape)
                {
                    return FailCurve(0);
                }

                _factor = factor;
                _ = FindItemWithoutPositiveSlope();
                return true;
            }

            if (!isFresh && (length <= Precision || length > GoodProgress * previous))
            {
                factor = null;
                previous = double.PositiveInfinity;
                continue;
            }

            previous = length;
            var share = TakeStep(move);
            if (share == 0)
            {
                return false;
            }

            if (FindExtremeCurve() || FindSteepItem())
            {
                return true;
            }

            if (AddNodes() || share < 1 || isDamped)
            {
                factor = null;
            }
        }

        return false;
    }

    /// <summary>Turns a part of the scale around if its mirror image agrees with more of the items.</summary>
    /// <remarks>
    /// <para>
    /// The model cannot tell a scale from its mirror image. In a two-parameter fit this holds for each set of linked items by
    /// itself, so each set chooses its own direction. Groups or an estimated shape can tie sets together, and then these choose
    /// one direction.
    /// </para>
    /// <para>
    /// Each item votes for the direction in which its slope is positive. A vote counts for more if the slope is clearly
    /// different from zero, so that many items that measure almost nothing cannot outvote a few good ones. It has a limit, so
    /// that one steep item cannot outvote several others.
    /// </para>
    /// </remarks>
    /// <returns>Whether any slope changed.</returns>
    private bool TurnReversedScales(CholeskyFactorization factor)
    {
        if (Values.Slopes.All(slope => slope >= 0))
        {
            return false;
        }

        var sets = _data.LinkItems();
        if (_isShared)
        {
            sets.LinkAll();
            (_curves, Values) = _curves.Turn(_data, Values, sets, [.. Values.Slopes.Select(_ => true)]);
            return true;
        }

        var covariance = factor.GetInverse();
        _curves.LinkDirections(_data, sets);
        var (votes, sums) = (new double[Values.Count], new double[Values.Count]);
        for (var item = 0; item < Values.Count; item++)
        {
            var slope = Values.Slopes[item];
            votes[sets.Find(item)] += Math.Clamp(slope / Math.Sqrt(covariance[2 * item, 2 * item]), -LargestVote, LargestVote);
            sums[sets.Find(item)] += slope;
        }

        // If the votes are equal, the sum of the slopes decides.
        var isReversed = votes.Zip(sums, (vote, sum) => vote < 0 || (vote == 0 && sum < 0)).ToArray();
        if (!isReversed.Contains(true))
        {
            return false;
        }

        (_curves, Values) = _curves.Turn(_data, Values, sets, isReversed);
        return true;
    }

    /// <summary>Takes a step, or the largest part of it that does not make the fit worse.</summary>
    /// <returns>The part of the step taken, which is 0 if no part helps.</returns>
    private double TakeStep(double[] move)
    {
        const double Rounding = 1e-12;
        var (before, curvesBefore, logLikelihood) = (Values, _curves, LogLikelihood);
        var layout = new ValueLayout(before.Count, _isShared, _curves.FreeCount);

        // A long step can go far past the best values. Do not let a slope change by more than its size, or than 1 if it is
        // smaller. Do not let a value of a curve change by more than 1 either.
        var share = 1.0;
        for (var item = 0; item < before.Count; item++)
        {
            share = Math.Min(share, Math.Max(1, Math.Abs(before.Slopes[item])) / Math.Abs(move[layout.GetSlope(item)]));
        }

        foreach (var change in move.AsSpan(layout.ItemRows))
        {
            share = Math.Min(share, 1 / Math.Abs(change));
        }

        for (var halving = 0; halving <= MostHalvings; halving++)
        {
            (_curves, Values) = curvesBefore.Move(_data, move.AsSpan(layout.ItemRows), share, MoveItems());
            Weigh();
            if (LogLikelihood >= logLikelihood - Rounding * Math.Abs(logLikelihood))
            {
                return share;
            }

            share /= 2;
        }

        (Values, _curves) = (before, curvesBefore);
        Weigh();
        return 0;

        ItemValues MoveItems() => new(
            [.. before.Slopes.Select((slope, item) => slope + share * move[layout.GetSlope(item)])],
            [.. before.Intercepts.Select((intercept, item) => intercept + share * move[layout.GetIntercept(item)])]);
    }

    // The curve that goes past a limit need not be the cause. If a large group says yes to everything, its mean moves away from
    // the others. Over everyone the standard deviation stays 1, so the curves of the others become narrow.
    private bool FindExtremeCurve() =>
        !_curves.AreWithinLimits() && FailCurve(_curves.FindLeastSettled(_data, _likelihood).Curve);

    private bool FindSteepItem()
    {
        var slopes = GetStandardValues().Slopes;
        var steepest = 0;
        for (var item = 1; item < slopes.Length; item++)
        {
            if (Math.Abs(slopes[item]) > Math.Abs(slopes[steepest]))
            {
                steepest = item;
            }
        }

        if (Math.Abs(slopes[steepest]) <= LargestSlope)
        {
            return false;
        }

        return !_isShared ? SetAside(steepest, UnresolvedReason.UnlimitedDiscrimination)
            : _curves is BentCurve ? FailCurve(0)
            : Fail(ItemFitError.FlatLikelihood);
    }

    /// <summary>Finds what can move without an effect on the likelihood. It sets an item aside, and nothing else.</summary>
    /// <param name="items">How much of the flat direction belongs to each item.</param>
    /// <param name="curves">How much of it belongs to each free curve.</param>
    private bool HandleFlatDirection(double[] items, double[] curves)
    {
        // A step keeps one curve where it is. If that is the one that the answers do not settle, everything else moves instead. So
        // look at each curve by itself first.
        if (curves.Length > 0 && _curves.FindLeastSettled(_data, _likelihood) is { Share: < LeastSettled } least)
        {
            return FailCurve(least.Curve);
        }

        // Items that nobody links share no value in a two-parameter fit. So if several linked sets have a flat direction, any mix
        // of these is flat too, and each item can hold a small part of it. Look only at the part in one of the sets and in the
        // curves.
        var largest = Array.IndexOf(items, items.Max());
        var whole = 1.0;
        if (!_isShared)
        {
            var sets = _data.LinkItems();
            whole = curves.Sum() +
                Enumerable.Range(0, items.Length).Where(item => sets.Find(item) == sets.Find(largest)).Sum(item => items[item]);
        }

        // Several items of a set can share a flat direction. So the item with the largest part is the one to set aside even if it
        // does not hold all of it. If many items share it, the cause is not an item. A group whose place is not settled takes
        // all the items that only it answered along, so it need not hold a large part.
        if (curves.Length > 0 && curves.Max() > items[largest])
        {
            return FailCurve(_curves.GetFreeCurve(Array.IndexOf(curves, curves.Max())));
        }

        return items[largest] < LeastPart * whole
            ? Fail(ItemFitError.FlatLikelihood)
            : SetAside(largest, UnresolvedReason.FlatLikelihood);
    }

    private bool FindItemWithoutPositiveSlope()
    {
        var values = GetStandardValues();
        var item = Array.IndexOf(values.Slopes, values.Slopes.Min());
        if (values.Slopes[item] >= SmallestSlope)
        {
            // An item with a slope of almost zero can have a difficulty that the bank cannot hold.
            item = 0;
            while (item < values.Count && HasDifficulty(values.Slopes[item], values.Intercepts[item]))
            {
                item++;
            }

            if (item == values.Count)
            {
                return false;
            }
        }

        return _isShared
            ? Fail(ItemFitError.NoSharedAbility)
            : SetAside(item, UnresolvedReason.NoPositiveDiscrimination);
    }

    private bool FailCurve(int curve)
    {
        FailedCurve = curve;
        return Fail(_curves.Unresolved);
    }

    private bool Fail(ItemFitError error)
    {
        _error = error;
        return true;
    }

    private bool SetAside(int item, UnresolvedReason reason)
    {
        ItemToSetAside = item;
        Reason = reason;
        return true;
    }

    private static ItemValues Start(FitData data)
    {
        // Averaging over ability brings the chances closer to a half. This factor undoes most of that for a slope of 1.
        const double Factor = 1.16;
        var slopes = new double[data.ItemCount];
        var intercepts = new double[data.ItemCount];
        Array.Fill(slopes, 1);
        for (var item = 0; item < slopes.Length; item++)
        {
            var yes = data.YesCounts[item];
            var no = data.ItemStarts[item + 1] - data.ItemStarts[item] - yes;
            intercepts[item] = Factor * Math.Log((yes + 0.5) / (no + 0.5));
        }

        return new ItemValues(slopes, intercepts);
    }
}
