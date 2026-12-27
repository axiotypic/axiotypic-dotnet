// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics.Regression;

/// <summary>A two-sided test with a normal reference when degrees of freedom are absent.</summary>
/// <remarks>
/// The statistic and the p-value are NaN if the estimate and its standard error are both zero, as they are for a contrast
/// with only zero weights.
/// </remarks>
public readonly record struct MarginalEstimate(double Estimate, double StandardError, double Statistic,
    int? DegreesOfFreedom, double PValue)
{
    /// <summary>Returns a two-sided interval around the estimate on the linear predictor scale.</summary>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        StudentTInference.ValidateLevel(level);

        var critical = StudentTInference.GetCentralQuantile(Reference(DegreesOfFreedom), level);
        return StudentTInference.GetCentralInterval(Estimate, StandardError, critical);
    }

    /// <summary>Gets the difference between an estimate and a target, in standard errors.</summary>
    internal static double GetStatistic(double estimate, double target, double error)
    {
        // Two large numbers of opposite sign can differ by more than a double can hold. Half of each is then exact.
        var difference = estimate - target;
        return double.IsFinite(difference) ? difference / error : (0.5 * estimate - 0.5 * target) / (0.5 * error);
    }

    internal static ContinuousDistribution Reference(int? df)
        => df is int degrees ? new StudentTDistribution(degrees) : NormalDistribution.Standard;
}
