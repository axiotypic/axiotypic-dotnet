// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Receives the sides of a closed outline in path coordinates.</summary>
internal interface IOutline
{
    void Add(PointD a, PointD b);
}
