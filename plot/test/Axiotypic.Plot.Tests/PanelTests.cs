// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.Tests;

public class PanelTests
{
    private static readonly Layer _points = Mark.Points(Column.Copy([1, 2]), Column.Copy([3.0, 4]));
    private static readonly Layer _line = Mark.Line(Column.Copy([1, 2]), Column.Copy([3.0, 4]));

    [Fact]
    public void LayersKeepTheirOrder()
    {
        var panel = Panel.Create(_line.WithKey("below"), _points.WithKey("above")).Add(_line.WithKey("top"));

        AssertKeys(["below", "above", "top"], panel);
        Assert.Equal(_points.WithKey("above"), panel.Layers[1]);
    }

    [Fact]
    public void ALayerWithNoKeyGetsTheNumberOfItsPlace()
    {
        AssertKeys(["layer-1", "fit", "layer-3"], Panel.Create(_points, _line.WithKey("fit"), _points));
        AssertKeys(["layer-1"], Plots.Points([1], [2]));
        Assert.Null(_points.Key);

        // One call or several give the same keys.
        Assert.Equal(Panel.Create(_points, _line, _points), Plots.Points([1, 2], [3.0, 4]).Add(_line).Add(_points));
    }

    [Fact]
    public void ADefaultKeyAvoidsTheKeysOfEarlierLayers()
    {
        AssertKeys(["layer-2", "layer-3", "layer-4"], Panel.Create(_points.WithKey("layer-2"), _line, _line));
    }

    [Fact]
    public void ManyDefaultKeysAvoidManyEarlierOnes()
    {
        const int Half = 2_000;
        var named = Enumerable.Range(Half + 1, Half).Select(number => _points.WithKey($"layer-{number}"));

        var panel = Panel.Create([.. named, .. Enumerable.Repeat(_line, Half)]);

        AssertKeys([.. Enumerable.Range(Half + 1, 2 * Half).Select(number => $"layer-{number}")], panel);
    }

    [Fact]
    public void AddingALayerFindsTheFirstFreeNumberAfterManyEarlierKeys()
    {
        const int Count = 2_000;
        var named = Enumerable.Range(Count + 1, Count).Reverse().Select(number => _points.WithKey($"layer-{number}"));
        var panel = Panel.Create([.. named]);
        var withGap = panel.ReplaceLayer("layer-3999", _points.WithKey("last"));

        Assert.Equal("layer-4001", panel.Add(_line).Layers[^1].Key);
        Assert.Equal("layer-3999", withGap.Add(_line).Layers[^1].Key);
        Assert.Equal(Panel.Create([.. withGap.Layers, _line]), withGap.Add(_line));
    }

    [Fact]
    public void OneLayerKeepsOnlyAKeyOfItsOwn()
    {
        var named = _points.WithKey("observations");
        var second = Panel.Create(named, _line).Layers[1];

        Assert.Same(named, Panel.Create(named).Layers[0]);
        Assert.Equal(Panel.Create(_line), Panel.Create(second));
        Assert.Equal("layer-2", second.Key);
        AssertMessage("Layer 1 is null.", "layers", () => Panel.Create((Layer)null!));
    }

    [Fact]
    public void LayersWithADefaultKeyDifferFromLayersWithTheSameKeyOfTheirOwn()
    {
        var panel = Plots.Points([1], [2]);
        var chosenByPanel = panel.Layers[0];
        var chosenByCaller = chosenByPanel.WithKey("layer-1");

        // They draw alike, but a panel treats them in different ways.
        Assert.NotEqual(chosenByPanel, chosenByCaller);
        AssertKeys(["layer-1", "layer-2"], panel.Add(chosenByPanel));
        Assert.Throws<ArgumentException>("layer", () => panel.Add(chosenByCaller));
        AssertKeys(["fit"], Panel.Create(_line.WithKey("fit")).ReplaceLayer("fit", chosenByPanel));
        AssertKeys(["layer-1"], Panel.Create(_line.WithKey("fit")).ReplaceLayer("fit", chosenByCaller));
    }

    [Fact]
    public void ADefaultKeyStaysWithItsPanel()
    {
        var first = Panel.Create(_points);
        var second = Panel.Create(_line, _points.WithKey("own"));

        // Both panels have a "layer-1", and the caller chose neither.
        AssertKeys(["layer-1", "layer-2", "own"], Panel.Create([.. first.Layers, .. second.Layers]));
        AssertKeys(["layer-1", "layer-2"], first.Add(second.Layers[0].WithTitle("Fit")));
    }

