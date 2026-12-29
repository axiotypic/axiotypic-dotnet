// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

internal sealed partial class ScalePreparation
{
    // Matplotlib uses the same share. See https://matplotlib.org/stable/users/explain/axes/autoscale.html#margins.
    private static readonly ExactNumber _defaultMargin = ExactNumber.FromDecimal(0.05m);

    private ExactNumber? _margin = axis?.Margin;
    private bool _smallestIsBaseline;
    private bool _largestIsBaseline;

    /// <summary>Moves each limit away from the data, unless a mark grows from it.</summary>
    /// <param name="limits">The smallest and largest values, which differ.</param>
    private PreparedDomain AddMargin(PreparedDomain limits)
    {
        var none = ExactNumber.FromInteger(0);
        var margin = _margin ?? _defaultMargin;
        var below = _smallestIsBaseline ? none : margin;
        var above = _largestIsBaseline ? none : margin;
        if (_kind is ScaleKind.Log10 or ScaleKind.SquareRoot)
        {
            return new NonlinearScale(limits, _kind).Extend(below, above);
        }

        var width = limits.End - limits.Start;
        var (start, end) = (limits.Start - (below * width), limits.End + (above * width));
        if (_kind == ScaleKind.Utc)
        {
            var latest = ExactNumber.FromInteger(DateTime.MaxValue.Ticks);
            (start, end) = (start.Sign < 0 ? none : start, end.CompareTo(latest) > 0 ? latest : end);
        }

        // A limit with a margin is calculated from both values.
        var fromDouble = limits.StartFromDouble || limits.EndFromDouble;
        return new(start, end)
        {
            StartFromDouble = below.IsZero ? limits.StartFromDouble : fromDouble,
            EndFromDouble = above.IsZero ? limits.EndFromDouble : fromDouble,
        };
    }
}
