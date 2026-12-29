// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

public sealed class FrameExtensionsTests
{
    [Fact]
    public void ARepeatedInputReportsBothPositionsBeforeCheckingTheType()
    {
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([2], "hours"),
            ReadOnlySeries.Create(["A"], "site"),
            ReadOnlySeries.Create([2.0], "hours"));

        var error = Assert.Throws<ArgumentException>("frame", () => frame.RequireUniqueSeries<double>("hours"));
        Assert.Contains("0 and 2", error.Message, StringComparison.Ordinal);
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
        Assert.Same(frame[1], frame.RequireUniqueSeries<string>("site"));
    }
}
