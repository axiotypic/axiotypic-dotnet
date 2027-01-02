// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class BetaDensityTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(-3)]
    public void ATinyLogitCanGiveANormalGradient(int steps)
    {
        // For equal shapes s the derivative is -s tanh(logit / 2). The cubic term is too small to affect rounding.
        var shape = Math.ScaleB(1, 1000);
        var logit = steps * double.Epsilon;
        var gradient = BetaDensity.LogitGradient(logit, shape, shape, BetaDensity.DigammaRemainders(shape, shape));
        Assert.Equal(-Math.ScaleB(steps, -75), gradient.Logit);
    }
}
