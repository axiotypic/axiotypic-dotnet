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

    // The most that an item can add to the choice of the direction of the scale, in standard errors of its slope.
    private const double LargestVote = 2;

    // Keep the second derivatives for the next step if the last one made the steps this much shorter.
    private const double GoodProgress = 0.1;

    // With nodes 0.75 standard errors apart, the sum over the nodes of a normal curve is wrong by about 1 in 1e15. The chance
    // of a yes has a pole at a distance of π / slope from the real line, which makes the error about e^(−2π² / 0.8), or 2e−11.
    private const double MostErrorsApart = 0.75;
    private const double MostLogOddsApart = 0.8;

    private readonly FitData _data;
    private readonly bool _isShared;
    private readonly ItemFitSettings _settings;
    private readonly int _workers;
    private readonly CancellationToken _cancellationToken;
    private MarginalLikelihood _likelihood;

    // The factor of the second derivatives at the values, after a fit that worked.
    private CholeskyFactorization? _factor;
    private ItemFitError? _error;

    internal ItemFitter(FitData data, ItemModel model, ItemValues? start, ItemFitSettings settings, int workers,
        CancellationToken cancellationToken)
    {
        _data = data;
        _isShared = model == ItemModel.Rasch;
        _settings = settings;
        _workers = workers;
        _cancellationToken = cancellationToken;
        _likelihood = new MarginalLikelihood(data, settings.Half, workers);
        Values = start ?? Start(data);
    }

    internal ItemValues Values { get; private set; }

    internal double LogLikelihood { get; private set; }

    internal int NodeCount => _likelihood.NodeCount;

    /// <summary>The item to set aside, if the fit ended with one.</summary>
    internal int ItemToSetAside { get; private set; } = -1;

    internal UnresolvedReason Reason { get; private set; }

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

    /// <summary>Gets the standard errors of the discrimination and difficulty of each item, after a fit that worked.</summary>
    internal (double Discrimination, double Difficulty)[] GetErrors()
    {
        var covariance = _factor!.GetInverse();
        var errors = new (double, double)[Values.Count];
        for (var item = 0; item < errors.Length; item++)
        {
            var (slope, intercept) = _isShared ? (errors.Length, item) : (2 * item, 2 * item + 1);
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

    private void Weigh()
    {
        LogLikelihood = _likelihood.Evaluate(Values, _cancellationToken);
        _likelihood.CountAnswers(_cancellationToken);
    }

    /// <summary>Updates the items from the weights, resets the scale of ability and weighs the nodes again.</summary>
    /// <returns>The largest change in a value, as a share of the slope of its item if that is more than 1.</returns>
    private double Improve()
    {
        var updated = _isShared
            ? ItemUpdate.UpdateShared(_data, _likelihood, Values, _workers, _cancellationToken)
            : ItemUpdate.UpdateEach(_data, _likelihood, Values, _workers, _cancellationToken);
        var sum = 0.0;
        foreach (var mean in _likelihood.Means)
        {
            sum += mean;
        }

        var center = sum / _data.PersonCount;
        var squares = 0.0;
        for (var person = 0; person < _data.PersonCount; person++)
        {
            var distance = _likelihood.Means[person] - center;
            squares += _likelihood.Variances[person] + distance * distance;
        }

        var spread = Math.Sqrt(squares / _data.PersonCount);
        var change = 0.0;
        for (var item = 0; item < updated.Count; item++)
        {
            updated.Intercepts[item] += center * updated.Slopes[item];
            updated.Slopes[item] *= spread;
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
        while (_settings.AddsNodes && AreTooFarApart())
        {
            _likelihood = new MarginalLikelihood(_data, 2 * _likelihood.Half, _workers, _likelihood);
            Weigh();
        }

        return NodeCount > before;
    }

    private bool AreTooFarApart()
    {
        var smallest = double.PositiveInfinity;
        foreach (var variance in _likelihood.Variances)
        {
            smallest = Math.Min(smallest, variance);
        }

        return _likelihood.Spacing > MostErrorsApart * Math.Sqrt(smallest) ||
            _likelihood.Spacing * Values.LargestSlope > MostLogOddsApart;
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
            var isFresh = factor is null;
            if (factor is null)
            {
                var information = ObservedInformation.Create(_data, _likelihood, Values, sums, _isShared, _workers,
                    _cancellationToken);
                var (flattest, parts) = information.GetFlattestDirection();
                if (Math.Abs(flattest) < _settings.FlatShare)
                {
                    return SetAsideFlatItem(parts);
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
            var gradient = ObservedInformation.GetGradient(sums, _isShared);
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

            if (FindSteepItem())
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

    /// <summary>Turns a scale round if its mirror image agrees with more of the items.</summary>
    /// <remarks>
    /// <para>
    /// The model cannot tell a scale from its mirror image. In a two-parameter fit this holds for each set of linked items by
    /// itself, so each set chooses its own direction.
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

        if (_isShared)
        {
            Values = new ItemValues([.. Values.Slopes.Select(slope => -slope)], Values.Intercepts);
            return true;
        }

        var covariance = factor.GetInverse();
        var sets = _data.LinkItems();
        var (votes, sums) = (new double[Values.Count], new double[Values.Count]);
        for (var item = 0; item < Values.Count; item++)
        {
            var slope = Values.Slopes[item];
            votes[sets.Find(item)] += Math.Clamp(slope / Math.Sqrt(covariance[2 * item, 2 * item]), -LargestVote, LargestVote);
            sums[sets.Find(item)] += slope;
        }

        // If the votes are equal, the sum of the slopes decides.
        var isReversed = votes.Zip(sums, (vote, sum) => vote < 0 || (vote == 0 && sum < 0)).ToArray();
        Values = new ItemValues([.. Values.Slopes.Select((slope, item) => isReversed[sets.Find(item)] ? -slope : slope)],
            Values.Intercepts);
        return isReversed.Contains(true);
    }

    /// <summary>Takes a step, or the largest part of it that does not make the fit worse.</summary>
    /// <returns>The part of the step taken, which is 0 if no part helps.</returns>
    private double TakeStep(double[] move)
    {
        const double Rounding = 1e-12;
        var (before, logLikelihood) = (Values, LogLikelihood);

        // A long step can go far past the best values. Do not let a slope change by more than its size, or than 1 if it is
        // smaller.
        var share = 1.0;
        for (var item = 0; item < before.Count; item++)
        {
            var change = Math.Abs(move[_isShared ? before.Count : 2 * item]);
            share = Math.Min(share, Math.Max(1, Math.Abs(before.Slopes[item])) / change);
        }

        for (var halving = 0; halving <= MostHalvings; halving++)
        {
            Values = Move(before, move, share);
            Weigh();
            if (LogLikelihood >= logLikelihood - Rounding * Math.Abs(logLikelihood))
            {
                return share;
            }

            share /= 2;
        }

        Values = before;
        Weigh();
        return 0;
    }

    private ItemValues Move(ItemValues values, double[] move, double share)
    {
        var slopes = new double[values.Count];
        var intercepts = new double[values.Count];
        for (var item = 0; item < values.Count; item++)
        {
            slopes[item] = values.Slopes[item] + share * move[_isShared ? values.Count : 2 * item];
            intercepts[item] = values.Intercepts[item] + share * move[_isShared ? item : 2 * item + 1];
        }

        return new ItemValues(slopes, intercepts);
    }

    private bool FindSteepItem()
    {
        var steepest = 0;
        for (var item = 1; item < Values.Count; item++)
        {
            if (Math.Abs(Values.Slopes[item]) > Math.Abs(Values.Slopes[steepest]))
            {
                steepest = item;
            }
        }

        if (Math.Abs(Values.Slopes[steepest]) <= LargestSlope)
        {
            return false;
        }

        return _isShared
            ? Fail(ItemFitError.FlatLikelihood)
            : SetAside(steepest, UnresolvedReason.UnlimitedDiscrimination);
    }

    /// <summary>Sets aside the item whose values can move without an effect on the likelihood.</summary>
    /// <param name="parts">How much of the flat direction belongs to each item.</param>
    private bool SetAsideFlatItem(double[] parts)
    {
        // Items that nobody links share no value in a two-parameter fit. So if several linked sets have a flat direction, any mix
        // of these is flat too, and each item can hold a small part of it. Look only at the part in one of the sets.
        var largest = Array.IndexOf(parts, parts.Max());
        var whole = 1.0;
        if (!_isShared)
        {
            var sets = _data.LinkItems();
            whole = Enumerable.Range(0, Values.Count).Where(item => sets.Find(item) == sets.Find(largest)).Sum(item => parts[item]);
        }

        // Several items of a set can share a flat direction. So the item with the largest part is the one to set aside even if it
        // does not hold all of it. If many items share it, the cause is not an item.
        return largest == Values.Count || parts[largest] < LeastPart * whole
            ? Fail(ItemFitError.FlatLikelihood)
            : SetAside(largest, UnresolvedReason.FlatLikelihood);
    }

    private bool FindItemWithoutPositiveSlope()
    {
        var item = Array.IndexOf(Values.Slopes, Values.Slopes.Min());
        if (Values.Slopes[item] >= SmallestSlope)
        {
            // An item with a slope of almost zero can have a difficulty that the bank cannot hold.
            item = 0;
            while (item < Values.Count && Math.Abs(Values.Intercepts[item] / Values.Slopes[item]) <= LargestDifficulty)
            {
                item++;
            }

            if (item == Values.Count)
            {
                return false;
            }
        }

        return _isShared
            ? Fail(ItemFitError.NoSharedAbility)
            : SetAside(item, UnresolvedReason.NoPositiveDiscrimination);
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
