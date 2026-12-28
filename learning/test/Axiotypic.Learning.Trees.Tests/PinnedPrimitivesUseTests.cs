// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning.Trees;

public sealed class PinnedPrimitivesUseTests
{
    [Fact]
    public void Library_CallsTensorPrimitivesOnlyWhereACollectionCannotAffectTheResult()
        => PinnedCalls.AssertPinned(typeof(BoostedTreesRegressor).Assembly);
}
