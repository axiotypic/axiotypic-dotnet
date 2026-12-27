// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>A copy of the rows of one study, with the units of its measurements.</summary>
/// <remarks>
/// A later change to the frame does not affect the copy. The copy keeps every named column, including one that a plan does
/// not read. It does not check the values. <see cref="AnalysisPlan.Check"/> does that.
/// </remarks>
public sealed class StudyData
{
    private readonly ImmutableDictionary<string, string> _units;

    private StudyData(string studyId, string revision, ImmutableArray<Input> inputs, ImmutableDictionary<string, string> units)
    {
        StudyId = studyId;
        Revision = revision;
        Inputs = inputs;
        _units = units;
    }

    /// <summary>Gets the name of the study.</summary>
    public string StudyId { get; }
    /// <summary>Gets the name of this version of the data.</summary>
    public string Revision { get; }
    /// <summary>Gets the number of rows.</summary>
    public int RowCount => Inputs[0].Length;

    // Two columns can have the same name. The check reports that if the plan reads them.
    internal ImmutableArray<Input> Inputs { get; }

    /// <summary>Copies the named columns of a frame.</summary>
    /// <exception cref="ArgumentException">
    /// A name is blank, the frame has no named columns or no rows, or the columns have different lengths.
    /// </exception>
    public static StudyData FromFrame(string studyId, string revision, IReadOnlyDataFrame frame)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(studyId);
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        ArgumentNullException.ThrowIfNull(frame);
        var inputs = ImmutableArray.CreateBuilder<Input>();
        for (var i = 0; i < frame.Count; i++)
        {
            var series = frame[i];
            if (!string.IsNullOrWhiteSpace(series.Name))
            {
                inputs.Add(new Input(series.Name, series.ItemType, series.IsCategorical, series.Length,
                    StudyColumn.Copy(series.Name, series)));
            }
        }

        return inputs.Count == 0 || inputs[0].Length == 0 || inputs.Any(input => input.Length != inputs[0].Length)
            ? throw new ArgumentException("Supply named columns that have the same number of rows, and at least one row.", nameof(frame))
            : new StudyData(studyId, revision, inputs.DrainToImmutable(), ImmutableDictionary.Create<string, string>(StringComparer.Ordinal));
    }

    /// <summary>Returns a copy that states the unit of a column.</summary>
    /// <remarks>
    /// The unit says what you know about the measurements. It does not convert them. It must have exactly the same
    /// characters as the unit in the plan, so "year" and "years" are different.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A name is blank, the study has no such column, or the column already has a unit.
    /// </exception>
    public StudyData WithUnit(string column, string unit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        if (!Inputs.Any(input => input.Name == column))
        {
            throw new ArgumentException($"The study has no column '{column}'.", nameof(column));
        }

        return _units.ContainsKey(column)
            ? throw new ArgumentException($"The column '{column}' already has a unit.", nameof(column))
            : new StudyData(StudyId, Revision, Inputs, _units.Add(column, unit));
    }

    internal string? UnitOf(string column) => _units.GetValueOrDefault(column);

    /// <summary>A copied column, or only its name and type if a plan cannot read that type.</summary>
    internal sealed record Input(string Name, Type ItemType, bool IsCategorical, int Length, StudyColumn? Values);
}
