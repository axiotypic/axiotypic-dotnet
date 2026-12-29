// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The sugar beet example of Halekoh and Højsgaard (2014), https://doi.org/10.18637/jss.v059.i09.</summary>
/// <remarks>
/// Three blocks have two whole plots each, one for each harvesting time. Each whole plot has five sowing times. Sections 3.2
/// and 3.3 print the sums of squares, and this response has the same ones. The design is balanced, so the tests depend only
/// on them.
/// </remarks>
internal static class SugarBeetExample
{
    internal static RegressionSpec Create()
    {
        const double block = 0.098 / 3;
        const double harvest = 0.289 / 3;
        const double wholePlots = 0.038 / 3;
        const double sow = 1.01;
        const double plots = 0.05;
        double[] blocks = [1, -1, 0];
        double[] pairs = [1, 0, -1];
        double[] times = [2, 1, 0, -1, -2];
        double[] errors = [1, -1, 0, 0, 0];
        var rows = Enumerable.Range(0, 30).Select(i => (Block: i / 10, Harvest: i / 5 % 2, Sow: i % 5)).ToArray();
        var y = rows.Select(r =>
        {
            var sign = r.Harvest == 0 ? 1 : -1;
            return 17 + blocks[r.Block] * Math.Sqrt(block / 20) + sign * Math.Sqrt(harvest / 30)
                + sign * pairs[r.Block] * Math.Sqrt(wholePlots / 20) + times[r.Sow] * Math.Sqrt(sow / 60)
                + sign * pairs[r.Block] * errors[r.Sow] * Math.Sqrt(plots / 8);
        }).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical("block", rows.Select(r => r.Block).ToArray(), [0, 1, 2], Coding.Treatment(0))
            .Categorical("sow", rows.Select(r => r.Sow).ToArray(), [0, 1, 2, 3, 4], Coding.Treatment(0))
            .Categorical("harvest", rows.Select(r => r.Harvest).ToArray(), [0, 1], Coding.Treatment(0)).Build();
        var plot = GroupIndex.Create(
            Series.Create(rows.Select(r => 2 * r.Block + r.Harvest).ToArray(), name: "plot"), [0, 1, 2, 3, 4, 5]);
        return new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(plot, new DesignMatrixBuilder(rows.Length).Intercept().Build());
    }
}
