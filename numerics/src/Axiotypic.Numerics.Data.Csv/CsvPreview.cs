// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Numerics.Data.Csv;

/// <summary>A description of the sampled prefix. It never changes a caller's schema.</summary>
public sealed class CsvPreview
{
    internal CsvPreview(int count, CsvColumnPreview[] columns)
    {
        SampledRecords = count;
        // The caller transfers a fresh array. Array.AsReadOnly would expose it through ICollection.SyncRoot.
        Columns = ImmutableCollectionsMarshal.AsImmutableArray(columns);
    }

    /// <summary>Gets the number of data records inspected, excluding the header.</summary>
    public int SampledRecords { get; }

    /// <summary>Gets the observed columns in input order, including repeated names.</summary>
    public IReadOnlyList<CsvColumnPreview> Columns { get; }
}
