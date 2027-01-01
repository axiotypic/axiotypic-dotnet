// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class PinnedPrimitivesUseTests
{
    [Fact]
    public void Library_CallsTensorPrimitivesOnlyWhereACollectionCannotAffectTheResult()
        => PinnedCalls.AssertPinned(typeof(ItemResponseModel).Assembly);
}
