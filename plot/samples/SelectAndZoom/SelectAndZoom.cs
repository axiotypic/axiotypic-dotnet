#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot;

// Row 1 has no time, so its point is left out. The other rows keep their numbers.
var readings = Plots.Points([1, double.NaN, 3, 4], [5.5, 6, 7.25, 8])
    .WithX(Axis.Linear().WithTitle("Time (h)")).WithY(Axis.Linear().WithTitle("Reading"));
var counts = Plots.Histogram<double>([0, 1, 1, 2, 4], Bins.Edges<double>([0, 1, 4]), HistogramScale.Count)
    .WithX(Axis.Linear().WithTitle("Errors"));
var prepared = Figure.Grid(1, 2, readings, counts).Prepare();

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var commands = args.Length > 1 ? args.Skip(1) : ReadCommands();

// Each view has its own selection and ranges. Both start from the same prepared figure.
ViewState[] views = [ViewState.Create(prepared), ViewState.Create(prepared)];
var layouts = new PlotLayout[2];
SizeD[] sizes = [new(640, 320), new(640, 320)];
var current = 0;
for (var i = 0; i < views.Length; i++)
{
    Show(i, views[i], sizes[i]);
}

foreach (var command in commands)
{
    var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var numbers = words.Skip(1).Select(word => double.Parse(word, CultureInfo.InvariantCulture)).ToArray();
    var (view, layout, size) = (views[current], layouts[current], sizes[current]);
    Console.WriteLine($"> {command}");
    switch (words.FirstOrDefault(), numbers)
    {
        case ("view", [1 or 2]):
            current = (int)numbers[0] - 1;
            break;
        case ("size", [var width, var height]):
            // The next layout finds the new positions. The view itself does not depend on them.
            Show(current, view, new(width, height));
            break;
        case ("click", [var x, var y]):
            Show(current, view.SelectAt(layout, new(x, y)), size);
            break;
        case ("drag", [var x, var y, var toX, var toY]):
            Show(current, view.Pan(layout, new(x, y), new(toX, toY)), size);
            break;
        case ("wheel", [var x, var y, var factor]):
            Show(current, view.Zoom(layout, new(x, y), factor), size);
            break;
        case ({ } name, []) when Enum.GetNames<ViewAction>().Contains(name):
            Show(current, view.Apply(Enum.Parse<ViewAction>(name)), size);
            break;
        default:
            Console.WriteLine($"Unknown command: {command}");
            break;
    }
}

// Keep the old view if the new one does not fit the page.
void Show(int index, ViewState view, SizeD page)
{
    if (!view.VisibleFigure.TryLayout(page, Figure.CreateDefaultTextStyle(), out var layout, out var diagnostics))
    {
        Console.WriteLine(diagnostics[0].Message);
        return;
    }

    (views[index], layouts[index], sizes[index]) = (view, layout, page);
    var drawing = new PictureBuilder(page);
    drawing.DrawPicture(layout.Picture, Affine2D.Identity);
    if (view.Selection is { } selected && layout.GetBounds(selected) is { } box)
    {
        drawing.DrawRectangle(box, new(Colors.Red, 2));
    }

    // The description gives a screen reader the same facts as the drawing.
    var text = $"{view.Selection?.ToString() ?? "Nothing is selected."} {view.VisibleFigure.Summary}";
    using var output = File.Create(Path.Combine(directory.FullName, $"SelectAndZoom-{index + 1}.svg"));
    SvgWriter.Write(drawing.Build(), output, new() { Title = $"View {index + 1}", Description = text });
    Console.WriteLine($"View {index + 1}, {view.Panel}: {text}");
}

static IEnumerable<string> ReadCommands()
{
    Console.WriteLine($"Type a command, such as {ViewAction.SelectNext}, or an empty line to stop.");
    while (Console.ReadLine() is { Length: > 0 } line)
    {
        yield return line;
    }
}
