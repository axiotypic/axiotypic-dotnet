// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Drawing.Tests;

public class Affine2DTests
{
    [Fact]
    public void ThenAppliesTheTransformsInReadingOrder()
    {
        var move = Affine2D.Translation(10, 0);
        var scale = Affine2D.Scaling(2);
        var point = new PointD(1, 1);

        Assert.Equal(new PointD(22, 2), move.Then(scale).Transform(point));
        Assert.Equal(new PointD(12, 2), scale.Then(move).Transform(point));
    }

    [Fact]
    public void ThenMatchesTheFrameworkProduct()
    {
        // Small whole numbers are exact in both types. The framework also applies its left matrix first.
        var first = new Affine2D(1, 2, 3, 5, 7, 11);
        var second = new Affine2D(-2, 13, 4, -3, 6, 17);
        var expected = new Matrix3x2(1, 2, 3, 5, 7, 11) * new Matrix3x2(-2, 13, 4, -3, 6, 17);

        Assert.Equal(
            new Affine2D(expected.M11, expected.M12, expected.M21, expected.M22, expected.M31, expected.M32),
            first.Then(second));
        Assert.Equal(
            second.Transform(first.Transform(new PointD(3, -2))),
            first.Then(second).Transform(new PointD(3, -2)));
    }

    [Fact]
    public void ElementsAreInTheOrderOfAnSvgMatrix()
    {
        var transform = new Affine2D(1, 2, 3, 4, 5, 6);

        Assert.Equal(new PointD(315, 426), transform.Transform(new PointD(10, 100)));
        Assert.Equal(new VectorD(310, 420), transform.Transform(new VectorD(10, 100)));
    }

    [Fact]
    public void TranslationMovesAPointAndLeavesAVector()
    {
        var move = Affine2D.Translation(3, -4);

        Assert.Equal(new PointD(4, -2), move.Transform(new PointD(1, 2)));
        Assert.Equal(new VectorD(1, 2), move.Transform(new VectorD(1, 2)));
    }

    [Fact]
    public void IdentityChangesNothing()
    {
        var transform = new Affine2D(1, 2, 3, 4, 5, 6);

        Assert.Equal(new PointD(1, 2), Affine2D.Identity.Transform(new PointD(1, 2)));
        Assert.Equal(transform, transform.Then(Affine2D.Identity));
        Assert.Equal(transform, Affine2D.Identity.Then(transform));
    }

    [Fact]
    public void ScalingCanDifferByDirectionAndMirror()
    {
        Assert.Equal(new PointD(6, -5), Affine2D.Scaling(2, -1).Transform(new PointD(3, 5)));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(90, 0, 1)]
    [InlineData(180, -1, 0)]
    [InlineData(270, 0, -1)]
    [InlineData(-90, 0, -1)]
    [InlineData(360, 1, 0)]
    [InlineData(810, 0, 1)]
    public void QuarterTurnsAreExactAndRunClockwise(double degrees, double x, double y)
    {
        Assert.Equal(new VectorD(x, y), Affine2D.RotationDegrees(degrees).Transform(new VectorD(1, 0)));
    }

    [Fact]
    public void ManyWholeTurnsDoNotChangeTheAngle()
    {
        Assert.Equal(Affine2D.RotationDegrees(280), Affine2D.RotationDegrees(1e18));
        Assert.Equal(Affine2D.RotationDegrees(-280), Affine2D.RotationDegrees(-1e18));
    }

    [Fact]
    public void OtherTurnsKeepLengths()
    {
        var turned = Affine2D.RotationDegrees(30).Transform(new VectorD(10, 0));

        Assert.Equal(10 * Math.Sqrt(3) / 2, turned.X, 1e-14);
        Assert.Equal(5, turned.Y, 1e-14);
    }

    [Fact]
    public void InverseUndoesTheTransform()
    {
        var transform = Affine2D.RotationDegrees(33).Then(Affine2D.Scaling(3, -0.5)).Then(Affine2D.Translation(40, -7));
        var point = new PointD(12, 34);

        Assert.True(transform.TryInvert(out var inverse));
        var there = inverse.Transform(transform.Transform(point));
        var back = transform.Transform(inverse.Transform(point));
        Assert.Equal(0, (there - point).Length, 1e-12);
        Assert.Equal(0, (back - point).Length, 1e-12);
    }

    [Fact]
    public void InversionCanReplaceTheOriginalTransform()
    {
        var transform = new Affine2D(2, 0, 0, -4, 10, 8);

        Assert.True(transform.TryInvert(out transform));
        Assert.Equal(new Affine2D(0.5, 0, 0, -0.25, -5, 2), transform);
    }

    [Fact]
    public void AThinButUsableTransformHasAnInverse()
    {
        var turn = Affine2D.RotationDegrees(45);
        var thin = turn.Then(Affine2D.Scaling(1, 1e-9)).Then(turn);

        Assert.True(thin.TryInvert(out var inverse));
        Assert.Equal(0, (inverse.Transform(thin.Transform(new PointD(2, 1))) - new PointD(2, 1)).Length, 1e-5);
    }

