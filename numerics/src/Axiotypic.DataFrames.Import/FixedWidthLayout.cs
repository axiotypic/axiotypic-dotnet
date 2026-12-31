// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

/// <summary>The position of each field in a file whose records all have the same length.</summary>
/// <remarks>
/// <para>Positions count from 1, as in the documents that describe such files. They count bytes, so a letter outside ASCII
/// takes more than one. Leave out the fields that you do not need. The frame has the columns in the order in which you add
/// them.</para>
/// <para>Each method returns a new layout and leaves this one as it was. Threads can share a layout.</para>
/// </remarks>
public sealed class FixedWidthLayout
{
    private FixedWidthLayout(int recordLength, bool hasLineEndings, ImmutableArray<FixedWidthField> fields)
    {
        RecordLength = recordLength;
        HasLineEndings = hasLineEndings;
        Fields = fields;
    }

    /// <summary>Gets the length of each record in bytes, without its line ending.</summary>
    public int RecordLength { get; }

    /// <summary>Gets whether each record is a line. Otherwise each record starts straight after the one before.</summary>
    public bool HasLineEndings { get; }

    internal ImmutableArray<FixedWidthField> Fields { get; }

    /// <summary>Starts a layout without fields.</summary>
    /// <param name="recordLength">The length of each record in bytes, without its line ending. It includes any part that no
    /// field covers.</param>
    /// <param name="hasLineEndings">Whether each record is a line, which ends in LF or CRLF. The last line need not.</param>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive, or no array can hold a record.</exception>
    public static FixedWidthLayout Create(int recordLength, bool hasLineEndings = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recordLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(recordLength, Array.MaxLength - FixedWidthRecords.LineEndingLength);
        return new(recordLength, hasLineEndings, []);
    }

    /// <summary>Adds a field that shares no position with another.</summary>
    /// <remarks>Spaces at either end of a field are padding. The reader removes them before it reads the value or compares it
    /// with the missing texts. An empty text here means a field of spaces alone.</remarks>
    /// <param name="column">The name and type of the column. To convert the value or give it categories, pass an
    /// <see cref="ImportField{TSource, T}"/>.</param>
    /// <param name="start">The position of the first byte, from 1.</param>
    /// <param name="width">The number of bytes.</param>
    /// <param name="missing">The texts that mean that there is no value, such as "99".</param>
    /// <exception cref="ArgumentNullException">The column or a missing text is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The start or the width is not positive.</exception>
    /// <exception cref="ArgumentException">The field does not fit in the record or shares a position with another, its name is
    /// taken, a missing text is wider than the field, or the column has its own source name or ordinal.</exception>
    public FixedWidthLayout Field(ColumnRef column, int start, int width, params string[] missing) =>
        Add(column, start, width, missing, mayOverlap: false);

    /// <summary>Adds a field that may share positions with others, such as a year within a date.</summary>
    /// <inheritdoc cref="Field(ColumnRef, int, int, string[])"/>
    public FixedWidthLayout OverlappingField(ColumnRef column, int start, int width, params string[] missing) =>
        Add(column, start, width, missing, mayOverlap: true);

    private FixedWidthLayout Add(ColumnRef column, int start, int width, string[] missing, bool mayOverlap)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(missing);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(start);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        string name = MessageText.Describe(column.Name);
        if (width > RecordLength - (long)start + 1)
        {
            throw new ArgumentException(
                $"Field '{name}' covers positions {start} to {start + (long)width - 1}, and a record has {RecordLength}.", nameof(width));
        }

        var source = FieldTypes.Resolve(column);
        if (source.SourceName is not null || source.Ordinal is not null)
        {
            throw new ArgumentException(
                $"Field '{name}' has a source name or ordinal of its own. A layout gives each field its position.", nameof(column));
        }

        foreach (string text in missing)
        {
            ArgumentNullException.ThrowIfNull(text, nameof(missing));
            if (Encoding.UTF8.GetByteCount(text.AsSpan().Trim(' ')) > width)
            {
                throw new ArgumentException(
                    $"The missing text '{MessageText.Describe(text)}' does not fit in the {width} positions of field '{name}'.",
                    nameof(missing));
            }
        }

        var field = new FixedWidthField(column, start, width, [.. missing.Select(static text => text.Trim(' '))], mayOverlap);
        foreach (var other in Fields)
        {
            if (string.Equals(other.Column.Name, column.Name, StringComparison.Ordinal))
            {
                throw new ArgumentException($"The layout already has a field '{name}'.", nameof(column));
            }

            if (field.Overlaps(other) && !mayOverlap && !other.MayOverlap)
            {
                throw new ArgumentException(
                    $"Field '{name}' covers positions {start} to {field.End} and overlaps field "
                    + $"'{MessageText.Describe(other.Column.Name)}' at positions {other.Start} to {other.End}. "
                    + $"If both are right, add one of them with {nameof(OverlappingField)}.", nameof(start));
            }
        }

        return new(RecordLength, HasLineEndings, Fields.Add(field));
    }
}
