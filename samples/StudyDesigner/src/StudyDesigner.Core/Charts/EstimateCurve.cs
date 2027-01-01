// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

    private readonly Func<double, double> _getDensity;
    private readonly Func<double, double> _getShareAbove;
    private readonly double _standardError;

    /// <summary>Creates the curve.</summary>
    /// <param name="plan">The planned study.</param>
    /// <param name="gain">The true gain. It is not negative.</param>
    public EstimateCurve(StudyPlan plan, double gain)
    {
        var (planned, inputs) = (plan.Planned, plan.Inputs);
        _standardError = planned.StandardError;
        var errors = gain / _standardError;
        if (inputs is { Design: StudyDesign.Regression, Regression: { } regression })
        {
            var statistic = new CoefficientStatistic(inputs.PlannedSize, regression.Adjusted.Length);
            var effect = gain / (inputs.StandardDeviation * regression.Spread);
            (_getDensity, _getShareAbove) = (value => statistic.GetDensity(value, effect), value => statistic.GetShareAbove(value, effect));
        }
        else
        {
            var statistic = new NoncentralStudentTDistribution(planned.DegreesOfFreedom, errors);
            (_getDensity, _getShareAbove) = (statistic.Density, statistic.UpperProbability);
        }

        // The density has one top. It is near the gain in standard errors or below it, so leave out the lower third or the upper one
        // in turn.
        var (low, high) = (0.0, 2 * errors);
        for (var i = 0; i < 40; i++)
        {
            var third = (high - low) / 3;
            (low, high) = _getDensity(low + third) < _getDensity(high - third)
                ? (low + third, high)
                : (low, high - third);
        }

        var top = (low + high) / 2;
        var highest = _getDensity(top);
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

            bool IsVisible(double distance) => _getDensity(top + (side * distance)) > LowestHeight * highest;
        }
    }

    /// <summary>Where the curve starts.</summary>
    public double First { get; }

    /// <summary>Where the curve ends.</summary>
    public double Last { get; }

    /// <summary>The height of its top.</summary>
    public double Highest { get; }

    /// <summary>The height of the curve. It shows only the shape, so it has no unit.</summary>
    public double GetHeight(double estimate) => _getDensity(estimate / _standardError);

    /// <summary>The share of the studies with an estimate above this one.</summary>
    public double GetShareAbove(double estimate) => _getShareAbove(estimate / _standardError);

    /// <summary>The share of the studies with an estimate below this one.</summary>
    public double GetShareBelow(double estimate) => 1 - GetShareAbove(estimate);

    /// <summary>The estimate that halves the studies above this one, or the end of the curve if that comes first.</summary>
    public double GetMiddleAbove(double estimate)
    {
        var (half, low, high) = (GetShareAbove(estimate) / 2, estimate, double.Max(estimate, Last));
        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) / 2;
            (low, high) = GetShareAbove(middle) > half ? (middle, high) : (low, middle);
        }

        return high;
    }
}
