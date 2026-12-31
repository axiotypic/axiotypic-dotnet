// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing.Raster;

namespace Axiotypic.Drawing.Tests;

public class ReplayTests
{
    [Fact]
    public void AGroupBlendsOverTheBackgroundInsideItsClipOnly()
    {
        var page = new PictureBuilder(new(3, 1));
        var group = new PictureBuilder(new(3, 1));
        group.FillRectangle(new(0, 0, 3, 1), new(255, 0, 0, 128));
        group.FillRectangle(new(0, 0, 2, 1), new(0, 0, 255, 128));
        page.DrawPicture(group.Build(), Affine2D.Identity, new(1, 0, 2, 1));
        var plan = new RenderPlan(page.Build(), new(3, 1), Affine2D.Identity, Colors.White, TestContext.Current.CancellationToken);
        var pixels = new byte[12];
        plan.Render(pixels, 12);

        // White outside the clip. Inside, the blue layer leaves 127/255 of the red-over-white result.
        Assert.Equal<byte>([255, 255, 255, 255, 127, 63, 191, 255, 255, 127, 127, 255], pixels);
    }

    [Fact]
    public void CancelingAfterARowStopsReplayBeforeTheNextRow()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var picture = new PictureBuilder(new(4, 3)).Build();
        var plan = new RenderPlan(picture, new(4, 3), Affine2D.Identity, Colors.Black, source.Token);
        var rows = 0;
        Assert.Throws<OperationCanceledException>(() => plan.Render(new byte[16], 0, _ =>
        {
            rows++;
            source.Cancel();
        }));
        Assert.Equal(1, rows);
    }
}
