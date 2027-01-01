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
        _ = Assert.Throws<InvalidOperationException>(() => options.RecognizeAllNumericTypes = true);
        _ = Assert.Throws<InvalidOperationException>(() => options.FormatProvider = CultureInfo.InvariantCulture);
        _ = Assert.Throws<InvalidOperationException>(() => options.NullText = "null");
        _ = Assert.Throws<InvalidOperationException>(() => options.EscapeText = true);
        _ = Assert.Throws<InvalidOperationException>(() => options.ShowTruncation = true);

        Assert.Equal(0, options.InitialOutputCapacity);
        Assert.Equal(int.MaxValue, options.MaximumCount);
        Assert.True(options.QuoteNonNumericValues);
        Assert.False(options.RecognizeAllNumericTypes);
        Assert.Null(options.FormatProvider);
        Assert.Null(options.NullText);
        Assert.False(options.EscapeText);
        Assert.False(options.ShowTruncation);
    }

    [Fact]
    public void NewOptions_StartWithTheDefaultsAndAcceptChanges()
    {
        var options = new CollectionOutputOptions();
        Assert.Equal(CollectionOutputOptions.Default.InitialOutputCapacity, options.InitialOutputCapacity);
        Assert.Equal(CollectionOutputOptions.Default.MaximumCount, options.MaximumCount);
        Assert.Equal(CollectionOutputOptions.Default.QuoteNonNumericValues, options.QuoteNonNumericValues);
        Assert.Equal(CollectionOutputOptions.Default.RecognizeAllNumericTypes, options.RecognizeAllNumericTypes);
        Assert.Equal(CollectionOutputOptions.Default.FormatProvider, options.FormatProvider);
        Assert.Equal(CollectionOutputOptions.Default.NullText, options.NullText);
        Assert.Equal(CollectionOutputOptions.Default.EscapeText, options.EscapeText);
        Assert.Equal(CollectionOutputOptions.Default.ShowTruncation, options.ShowTruncation);

        options.InitialOutputCapacity = 2048;
        options.MaximumCount = 0;
        options.QuoteNonNumericValues = false;
        options.RecognizeAllNumericTypes = true;
        options.FormatProvider = CultureInfo.InvariantCulture;
        options.NullText = "null";
        options.EscapeText = true;
        options.ShowTruncation = true;

        Assert.Equal(2048, options.InitialOutputCapacity);
        Assert.Equal(0, options.MaximumCount);
        Assert.False(options.QuoteNonNumericValues);
        Assert.True(options.RecognizeAllNumericTypes);
        Assert.Same(CultureInfo.InvariantCulture, options.FormatProvider);
        Assert.Equal("null", options.NullText);
        Assert.True(options.EscapeText);
        Assert.True(options.ShowTruncation);
    }

    [Fact]
    public void MaximumCount_RejectsNegativeValues()
    {
        var options = new CollectionOutputOptions();

        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => options.MaximumCount = -1);

        Assert.Equal(int.MaxValue, options.MaximumCount);
    }
}
