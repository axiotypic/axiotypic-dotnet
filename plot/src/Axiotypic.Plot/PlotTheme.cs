// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The background and ink of a figure. Both choices use the same geometry.</summary>
/// <remarks><see cref="Figure.WithBackground"/> can replace the background and keep the ink.</remarks>
public enum PlotTheme
{
    /// <summary>Dark ink on a white page.</summary>
    Light,

    /// <summary>Light ink on a dark page.</summary>
    Dark,
}
