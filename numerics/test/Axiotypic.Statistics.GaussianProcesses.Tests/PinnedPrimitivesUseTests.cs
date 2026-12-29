// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class PinnedPrimitivesUseTests
{
    [Fact]
    public void Library_CallsTensorPrimitivesOnlyWhereACollectionCannotAffectTheResult()
        => PinnedCalls.AssertPinned(typeof(HilbertSpaceBasis).Assembly);
}
