// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class CollectionOutputOptionsTests
{
    [Fact]
    public void Default_RejectsChanges()
    {
        var options = CollectionOutputOptions.Default;

        _ = Assert.Throws<InvalidOperationException>(() => options.InitialOutputCapacity = 2048);
        _ = Assert.Throws<InvalidOperationException>(() => options.MaximumCount = 1);
        _ = Assert.Throws<InvalidOperationException>(() => options.QuoteNonNumericValues = false);

        Assert.Equal(0, options.InitialOutputCapacity);
        Assert.Equal(int.MaxValue, options.MaximumCount);
        Assert.True(options.QuoteNonNumericValues);
    }

    [Fact]
    public void NewOptions_StartWithTheDefaultsAndAcceptChanges()
    {
        var options = new CollectionOutputOptions();
        Assert.Equal(CollectionOutputOptions.Default.InitialOutputCapacity, options.InitialOutputCapacity);
        Assert.Equal(CollectionOutputOptions.Default.MaximumCount, options.MaximumCount);
        Assert.Equal(CollectionOutputOptions.Default.QuoteNonNumericValues, options.QuoteNonNumericValues);

        options.InitialOutputCapacity = 2048;
        options.MaximumCount = 0;
        options.QuoteNonNumericValues = false;

        Assert.Equal(2048, options.InitialOutputCapacity);
        Assert.Equal(0, options.MaximumCount);
        Assert.False(options.QuoteNonNumericValues);
    }

    [Fact]
    public void MaximumCount_RejectsNegativeValues()
    {
        var options = new CollectionOutputOptions();

        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => options.MaximumCount = -1);

        Assert.Equal(int.MaxValue, options.MaximumCount);
    }
}
