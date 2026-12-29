// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A named column of known contributions to the predictor.</summary>
public sealed class OffsetColumn
{
    internal OffsetColumn(string name, Func<IReadOnlyDataFrame, Offset> read) => (Name, Read) = (name, read);
    internal string Name { get; }
    internal Func<IReadOnlyDataFrame, Offset> Read { get; }
}
