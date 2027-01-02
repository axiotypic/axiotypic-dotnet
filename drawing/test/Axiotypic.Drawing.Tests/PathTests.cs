// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.Drawing.Tests;

public class PathTests
{
    [Fact]
    public void CommandsAndPointsKeepTheirOrder()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(1, 0));
        builder.QuadraticTo(new(2, 0), new(2, 1));
        builder.CubicTo(new(2, 2), new(1, 3), new(0, 3));
        builder.Close();
        builder.MoveTo(new(5, 5));
        builder.LineTo(new(6, 6));
        var path = builder.Build();

        Assert.Equal(
            [
                PathCommand.Move, PathCommand.Line, PathCommand.Quadratic, PathCommand.Cubic, PathCommand.Close,
                PathCommand.Move, PathCommand.Line,
            ],
            path.Commands.ToArray());
        Assert.Equal(
            [
                new(0, 0), new(1, 0), new(2, 0), new(2, 1), new(2, 2), new(1, 3), new(0, 3),
                new(5, 5), new(6, 6),
            ],
            path.Points.ToArray());
    }

    [Fact]
    public void EachSegmentHasTheCommandAndItsPoints()
    {
        var path = MixedPath();
        (PathCommand, PointD[])[] expected =
        [
            (PathCommand.Move, [new(0, 0)]),
            (PathCommand.Line, [new(1, 0)]),
            (PathCommand.Quadratic, [new(2, 0), new(2, 1)]),
            (PathCommand.Cubic, [new(2, 2), new(1, 3), new(0, 3)]),
            (PathCommand.Close, []),
            (PathCommand.Move, [new(5, 5)]),
            (PathCommand.Line, [new(6, 6)]),
            (PathCommand.Move, [new(7, 8)]),
            (PathCommand.Close, []),
        ];

        var segments = Segments(path);

        Assert.Equal(expected.Length, segments.Count);
        Assert.All(expected, (item, index) =>
        {
            Assert.Equal(item.Item1, segments[index].Command);
            Assert.Equal(item.Item2, segments[index].Points.ToArray());
        });
    }

    [Fact]
    public void TheSegmentsShareTheStorageOfThePath()
    {
        var path = MixedPath();
        var next = 0;
        foreach (var segment in path.EnumerateSegments())
        {
            // Spans are equal when they start at the same place in memory and have the same length.
            Assert.True(segment.Points == path.Points.Slice(next, segment.Points.Length));
            next += segment.Points.Length;
        }

        Assert.Equal(path.Points.Length, next);
    }

    [Fact]
    public void AnEmptyPathHasNoSegments()
    {
        var builder = new PathBuilder();
        Assert.Empty(Segments(builder.Build()));

        builder.MoveTo(new(1, 1));
        Assert.Empty(Segments(builder.Build()));
        Assert.Empty(default(PathSegmentEnumerator));

        // The default segment has the first command of the enum, Move, but no point.
        var missing = builder.Build().EnumerateSegments().FirstOrDefault();
        Assert.Equal(PathCommand.Move, missing.Command);
        Assert.True(missing.Points.IsEmpty);
    }

    [Fact]
    public void SegmentsCanBeKeptAndEnumeratedAgain()
    {
        var segments = MixedPath().EnumerateSegments();
        var first = segments.ToArray();
        var second = segments.ToArray();

        Assert.Equal(9, first.Length);
        Assert.Equal(first, second);
        Assert.Equal(first.Length, first.Distinct().Count());
        Assert.NotEqual(first[0], Segments(MixedPath())[0]);
        Assert.Equal([new(2, 2), new(1, 3), new(0, 3)], first[3].Points.ToArray());
    }

    [Fact]
    public void ACopyOfASegmentEnumeratorMovesOnItsOwn()
    {
        var segments = MixedPath().EnumerateSegments();
        Assert.True(segments.MoveNext());
        Assert.True(segments.MoveNext());

        Assert.Equal(PathCommand.Quadratic, segments.First().Command);
        Assert.Equal(7, segments.Count());
        Assert.Equal(PathCommand.Line, segments.Current.Command);
        while (segments.MoveNext())
        {
        }

        Assert.False(segments.MoveNext());
    }

    [Fact]
    public void ResettingASegmentEnumeratorStartsAgain()
    {
        IEnumerator<PathSegment> segments = MixedPath().EnumerateSegments();
        Assert.True(segments.MoveNext());
        var first = segments.Current;
        Assert.True(segments.MoveNext());
        segments.Reset();

        Assert.True(segments.MoveNext());
        Assert.Equal(first, segments.Current);
    }

    [Fact]
    public void ALoopOverSegmentsAllocatesNothing()
    {
        var path = MixedPath();
        var expected = Sum();

        var before = AllocationCounter.Start();
        var actual = Sum();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(54, expected);
        Assert.Equal(expected, actual);

        double Sum()
        {
            var sum = 0.0;
            foreach (var segment in path.EnumerateSegments())
            {
                foreach (var point in segment.Points)
                {
                    sum += point.X + point.Y;
                }
            }

            return sum;
        }
    }

    [Fact]
    public void TheReadmeExampleAddsUpTheStraightLines()
    {
        // A triangle with sides of 3, 4 and 5, then an open line of 2 before a curve.
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(3, 0));
        builder.LineTo(new(3, 4));
        builder.Close();
        builder.MoveTo(new(10, 0));
        builder.LineTo(new(12, 0));
        builder.QuadraticTo(new(14, 0), new(14, 2));

        Assert.Equal(14, StraightLength(builder.Build()));

        static double StraightLength(Path2D path)
        {
            PointD start = default, last = default;
            var length = 0.0;
            foreach (var segment in path.EnumerateSegments())
            {
                var end = segment.Command == PathCommand.Close ? start : segment.Points[^1];
                if (segment.Command == PathCommand.Move)
                {
                    start = end;
                }
                else if (segment.Command is PathCommand.Line or PathCommand.Close)
                {
                    length += (end - last).Length;
                }

                last = end;
            }

            return length;
        }
    }

    [Fact]
    public void MixedSegmentsStartAtThePreviousEnd()
    {
        var builder = new PathBuilder();
        builder.MoveTo(default);
        builder.LineTo(new(4, 2));
        builder.QuadraticTo(new(8, 18), new(12, 2));
        builder.CubicTo(new(12, -10), new(20, -10), new(20, 2));
        builder.Close();
        builder.MoveTo(new(-2, 1));
        builder.LineTo(new(-1, 1));

        // Both turns are halfway along. The quadratic reaches y = 10 and the cubic reaches y = -7.
        Assert.Equal(new RectD(-2, -7, 22, 17), builder.Build().Bounds);
    }

    [Fact]
    public void AnEmptyPathHasNoBounds()
    {
        Assert.Null(new PathBuilder().Build().Bounds);
    }

    [Fact]
    public void AMoveWithNothingAfterItLeavesNoTrace()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(-100, -100));
        Assert.True(builder.Build().Commands.IsEmpty);
        Assert.Null(builder.Build().Bounds);

        builder.MoveTo(new(1, 1));
        builder.LineTo(new(2, 3));
        builder.MoveTo(new(500, 500));
        var path = builder.Build();

        Assert.Equal([PathCommand.Move, PathCommand.Line], path.Commands.ToArray());
        Assert.Equal(new RectD(1, 1, 1, 2), path.Bounds);
    }

    [Fact]
    public void AMoveStillCountsAfterBuild()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(1, 1));
        _ = builder.Build();
        builder.LineTo(new(2, 2));

        Assert.Equal(new RectD(1, 1, 1, 1), builder.Build().Bounds);
    }

    [Fact]
    public void ABuiltPathDoesNotChange()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(1, 1));
        var before = builder.Build();
        builder.LineTo(new(9, 9));
        var after = builder.Build();

        Assert.Equal(2, before.Points.Length);
        Assert.Equal(new RectD(0, 0, 1, 1), before.Bounds);
        Assert.Equal(new RectD(0, 0, 9, 9), after.Bounds);
    }

    [Fact]
    public void EachContourNeedsAMove()
    {
        Action<PathBuilder>[] steps =
        [
            builder => builder.LineTo(new(1, 1)),
            builder => builder.QuadraticTo(new(1, 1), new(2, 2)),
            builder => builder.CubicTo(new(1, 1), new(2, 2), new(3, 3)),
            builder => builder.Close(),
        ];

        Assert.All(steps, step =>
        {
            var builder = new PathBuilder();
            _ = Assert.Throws<InvalidOperationException>(() => step(builder));
            Assert.True(builder.Build().Commands.IsEmpty);

            builder.MoveTo(new(0, 0));
            builder.LineTo(new(1, 0));
            builder.Close();
            _ = Assert.Throws<InvalidOperationException>(() => step(builder));
            Assert.Equal(3, builder.Build().Commands.Length);
            Assert.Equal(2, builder.Build().Points.Length);
        });
    }

    [Fact]
    public void ClosingAfterAMoveRecordsADot()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(3, 4));
        builder.Close();

        Assert.Equal(new RectD(3, 4, 0, 0), builder.Build().Bounds);
    }

    [Fact]
    public void FillRuleIsKept()
    {
        Assert.Equal(FillRule.NonZero, new PathBuilder().Build().FillRule);
        Assert.Equal(FillRule.EvenOdd, new PathBuilder(FillRule.EvenOdd).Build().FillRule);
        _ = Assert.Throws<ArgumentOutOfRangeException>("fillRule", () => new PathBuilder((FillRule)2));
    }

    [Fact]
    public void GenericCodeAndReflectionCanCreateABuilder()
    {
        var expected = Build(new PathBuilder(FillRule.NonZero));

        AssertSame(new PathBuilder());
        AssertSame(Make<PathBuilder>());
        AssertSame(Assert.IsType<PathBuilder>(typeof(PathBuilder).GetConstructor(Type.EmptyTypes)?.Invoke(null)));

        void AssertSame(PathBuilder builder)
        {
            var path = Build(builder);
            Assert.Equal(FillRule.NonZero, path.FillRule);
            Assert.Equal(expected.Commands.ToArray(), path.Commands.ToArray());
            Assert.Equal(expected.Points.ToArray(), path.Points.ToArray());
        }

        static T Make<T>()
            where T : new()
        {
            return new();
        }

        static Path2D Build(PathBuilder builder)
        {
            builder.AddCircle(new(1, 2), 3);
            return builder.Build();
        }
    }

    [Fact]
    public void TheFillRuleStaysOptionalForCallersCompiledAgainstIt()
    {
        var parameter = Assert.Single(typeof(PathBuilder).GetConstructor([typeof(FillRule)])!.GetParameters());

        Assert.Equal("fillRule", parameter.Name);
        Assert.True(parameter.IsOptional);
        Assert.Equal((int)FillRule.NonZero, Convert.ToInt32(parameter.RawDefaultValue, null));
        Assert.Equal(FillRule.EvenOdd, new PathBuilder(fillRule: FillRule.EvenOdd).Build().FillRule);
    }

    [Fact]
    public void QuadraticBoundsReachTheTurn()
    {
        var bounds = Quadratic(new(0, 0), new(50, 100), new(100, 0)).Bounds;

        // Halfway along, the curve is halfway to its control point.
        Assert.Equal(new RectD(0, 0, 100, 50), bounds);
    }

    [Fact]
    public void CubicBoundsReachBothTurns()
    {
        var bounds = Cubic(new(0, 0), new(10, 100), new(20, -100), new(30, 0)).Bounds!.Value;

        // Y is 300 t (1 - t) (1 - 2 t), which turns at 100 √3 / 6 on each side of zero.
        var turn = 100 * Math.Sqrt(3) / 6;
        Assert.Equal((0, 30), (bounds.X, bounds.Width));
        Assert.Equal(-turn, bounds.Y, 1e-12);
        Assert.Equal(turn, bounds.Bottom, 1e-12);
    }

    [Fact]
    public void CubicWithASlopeThatIsALineReachesItsTurn()
    {
        // This is the quadratic with control point (50, 100), written as a cubic. Its slope has no squared term.
        var bounds = Cubic(new(0, 0), new(100 / 3.0, 200 / 3.0), new(200 / 3.0, 200 / 3.0), new(100, 0)).Bounds!.Value;

        Assert.Equal(50, bounds.Bottom, 1e-12);
    }

    [Fact]
    public void ControlPointsOutsideTheCurveDoNotEnlargeTheBounds()
    {
        var bounds = Cubic(new(0, 0), new(0, 100), new(100, 100), new(100, 0)).Bounds;

        Assert.Equal(new RectD(0, 0, 100, 75), bounds);
    }

    [Fact]
    public void AnEarlierContourCanBoundJustOneAxisOfACubic()
    {
        // The line spans both x controls but only the first y control. The cubic reaches y = 4 at t = 2/3.
        var path = new PathBuilder();
        path.MoveTo(new(-10, -1));
        path.LineTo(new(12, 1));
        path.MoveTo(default);
        path.CubicTo(new(12, 0), new(-6, 9), new(6, 0));
        var bounds = path.Build().Bounds!.Value;

        Assert.Equal((-10, 12, -1), (bounds.X, bounds.Right, bounds.Y));
        Assert.Equal(4, bounds.Bottom, 1e-14);
    }

    [Theory]
    [InlineData(PathCommand.Quadratic)]
    [InlineData(PathCommand.Cubic)]
    public void AContainedCurveHasTheSameBoundsInEitherDrawingOrder(PathCommand command)
    {
        // With the curve first we must measure its turns. With the line first all controls fit.
        var curveFirst = new PathBuilder();
        var lineFirst = new PathBuilder();
        AddCurve(curveFirst);
        foreach (var path in new[] { curveFirst, lineFirst })
        {
            path.MoveTo(new(-10, -20));
            path.LineTo(new(25, 30));
        }

        AddCurve(lineFirst);
        var measured = curveFirst.Build().Bounds;
        Assert.Equal(new RectD(-10, -20, 35, 50), measured);
        Assert.Equal(measured, lineFirst.Build().Bounds);

        void AddCurve(PathBuilder path)
        {
            path.MoveTo(default);
            if (command == PathCommand.Quadratic)
            {
                path.QuadraticTo(new(25, 30), new(6, 3));
            }
            else
            {
                path.CubicTo(new(25, 30), new(-10, -20), new(6, 3));
            }
        }
    }

    [Theory]
    [InlineData(1e16, true)]
    [InlineData(-1e16, false)]
    [InlineData(1e-307, true)]
    [InlineData(0, true)]
    [InlineData(0, false)]
    public void AClipKeepsACurveNarrowerThanOneStepOfADouble(double start, bool increasing)
    {
        // The quadratic reaches half a step. The cubics reach four ninths and three quarters of a step.
        // The smallest rectangle that contains any one of them spans a full step.
        var control = increasing ? Math.BitIncrement(start) : Math.BitDecrement(start);
        var clip = RectD.FromCorners(new(start, 0), new(control, 10));
        Path2D[] paths =
        [
            Quadratic(new(start, 0), new(control, 5), new(start, 10)),
            Cubic(new(start, 0), new(control, 3), new(start, 7), new(start, 10)),
            Cubic(new(start, 0), new(control, 3), new(control, 7), new(start, 10)),
        ];

        Assert.All(paths, path =>
        {
            var shape = new PictureBuilder(new(10, 10));
            shape.FillPath(path, Colors.Black);
            var page = new PictureBuilder(new(10, 10));
            page.DrawPicture(shape.Build(), Affine2D.CreateTranslation(-clip.X, 0), clip);

            Assert.Equal(new RectD(0, 0, clip.Width, 10), page.Build().InkBounds);
            Assert.Equal(clip, path.Bounds);
        });
    }

    [Fact]
    public void SmallestRepresentableTurnsKeepTheirSize()
    {
        const double Step = double.Epsilon;

        // Both turns are halfway along. Their heights are half and three quarters of the control height.
        Assert.Equal(Step, Quadratic(default, new(1, 2 * Step), new(2, 0)).Bounds!.Value.Bottom);
        Assert.Equal(3 * Step, Cubic(default, new(1, 4 * Step), new(2, 4 * Step), new(3, 0)).Bounds!.Value.Bottom);
    }

    [Fact]
    public void OppositeSignsCanLeaveASmallTurnNearZero()
    {
        // At halfway the large terms cancel. Subtracting the start from a control first would lose the remainder.
        var quadratic = Quadratic(new(0, 1e16), new(1, -1e16 + 2), new(2, 1e16));
        var cubic = Cubic(new(0, 3e16), new(1, -1e16 + 4), new(2, -1e16 + 4), new(3, 3e16));

        Assert.Equal(1, quadratic.Bounds!.Value.Y);
        Assert.Equal(3, cubic.Bounds!.Value.Y);
    }

    [Theory]
    [InlineData(2, -1, 5, 1)]
    [InlineData(0, -99, 165, -27)]
    [InlineData(0, -99_999_999, 99_999_999, -33_333_333)]
    [InlineData(0, -0.21, 0, -0.105)]
    public void AClipKeepsAQuadraticWhoseTurnIsExact(double start, double control, double end, double minimum)
    {
        // The heights are exact even when the turn position or the square of the slope rounds.
        var curve = Quadratic(new(0, start), new(1, control), new(2, end));
        var reversed = Quadratic(new(2, end), new(1, control), new(0, start));
        var clip = new RectD(0, minimum, 2, Math.BitIncrement(minimum) - minimum);
        var child = new PictureBuilder(new(2, 1));
        child.FillPath(curve, Colors.Red);
        var page = new PictureBuilder(new(2, 1));
        page.DrawPicture(child.Build(), Affine2D.Identity, clip);

        Assert.Equal(minimum, curve.Bounds!.Value.Y);
        Assert.Equal(curve.Bounds, reversed.Bounds);
        Assert.NotNull(page.Build().InkBounds);
    }

    [Fact]
    public void AQuadraticRoundsTheDivisionOutwardForBothTurns()
    {
        // The turns at t = 1/3 have coordinates -1/3 and 1/3. Division rounds both toward zero.
        var curve = Quadratic(default, new(-1, 1), new(1, -1));
        var outside = Math.BitIncrement(1.0 / 3);
        var bounds = curve.Bounds!.Value;
        Assert.Equal(-outside, bounds.X);
        Assert.True(bounds.Bottom >= outside);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-900)]
    [InlineData(900)]
    public void AQuadraticTurnJustBeyondTheClipRoundsOutwardOnBothAxes(int exponent)
    {
        // In units of 2^exponent, Y = 1e16 (4t - 1)² - 16t². At t = 1/4 it is -1 and still decreasing.
        // The minimum is -1 - 1/(1e16 - 1), less than one step below -1. X runs in reverse.
        var unit = Math.ScaleB(1, exponent);
        var near = 1e16 * unit;
        var control = -3e16 * unit;
        var far = (9e16 - 16) * unit;
        var curve = Quadratic(new(far, near), new(control, control), new(near, far));
        var bounds = curve.Bounds!.Value;

        Assert.Equal(Math.BitDecrement(-unit), bounds.X);
        Assert.Equal(Math.BitDecrement(-unit), bounds.Y);
    }

    [Theory]
    [InlineData(8, -8)]
    [InlineData(10_000_000, -10_000_000.015)]
    [InlineData(74_506_000, -74_506_000.83267161)]
    public void CubicBoundsIncludeTheTurnNearTheQuarterPointInBothDirections(double change, double expected)
    {
        // Y = 1e16 (4t - 1)² (1 + 2t) - 64k t³ reaches -k at t = 1/4. X runs in reverse.
        // The minimum is at t = 1/(4 √(1 - 2k/1e16)). Expanding its height 1e16 (1 - 4t)
        // gives -k - 1.5k²/1e16 - 2.5k³/1e32 to within 2e-16 for all three changes.
        var far = 27e16 - (64 * change);
        var curve = Cubic(new(far, 1e16), new(-3e16, -1e16), new(-1e16, -3e16), new(1e16, far));
        var bounds = curve.Bounds!.Value;

        Assert.InRange(bounds.X, expected - (change * 2e-15), expected);
        Assert.InRange(bounds.Y, expected - (change * 2e-15), expected);
    }

    [Fact]
    public void CubicBoundsIncludeATurnNearAnEndMuchSmallerThanTheControls()
    {
        // Y = (8t - 7)² (3000 + 3e13 (1 - t)) - 1536 t³ is exactly -1029 at t = 7/8, where it is still decreasing.
        // X runs in reverse.
        const double Start = 1_470_000_000_147_000;
        const double Control1 = -139_999_999_965_000;
        const double Control2 = 9_999_999_987_000;
        const double End = 1464;
        var curve = Cubic(new(End, Start), new(Control2, Control1), new(Control1, Control2), new(Start, End));
        var bounds = curve.Bounds!.Value;

        // The slope there is -3528 and the curvature is 2 × 64 × 3.75e12, so the turn is less than 1e-7 lower.
        Assert.InRange(bounds.X, -1029 - 1e-7, -1029);
        Assert.InRange(bounds.Y, -1029 - 1e-7, -1029);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AnExactlyRepresentableCubicTurnStaysOnTheClipEdge(int sign)
    {
        // Y = 1 + s (4t - 1)² (1 + 2t) touches 1 at t = 1/4. Reflect it to test a maximum too.
        var scale = sign * (1L << 32);
        var curve = Cubic(
            new(0, scale + sign), new(1, -scale + sign), new(2, (-3 * scale) + sign), new(3, (27 * scale) + sign));
        var child = new PictureBuilder(new(3, 1));
        child.FillPath(curve, Colors.Blue);
        var page = new PictureBuilder(new(3, 1));
        page.DrawPicture(child.Build(), Affine2D.Identity, new(0, -1, 3, 2));

        var bounds = curve.Bounds!.Value;
        Assert.Equal(sign, sign > 0 ? bounds.Y : bounds.Bottom);
        Assert.Null(page.Build().InkBounds);
    }

    [Theory]
    [InlineData(54)]
    [InlineData(1000)]
    [InlineData(-1000)]
    public void AClipKeepsAQuadraticThatTouchesZeroAwayFromTheMidpoint(int exponent)
    {
        // At t = 2/3 the height (3t - 2)² × unit is zero. For unit = 2^54, rounding t loses two units.
        // At the other scales, squaring the control height would overflow or round to zero.
        var unit = Math.ScaleB(1, exponent);
        var curve = Quadratic(new(0, 4 * unit), new(1, -2 * unit), new(2, unit));
        var height = Math.ScaleB(unit, -54);
        var child = new PictureBuilder(new(2, height));
        child.FillPath(curve, Colors.Red);
        var page = new PictureBuilder(new(2, height));
        page.DrawPicture(child.Build(), Affine2D.Identity, new(0, 0, 2, height));

        Assert.Equal(0, curve.Bounds!.Value.Y);
        Assert.NotNull(page.Build().InkBounds);
    }

    [Theory]
    [InlineData(54)]
    [InlineData(1000)]
    [InlineData(-1000)]
    public void MovingTheFarEndByOneStepMovesTheQuadraticTurnAcrossZero(int exponent)
    {
        // Adding d to the first height gives a minimum of d / (9 + d / unit), within one part in 10^15 of d / 9.
        var unit = Math.ScaleB(1, exponent);
        foreach (var far in new[] { Math.BitDecrement(4 * unit), Math.BitIncrement(4 * unit) })
        {
            var curve = Quadratic(new(0, far), new(1, -2 * unit), new(2, unit));
            var expected = (far - (4 * unit)) / 9;
            Assert.Equal(expected, curve.Bounds!.Value.Y, Math.Max(double.Epsilon, Math.Abs(expected) * 1e-15));
        }
    }

    [Fact]
    public void AQuadraticTurnSmallerThanTheSmallestDoubleStillCrossesZero()
    {
        // The first height differs from 4 × unit by four subnormal steps. The turn crosses zero by about 4/9 of one.
        var unit = Math.ScaleB(1, -1021);
        var far = Math.BitDecrement(4 * unit);
        var low = Quadratic(new(0, far), new(1, -2 * unit), new(2, unit));
        var high = Quadratic(new(0, -far), new(1, 2 * unit), new(2, -unit));

        Assert.Equal(-double.Epsilon, low.Bounds!.Value.Y);
        Assert.InRange(high.Bounds!.Value.Bottom, double.Epsilon, 4 * double.Epsilon);
    }

    [Theory]
    [InlineData(1, 3, -1)]
    [InlineData(2, 2, 0)]
    [InlineData(3, 1, -1)]
    public void ScalingForTheFarEndKeepsASubnormalQuadraticTurn(int steps, double far, int minimum)
    {
        // The square of the control is four subnormal steps. The minimum is
        // (steps × far - 4) / (far + steps × epsilon + 2 × control) steps, rounded down.
        var near = steps * double.Epsilon;
        var control = Math.ScaleB(1, -536);
        var curve = Quadratic(new(0, near), new(1, -control), new(2, far));
        var reversed = Quadratic(new(0, far), new(1, -control), new(2, near));

        Assert.Equal(minimum * double.Epsilon, curve.Bounds!.Value.Y);
        Assert.Equal(curve.Bounds, reversed.Bounds);
    }

    [Fact]
    public void AClipKeepsACubicThatTouchesZeroAwayFromTheMidpoint()
    {
        // The height is 3(3t - 1)²(1 + 2t) × unit. The minimum is exactly zero at t = 1/3.
        var unit = Math.ScaleB(1, 108);
        var curve = Cubic(new(0, 3 * unit), new(1, -unit), new(2, -8 * unit), new(3, 36 * unit));
        var child = new PictureBuilder(new(3, 1));
        child.FillPath(curve, Colors.Red);
        var page = new PictureBuilder(new(3, 1));
        page.DrawPicture(child.Build(), Affine2D.Identity, new(0, 0, 3, 1));

        Assert.Equal(0, curve.Bounds!.Value.Y);
        Assert.NotNull(page.Build().InkBounds);
    }

    [Fact]
    public void ScalingForTheFarEndKeepsASubnormalCubicTurn()
    {
        // At t = u the height is about -u² / 2. The minimum lies between -u² and zero.
        var u = Math.ScaleB(1, -537);
        var curve = Cubic(new(0, double.Epsilon), new(1, -u), new(2, 0.5), new(3, 0.5));
        var reversed = Cubic(new(0, 0.5), new(1, 0.5), new(2, -u), new(3, double.Epsilon));

        Assert.Equal(-double.Epsilon, curve.Bounds!.Value.Y);
        Assert.Equal(curve.Bounds, reversed.Bounds);
    }

    [Theory]
    [InlineData(PathCommand.Quadratic, -6)]
    [InlineData(PathCommand.Cubic, -2)]
    public void AClipKeepsASubnormalTurnFromZero(PathCommand command, int minimum)
    {
        // With u² = double.Epsilon, the quadratic reaches -4u² / (0.75 + 4u), about -5⅓ steps.
        // The cubic with h = 0.625 turns at u / (2h + 3u), at about -3u² / (4h) or -1.2 steps.
        var u = Math.ScaleB(1, -537);
        var curve = command == PathCommand.Quadratic
            ? Quadratic(default, new(1, -2 * u), new(2, 0.75))
            : Cubic(default, new(1, -u), new(2, 0.625), new(3, 0.625));
        var reversed = command == PathCommand.Quadratic
            ? Quadratic(new(2, 0.75), new(1, -2 * u), default)
            : Cubic(new(3, 0.625), new(2, 0.625), new(1, -u), default);

        var clip = new RectD(0, minimum * double.Epsilon, 3, double.Epsilon);
        var child = new PictureBuilder(new(3, 1));
        child.FillPath(curve, Colors.Red);
        var page = new PictureBuilder(new(3, 1));
        page.DrawPicture(child.Build(), Affine2D.Identity, clip);

        Assert.Equal(clip.Y, curve.Bounds!.Value.Y);
        Assert.Equal(curve.Bounds, reversed.Bounds);
        Assert.NotNull(page.Build().InkBounds);
    }

    [Fact]
    public void AOneStepChangeCanMoveACubicTurnToEitherSideOfZero()
    {
        // At t = 1/3 the last point has weight 1/27. Moving it by 32 changes the location of the minimum
        // by less than 1e-16 and its height by 32/27 to within 1e-14.
        const double Unit = 1L << 52;
        foreach (var change in new[] { -32, 32 })
        {
            var curve = Cubic(new(0, 3 * Unit), new(1, -Unit), new(2, -8 * Unit), new(3, (36 * Unit) + change));
            Assert.Equal(change / 27.0, curve.Bounds!.Value.Y, 1e-14);
        }
    }

    [Fact]
    public void BoundsHoldForVeryLargeAndVerySmallCurves()
    {
        double[] scales = [1e300, 1e-300, double.Epsilon];
        Assert.All(scales, scale =>
        {
            var turn = 100 * Math.Sqrt(3) / 6 * scale;
            var cubic = Cubic(new(0, 0), new(0, 100 * scale), new(0, -100 * scale), new(0, 0)).Bounds!.Value;
            var quadratic = Quadratic(new(scale, 0), new(0, 0), new(scale, 0)).Bounds!.Value;

            Assert.Equal(turn, cubic.Bottom, Math.Max(turn * 1e-12, 100 * double.Epsilon));
            Assert.Equal(-turn, cubic.Y, Math.Max(turn * 1e-12, 100 * double.Epsilon));
            Assert.InRange(quadratic.X, 0, scale);
            Assert.InRange(quadratic.Right, scale, 2 * scale);
        });
    }

    [Fact]
    public void AZeroControlDoesNotHideALargeCoordinate()
    {
        // Enlarging a whole axis because the first control is zero would overflow.
        var unit = Math.ScaleB(1, 1018);
        var high = 9 * unit;
        var quadratic = Quadratic(new(0, high), new(1, 0), new(2, high));
        var cubic = Cubic(default, new(1, 0), new(2, high), new(3, 0));
        var reversed = Cubic(new(3, 0), new(2, high), new(1, 0), default);

        // The quadratic halves the height. The cubic reaches four ninths of it at t = 2/3.
        Assert.Equal(high / 2, quadratic.Bounds!.Value.Y);
        Assert.Equal(4, cubic.Bounds!.Value.Bottom / unit, 1e-14);
        Assert.Equal(cubic.Bounds, reversed.Bounds);
    }

    [Fact]
    public void BoundsReachASmallTurnNextToALargeCoordinate()
    {
        // The turn is so close to the end at zero that its position, measured from the other end, rounds almost to 1.
        const double Large = 1e18;
        var quadratic = -9e18 / (Large + 6e9);
        var cubic = -0.75 * 1000 * 1000 / Large;

        Assert.Equal(quadratic, Quadratic(new(Large, 0), new(-3e9, 0), new(0, 0)).Bounds!.Value.X, 1e-12);
        Assert.Equal(quadratic, Quadratic(new(0, 0), new(-3e9, 0), new(Large, 0)).Bounds!.Value.X, 1e-12);
        Assert.Equal(cubic, Cubic(new(Large, 0), new(Large, 0), new(-1000, 0), new(0, 0)).Bounds!.Value.X, 1e-24);
        Assert.Equal(cubic, Cubic(new(0, 0), new(-1000, 0), new(Large, 0), new(Large, 0)).Bounds!.Value.X, 1e-24);
    }

    [Fact]
    public void AFlatStartCanHaveATurnVeryCloseToIt()
    {
        // Y = -3e130 t² + (1e300 + 3e130) t³ turns at 2e130 / (1e300 + 3e130), about 2e-170.
        // The height of the turn fits in a double even though the square of its position rounds to zero.
        var curve = Cubic(default, new(1, 0), new(2, -1e130), new(3, 1e300));
        var reversed = Cubic(new(3, 1e300), new(2, -1e130), new(1, 0), default);

        Assert.Equal(-4e-210, curve.Bounds!.Value.Y, 1e-222);
        Assert.Equal(curve.Bounds, reversed.Bounds);
    }

    [Fact]
    public void AShortFirstStepCanSetTheBoundsOfALongCurve()
    {
        // Near zero, y = -3e-40 t (1 - t)² + 1e300 t³ turns at about t = 1e-170.
        // The ratio of the first and last slopes rounds to zero, but the height of the turn fits.
        var curve = Cubic(default, new(1, -1e-40), new(2, 0), new(3, 1e300));
        var reversed = Cubic(new(3, 1e300), new(2, 0), new(1, -1e-40), default);

        Assert.Equal(-2e-210, curve.Bounds!.Value.Y, 1e-222);
        Assert.Equal(curve.Bounds, reversed.Bounds);
    }

    [Fact]
    public void AClipKeepsThePartOfACurveThatJustPassesItsEnd()
    {
        // Each curve turns less than one step of a double above its higher endpoint.
        var justAbove = Math.BitDecrement(-1);
        Path2D[] curves =
        [
            Cubic(new(0, -1), new(1, justAbove), new(2, 1), new(3, 1)),
            Cubic(new(3, 1), new(2, 1), new(1, justAbove), new(0, -1)),
            Quadratic(default, new(1, -1e-40), new(2, 1e300)),
            Quadratic(new(2, 1e300), new(1, -1e-40), default),
            Cubic(default, new(1, 0), new(2, -1e-40), new(3, 1e300)),
            Cubic(new(3, 1e300), new(2, -1e-40), new(1, 0), default),
        ];

        Assert.All(curves, curve =>
        {
            var end = Math.Min(curve.Points[0].Y, curve.Points[^1].Y);
            var clip = RectD.FromCorners(new(0, Math.BitDecrement(end)), new(3, end));
            var child = new PictureBuilder(new(3, 3));
            child.FillPath(curve, Colors.Red);
            var page = new PictureBuilder(new(3, 3));
            page.DrawPicture(child.Build(), Affine2D.Identity, clip);

            Assert.Equal(clip.Y, curve.Bounds!.Value.Y);
            Assert.NotNull(page.Build().InkBounds);
        });
    }

    [Fact]
    public void APathTooWideForFiniteBoundsOverflows()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(-double.MaxValue, 0));
        builder.LineTo(new(double.MaxValue, 0));

        _ = Assert.Throws<OverflowException>(builder.Build);
    }

    [Fact]
    public void ATurnOfTheSmallestDoublesIsNotLostToRounding()
    {
        // In units of the smallest double, the height is 6t(1 - t)² - 12t²(1 - t) + 5t³. At t = 0.6 it is -0.072,
        // and it stays above -1. Rounding each step to a whole unit gives zero, which is already an end.
        const double Step = double.Epsilon;
        var curve = Cubic(default, new(1, 2 * Step), new(2, -4 * Step), new(3, 5 * Step));

        Assert.Equal(-Step, curve.Bounds!.Value.Y);
    }

    [Fact]
    public void AClipKeepsACubicWhoseFirstSlopeIsTinyBesideItsLast()
    {
        // With u = 2^-537, the height at t = u is 2 steps + u³(-0.5 - 7.5u + 7u²), which is below the start.
        const double Step = double.Epsilon;
        var control2 = new PointD(2, Math.ScaleB(-1.5, -537));
        Path2D[] curves =
        [
            Cubic(new(0, 2 * Step), new(1, 3 * Step), control2, new(3, 1)),
            Cubic(new(3, 1), control2, new(1, 3 * Step), new(0, 2 * Step)),
        ];
        foreach (var curve in curves)
        {
            var child = new PictureBuilder(new(16, 16));
            child.FillPath(curve, Colors.Blue);
            var page = new PictureBuilder(new(16, 16));
            page.DrawPicture(child.Build(), Affine2D.Identity, new(0, Step, 4, Step));

            Assert.Equal(Step, curve.Bounds!.Value.Y);
            Assert.NotNull(page.Build().InkBounds);
        }
    }

    [Fact]
    public void CubicBoundsRoundOnceWhenHeightsDifferByHundredsOfPowersOfTwo()
    {
        // The first curve dips below zero by less than the smallest double. The second dips by slightly less than
        // 3 × 2^-260 / (4 × 3 × 2^540), which is 2^-802.
        AssertLowerEdge(-double.Epsilon, 0, Math.ScaleB(0.5625, -574), Math.ScaleB(-0.9375, 213), Math.ScaleB(1, 1000));
        AssertLowerEdge(
            -Math.ScaleB(1, -802), 0, -Math.ScaleB(1, -130), Math.ScaleB(3, 540), Math.ScaleB(1, 962));
    }

    [Fact]
    public void CubicBoundsOfHugeHeightsAreTheNearestDoubles()
    {
        // The exact minimum is u(10812 - √(4 × 308³)) / 82². Call the edge n × 2^935. It is not above the minimum when
        // (10812 × 2^65 - 82² n)² is at least 4 × 308³ × 2^130, and the next double is.
        const long Edge = 6824937197401495;
        var u = Math.ScaleB(1, 1000);

        Assert.True(IsBelow(Edge));
        Assert.False(IsBelow(Edge + 1));
        AssertLowerEdge(Math.ScaleB(Edge, 935), 3 * u, u, -13 * u, 43 * u);

        static bool IsBelow(long edge)
        {
            var distance = (new BigInteger(10812) << 65) - (82 * 82 * new BigInteger(edge));
            return distance.Sign > 0 && distance * distance >= (4 * BigInteger.Pow(308, 3)) << 130;
        }
    }

    [Fact]
    public void AQuadraticThatTurnsAtADoubleAllocatesNothing()
    {
        // The turn is at 1/3, which a double cannot hold, but its height is exactly 3.
        PathCommand[] commands = [PathCommand.Move, PathCommand.Quadratic];
        PointD[] points = [new(0, 4), new(1, 1), new(2, 7)];
        var expected = PathBounds.Measure(commands, points);

        var before = AllocationCounter.Start();
        var actual = PathBounds.Measure(commands, points);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(new RectD(0, 3, 2, 4), expected);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(PathCommand.Quadratic, -13 / 9.0)]
    [InlineData(PathCommand.Cubic, -40 / 27.0)]
    public void AClipKeepsACurveWhoseTurnRoundsInward(PathCommand command, double turn)
    {
        // Without the unit, the quadratic has heights 4, -3 and -1 and turns at t = 7/9. The cubic has heights
        // 5, 0, -8 and 8 and turns at t = 5/9. The double nearest to each turn is above it. In this unit that is
        // 1.8 for the quadratic and 5.9 for the cubic, and each curve is still inside the clip at both of its sides.
        var unit = Math.ScaleB(1, 56);
        var curve = command == PathCommand.Quadratic
            ? Quadratic(new(-7e9, 4 * unit), new(-2.5e9, -3 * unit), new(2e9, -unit))
            : Cubic(new(-5e9, 5 * unit), new(-2e9, 0), new(1e9, -8 * unit), new(4e9, 8 * unit));
        var edge = turn * unit;
        var child = new PictureBuilder(new(16, 16));
        child.FillPath(curve, Colors.Blue);
        var page = new PictureBuilder(new(16, 16));
        page.DrawPicture(
            child.Build(), Affine2D.CreateTranslation(8, 16 - edge), new(-8, Math.BitDecrement(edge), 16, 16));

        Assert.Equal(Math.BitDecrement(edge), curve.Bounds!.Value.Y);
        Assert.NotNull(page.Build().InkBounds);
    }

    [Theory]
    [InlineData(PathCommand.Quadratic, -100)]
    [InlineData(PathCommand.Quadratic, 1)]
    [InlineData(PathCommand.Cubic, -100)]
    [InlineData(PathCommand.Cubic, 1)]
    public void BoundsAreTheNearestDoublesThatHoldTheWholeCurve(PathCommand command, int lowest)
    {
        // Whole numbers give the exact height at any multiple of 2^-40. The multiple nearest to a turn is less than
        // 2^-41 from it, which changes the height by less than 2^-70.
        const int Bits = 40;
        var margin = BigInteger.One << ((3 * Bits) - 70);
        var numbers = new GeneratedNumbers(20270102);
        var turns = 0;
        for (var i = 0; i < 5000; i++)
        {
            var (y0, y1, y2, y3) = (Height(), Height(), Height(), Height());
            var isCubic = command == PathCommand.Cubic;
            var curve = isCubic
                ? Cubic(new(-y0, y0), new(-y1, y1), new(-y2, y2), new(-y3, y3))
                : Quadratic(new(-y0, y0), new(-y1, y1), new(-y3, y3));
            var reversed = isCubic
                ? Cubic(new(-y3, y3), new(-y2, y2), new(-y1, y1), new(-y0, y0))
                : Quadratic(new(-y3, y3), new(-y1, y1), new(-y0, y0));

            // Write the slope as a multiple of a t² + 2 b t + c.
            var (a, b, c) = isCubic
                ? (y3 - (3 * y2) + (3 * y1) - y0, y2 - (2 * y1) + y0, y1 - y0)
                : (0, y3 - (2 * y1) + y0, 2 * (y1 - y0));
            var root = Math.Sqrt(((double)b * b) - ((double)a * c));
            double[] positions = a == 0 ? [-c / (2.0 * b)] : [(-b + root) / a, (-b - root) / a];
            var (low, high) = (Exact(Math.Min(y0, y3)), Exact(Math.Max(y0, y3)));
            foreach (var position in positions)
            {
                if (position is > 0 and < 1)
                {
                    var height = HeightAt((long)Math.Round(Math.ScaleB(position, Bits)));
                    turns += height < low || height > high ? 1 : 0;
                    low = BigInteger.Min(low, height);
                    high = BigInteger.Max(high, height);
                }
            }

            // X is -Y, so its lower edge measures the other turn without the rounding of a width.
            var bounds = curve.Bounds!.Value;
            Assert.Equal(bounds, reversed.Bounds);
            CheckLowerEdge(bounds.Y, low);
            CheckLowerEdge(bounds.X, -high);
            Assert.True(bounds.Bottom >= -bounds.X);
            Assert.True(bounds.Right >= -bounds.Y);

            BigInteger HeightAt(long t)
            {
                BigInteger u = (1L << Bits) - t;
                return isCubic
                    ? (y0 * u * u * u) + (3 * y1 * u * u * t) + (3 * y2 * u * t * t) + ((BigInteger)y3 * t * t * t)
                    : ((y0 * u * u) + (2 * y1 * u * t) + ((BigInteger)y3 * t * t)) << Bits;
            }
        }

        Assert.InRange(turns, 1000, int.MaxValue);

        int Height()
        {
            return (int)Math.Floor(numbers.Next(lowest, 101));
        }

        static BigInteger Exact(double value)
        {
            return new(Math.Floor(Math.ScaleB(value, 3 * Bits)));
        }

        void CheckLowerEdge(double edge, BigInteger lowestPoint)
        {
            Assert.True(Exact(edge) <= lowestPoint, $"{edge:R} stops short of the curve.");
            Assert.True(Exact(Math.BitIncrement(edge)) >= lowestPoint - margin, $"{edge:R} is not the nearest double.");
        }
    }

    [Fact]
    public void BoundsMatchPointsAlongRandomCurves()
    {
        const int Steps = 1000;
        var numbers = new GeneratedNumbers(20261222);
        for (var i = 0; i < 500; i++)
        {
            var (start, control1, control2, end) = (Point(), Point(), Point(), Point());
            Check(Cubic(start, control1, control2, end), t => CubicAt(start, control1, control2, end, t));

            // The same curve as a cubic has its control points two thirds of the way to the quadratic's.
            Check(
                Quadratic(start, control1, end),
                t => CubicAt(start, start + ((control1 - start) * (2 / 3.0)), end + ((control1 - end) * (2 / 3.0)), end, t));
        }

        PointD Point()
        {
            return new(numbers.Next(-100, 100), numbers.Next(-100, 100));
        }

        static void Check(Path2D path, Func<double, PointD> at)
        {
            var points = Enumerable.Range(0, Steps + 1).Select(step => at((double)step / Steps)).ToArray();
            var bounds = path.Bounds!.Value;

            // No sample is outside. The gap to the nearest sample shrinks with the square of the step, so it is small.
            Assert.InRange(points.Min(p => p.X) - bounds.X, -1e-12, 1e-3);
            Assert.InRange(points.Min(p => p.Y) - bounds.Y, -1e-12, 1e-3);
            Assert.InRange(bounds.Right - points.Max(p => p.X), -1e-12, 1e-3);
            Assert.InRange(bounds.Bottom - points.Max(p => p.Y), -1e-12, 1e-3);
        }
    }

    [Fact]
    public void AnEllipseIsOneClosedContourOfEightCurves()
    {
        var builder = new PathBuilder();
        builder.AddEllipse(new(10, 20), 3, 4);
        var path = builder.Build();

        Assert.Equal(
            [PathCommand.Move, .. Enumerable.Repeat(PathCommand.Cubic, 8), PathCommand.Close],
            path.Commands.ToArray());
        Assert.Equal(new PointD(13, 20), path.Points[0]);
        Assert.Equal(path.Points[0], path.Points[^1]);
        Assert.Equal(new RectD(7, 16, 6, 8), path.Bounds);

        // Clockwise on the page: right, bottom, left, top.
        Assert.Equal(new PointD(10, 24), path.Points[6]);
        Assert.Equal(new PointD(7, 20), path.Points[12]);
        Assert.Equal(new PointD(10, 16), path.Points[18]);
    }

    [Fact]
    public void ACircleStaysWithinItsStatedError()
    {
        const double Radius = 300;
        var builder = new PathBuilder();
        builder.AddEllipse(default, Radius, Radius);
        var points = builder.Build().Points.ToArray();

        var largest = 0.0;
        for (var curve = 0; curve < 8; curve++)
        {
            var from = 3 * curve;
            for (var step = 0; step <= 100; step++)
            {
                var point = CubicAt(points[from], points[from + 1], points[from + 2], points[from + 3], step / 100.0);
                largest = Math.Max(largest, Math.Abs((point - default(PointD)).Length - Radius));
            }
        }

        // The plan gives 0.0013 units at this radius. The documentation promises 0.0005%, which is 0.0015.
        Assert.InRange(largest, 0.0012, 0.0013);
    }

    [Fact]
    public void AnEllipseIsSeparateFromTheContoursAroundIt()
    {
        var builder = new PathBuilder(FillRule.EvenOdd);
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(20, 0));
        builder.AddEllipse(new(5, 5), 1, 1);

        Assert.Equal(12, builder.Build().Commands.Length);
        _ = Assert.Throws<InvalidOperationException>(() => builder.LineTo(new(1, 1)));
    }

    [Fact]
    public void AnEllipseRejectsBadRadiiAndAddsNothing()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(1, 1));

        _ = Assert.Throws<ArgumentOutOfRangeException>("radiusX", () => builder.AddEllipse(default, -1, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("radiusY", () => builder.AddEllipse(default, 1, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("radiusX", () => builder.AddEllipse(default, double.NaN, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("radiusY", () => builder.AddEllipse(default, 1, double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "radiusX",
            () => builder.AddEllipse(new(-double.MaxValue, 0), double.MaxValue, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            "radiusY",
            () => builder.AddEllipse(new(0, double.MaxValue), 1, double.MaxValue));

        builder.LineTo(new(2, 2));
        Assert.Equal(3, builder.Build().Commands.Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AnEllipseThatReachesTooFarReportsTheSuppliedRadiusAndAddsNothing(int sign)
    {
        // A negative center takes the left or top edge out of range, and a positive one the right or bottom edge.
        const double Radius = double.MaxValue / 2;
        var center = sign * double.MaxValue;
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(1, 1));

        Reject();
        builder.LineTo(new(2, 2));
        builder.MoveTo(new(3, 3));
        Reject();
        builder.LineTo(new(4, 4));

        var path = builder.Build();
        Assert.Equal([PathCommand.Move, PathCommand.Line, PathCommand.Line, PathCommand.Move, PathCommand.Line],
            path.Commands.ToArray());
        Assert.Equal([new(0, 0), new(1, 1), new(2, 2), new(3, 3), new(4, 4)], path.Points.ToArray());

        void Reject()
        {
            var x = Assert.Throws<ArgumentOutOfRangeException>("radiusX", () => builder.AddEllipse(new(center, 0), Radius, 1));
            var y = Assert.Throws<ArgumentOutOfRangeException>("radiusY", () => builder.AddEllipse(new(0, center), 1, Radius));
            Assert.Equal(Radius, x.ActualValue);
            Assert.Equal(Radius, y.ActualValue);
            Assert.Contains("edge", x.Message, StringComparison.Ordinal);
            Assert.Contains("edge", y.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ABadRadiusIsReportedAsSuppliedEvenFarFromTheOrigin(double bad)
    {
        var builder = new PathBuilder();

        var x = Assert.Throws<ArgumentOutOfRangeException>("radiusX", () => builder.AddEllipse(new(double.MaxValue, 0), bad, 1));
        var y = Assert.Throws<ArgumentOutOfRangeException>("radiusY", () => builder.AddEllipse(new(0, double.MaxValue), 1, bad));

        Assert.Equal(bad, x.ActualValue);
        Assert.Equal(bad, y.ActualValue);
        Assert.DoesNotContain("edge", x.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("edge", y.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ABadVerticalRadiusIsReportedBeforeASideThatOverflows()
    {
        const double Large = double.MaxValue;
        var builder = new PathBuilder();

        var error = Assert.Throws<ArgumentOutOfRangeException>("radiusY", () => builder.AddEllipse(new(Large, 0), Large, -1));

        Assert.Equal(-1d, error.ActualValue);
    }

    [Fact]
    public void TheHorizontalRadiusIsReportedWhenAnEllipseOverflowsBothWays()
    {
        const double Large = double.MaxValue;
        var builder = new PathBuilder();

        var error = Assert.Throws<ArgumentOutOfRangeException>("radiusX", () => builder.AddEllipse(new(Large, Large), Large, Large));

        Assert.Equal(Large, error.ActualValue);
    }

    [Fact]
    public void AnEllipseCanHaveNoSize()
    {
        var builder = new PathBuilder();
        builder.AddEllipse(new(1, 2), 0, 0);

        Assert.Equal(new RectD(1, 2, 0, 0), builder.Build().Bounds);
    }

    [Fact]
    public void TheReadmeWasherHasTheStatedBoundsAndPosition()
    {
        var path = Washer(new PointD(0, 0), 10, 4);
        var place = Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(50, 20));

        Assert.Equal(new RectD(-10, -10, 20, 20), path.Bounds);
        Assert.Equal(new PointD(50, 30), place.Transform(path.Points[0]));

        static Path2D Washer(PointD center, double outer, double inner)
        {
            var builder = new PathBuilder(FillRule.EvenOdd);
            builder.AddEllipse(center, outer, outer);
            builder.AddEllipse(center, inner, inner);
            return builder.Build();
        }
    }

    private static void AssertLowerEdge(double expected, double start, double control1, double control2, double end)
    {
        Assert.Equal(
            expected, Cubic(new(0, start), new(1, control1), new(2, control2), new(3, end)).Bounds!.Value.Y);
        Assert.Equal(
            expected, Cubic(new(3, end), new(2, control2), new(1, control1), new(0, start)).Bounds!.Value.Y);
    }

    private static Path2D Quadratic(PointD start, PointD control, PointD end)
    {
        var builder = new PathBuilder();
        builder.MoveTo(start);
        builder.QuadraticTo(control, end);
        return builder.Build();
    }

    private static Path2D Cubic(PointD start, PointD control1, PointD control2, PointD end)
    {
        var builder = new PathBuilder();
        builder.MoveTo(start);
        builder.CubicTo(control1, control2, end);
        return builder.Build();
    }

    private static PointD CubicAt(PointD start, PointD control1, PointD control2, PointD end, double t)
    {
        var u = 1 - t;
        var (a, b, c, d) = (u * u * u, 3 * u * u * t, 3 * u * t * t, t * t * t);
        return new(
            (a * start.X) + (b * control1.X) + (c * control2.X) + (d * end.X),
            (a * start.Y) + (b * control1.Y) + (c * control2.Y) + (d * end.Y));
    }

    /// <summary>A closed contour with every command, an open one, and one that closes right after its move.</summary>
    private static Path2D MixedPath()
    {
        var builder = new PathBuilder();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(1, 0));
        builder.QuadraticTo(new(2, 0), new(2, 1));
        builder.CubicTo(new(2, 2), new(1, 3), new(0, 3));
        builder.Close();
        builder.MoveTo(new(5, 5));
        builder.LineTo(new(6, 6));
        builder.MoveTo(new(7, 8));
        builder.Close();
        return builder.Build();
    }

    private static List<PathSegment> Segments(Path2D path)
    {
        List<PathSegment> segments = [];
        foreach (var segment in path.EnumerateSegments())
        {
            segments.Add(segment);
        }

        return segments;
    }
}
