// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Drawing.Tests;

public class Affine2DTests
{
    [Fact]
    public void ThenAppliesTheTransformsInReadingOrder()
    {
        var move = Affine2D.CreateTranslation(10, 0);
        var scale = Affine2D.CreateScale(2);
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
    public void FactoriesMatchTheFramework()
    {
        // These numbers are exact in both types. The framework's rotation takes radians and stores rounded floats.
        AssertSame(Matrix3x2.CreateTranslation(3, -4), Affine2D.CreateTranslation(3, -4), 0);
        AssertSame(Matrix3x2.CreateScale(2.5f), Affine2D.CreateScale(2.5), 0);
        AssertSame(Matrix3x2.CreateScale(2, -0.5f), Affine2D.CreateScale(2, -0.5), 0);
        AssertSame(Matrix3x2.CreateRotation(float.Pi / 6), Affine2D.CreateRotationDegrees(30), 1e-6);
        AssertSame(Matrix3x2.CreateScale(2.5f, new Vector2(4, 8)), Affine2D.CreateScale(2.5, center: new(4, 8)), 0);
        AssertSame(
            Matrix3x2.CreateScale(2, -0.5f, new Vector2(4, 8)),
            Affine2D.CreateScale(2, -0.5, new PointD(4, 8)),
            0);
        AssertSame(
            Matrix3x2.CreateRotation(float.Pi / 6, new Vector2(4, 8)),
            Affine2D.CreateRotationDegrees(30, new PointD(4, 8)),
            1e-5);

        static void AssertSame(Matrix3x2 expected, Affine2D actual, double tolerance)
        {
            Assert.Equal(expected.M11, actual.M11, tolerance);
            Assert.Equal(expected.M12, actual.M12, tolerance);
            Assert.Equal(expected.M21, actual.M21, tolerance);
            Assert.Equal(expected.M22, actual.M22, tolerance);
            Assert.Equal(expected.M31, actual.OffsetX, tolerance);
            Assert.Equal(expected.M32, actual.OffsetY, tolerance);
        }
    }

    [Fact]
    public void FactoriesTakeNamedArgumentsAndConvertToDelegates()
    {
        Assert.Equal(new(1, 0, 0, 1, 3, 4), Affine2D.CreateTranslation(y: 4, x: 3));
        Assert.Equal(new(2, 0, 0, 2, 0, 0), Affine2D.CreateScale(factor: 2));
        Assert.Equal(new(2, 0, 0, 5, 0, 0), Affine2D.CreateScale(y: 5, x: 2));
        Assert.Equal(new(0, 1, -1, 0, 0, 0), Affine2D.CreateRotationDegrees(degrees: 90));

        Func<double, double, Affine2D> move = Affine2D.CreateTranslation;
        Func<double, Affine2D> scale = Affine2D.CreateScale;
        Func<double, double, Affine2D> stretch = Affine2D.CreateScale;
        Func<double, Affine2D> turn = Affine2D.CreateRotationDegrees;
        Assert.Equal(new(1, 0, 0, 1, 3, 4), move(3, 4));
        Assert.Equal(new(2, 0, 0, 2, 0, 0), scale(2));
        Assert.Equal(new(2, 0, 0, 5, 0, 0), stretch(2, 5));
        Assert.Equal(new(0, 1, -1, 0, 0, 0), turn(90));

        Func<double, PointD, Affine2D> scaleAbout = Affine2D.CreateScale;
        Func<double, double, PointD, Affine2D> stretchAbout = Affine2D.CreateScale;
        Func<double, PointD, Affine2D> turnAbout = Affine2D.CreateRotationDegrees;
        Assert.Equal(new(2, 0, 0, 2, -3, -4), scaleAbout(2, new(3, 4)));
        Assert.Equal(new(2, 0, 0, 5, -3, -16), stretchAbout(2, 5, new(3, 4)));
        Assert.Equal(new(0, 1, -1, 0, 7, 1), turnAbout(90, new(3, 4)));
    }

    [Fact]
    public void ACenterCanBeNamedOrLeaveOutItsType()
    {
        Assert.Equal(new(2, 0, 0, 2, -3, -4), Affine2D.CreateScale(2, center: new(3, 4)));
        Assert.Equal(new(2, 0, 0, 2, -3, -4), Affine2D.CreateScale(center: new(3, 4), factor: 2));
        Assert.Equal(new(2, 0, 0, 5, -3, -16), Affine2D.CreateScale(2, 5, new(3, 4)));
        Assert.Equal(new(0, 1, -1, 0, 7, 1), Affine2D.CreateRotationDegrees(90, new(3, 4)));

        // The name also chooses between a zero factor and the origin.
        Assert.Equal(new(2, 0, 0, 0, 0, 0), Affine2D.CreateScale(2, y: default));
        Assert.Equal(new(2, 0, 0, 2, 0, 0), Affine2D.CreateScale(2, center: default));
    }

    [Fact]
    public void PointsAndVectorsCanLeaveOutTheirType()
    {
        var move = Affine2D.CreateTranslation(10, 10);

        PointD moved = move.TransformPoint(new(1, 2));
        VectorD same = move.TransformVector(new(1, 2));
        Assert.Equal(new PointD(11, 12), moved);
        Assert.Equal(new VectorD(1, 2), same);
        Assert.Equal(moved, move.Transform(point: new(1, 2)));
        Assert.Equal(same, move.Transform(vector: new(1, 2)));
        Assert.Equal(new VectorD(10, 10), moved.Subtract(start: new(1, 2)));
        Assert.Equal(new PointD(10, 10), moved.Subtract(displacement: new(1, 2)));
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
        var move = Affine2D.CreateTranslation(3, -4);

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
    public void OnlyATransformThatChangesNothingIsTheIdentity()
    {
        Assert.True(Affine2D.Identity.IsIdentity);
        Assert.True(new Affine2D(1, -0.0, -0.0, 1, -0.0, -0.0).IsIdentity);
        Assert.True(Affine2D.CreateRotationDegrees(-360, new PointD(3, 4)).IsIdentity);
        Assert.True(Affine2D.CreateScale(1, new PointD(0.1, 1e300)).IsIdentity);

        Affine2D[] others =
        [
            default,
            new(Math.BitIncrement(1), 0, 0, 1, 0, 0),
            new(1, double.Epsilon, 0, 1, 0, 0),
            new(1, 0, double.Epsilon, 1, 0, 0),
            new(1, 0, 0, Math.BitDecrement(1), 0, 0),
            new(1, 0, 0, 1, double.Epsilon, 0),
            new(1, 0, 0, 1, 0, double.Epsilon),
        ];
        Assert.All(others, transform => Assert.False(transform.IsIdentity));
    }

    [Fact]
    public void ACenterStaysInPlace()
    {
        PointD[] centers = [default, new(50, 20), new(-0.1, 300.7), new(12.3, -45.6)];

        Assert.All(centers, center =>
        {
            Affine2D[] transforms =
            [
                Affine2D.CreateRotationDegrees(90, center),
                Affine2D.CreateRotationDegrees(180, center),
                Affine2D.CreateRotationDegrees(-90, center),
                Affine2D.CreateRotationDegrees(33, center),
                Affine2D.CreateScale(2.7, center),
                Affine2D.CreateScale(0, center),
                Affine2D.CreateScale(3.1, 0.2, center),
                Affine2D.CreateScale(-1, 1, center),
                Affine2D.CreateScale(-2.3, -0.7, center),
            ];

            Assert.All(
                transforms,
                transform => Assert.Equal(0, (transform.TransformPoint(center) - center).Length, 1e-12));
        });
    }

    [Fact]
    public void ASmallChangeAboutADistantCenterKeepsItsOffset()
    {
        // Doubles near 1e17 are 16 apart. Moving the center there and back would round these offsets away.
        var center = new PointD(1e17, 1e17);

        // The sine of a tiny angle is the angle in radians, so the offset is 1e17 * 1e-15 * pi / 180 each way.
        var turned = Affine2D.CreateRotationDegrees(1e-15, center).TransformPoint(default);
        Assert.Equal(100 * Math.PI / 180, turned.X, 1e-12);
        Assert.Equal(-100 * Math.PI / 180, turned.Y, 1e-12);

        // The next double after 1 is 1 + 2^-52.
        var scaled = Affine2D.CreateScale(Math.BitIncrement(1), center).TransformPoint(default);
        Assert.Equal(-1e17 * Math.Pow(2, -52), scaled.X, 1e-12);
        Assert.Equal(-1e17 * Math.Pow(2, -52), scaled.Y, 1e-12);
    }

    [Fact]
    public void ACenterMatchesMovingToTheOriginAndBack()
    {
        var numbers = new GeneratedNumbers(20270101);
        for (var i = 0; i < 10_000; i++)
        {
            var center = new PointD(numbers.Next(-1000, 1000), numbers.Next(-1000, 1000));
            var degrees = i % 4 == 0 ? 90 * (i % 7) : numbers.Next(-720, 720);
            var (x, y) = (numbers.Next(-5, 5), numbers.Next(-5, 5));

            AssertAbout(Affine2D.CreateRotationDegrees(degrees), Affine2D.CreateRotationDegrees(degrees, center));
            AssertAbout(Affine2D.CreateScale(x), Affine2D.CreateScale(x, center));
            AssertAbout(Affine2D.CreateScale(x, y), Affine2D.CreateScale(x, y, center));

            void AssertAbout(Affine2D transform, Affine2D actual)
            {
                var expected = Affine2D.CreateTranslation(-center.X, -center.Y)
                    .Then(transform)
                    .Then(Affine2D.CreateTranslation(center.X, center.Y));

                // No product is above 5000, where doubles are about 1e-12 apart. Each way rounds a few times.
                Assert.Equal(
                    (expected.M11, expected.M12, expected.M21, expected.M22),
                    (actual.M11, actual.M12, actual.M21, actual.M22));
                Assert.Equal(expected.OffsetX, actual.OffsetX, 1e-11);
                Assert.Equal(expected.OffsetY, actual.OffsetY, 1e-11);
            }
        }
    }

    [Theory]
    [InlineData(0, 13, 20)]
    [InlineData(90, 10, 23)]
    [InlineData(180, 7, 20)]
    [InlineData(270, 10, 17)]
    [InlineData(-90, 10, 17)]
    [InlineData(450, 10, 23)]
    public void QuarterTurnsAboutACenterRunClockwise(double degrees, double x, double y)
    {
        var turn = Affine2D.CreateRotationDegrees(degrees, new PointD(10, 20));

        Assert.Equal(new PointD(x, y), turn.TransformPoint(new PointD(13, 20)));
    }

    [Fact]
    public void ScalingAboutACenterCanDifferByDirectionAndMirror()
    {
        var center = new PointD(10, 20);
        var point = new PointD(13, 21);

        Assert.Equal(new PointD(16, 22), Affine2D.CreateScale(2, center).TransformPoint(point));
        Assert.Equal(new PointD(16, 25), Affine2D.CreateScale(2, 5, center).TransformPoint(point));
        Assert.Equal(new PointD(7, 21), Affine2D.CreateScale(-1, 1, center).TransformPoint(point));
        Assert.Equal(new VectorD(-3, 1), Affine2D.CreateScale(-1, 1, center).TransformVector(point - center));
    }

    [Fact]
    public void ScalingByZeroSendsEverythingToTheCenter()
    {
        var center = new PointD(10, 20);
        var flat = Affine2D.CreateScale(0, center);

        Assert.Equal(center, flat.TransformPoint(new PointD(-7, 1e300)));
        Assert.Equal(default, flat.TransformVector(new VectorD(-7, 1e300)));
        Assert.False(flat.TryInvert(out _));
        Assert.Equal(default, default(Affine2D).TransformPoint(center));
        Assert.Equal(default, default(Affine2D).TransformVector(new VectorD(10, 20)));
    }

    [Fact]
    public void ScalingCanDifferByDirectionAndMirror()
    {
        Assert.Equal(new PointD(6, -5), Affine2D.CreateScale(2, -1).Transform(new PointD(3, 5)));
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
        Assert.Equal(new VectorD(x, y), Affine2D.CreateRotationDegrees(degrees).Transform(new VectorD(1, 0)));
    }

    [Fact]
    public void ManyWholeTurnsDoNotChangeTheAngle()
    {
        Assert.Equal(Affine2D.CreateRotationDegrees(280), Affine2D.CreateRotationDegrees(1e18));
        Assert.Equal(Affine2D.CreateRotationDegrees(-280), Affine2D.CreateRotationDegrees(-1e18));
    }

    [Fact]
    public void OtherTurnsKeepLengths()
    {
        var turned = Affine2D.CreateRotationDegrees(30).Transform(new VectorD(10, 0));

        Assert.Equal(10 * Math.Sqrt(3) / 2, turned.X, 1e-14);
        Assert.Equal(5, turned.Y, 1e-14);
    }

    [Fact]
    public void InverseUndoesTheTransform()
    {
        var transform = Affine2D.CreateRotationDegrees(33)
            .Then(Affine2D.CreateScale(3, -0.5))
            .Then(Affine2D.CreateTranslation(40, -7));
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
        var turn = Affine2D.CreateRotationDegrees(45);
        var thin = turn.Then(Affine2D.CreateScale(1, 1e-9)).Then(turn);

        Assert.True(thin.TryInvert(out var inverse));
        Assert.Equal(0, (inverse.Transform(thin.Transform(new PointD(2, 1))) - new PointD(2, 1)).Length, 1e-5);
    }

    [Fact]
    public void VeryDifferentScalesHaveAnAccurateInverse()
    {
        // A plot can scale one axis far more than the other. Without a turn first, that loses nothing.
        Affine2D[] transforms =
        [
            Affine2D.CreateScale(1, 1e-12),
            Affine2D.CreateScale(1e8, 1e-6),
            Affine2D.CreateScale(1, 1e-12).Then(Affine2D.CreateRotationDegrees(30)),
            Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateScale(1, 1e-12)),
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
            Affine2D.CreateScale(0),
            Affine2D.CreateScale(1, 0),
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
            var transform = Turn().Then(Stretch()).Then(Turn()).Then(Affine2D.CreateScale(1, 0)).Then(Turn())
                .Then(Stretch()).Then(Turn());

            Assert.False(transform.TryInvert(out _));
        }

        Affine2D Turn()
        {
            return Affine2D.CreateRotationDegrees(numbers.Next(0, 360));
        }

        Affine2D Stretch()
        {
            return Affine2D.CreateScale(numbers.Next(0.1, 2), numbers.Next(0.1, 2));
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
        var transform = Affine2D.CreateScale(factor);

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
        Assert.False(Affine2D.CreateScale(1e-200).TryInvert(out _));
        Assert.False(Affine2D.CreateScale(1e200).TryInvert(out _));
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
            ("x", () => _ = Affine2D.CreateTranslation(bad, 0)),
            ("y", () => _ = Affine2D.CreateTranslation(0, bad)),
            ("factor", () => _ = Affine2D.CreateScale(bad)),
            ("x", () => _ = Affine2D.CreateScale(bad, 1)),
            ("y", () => _ = Affine2D.CreateScale(1, bad)),
            ("degrees", () => _ = Affine2D.CreateRotationDegrees(bad)),
            ("factor", () => _ = Affine2D.CreateScale(bad, center: new(1, 2))),
            ("x", () => _ = Affine2D.CreateScale(bad, 1, new PointD(1, 2))),
            ("y", () => _ = Affine2D.CreateScale(1, bad, new PointD(1, 2))),
            ("degrees", () => _ = Affine2D.CreateRotationDegrees(bad, new PointD(1, 2))),
        ];

        Assert.All(cases, test => Assert.Throws<ArgumentOutOfRangeException>(test.Name, test.Create));
    }

    [Fact]
    public void ResultsTooLargeForADoubleOverflow()
    {
        var scale = Affine2D.CreateScale(1e200);

        _ = Assert.Throws<OverflowException>(() => scale.Then(scale));
        _ = Assert.Throws<OverflowException>(() => scale.Transform(new PointD(1e200, 0)));
        _ = Assert.Throws<OverflowException>(() => scale.Transform(new VectorD(0, 1e200)));
        _ = Assert.Throws<OverflowException>(() => scale.TransformPoint(new PointD(1e200, 0)));
        _ = Assert.Throws<OverflowException>(() => scale.TransformVector(new VectorD(0, 1e200)));
        _ = Assert.Throws<OverflowException>(() => Affine2D.CreateScale(1e200, new PointD(1e200, 0)));
        _ = Assert.Throws<OverflowException>(() => Affine2D.CreateScale(1, 1e200, new PointD(0, 1e200)));
        _ = Assert.Throws<OverflowException>(
            () => Affine2D.CreateRotationDegrees(90, new PointD(double.MaxValue, double.MaxValue)));
    }
}
