// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Warnings;

internal sealed record Truth(double Mean, double Sd, double Q95, double Q975, double Tail = 0.025)
{
    private static readonly NormalDistribution s_normal = NormalDistribution.Standard;
    private static readonly StudentTDistribution s_student = new(5);
    internal static readonly Truth Gaussian = Normal(1);
    internal static readonly Truth Lognormal = new(Math.Exp(0.5), Math.Sqrt(Math.E * (Math.E - 1)),
        Math.Exp(Gaussian.Q95), Math.Exp(Gaussian.Q975));
    internal static readonly Truth Student = new(0, Math.Sqrt(5.0 / 3), s_student.Quantile(0.95), s_student.Quantile(0.975));
    internal static readonly Truth Discrete = new(2.2, Math.Sqrt(6.52 - 2.2 * 2.2), 4, 5, 0.01);
    internal static readonly Truth Funnel = new(0, Math.Exp(2.25), Invert(FunnelCdf, 0.95), Invert(FunnelCdf, 0.975));

    internal static Truth Normal(double sd) => new(0, sd, sd * s_normal.Quantile(0.95), sd * s_normal.Quantile(0.975));

    internal static Truth Mixture(double p)
    {
        double Cdf(double x) => (1 - p) * s_normal.CumulativeProbability(x + 3) + p * s_normal.CumulativeProbability(x - 3);
        return new(6 * p - 3, Math.Sqrt(1 + 36 * p * (1 - p)), Invert(Cdf, 0.95), Invert(Cdf, 0.975));
    }

    private static double Invert(Func<double, double> cdf, double p)
    {
        double lo = -100, hi = 100;
        for (var i = 0; i < 64; i++)
        {
            var x = (lo + hi) / 2;
            if (cdf(x) < p)
            {
                lo = x;
            }
            else
            {
                hi = x;
            }
        }

        return hi;
    }

    // Integrate over omega / 3. The omitted normal tails have mass below 2e-23.
    private static double FunnelCdf(double x)
    {
        const int Steps = 2048;
        const double H = 20.0 / Steps;
        var sum = 0.0;
        for (var i = 0; i <= Steps; i++)
        {
            var z = -10 + H * i;
            var weight = i is 0 or Steps ? 1 : i % 2 == 0 ? 2 : 4;
            sum += weight * Math.Exp(-z * z / 2) * s_normal.CumulativeProbability(x * Math.Exp(-1.5 * z));
        }

        return sum * H / (3 * Math.Sqrt(2 * Math.PI));
    }
}
