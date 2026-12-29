// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

public sealed class RowSelectionTests
{
    [Fact]
    public void SamplingCopiesRowAlignedInputsAndRetainsTheOriginalSchema()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1, 2])
            .Continuous<double>("z", [3, 2, 7], center: Center.Mean).Build();
        var hits = Series.Create([1, 4, 2], name: "hits");
        var sizes = Series.Create([4, 6, 8], name: "n");
        var spec = new RegressionSpec(design, Response.Binomial(hits, sizes), Link.Logit,
            Offset.Fixed([0.1, 0.2, 0.3])).Without(design.Schema.Term("x"));
        int[] ids = [2, 0, 2];
        var rows = spec.SelectRows(ids);
        ids[0] = 1;
        Assert.Same(spec.Design.Schema, rows.Design.Schema);
        Assert.Equal([0, 2], rows.FullColumnIndices);
        Assert.Equal([3d, -1, 3], Enumerable.Range(0, 3).Select(i => rows.Design[i, 1]));
        Assert.Equal([0.3, 0.1, 0.3], rows.Offset!.Values.ToArray());
        var counts = Assert.IsType<BinomialResponse>(rows.Response);
        Assert.Equal("hits", counts.Name);
        Assert.Equal("n", counts.TrialsName);
        Assert.Equal([2, 1, 2], counts.Successes.ToArray());
        Assert.Equal([8, 4, 8], counts.Trials.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => spec.SelectRows([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => spec.SelectRows([0, -1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => spec.SelectRows([3]));
        var missing = new RegressionSpec(design, Response.Gaussian([1, 2, double.NaN]), Link.Identity);
        Assert.Throws<InvalidOperationException>(() => missing.SelectRows([0, 1]));
    }
}
