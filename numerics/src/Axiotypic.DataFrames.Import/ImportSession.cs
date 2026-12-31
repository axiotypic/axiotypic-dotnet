// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames.Import;

// One session per enumeration. Only Commit advances the column buffers.
internal sealed class ImportSession(ColumnBuffer[] columns, FrameImportOptions options, string defaultSource, bool report)
{
    private readonly List<int>? _indices = report ? [] : null;
    private readonly Dictionary<FrameImportReason, long> _counts = [];
    private readonly List<FrameImportIssue> _issues = [];
    private int _record;
    private int _accepted;
    private long? _startLine;
    private bool _rejected;
    private bool _truncated;

    internal int Count => _accepted;

    internal static void ValidateBatchSize(int batchSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, Array.MaxLength);
    }

    internal void BeginRecord(long? startLine = null)
    {
        if (_record >= options.MaxRows)
        {
            throw new InvalidOperationException($"The input exceeds the limit of {options.MaxRows} records.");
        }

        _rejected = false;
        _startLine = startLine;
    }

    internal void Check(ColumnBuffer? column, FrameImportReason? error, int? inputColumn = null, int? position = null)
    {
        if (error is not { } reason)
        {
            return;
        }

        if (_indices is null)
        {
            throw new FrameImportException(CreateIssue(column, reason, inputColumn, position));
        }

        _rejected = true;
        _counts[reason] = _counts.GetValueOrDefault(reason) + 1;
        if (_issues.Count < options.MaxIssues)
        {
            _issues.Add(CreateIssue(column, reason, inputColumn, position));
        }
        else
        {
            _truncated = true;
        }
    }

    // Stops a report too, because the reader cannot tell where the next record starts.
    [DoesNotReturn]
    internal void Stop(ColumnBuffer? column, FrameImportReason reason, int position, string problem) =>
        throw new FrameImportException(CreateIssue(column, reason, inputColumn: null, position), $"Record {_record} {problem}");

    internal void Commit()
    {
        if (!_rejected)
        {
            foreach (var column in columns)
            {
                column.Append(_accepted, options.MaxRows);
            }

            _indices?.Add(_record);
            _accepted++;
        }

        _record++;
    }

    internal ReadOnlyDataFrame Freeze()
    {
        var result = new ReadOnlySeries[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            result[i] = columns[i].Freeze(_accepted);
        }

        // Only the column positions restart. Limits and diagnostics still count from the start of the input.
        _accepted = 0;
        return ReadOnlyDataFrame.Create(result);
    }

    private FrameImportIssue CreateIssue(ColumnBuffer? column, FrameImportReason reason, int? inputColumn, int? position) =>
        new(options.Source ?? defaultSource, _record, column, reason, _startLine, inputColumn, position);

    internal FrameImportResult Report() => new(Freeze(), _record, _indices!.ToImmutableArray(),
        _counts.ToFrozenDictionary(), _issues.ToImmutableArray(), _truncated);
}
