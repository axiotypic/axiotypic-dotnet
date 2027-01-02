// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

// Average likelihoods close to one, optionally with importance weights also close to one.
internal struct CenteredLikelihood
{
    private CompensatedSum _linear, _remainder, _mass;

    // Below this magnitude, rounding exp(x) near one can lose half the digits of x or more.
    internal static double Limit => Math.Sqrt(DoubleConstants.MachineEpsilon);

    internal readonly double LogMean => VectorFunctions.LogOnePlus((_linear.Value + _remainder.Value) / _mass.Value);

    // Return exp(x) − 1 for relative efficiency. Keep its nonlinear part separate in the mean
    // because opposite log densities can cancel exactly. At the limit, x⁴/24 is below one ulp of x²/2.
    internal double Add(double x, double weightChange = 0)
    {
        var remainder = x * x * (0.5 + (x / 6));
        var change = x + remainder;
        _linear.Add(x);
        _remainder.Add(remainder + (weightChange * change));
        _mass.Add(1 + weightChange);
        return change;
    }
}