    [Fact]
    public void VeryDifferentScalesHaveAnAccurateInverse()
    {
        // A plot can scale one axis far more than the other. Without a turn first, that loses nothing.
        Affine2D[] transforms =
        [
            Affine2D.Scaling(1, 1e-12),
            Affine2D.Scaling(1e8, 1e-6),
            Affine2D.Scaling(1, 1e-12).Then(Affine2D.RotationDegrees(30)),
            Affine2D.RotationDegrees(90).Then(Affine2D.Scaling(1, 1e-12)),
        ];

        Assert.All(transforms, transform =>
        {
            Assert.True(transform.TryInvert(out var inverse));
            Assert.Equal(1, inverse.Transform(transform.Transform(new VectorD(1, 0))).X, 1e-14);
            Assert.Equal(1, inverse.Transform(transform.Transform(new VectorD(0, 1))).Y, 1e-14);
        });
    }

    [Fact]
    public void ATransformThatFlattensHasNoInverse()
    {
        Affine2D[] flat =
        [
            default,
            Affine2D.Scaling(0),
            Affine2D.Scaling(1, 0),
            new(1, 2, 2, 4, 0, 0),
            // On paper this is flat. Rounding leaves a determinant of 5.6e-17.
            new(0.1, 0.3, 1, 3, 0, 0),
            // The first step is flat. The second leaves only rounding in M12 and M22.
            new Affine2D(1, 3, 3, 9, 0, 0).Then(new Affine2D(1, 0.3, 0, -0.1, 0, 1)),
        ];

        Assert.All(flat, transform =>
        {
            Assert.False(transform.TryInvert(out var inverse));
            Assert.Equal(default, inverse);
        });
    }

    [Fact]
    public void AFlatStepLeavesNoInverseHoweverManyTurnsSurroundIt()
    {
        // On paper each of these is flat. Rounding builds up with each step.
        var numbers = new GeneratedNumbers(20261222);
        for (var i = 0; i < 20_000; i++)
        {
            var transform = Turn().Then(Stretch()).Then(Turn()).Then(Affine2D.Scaling(1, 0)).Then(Turn())
                .Then(Stretch()).Then(Turn());

            Assert.False(transform.TryInvert(out _));
        }

        Affine2D Turn()
        {
            return Affine2D.RotationDegrees(numbers.Next(0, 360));
        }

        Affine2D Stretch()
        {
            return Affine2D.Scaling(numbers.Next(0.1, 2), numbers.Next(0.1, 2));
        }
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1e-153)]
    [InlineData(1e-155)]
    [InlineData(1e-158)]
    [InlineData(1e-161)]
    [InlineData(2e-162)]
    public void AVerySmallScaleHasAnAccurateInverseOrNone(double factor)
    {
        var transform = Affine2D.Scaling(factor);

        // The product of the factors is a normal double down to about 1.5e-154.
        Assert.Equal(factor > 1.5e-154, transform.TryInvert(out var inverse));
        if (inverse != default)
        {
            Assert.Equal(1, inverse.Transform(transform.Transform(new PointD(1, 1))).X, 1e-14);
        }
    }

    [Fact]
    public void ATransformWithNumbersOutOfRangeHasNoInverse()
    {
        Assert.False(Affine2D.Scaling(1e-200).TryInvert(out _));
        Assert.False(Affine2D.Scaling(1e200).TryInvert(out _));
        Assert.False(new Affine2D(1e-10, 0, 0, 1e-10, 1e300, 0).TryInvert(out _));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteNumbersAreRejectedByName(double bad)
    {
        (string Name, Action Create)[] cases =
        [
            ("m11", () => _ = new Affine2D(bad, 0, 0, 1, 0, 0)),
            ("m12", () => _ = new Affine2D(1, bad, 0, 1, 0, 0)),
            ("m21", () => _ = new Affine2D(1, 0, bad, 1, 0, 0)),
            ("m22", () => _ = new Affine2D(1, 0, 0, bad, 0, 0)),
            ("offsetX", () => _ = new Affine2D(1, 0, 0, 1, bad, 0)),
            ("offsetY", () => _ = new Affine2D(1, 0, 0, 1, 0, bad)),
            ("x", () => _ = Affine2D.Translation(bad, 0)),
            ("y", () => _ = Affine2D.Translation(0, bad)),
            ("factor", () => _ = Affine2D.Scaling(bad)),
            ("x", () => _ = Affine2D.Scaling(bad, 1)),
            ("y", () => _ = Affine2D.Scaling(1, bad)),
            ("degrees", () => _ = Affine2D.RotationDegrees(bad)),
        ];

        Assert.All(cases, test => Assert.Throws<ArgumentOutOfRangeException>(test.Name, test.Create));
    }

    [Fact]
    public void ResultsTooLargeForADoubleOverflow()
    {
        var scale = Affine2D.Scaling(1e200);

        _ = Assert.Throws<OverflowException>(() => scale.Then(scale));
        _ = Assert.Throws<OverflowException>(() => scale.Transform(new PointD(1e200, 0)));
        _ = Assert.Throws<OverflowException>(() => scale.Transform(new VectorD(0, 1e200)));
    }
}
