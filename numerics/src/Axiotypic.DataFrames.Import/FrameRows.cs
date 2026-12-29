// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

/// <summary>Starts a typed mapping from application records to frame columns.</summary>
public static class FrameRows
{
    /// <summary>Starts an empty mapping. Add at least one column before reading.</summary>
    public static FrameMapping<TRow> For<TRow>() => new();
}
