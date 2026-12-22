// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Named colors with their CSS values.</summary>
/// <remarks>
/// These are the sixteen basic colors of CSS, with <see cref="SteelBlue"/> and <see cref="Transparent"/>. Some CSS
/// values surprise people. <see cref="Green"/> is dark, and <see cref="Lime"/> is the brightest green.
/// </remarks>
public static class Colors
{
    /// <summary>Gets <c>#00FFFF</c>.</summary>
    public static Rgba32 Aqua => new(0, 255, 255, 255);

    /// <summary>Gets <c>#000000</c>.</summary>
    public static Rgba32 Black => new(0, 0, 0, 255);

    /// <summary>Gets <c>#0000FF</c>.</summary>
    public static Rgba32 Blue => new(0, 0, 255, 255);

    /// <summary>Gets <c>#FF00FF</c>.</summary>
    public static Rgba32 Fuchsia => new(255, 0, 255, 255);

    /// <summary>Gets <c>#808080</c>.</summary>
    public static Rgba32 Gray => new(128, 128, 128, 255);

    /// <summary>Gets <c>#008000</c>.</summary>
    public static Rgba32 Green => new(0, 128, 0, 255);

    /// <summary>Gets <c>#00FF00</c>.</summary>
    public static Rgba32 Lime => new(0, 255, 0, 255);

    /// <summary>Gets <c>#800000</c>.</summary>
    public static Rgba32 Maroon => new(128, 0, 0, 255);

    /// <summary>Gets <c>#000080</c>.</summary>
    public static Rgba32 Navy => new(0, 0, 128, 255);

    /// <summary>Gets <c>#808000</c>.</summary>
    public static Rgba32 Olive => new(128, 128, 0, 255);

    /// <summary>Gets <c>#800080</c>.</summary>
    public static Rgba32 Purple => new(128, 0, 128, 255);

    /// <summary>Gets <c>#FF0000</c>.</summary>
    public static Rgba32 Red => new(255, 0, 0, 255);

    /// <summary>Gets <c>#C0C0C0</c>.</summary>
    public static Rgba32 Silver => new(192, 192, 192, 255);

    /// <summary>Gets <c>#4682B4</c>.</summary>
    public static Rgba32 SteelBlue => new(70, 130, 180, 255);

    /// <summary>Gets <c>#008080</c>.</summary>
    public static Rgba32 Teal => new(0, 128, 128, 255);

    /// <summary>Gets a color that paints nothing. Fill a symbol with it to draw only the outline.</summary>
    public static Rgba32 Transparent => default;

    /// <summary>Gets <c>#FFFFFF</c>.</summary>
    public static Rgba32 White => new(255, 255, 255, 255);

    /// <summary>Gets <c>#FFFF00</c>.</summary>
    public static Rgba32 Yellow => new(255, 255, 0, 255);
}
