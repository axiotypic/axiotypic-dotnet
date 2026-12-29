// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>Uncorrected odds and a two-sided Wald interval on the natural log scale.</summary>
public sealed class TableOdds
{
    internal TableOdds(int a, int b, int c, int d, double level)
    {
        var critical = NormalDistribution.Standard.GetInterval(level).Upper;
        var ad = (long)a * d;
        var bc = (long)b * c;
        OddsRatio = (double)ad / bc;
        YulesQ = (double)(ad - bc) / (ad + bc);
        LogOddsRatio = OddsRatio is > 0.5 and < 1.5
            ? GammaFunctions.LogOnePlus((double)(ad - bc) / bc)
            : Math.Log(OddsRatio);
        LogStandardError = ad == 0 || bc == 0 ? double.NaN : Math.Sqrt((1.0 / a) + (1.0 / b) + (1.0 / c) + (1.0 / d));
        var halfWidth = critical * LogStandardError;
        LogInterval = (LogOddsRatio - halfWidth, LogOddsRatio + halfWidth);
    }

    /// <summary>Gets the cross-product ratio, including zero, positive infinity or NaN for zero over zero.</summary>
    public double OddsRatio { get; }

    /// <summary>Gets the natural logarithm of the odds ratio, including either infinity or NaN.</summary>
    public double LogOddsRatio { get; }

    /// <summary>Gets the standard error of the log odds ratio, or NaN for any zero cell.</summary>
    public double LogStandardError { get; }

    /// <summary>Gets the log odds ratio interval. Both limits are NaN for any zero cell.</summary>
    public (double Lower, double Upper) LogInterval { get; }

    /// <summary>Gets Yule's Q, the difference of cross products divided by their sum, or NaN for a zero sum.</summary>
    public double YulesQ { get; }
}
