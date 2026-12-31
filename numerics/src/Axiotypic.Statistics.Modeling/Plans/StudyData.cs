// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A copy of the rows of one study, with the units of its measurements. It never changes.</summary>
/// <remarks>
/// The copy keeps the values and leaves out category sets and value labels. The levels in a plan decide which keys are
/// valid, so that two studies cannot apply different rules. A unit is what you say about a column. This type cannot check
/// it, and it never guesses one from a name.
/// </remarks>
public sealed class StudyData
{
    private readonly ILookup<string, StudyColumn> _columns;
    private readonly ImmutableSortedDictionary<string, string> _units;

    private StudyData(string studyId, string revision, int rowCount, ILookup<string, StudyColumn> columns,
        ImmutableSortedDictionary<string, string> units)
    {
        StudyId = studyId;
        Revision = revision;
        RowCount = rowCount;
        _columns = columns;
        _units = units;
    }

    /// <summary>Gets the name of the study.</summary>
    public string StudyId { get; }

    /// <summary>Gets the name of this version of the data.</summary>
    public string Revision { get; }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount { get; }

    /// <summary>Gets the units by column, in ordinal order of the columns.</summary>
    public IReadOnlyDictionary<string, string> Units => _units;

    /// <summary>Copies the named columns of a frame. A later change to the frame has no effect on the copy.</summary>
    /// <param name="studyId">The name of the study.</param>
    /// <param name="revision">The name of this version of the data, such as <c>v1</c> or a date.</param>
    /// <param name="frame">The rows. A plan can use a column of text, numbers or Boolean values. It ignores other columns.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, the frame has no rows, or its columns have
    /// different lengths.</exception>
    public static StudyData FromFrame(string studyId, string revision, IReadOnlyDataFrame frame)
    {
        PlanText.Require(studyId, nameof(studyId));
        PlanText.Require(revision, nameof(revision));
        ArgumentNullException.ThrowIfNull(frame);
        var count = FrameColumnIndex.GetColumnCount(frame);
        var rows = count == 0 ? 0 : frame[0].Length;
        if (rows <= 0)
        {
            throw new ArgumentException("The frame has no rows.", nameof(frame));
        }

        var columns = new List<StudyColumn>(count);
        for (var i = 0; i < count; i++)
        {
            var series = frame[i];
            if (series.Length != rows)
            {
                throw new ArgumentException("The columns have different lengths.", nameof(frame));
            }

            if (series.Name is { } name)
            {
                var copy = SavedNumberType.TryCopy(series) ?? SavedKeyType.TryCopy(series);
                if (copy is not null && copy.Length != rows)
                {
                    throw new ArgumentException($"Column {i} reports {rows} rows but supplies {copy.Length}.", nameof(frame));
                }

                columns.Add(new StudyColumn(name, series.ItemType.Name, series.IsCategorical, copy));
            }
        }

        return new StudyData(studyId, revision, rows, columns.ToLookup(column => column.Name, StringComparer.Ordinal),
            ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal));
    }

    /// <summary>Copies the data with the unit of one column.</summary>
    /// <param name="column">The name of a column in the frame, with no unit yet.</param>
    /// <param name="unit">The unit, such as <c>year</c>. A plan compares it exactly. Use <c>1</c> for a number with no unit.</param>
    /// <exception cref="ArgumentException">The frame has no such column, the column has a unit already, or the unit is blank or
    /// is not valid text.</exception>
    public StudyData WithUnit(string column, string unit)
    {
        ArgumentNullException.ThrowIfNull(column);
        PlanText.Require(unit, nameof(unit));
        if (!_columns.Contains(column))
        {
            throw new ArgumentException($"The study has no column {PlanText.Show(column)}.", nameof(column));
        }

        return _units.ContainsKey(column)
            ? throw new ArgumentException($"The column {PlanText.Show(column)} has a unit already.", nameof(column))
            : new StudyData(StudyId, Revision, RowCount, _columns, _units.Add(column, unit));
    }

    /// <summary>Finds the columns with a name. More than one is ambiguous.</summary>
    internal IEnumerable<StudyColumn> Find(string name) => _columns[name];
}

/// <summary>One column of a study.</summary>
/// <param name="Name">The name of the column.</param>
/// <param name="TypeName">The element type for a message.</param>
/// <param name="WasCategorical">Whether the original had a category set, so that its numbers can be codes.</param>
/// <param name="Values">The copied values, or null for a type that no plan can use.</param>
internal sealed record StudyColumn(string Name, string TypeName, bool WasCategorical, ReadOnlySeries? Values);
