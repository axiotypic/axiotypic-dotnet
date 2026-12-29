// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Drawing;
using Axiotypic.Processes;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

internal static class Comparison
{
    private const double Em = 14;
    private static readonly TextStyle s_style = new(DejaVuSans.Regular, Em);

    internal static async Task RunAsync(string[] arguments)
    {
        var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
        Random? order = arguments.Length > 0 ? new(int.Parse(arguments[0], CultureInfo.InvariantCulture)) : null;
        string script = Path.Combine(directory, "Examples.R");
        string examples = await CaptureAsync("Rscript", [script], input: null).ConfigureAwait(false);
        Write("Graph", "Variables", "Arrows", "Page", "Crossings", "dot");
        int ours = 0;
        int theirs = 0;
        foreach (var (title, graph) in Read(examples, order))
        {
            var diagram = CausalPlot.Diagram(graph);
            var page = SmallestPage(diagram);
            var view = diagram.Layout(page, s_style);
            int found = Count([.. view.Arrows.Select(arrow => (arrow.From.Id, arrow.To.Id, arrow.Points.ToArray()))]);
            string drawing = await CaptureAsync("dot", ["-Tplain"], Describe(view)).ConfigureAwait(false);
            int other = Count(ReadRoutes(drawing));
            Write(title, view.Nodes.Length, view.Arrows.Length, $"{page.Width:0} x {page.Height:0}", found, other);
            ours += found;
            theirs += other;
        }

        Write("Total", "", "", "", ours, theirs);

        static void Write(params object[] cells) =>
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0,-32}{1,10}{2,8}{3,12}{4,11}{5,6}", cells));
    }

    private static IEnumerable<(string Title, Dag Graph)> Read(string text, Random? order)
    {
        foreach (var record in text.Split("graph\t", StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = record.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')).ToArray();
#pragma warning disable CA5394 // The order must be repeatable, not secure.
            order?.Shuffle(lines.AsSpan(1));
#pragma warning restore CA5394
            var builder = new DagBuilder();
            var variables = lines.Where(line => line[0] == "variable")
                .ToDictionary(line => line[1], line => builder.Observed(line[1]));
            foreach (var arrow in lines.Where(line => line[0] == "arrow"))
            {
                builder.Arrow(variables[arrow[1]], variables[arrow[2]]);
            }

            yield return (lines[0][0], builder.Build());
        }
    }

    // Finds the smallest whole height for a wide page, then the smallest whole width at that height.
    private static SizeD SmallestPage(DagDiagram diagram)
    {
        const int Large = 20_000;
        int height = Smallest(size => new(Large, size));
        return new(Smallest(size => new(size, height)), height);

        int Smallest(Func<int, SizeD> page)
        {
            int low = 0, high = Large;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                try
                {
                    diagram.Layout(page(middle), s_style);
                    high = middle;
                }
                catch (InvalidOperationException)
                {
                    low = middle;
                }
            }

            return high;
        }
    }

    // Gives dot the same outlines and gaps. It chooses its own layers, orders and curves.
    private static string Describe(DiagramLayout view)
    {
        var text = new StringBuilder("digraph { node [shape=box, fixedsize=true, label=\"\"];\n");
        text.AppendLine(CultureInfo.InvariantCulture, $"nodesep={Em / 72}; ranksep={1.6 * Em / 72};");
        var names = new Dictionary<DagVariable, string>();
        foreach (var node in view.Nodes)
        {
            names.Add(node.Variable, $"n{names.Count}");
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{names[node.Variable]} [width={node.Bounds.Width / 72}, height={node.Bounds.Height / 72}];");
        }

        foreach (var arrow in view.Arrows)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{names[arrow.From]} -> {names[arrow.To]};");
        }

        return text.Append('}').ToString();
    }

    private static List<(string From, string To, PointD[] Points)> ReadRoutes(string drawing)
    {
        List<(string, string, PointD[])> arrows = [];
        foreach (var line in drawing.Split('\n').Where(line => line.StartsWith("edge ", StringComparison.Ordinal)))
        {
            // edge <from> <to> <n> <x1> <y1> ... The points control Bézier curves that join end to end.
            var words = line.Split(' ');
            int count = int.Parse(words[3], CultureInfo.InvariantCulture);
            var control = Enumerable.Range(0, count).Select(i => new PointD(
                double.Parse(words[4 + 2 * i], CultureInfo.InvariantCulture) * 72,
                -double.Parse(words[5 + 2 * i], CultureInfo.InvariantCulture) * 72)).ToArray();
            List<PointD> points = [control[0]];
            for (int i = 0; i + 3 < count; i += 3)
            {
                for (int step = 1; step <= 16; step++)
                {
                    double t = step / 16d;
                    double s = 1 - t;
                    double[] weights = [s * s * s, 3 * s * s * t, 3 * s * t * t, t * t * t];
                    var curve = control.AsSpan(i, 4).ToArray().Zip(weights).ToArray();
                    points.Add(new(curve.Sum(part => part.First.X * part.Second), curve.Sum(part => part.First.Y * part.Second)));
                }
            }

            arrows.Add((words[1], words[2], [.. points]));
        }

        return arrows;
    }

    // Counts the points where two routes meet, apart from an end that they share.
    private static int Count(List<(string From, string To, PointD[] Points)> arrows)
    {
        int count = 0;
        for (int i = 0; i < arrows.Count; i++)
        {
            for (int j = i + 1; j < arrows.Count; j++)
            {
                var (first, second) = (arrows[i], arrows[j]);
                for (int k = 1; k < first.Points.Length; k++)
                {
                    for (int l = 1; l < second.Points.Length; l++)
                    {
                        if (Meet(first.Points[k - 1], first.Points[k], second.Points[l - 1], second.Points[l]) is { } point
                            && !(first.From == second.From && Near(point, first.Points[0]))
                            && !(first.To == second.To && Near(point, first.Points[^1])))
                        {
                            count++;
                        }
                    }
                }
            }
        }

        return count;

        static bool Near(PointD a, PointD b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1;
    }

    private static PointD? Meet(PointD a, PointD b, PointD c, PointD d)
    {
        double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
        double cross = rx * sy - ry * sx;
        double t = ((c.X - a.X) * sy - (c.Y - a.Y) * sx) / cross;
        double u = ((c.X - a.X) * ry - (c.Y - a.Y) * rx) / cross;
        // Parallel segments give an infinite or undefined position, so they fail this check.
        return t is >= 0 and < 1 && u is >= 0 and < 1 ? new(a.X + t * rx, a.Y + t * ry) : null;
    }

    private static async Task<string> CaptureAsync(string program, string[] arguments, string? input)
    {
        var command = new ProcessCommand(program, arguments) { Input = input, Timeout = TimeSpan.FromMinutes(1) };
        var result = await new ProcessRunner().RunAsync(command).ConfigureAwait(false);
        result.EnsureSuccess();
        return result.StandardOutput;
    }
}
