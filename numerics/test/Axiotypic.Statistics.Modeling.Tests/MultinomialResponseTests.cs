// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

public sealed class MultinomialResponseTests
{
    [Fact]
    public void TheResponseCopiesEachRowAndKeepsRowsWithNoTrials()
    {
        int[][] rows = [[2, 1, 0], [0, 0, 0], [int.MaxValue - 1, 0, 1]];
        var counts = Response.Multinomial(rows);
        rows[0][1] = 3;
        rows[1] = [1, 2, 3];
        Assert.Equal(3, counts.Count);
        Assert.Equal(3, counts.CategoryCount);
        Assert.Equal([2, 1, 0, 0, 0, 0, int.MaxValue - 1, 0, 1], counts.Counts.ToArray());
        Assert.Equal([3, 0, int.MaxValue], counts.Trials.ToArray());
    }

    [Fact]
    public void EachRowNeedsTheSameCategoriesAndATotalThatFits()
    {
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([]));
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([[1]]));
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([[2, 3], [1, 2, 3]]));
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([[1, 3], null!]));
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([[2, -1]]));
        Assert.Throws<ArgumentException>("counts", () => Response.Multinomial([[int.MaxValue, 1]]));
    }
}