    [Fact]
    public void AKeyUsedTwiceIsReportedByTheCallThatRepeatsIt()
    {
        var fit = _line.WithKey("fit");
        const string Advice = " Give each layer of a panel its own key with WithKey.";

        AssertMessage(
            "Layers 1 and 3 both have the key 'fit'." + Advice, "layers", () => Panel.Create(fit, _points, _points.WithKey("fit")));
        AssertMessage(
            "Layers 2 and 3 both have the key 'fit'." + Advice, "layer", () => Panel.Create(_points, fit).Add(fit));
        AssertMessage(
            "Layers 1 and 2 both have the key 'fit'." + Advice,
            "layer",
            () => Panel.Create(fit, _points).ReplaceLayer("layer-2", _points.WithKey("fit")));

        // A default key counts too.
        AssertMessage(
            "Layers 1 and 2 both have the key 'layer-1'." + Advice, "layers", () => Panel.Create(_points, _line.WithKey("layer-1")));

        // Case matters, and two panels can use the same key.
        AssertKeys(["fit", "Fit"], Panel.Create(fit, _line.WithKey("Fit")));
        AssertKeys(["fit"], Panel.Create(fit));
    }

    [Fact]
    public void ReplacingALayerKeepsThePanelAndSharesTheRest()
    {
        var axis = Axis.Linear().WithTitle("Dose");
        var before = Panel.Create(_points, _line.WithKey("fit"), _points).WithX(axis).WithY(axis);
        var same = Panel.Create(_points, _line.WithKey("fit"), _points).WithX(axis).WithY(axis);

        var after = before.ReplaceLayer("fit", _points.WithTitle("Observations"));

        Assert.Equal(same, before);
        AssertKeys(["layer-1", "fit", "layer-3"], after);
        Assert.Equal(_points.WithTitle("Observations").WithKey("fit"), after.Layers[1]);
        Assert.Same(_points.Data, after.Layers[1].Data);
        Assert.Same(before.Layers[0], after.Layers[0]);
        Assert.Same(before.Layers[2], after.Layers[2]);
        Assert.Same(axis, after.X);
        Assert.Same(axis, after.Y);
    }

    [Fact]
    public void ReplacingALayerCanNameIt()
    {
        var panel = Plots.Points([1, 2], [3.0, 4]);

        var named = panel.ReplaceLayer("layer-1", panel.Layers[0].WithKey("observations"));

        AssertKeys(["observations"], named);
        AssertKeys(["layer-1"], panel);
        Assert.Same(panel.Layers[0].Data, named.Layers[0].Data);

        // The key of a layer that the caller named is not a default.
        var fit = Panel.Create(_line.WithKey("fit")).ReplaceLayer("fit", _points).Layers[0];
        AssertKeys(["layer-1", "fit"], panel.Add(fit));
    }

    [Fact]
    public void AnUnknownKeyIsReportedWithTheKnownOnes()
    {
        AssertMessage(
            "The panel has no layer with the key 'Fit'. Its keys are 'layer-1', 'fit'.",
            "key",
            () => Panel.Create(_points, _line.WithKey("fit")).ReplaceLayer("Fit", _points));
        AssertMessage(
            "The panel has no layer with the key 'fit'. It has no layers.",
            "key",
            () => Panel.Create().ReplaceLayer("fit", _points));
    }

    [Fact]
    public void ALaterAxisReplacesTheEarlierOne()
    {
        var panel = Panel.Create(_points);
        var (dose, response) = (Axis.Linear().WithTitle("Dose"), Axis.Linear(new Range<int>(0, 9)));

        Assert.Same(dose, panel.WithX(response).WithY(response).WithX(dose).X);
        Assert.Same(response, panel.WithX(response).WithY(response).WithX(dose).Y);
        Assert.Equal(panel.WithX(dose).WithY(response), panel.WithY(response).WithX(dose));
        Assert.Null(panel.X);
    }

    [Fact]
    public void AnEmptyPanelIsAllowed()
    {
        Assert.Empty(Panel.Create().Layers);
        Assert.Equal(Panel.Create(_points, _line), Panel.Create().Add(_points).Add(_line));
    }

    [Fact]
    public void AMissingArgumentIsRejected()
    {
        var panel = Panel.Create(_points);

        AssertMessage("Layer 2 is null.", "layers", () => Panel.Create(_points, null!));
        Assert.Throws<ArgumentNullException>("layer", () => panel.Add(null!));
        Assert.Throws<ArgumentNullException>("key", () => panel.ReplaceLayer(null!, _points));
        Assert.Throws<ArgumentNullException>("layer", () => panel.ReplaceLayer("layer-1", null!));
        Assert.Throws<ArgumentNullException>("axis", () => panel.WithX(null!));
        Assert.Throws<ArgumentNullException>("axis", () => panel.WithY(null!));
    }

    private static void AssertKeys(string[] expected, Panel panel)
    {
        Assert.Equal(expected, panel.Layers.Select(layer => layer.Key));
    }

    private static void AssertMessage(string expected, string parameter, Func<object> call)
    {
        var error = Assert.Throws<ArgumentException>(parameter, call);
        Assert.StartsWith(expected, error.Message, StringComparison.Ordinal);
    }
}
