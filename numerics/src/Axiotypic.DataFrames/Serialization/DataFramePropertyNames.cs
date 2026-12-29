// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Serialization;

internal static class DataFramePropertyNames
{
    public const string Categories = "cat";
    public const string Columns = "col";
    public const string DataType = "d";
    public const string Labels = "lbl";
    public const string Length = "l";
    public const string Frames = "frames";
    public const string Name = "name";
    public const string Ordered = "ord";
    public const string Values = "v";
    public const string Data = "vec";

    /// <summary>Gets every name above.</summary>
    public static ReadOnlySpan<string> All =>
        new[] { Categories, Columns, DataType, Labels, Length, Frames, Name, Ordered, Values, Data };
}
