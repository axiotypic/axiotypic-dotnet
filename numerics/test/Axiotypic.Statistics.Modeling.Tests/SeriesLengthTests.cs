// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

public sealed class SeriesLengthTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ASeriesMustSupplyTheRowsItReports(int length)
    {
        var series = new CustomSeries<int>("x", length, [1, 2]);
        var builder = new DesignMatrixBuilder(length).Intercept();
        Assert.Throws<ArgumentException>("series", () => builder.Continuous(series));
        Assert.Throws<ArgumentException>("series", () => builder.Categorical(series, levels: [1, 2]));
        Assert.Throws<ArgumentException>("series", () => GroupIndex.Create(series, [1, 2]));
        Assert.Throws<ArgumentException>("counts", () => Response.Poisson(series));
        Assert.Throws<ArgumentException>("series", () => Offset.Fixed(series));
        Assert.Throws<ArgumentException>("precisions", () => ObservationWeights.Precision(series));

        // A rejected column must not reserve the name or change the row count.
        var design = builder.Continuous<int>("x", new int[length]).Build();
        Assert.Equal(length, design.RowCount);
        Assert.Equal(2, design.ColumnCount);
    }

    [Fact]
    public void AStudyChecksTheRowsBeforeKeepingAColumn()
    {
        var frame = new CustomFrame(new CustomSeries<int>("n", 2, [1]));
        Assert.Throws<ArgumentException>("frame", () => StudyData.FromFrame("study", "v1", frame));
    }

    [Fact]
    public void ATransformChecksTheLengthEvenForASingleInput()
    {
        var data = new CustomFrame(new CustomSeries<int>("x", 1, [0, 1]));
        var numbers = new DesignMatrixBuilder().Continuous<int>("x", [1]).Build().Schema;
        var levels = new DesignMatrixBuilder().Intercept().Categorical<int>("x", [1], [0, 1]).Build().Schema;
        Assert.Throws<ArgumentException>("data", () => numbers.Transform(data));
        Assert.Throws<ArgumentException>("data", () => levels.Transform(data));
    }
}
