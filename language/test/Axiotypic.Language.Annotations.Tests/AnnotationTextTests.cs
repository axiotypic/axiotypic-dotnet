// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class AnnotationTextTests
{
    [Fact]
    public void ConstructorsRejectOversizedInputBeforeCopyingIt()
    {
        const int Length = 1_000_000;
        var text = new string('a', Length);

        var before = AllocationCounter.Start();
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenText(text.AsMemory()));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreebankPosTag(text));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UniversalFeatureName(text));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UniversalPosTag(text));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UniversalRelationTag(text));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 0, Length - 1);
    }

    [Fact]
    public void ConstructorsStillReportMalformedTextAboveTheLengthLimit()
    {
        var text = new string('a', TokenText.MaxSerializedCharLength) + "\uD800";

        Assert.Throws<ArgumentException>("word", () => new TokenText(text));
        Assert.Throws<ArgumentException>("word", () => new TokenText(text.AsMemory()));
        Assert.Throws<FormatException>(() => new TreebankPosTag(text));
        Assert.Throws<FormatException>(() => new UniversalFeatureName(text));
        Assert.Throws<FormatException>(() => new UniversalPosTag(text));
        Assert.Throws<FormatException>(() => new UniversalRelationTag(text));
    }
}
