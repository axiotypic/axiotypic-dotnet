// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace StudyDesigner.Core.Charts;

public class ChartLabelPlacerTests
{
    private static readonly RectD s_page = new(0, 0, 100, 100);

    [Fact]
    public void Label_TakesItsFirstPlaceThatIsFree()
    {
        var place = Assert.Single(ChartLabelPlacer.Place(
            [(new(50, 50), new(20, 10), [LabelPlace.Above, LabelPlace.Below], 4)], s_page, []));

        Assert.Equal(new RectD(40, 36, 20, 10), place);
    }

    [Fact]
    public void Label_TakesItsFirstPlaceThatIsFree_AtAnyFraction()
    {
        for (var i = 1; i < 100; i++)
        {
            var anchor = new PointD(40 + (i / 7.0), 50 + (i / 11.0));
            var place = Assert.Single(ChartLabelPlacer.Place(
                [(anchor, new(20.1, 10.3), [LabelPlace.AboveRight, LabelPlace.AboveLeft], 4)], s_page, []));

            Assert.Equal(anchor.X + 4, place.X);
        }
    }

    [Fact]
    public void Label_MovesOffAnotherLabelAndAMarker()
    {
        var places = ChartLabelPlacer.Place(
            [
                (new(50, 50), new(20, 10), [LabelPlace.Above], 4),
                (new(55, 50), new(20, 10), [LabelPlace.Above, LabelPlace.Right, LabelPlace.Below], 4),
            ],
            s_page, [new(60, 45, 10, 10)]);

        Assert.Equal(new RectD(45, 54, 20, 10), places[1]);
    }

    [Fact]
    public void Label_StaysOnThePage()
    {
        var place = Assert.Single(ChartLabelPlacer.Place(
            [(new(95, 50), new(20, 10), [LabelPlace.Right, LabelPlace.Above, LabelPlace.Left], 4)], s_page, []));

        Assert.Equal(new RectD(71, 45, 20, 10), place);
    }

    [Fact]
    public void Label_CoversLeast_IfNoPlaceIsFree()
    {
        var place = Assert.Single(ChartLabelPlacer.Place(
            [(new(50, 50), new(20, 10), [LabelPlace.Above, LabelPlace.Below], 4)], s_page,
            [new(0, 0, 100, 50), new(40, 60, 20, 40)]));

        Assert.Equal(54, place.Y);
    }
}
