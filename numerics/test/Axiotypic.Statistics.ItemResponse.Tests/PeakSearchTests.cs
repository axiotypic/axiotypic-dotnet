// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Cancels a search for a peak from the function that it searches.</summary>
public sealed class PeakSearchTests
{
    // The search starts here, so that the peak at 0 lies inside a step.
    private const double Start = 0.3;

    [Fact]
    public void CancelingDuringAWalkStopsIt()
    {
        using var source = new CancellationTokenSource();
        var evaluations = 0;
        var search = new PeakSearch(ability =>
        {
            evaluations++;
            source.Cancel();
            return Evaluate(ability);
        }, source.Token);

        var thrown = Assert.Throws<OperationCanceledException>(() => search.Walk(Start, direction: 1, (_, _) => true));

        Assert.Equal(source.Token, thrown.CancellationToken);
        Assert.Equal(1, evaluations);
    }

    [Fact]
    public void CancelingAfterTheWalksStopsTheSearch()
    {
        using var source = new CancellationTokenSource();
        var hasWalked = false;
        var search = new PeakSearch(ability =>
        {
            if (hasWalked)
            {
                source.Cancel();
            }

            return Evaluate(ability);
        }, source.Token);
        search.Walk(Start, direction: -1, (_, _) => true);
        search.Walk(Start, direction: 1, (_, _) => true);
        hasWalked = true;

        var thrown = Assert.Throws<OperationCanceledException>(() => search.GetHighest());

        Assert.Equal(source.Token, thrown.CancellationToken);
    }

    // The logarithm of a normal curve. Its second derivative is −1 everywhere, so a step can be at most 1 / 2.
    private static PeakSearch.Point Evaluate(double ability) =>
        new(-ability * ability / 2, -ability, SecondDerivative: -1, Step: 0.5, ThirdDerivative: 0);
}
