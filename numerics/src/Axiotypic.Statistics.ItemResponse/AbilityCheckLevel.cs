// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The share of the people whose ability lies in one range, as the fit assumed it and as the answers suggest.</summary>
public sealed class AbilityCheckLevel
{
    internal AbilityCheckLevel(double lower, double upper, double assumedShare, double estimatedShare)
    {
        Lower = lower;
        Upper = upper;
        AssumedShare = assumedShare;
        EstimatedShare = estimatedShare;
    }

    /// <summary>Gets the lower end of the range, which is negative infinity for the first one.</summary>
    /// <remarks>
    /// It is the distance from the mean ability in standard deviations. In a fit without groups this is the ability itself. In a
    /// fit with groups, the mean and the standard deviation are those of the group.
    /// </remarks>
    public double Lower { get; }

    /// <summary>Gets the upper end of the range, which is positive infinity for the last one.</summary>
    public double Upper { get; }

    /// <summary>Gets the share of the people in the range under the normal curve of the fit, from 0 to 1.</summary>
    public double AssumedShare { get; }

    /// <summary>
    /// Gets the share under the curve that describes the answers best. It is NaN if <see cref="AbilityCheck.Gap"/> is NaN.
    /// </summary>
    public double EstimatedShare { get; }

    /// <summary>Writes the range and the two shares in the invariant culture.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{DescribeRange()}: {AssumedShare:F2} of the people under the normal curve, and ") + (double.IsNaN(EstimatedShare)
            ? "the answers cannot tell"
            : string.Create(CultureInfo.InvariantCulture, $"{EstimatedShare:F2} from the answers"));

    internal string DescribeRange() => AbilityRanges.Describe(Lower, Upper);
}
