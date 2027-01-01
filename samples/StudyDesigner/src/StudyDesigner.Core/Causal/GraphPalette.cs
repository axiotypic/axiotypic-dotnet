// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace StudyDesigner.Core.Causal;

/// <summary>The colors of the graph in one theme.</summary>
public sealed class GraphPalette
{
    private GraphPalette()
    {
    }

    /// <summary>The colors on a light background.</summary>
    public static GraphPalette Light { get; } = new()
    {
        Canvas = new(249, 249, 249, 255),
        Box = new(255, 255, 255, 255),
        BoxEdge = new(141, 141, 141, 255),
        Text = new(27, 27, 27, 255),
        QuietText = new(96, 96, 96, 255),
        Accent = new(0, 95, 184, 255),
        Problem = new(196, 43, 28, 255),
        Success = new(15, 123, 15, 255),
        Other = new(138, 138, 138, 255),
    };

    /// <summary>The colors on a dark background.</summary>
    public static GraphPalette Dark { get; } = new()
    {
        Canvas = new(35, 35, 35, 255),
        Box = new(50, 50, 50, 255),
        BoxEdge = new(162, 162, 162, 255),
        Text = new(255, 255, 255, 255),
        QuietText = new(200, 200, 200, 255),
        Accent = new(96, 205, 255, 255),
        Problem = new(255, 153, 164, 255),
        Success = new(108, 203, 95, 255),
        Other = new(157, 157, 157, 255),
    };

    /// <summary>The background of the graph.</summary>
    public required Rgba32 Canvas { get; init; }

    /// <summary>The background of a variable.</summary>
    public required Rgba32 Box { get; init; }

    /// <summary>The outline of a variable.</summary>
    public required Rgba32 BoxEdge { get; init; }

    /// <summary>The names and the effects.</summary>
    public required Rgba32 Text { get; init; }

    /// <summary>The roles.</summary>
    public required Rgba32 QuietText { get; init; }

    /// <summary>The effect of the question, and what is selected.</summary>
    public required Rgba32 Accent { get; init; }

    /// <summary>Bias, and a loop.</summary>
    public required Rgba32 Problem { get; init; }

    /// <summary>The mark of a valid choice.</summary>
    public required Rgba32 Success { get; init; }

    /// <summary>The arrows that do not matter for the question.</summary>
    public required Rgba32 Other { get; init; }

    /// <summary>The color of an arrow.</summary>
    /// <param name="kind">What the arrow does for the question.</param>
    public Rgba32 this[ArrowKind kind] => kind switch
    {
        ArrowKind.Effect => Accent,
        ArrowKind.Bias or ArrowKind.Loop => Problem,
        _ => Other,
    };
}
