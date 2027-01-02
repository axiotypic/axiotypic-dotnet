// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Statistics;

namespace Axiotypic.Consumer;

public class NamespaceTests
{
    [Fact]
    public void TheFactoryWorksWithAnOrdinaryImportOutsideTheNamespace()
    {
        int[] x = [0, 1, 2];
        double[] y = [1, 3, 5];
        var line = Mark.FittedLine(LinearRegression.Fit(x, y), new Range<int>(0, 2)).WithKey("fit");
        var prepared = Figure.Single(Plots.Points(x, y).Add(line)).Prepare(TestContext.Current.CancellationToken);
        Assert.True(prepared.TryGetTable("fit", out var table));
        Assert.Same(prepared.GetTable("fit"), table);
        Assert.Equal(2, Assert.Single(table.Values<double>("slope")));
        Assert.False(prepared.TryGetTable("layer-1", out var raw));
        Assert.Null(raw);
        Assert.False(prepared.TryGetTable("absent", out var absent));
        Assert.Null(absent);
    }
}
