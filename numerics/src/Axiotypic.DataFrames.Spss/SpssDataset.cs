// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss;

/// <summary>A frame, and the parts of the file that a frame cannot hold.</summary>
public sealed class SpssDataset
{
    private readonly Dictionary<string, SpssVariable> _byName;

    /// <summary>Joins a frame with the parts of an SPSS file that a frame cannot hold.</summary>
    /// <param name="frame">The values. Each column becomes a variable, except a column of reasons.</param>
    /// <param name="variables">Descriptions of the columns, in any order. A column without one gets a description with only
    /// its name.</param>
    /// <param name="label">The title of the file.</param>
    /// <param name="weightColumn">The column that weights the rows.</param>
    /// <exception cref="ArgumentException">Two descriptions have the same name, or the frame does not have a column that a
    /// description or the weight names. A column of reasons must have the type <see cref="NaValue{T}"/> of
    /// <see cref="string"/> and no description of its own.</exception>
    public SpssDataset(ReadOnlyDataFrame frame, IEnumerable<SpssVariable>? variables = null, string? label = null,
        string? weightColumn = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in frame)
        {
            if (string.IsNullOrEmpty(column.Name) || !names.Add(column.Name))
            {
                throw new ArgumentException("Each column of the frame needs a name of its own.", nameof(frame));
            }
        }

        var given = new Dictionary<string, SpssVariable>(StringComparer.Ordinal);
        var reasons = new HashSet<string>(StringComparer.Ordinal);
        foreach (var variable in variables ?? [])
        {
            ArgumentNullException.ThrowIfNull(variable, nameof(variables));
            if (!given.TryAdd(variable.Name, variable))
            {
                throw new ArgumentException($"Two descriptions have the name '{MessageText.Describe(variable.Name)}'.", nameof(variables));
            }

            if (!names.Contains(variable.Name))
            {
                throw new ArgumentException($"The frame has no column '{MessageText.Describe(variable.Name)}'.", nameof(variables));
            }

            if (variable.ReasonColumn is { } name && (frame[name] is not ReadOnlySeries<NaValue<string>> || !reasons.Add(name)))
            {
                throw new ArgumentException(
                    $"'{MessageText.Describe(variable.Name)}' needs a column of reasons of its own, with the name '{MessageText.Describe(name)}' "
                    + "and the type NaValue<string>.", nameof(variables));
            }
        }

        if (given.Keys.FirstOrDefault(reasons.Contains) is { } both)
        {
            throw new ArgumentException($"'{MessageText.Describe(both)}' is a column of reasons, so it cannot have a description.", nameof(variables));
        }

        SpssVariable[] all = [.. frame.Select(column => column.Name!).Where(name => !reasons.Contains(name))
            .Select(name => given.GetValueOrDefault(name) ?? new(name))];
        _byName = all.ToDictionary(variable => variable.Name, StringComparer.Ordinal);
        if (weightColumn is not null && !_byName.ContainsKey(weightColumn))
        {
            throw new ArgumentException($"The frame has no column '{MessageText.Describe(weightColumn)}' for the weights.", nameof(weightColumn));
        }

        Frame = frame;
        Label = label;
        WeightColumn = weightColumn;
        Variables = ImmutableCollectionsMarshal.AsImmutableArray(all);
    }

    internal SpssDataset(ReadOnlyDataFrame frame, string? label, string? weightColumn, SpssVariable[] variables)
    {
        Frame = frame;
        Label = label;
        WeightColumn = weightColumn;
        // A read-only array wrapper would expose the variables through ICollection.SyncRoot.
        Variables = ImmutableCollectionsMarshal.AsImmutableArray(variables);
        _byName = variables.ToDictionary(variable => variable.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the values, with one column for each variable, and perhaps a column of reasons for a variable that
    /// declares missing codes. The reader puts it right after the column.</summary>
    public ReadOnlyDataFrame Frame { get; }

    /// <summary>Gets the title of the file, or null if it has none. SPSS calls this the file label.</summary>
    public string? Label { get; }

    /// <summary>Gets the name of the column that weights the rows, or null if the file names none. The reader does not apply
    /// the weights.</summary>
    public string? WeightColumn { get; }

    /// <summary>Gets the variables in the order of the columns. A column of reasons is not a variable, so find a column by its name and
    /// not by its position here.</summary>
    public IReadOnlyList<SpssVariable> Variables { get; }

    /// <summary>Puts another frame in place of this one, such as one with fewer rows or more columns. Each column that is
    /// still there keeps its description. A new column gets a description with only its name.</summary>
    /// <remarks>If the frame no longer has a column of reasons, its variable loses them, and the writer cannot tell why an
    /// answer is missing. If the frame no longer has the column of weights, <see cref="WeightColumn"/> is null.</remarks>
    public SpssDataset WithFrame(ReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var kept = Variables
            .Where(variable => frame[variable.Name] is not null)
            .Select(variable => variable.ReasonColumn is { } reasons && frame[reasons] is null
                ? new SpssVariable(variable) { ReasonColumn = null }
                : variable);
        return new(frame, kept, Label, WeightColumn is { } weight && frame[weight] is not null ? weight : null);
    }

    /// <summary>Gets the variable with this exact, case-sensitive name.</summary>
    /// <exception cref="ArgumentException">There is no such variable.</exception>
    public SpssVariable Variable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out var variable)
            ? variable
            : throw new ArgumentException($"The file has no variable '{MessageText.Describe(name)}'.", nameof(name));
    }

    /// <summary>Gets the variable with the name of this column. The type of the column does not matter.</summary>
    /// <exception cref="ArgumentException">There is no such variable.</exception>
    public SpssVariable Variable(ColumnRef column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return _byName.TryGetValue(column.Name, out var variable)
            ? variable
            : throw new ArgumentException($"The file has no variable '{MessageText.Describe(column.Name)}'.", nameof(column));
    }
}
