// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class CoverageTests
{
    [Theory]
    [InlineData(-1e20, 8)]
    [InlineData(-1e20, 1e20)]
    public void ALongDiagonalKeepsItsPositionOnThePage(double top, double bottom)
    {
        // At y = 6.5 the left edge is x = 6.5, regardless of how far away its ends are.
        var path = new PathBuilder();
        path.MoveTo(new(top, top));
        path.LineTo(new(bottom, bottom));
        path.LineTo(new(bottom, top));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
        var row = new Vector4[8];
        new Scanlines(8, limit, token).Paint(row, 6, shape, default, null, Vector4.One);
        Assert.Equal(Vector4.Zero, row[5]);
        Assert.Equal(36f / 64, row[6].W);
        Assert.Equal(Vector4.One, row[7]);
    }

    [Fact]
    public void AShortSegmentCanBecomeAWholePixel()
    {
        var path = new PathBuilder();
        path.MoveTo(new(0, 1));
        path.LineTo(new(1e-10, 1));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Scaling(1e10, 1), new(Colors.White, 2), limit);
        var row = new Vector4[2];
        new Scanlines(2, limit, token).Paint(row, 0, shape, default, null, Vector4.One);
        Assert.Equal(Vector4.One, row[0]);
        Assert.Equal(Vector4.Zero, row[1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AStrokeAndItsClipCoverTheSameSamplesAcrossBands(int scale)
    {
        // A bevel at a right angle, a square cap and a dash across the corner.
        var path = new PathBuilder();
        path.MoveTo(new(2, 8));
        path.LineTo(new(2, 2));
        path.LineTo(new(9, 2));
        var line = path.Build();
        var pen = new Pen(Colors.White, 2) { Join = LineJoin.Bevel, Cap = LineCap.Square, Dashes = [8, 3] };
        var clip = new RectD(1.25, 1.5, 9, 7);
        var child = new PictureBuilder(new(10, 10));
        child.DrawPath(line, pen);
        var page = new PictureBuilder(new(10, 10));
        page.DrawPicture(child.Build(), Affine2D.Identity, clip);
        var expected = PixelImage.Render(page.Build(), scale);

        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(line, Affine2D.Scaling(scale), pen, limit);
        var scanner = new Scanlines(expected.Width, limit, token);
        var window = new Clip(clip, Affine2D.Scaling(1.0 / scale), null);
        var row = new Vector4[expected.Width];
        for (var y = 0; y < expected.Height; y++)
        {
            Array.Clear(row);
            scanner.Paint(row, y, shape, default, window, Vector4.One);
            for (var x = 0; x < row.Length; x++)
            {
                Assert.Equal(expected[x, y], row[x]);
            }
        }
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void AnOpenPathCrossingItselfOwnsEachDiagonalSampleOnce(FillRule rule)
    {
        var path = new PathBuilder(rule);
        path.MoveTo(new(1, 1));
        path.LineTo(new(8, 8));
        path.LineTo(new(8, 1));
        path.LineTo(new(1, 8));
        var token = TestContext.Current.CancellationToken;
        var limit = new WorkLimit(token);
        var shape = Shape.Create(path.Build(), Affine2D.Identity, null, limit);
        var scanner = new Scanlines(9, limit, token);
        var row = new Vector4[9];
        scanner.Paint(row, 2, shape, default, null, Vector4.One);

        // The eight subrows include 1 through 8 samples on the left edge, 7 through 0 on the right.
        Assert.Equal(36f / 64, row[6].W);
        Assert.Equal(28f / 64, row[2].W);
        Assert.Equal(Vector4.Zero, row[4]);
    }
}
