// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

// Keep only the two terms needed for a compensated sum of finite values. Grouped log
// likelihoods reject nonfinite totals after summing.
internal struct CompensatedSum(double initial)
{
    private double _sum = initial;
    private double _correction;

    internal readonly double Value => _sum + _correction;

    internal void Add(double term)
    {
        var next = _sum + term;
        _correction += FloatingPointSummation<double>.RoundingError(_sum, term, next);
        _sum = next;
    }
}
