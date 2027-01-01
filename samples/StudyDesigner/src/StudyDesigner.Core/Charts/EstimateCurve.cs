// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core.Charts;

/// <summary>
/// What many studies estimate if the gain is the same in all of them. Each study has its own spread, and the test compares the
/// estimate with that. The limit in points is therefore not the same in each study. This curve scales each estimate to the
/// planned spread, so that one limit holds for all and the area above it is the power.
/// </summary>
internal sealed class EstimateCurve
{
    // The curve ends where it is this low next to its top, which is too low to see.
    private const double LowestHeight = 0.001;

    private readonly ImmutableArray<(NoncentralStudentTDistribution Statistic, double Share)> _parts;
    private readonly double _standardError;

    /// <summary>Creates the curve.</summary>
    /// <param name="plan">The planned study.</param>
    /// <param name="gain">The true gain. It is not negative.</param>
    public EstimateCurve(StudyPlan plan, double gain)
    {
        var planned = plan.Planned;
        _standardError = planned.StandardError;

        // Without a gain, the precision of a study does not change its statistic.
        _parts = gain == 0
            ? [(new(planned.DegreesOfFreedom, 0), 1)]
            : [.. plan.Precisions.Select(point => (new NoncentralStudentTDistribution(
                planned.DegreesOfFreedom, point.Precision * gain / planned.StandardError), point.Share))];

        // The density has one top. It is between zero and the largest noncentrality, so leave out the lower third or the upper one
        // in turn.
        var (low, high) = (0.0, _parts.Max(part => part.Statistic.Noncentrality));
        for (var i = 0; i < 40; i++)
        {
            var third = (high - low) / 3;
            (low, high) = GetDensity(low + third) < GetDensity(high - third)
                ? (low + third, high)
                : (low, high - third);
        }

        var top = (low + high) / 2;
        var highest = GetDensity(top);
        (First, Last, Highest) = (_standardError * FindEnd(-1), _standardError * FindEnd(1), highest);

        double FindEnd(int side)
        {
            var (near, far) = (0.0, 1.0);
            while (IsVisible(far))
            {
                (near, far) = (far, 2 * far);
            }

            for (var i = 0; i < 20; i++)
            {
                var middle = (near + far) / 2;
                (near, far) = IsVisible(middle) ? (middle, far) : (near, middle);
            }

            return top + (side * far);

            bool IsVisible(double distance) => GetDensity(top + (side * distance)) > LowestHeight * highest;
        }
    }

    /// <summary>Where the curve starts.</summary>
    public double First { get; }

    /// <summary>Where the curve ends.</summary>
    public double Last { get; }

    /// <summary>The height of its top.</summary>
    public double Highest { get; }

    /// <summary>The height of the curve. It shows only the shape, so it has no unit.</summary>
    public double GetHeight(double estimate) => GetDensity(estimate / _standardError);

    /// <summary>The share of the studies with an estimate above this one.</summary>
    public double GetShareAbove(double estimate) =>
        _parts.Sum(part => part.Share * part.Statistic.UpperProbability(estimate / _standardError));

    /// <summary>The share of the studies with an estimate below this one.</summary>
    public double GetShareBelow(double estimate) =>
        _parts.Sum(part => part.Share * part.Statistic.CumulativeProbability(estimate / _standardError));

    /// <summary>The estimate that halves the studies above this one. Above the end of the curve, it is the end.</summary>
    public double GetMiddleAbove(double estimate)
    {
        var half = GetShareAbove(estimate) / 2;
        var (low, high) = (estimate, double.Max(estimate, Last));
        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) / 2;
            (low, high) = GetShareAbove(middle) > half ? (middle, high) : (low, middle);
        }

        return (low + high) / 2;
    }

    private double GetDensity(double statistic) => _parts.Sum(part => part.Share * part.Statistic.Density(statistic));
}
