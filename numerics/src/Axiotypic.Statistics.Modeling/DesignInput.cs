// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A named predictor and the rule for converting it to design columns.</summary>
/// <remarks>
/// A design input describes what to read from a new frame. Its name and element type identify the
/// series, and its encoding can produce one or more columns. Interactions reuse those columns.
/// </remarks>
public abstract class DesignInput
{
    private protected DesignInput(string name, Type type, int width)
    {
        Name = name;
        ItemType = type;
        ColumnCount = width;
    }

    /// <summary>Gets the ordinal, case-sensitive frame name.</summary>
    public string Name { get; }
    /// <summary>Gets the required element type of the prediction series.</summary>
    public Type ItemType { get; }
    /// <summary>Gets the number of main-effect columns.</summary>
    public int ColumnCount { get; }

    internal abstract TermKind TermKind { get; }
    internal abstract double[] Read(IReadOnlySeries data);
    internal abstract double ReadGroupKey(GroupIndex groups, int row, string parameter);

    /// <summary>Writes every main-effect column for one value. A missing value gives NaN in each.</summary>
    /// <returns>False if a column overflows.</returns>
    internal abstract bool TryEncode(double value, Span<double> columns);
    internal virtual string Label(int column) => Name;
    internal virtual bool UsesIndicators => false;
    internal virtual bool UsesDefaultCoding => false;
    internal virtual bool SameTransform(DesignInput other) => ReferenceEquals(this, other);
    internal abstract void CheckSaved();
    internal abstract void Write(Utf8JsonWriter writer);
}
