// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian;

namespace DiagnosisTrial;

/// <summary>Builds a case again with data that its fitted model made.</summary>
internal static class Twin
{
    [ThreadStatic]
    private static double[]? s_data;

    internal static double[] Or(double[] y) => s_data ?? y;

    internal static int[] Or(int[] y) => s_data is null ? y : [.. s_data.Select(v => (int)v)];

    internal static Model Build(Func<int, Model> build, int seed, double[] data)
    {
        s_data = data;
        try
        {
            return build(seed);
        }
        finally
        {
            s_data = null;
        }
    }
}
