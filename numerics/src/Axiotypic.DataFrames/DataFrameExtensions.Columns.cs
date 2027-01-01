// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>Finds a unique name by ordinal comparison, then checks its type. Returns the original series.</summary>
    /// <exception cref="ArgumentNullException">The frame or name is null.</exception>
    /// <exception cref="ArgumentException">The name is blank, missing or ambiguous, the type is wrong or unsupported, or the frame has unequal lengths.</exception>
    public static IReadOnlySeries<T> Column<T>(this IReadOnlyDataFrame frame, string name) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Series.ThrowIfNotSupported<T>();

        if (frame is ReadOnlyDataFrame { FixedNames: { } names } readOnly)
        {
            if (!names.TryFind(name, out var found))
            {
                throw MissingColumn();
            }

            return found.Second is int second
                ? throw AmbiguousColumn(found.First, second)
                : RequireColumn<T>(readOnly[found.First], found.First, nameof(frame));
        }

        // Names can change between calls. A later match is ambiguous even if only one has the requested type.
        IReadOnlySeries? match = null;
        var first = -1;
        int? length = null;
        var count = FrameColumnIndex.GetColumnCount(frame);
        var validate = NeedsColumnValidation(frame);
        for (var i = 0; i < count; i++)
        {
            var series = validate ? FrameColumnIndex.Read(frame, i, ref length) : frame[i];
            if (!string.Equals(series.Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            if (match is not null)
            {
                throw AmbiguousColumn(first, i);
            }

            match = series;
            first = i;
        }

        return match is null ? throw MissingColumn() : RequireColumn<T>(match, first, nameof(frame));

        ArgumentException MissingColumn() =>
            new(new FrameIssue(FrameIssueCode.Missing, name, typeof(T)).ToString(), nameof(frame));

        ArgumentException AmbiguousColumn(int a, int b) =>
            new(new FrameIssue(FrameIssueCode.Ambiguous, name, typeof(T), a, b).ToString(), nameof(frame));
    }

    /// <summary>Finds a unique column with the required name and type. Shares the series and its storage.</summary>
    /// <exception cref="ArgumentNullException">The frame or reference is null.</exception>
    /// <exception cref="ArgumentException">The column is missing, ambiguous or mistyped, or the frame has unequal lengths.</exception>
    public static IReadOnlySeries<T> Column<T>(this IReadOnlyDataFrame frame, ColumnRef<T> reference) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(reference);
        return frame.Column<T>(reference.Name);
    }

    /// <summary>Returns the original series at a zero-based position, even when the name is absent or repeated.</summary>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame has no column at this position.</exception>
    /// <exception cref="ArgumentException">The type is wrong or unsupported, or the frame has unequal lengths.</exception>
    public static IReadOnlySeries<T> Column<T>(this IReadOnlyDataFrame frame, int index) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var count = FrameColumnIndex.GetColumnCount(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        Series.ThrowIfNotSupported<T>();
        if (!NeedsColumnValidation(frame))
        {
            return RequireColumn<T>(frame[index], index, nameof(frame));
        }

        int? length = null;
        var selected = FrameColumnIndex.Read(frame, 0, ref length);
        for (var i = 1; i < count; i++)
        {
            var series = FrameColumnIndex.Read(frame, i, ref length);
            if (i == index)
            {
                selected = series;
            }
        }

        return RequireColumn<T>(selected, index, nameof(frame));
    }

    /// <summary>Lists column metadata in frame order without reading cells. Category sets remain shared.</summary>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentException">The frame has an invalid column count, unequal lengths or an unsupported column type.</exception>
    public static IReadOnlyList<ColumnDescription> DescribeColumns(this IReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var columns = new ColumnDescription[FrameColumnIndex.GetColumnCount(frame)];
        int? length = null;
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = new(i, FrameColumnIndex.Read(frame, i, ref length));
        }

        // Array.AsReadOnly would expose the array through ICollection.SyncRoot.
        return ImmutableCollectionsMarshal.AsImmutableArray(columns);
    }

    /// <summary>Reports every missing, ambiguous or mistyped requirement without reading cells.</summary>
    /// <param name="frame">The frame to inspect.</param>
    /// <param name="schema">The names and types to require, in any column order.</param>
    /// <param name="exact">Also report every column outside the schema, including unnamed columns.</param>
    /// <exception cref="ArgumentNullException">The frame or schema is null.</exception>
    /// <exception cref="ArgumentException">The frame has an invalid column count, unequal lengths or an unsupported column type.</exception>
    public static FrameCheck Check(this IReadOnlyDataFrame frame, FrameSchema schema, bool exact = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(schema);
        var issues = new List<FrameIssue>();
        Match(new FrameColumnIndex(frame), schema, exact, issues.Add);
        return new(issues);
    }

    /// <summary>Resolves all required columns in one pass over the frame. The result shares the selected series.</summary>
    /// <remarks>Column order does not matter. Set <paramref name="exact"/> to reject extra columns. Bind again after replacing a series.</remarks>
    /// <exception cref="ArgumentNullException">The frame or schema is null.</exception>
    /// <exception cref="ArgumentException">The frame is malformed or does not satisfy the schema. Use <see cref="Check"/> for all mismatches.</exception>
    public static FrameBinding Bind(this IReadOnlyDataFrame frame, FrameSchema schema, bool exact = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(schema);
        var index = new FrameColumnIndex(frame);
        var columns = new IReadOnlySeries[schema.Fields.Count];
        Match(index, schema, exact, static issue => throw new ArgumentException(issue.ToString(), nameof(frame)), columns);
        return new(schema, columns, index.RowCount);
    }

    // When the frame owns its column list it enforces equal lengths. A direct lookup then needs to
    // check only the selected type. A shared list or third-party frame can change outside that contract.
    private static bool NeedsColumnValidation(IReadOnlyDataFrame frame) =>
        frame is not (ReadOnlyDataFrame or DataFrame { SharesColumnList: false });

    internal static IReadOnlySeries<T> RequireColumn<T>(IReadOnlySeries series, int index, string parameter)
        where T : IEquatable<T>
    {
        return series.ItemType == typeof(T) && series is IReadOnlySeries<T> typed
            ? typed
            : throw new ArgumentException(
                new FrameIssue(FrameIssueCode.WrongType, series.Name, typeof(T), index, actualType: series.ItemType).ToString(),
                parameter);
    }

    // Check collects every issue. Bind stops at the first issue and keeps each match in schema order.
    private static void Match(FrameColumnIndex index, FrameSchema schema, bool exact, Action<FrameIssue> report,
        IReadOnlySeries[]? columns = null)
    {
        for (var i = 0; i < schema.Fields.Count; i++)
        {
            if (index.Find(schema.Fields[i], out var position) is { } issue)
            {
                report(issue);
            }
            else if (columns is not null)
            {
                columns[i] = index[position].Series;
            }
        }

        if (exact)
        {
            for (var i = 0; i < index.Count; i++)
            {
                var (name, series) = index[i];
                if (name is null || !schema.TryGetPosition(name, out _))
                {
                    report(new(FrameIssueCode.Unexpected, name, null, i, actualType: series.ItemType));
                }
            }
        }
    }
}
