// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A two-sided population contrast test with approximate fractional degrees of freedom.</summary>
/// <remarks>
/// See appendix A of <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see>.
/// </remarks>
public readonly record struct SatterthwaiteTTest(double Estimate, double StandardError, double Statistic,
    double DegreesOfFreedom, double PValue)
{
    /// <summary>Gets the two-sided interval for the contrast, centered on its estimate.</summary>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
        => MixedModelFit.ConfidenceInterval(Estimate, StandardError, DegreesOfFreedom, level);
}
