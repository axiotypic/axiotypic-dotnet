// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Forms;

/// <summary>Creates fields that change one part of the inputs, with what is wrong with each of them.</summary>
/// <typeparam name="TPart">The type of the part.</typeparam>
public sealed class FieldFactory<TPart>
{
    private readonly IReadOnlyDictionary<string, string> _problems;
    private readonly Func<StudyInputs, Func<TPart, TPart>, StudyInputs> _update;

    internal FieldFactory(
        IReadOnlyDictionary<string, string> problems, Func<StudyInputs, Func<TPart, TPart>, StudyInputs> update) =>
        (_problems, _update) = (problems, update);

    /// <summary>Creates a factory for a smaller part. The part then does not have to know which inputs it is in.</summary>
    /// <typeparam name="TInner">The type of the smaller part.</typeparam>
    /// <param name="get">Gets the smaller part.</param>
    /// <param name="set">Replaces the smaller part.</param>
    public FieldFactory<TInner> ForPart<TInner>(Func<TPart, TInner> get, Func<TPart, TInner, TPart> set) =>
        new(_problems, (latest, change) => _update(latest, part => set(part, change(get(part)))));

    /// <summary>A number.</summary>
    /// <param name="id">The name that a problem with this field has.</param>
    /// <param name="label">What to enter.</param>
    /// <param name="value">The number.</param>
    /// <param name="change">Puts another number into the part.</param>
    public NumberField Number(string id, string label, double value, Func<TPart, double, TPart> change) =>
        new(id, label, value, Lift(change)) { Problem = Find(id) };

    /// <summary>A list of numbers.</summary>
    /// <param name="id">The name that a problem with this field has.</param>
    /// <param name="label">What to enter.</param>
    /// <param name="text">The text.</param>
    /// <param name="change">Puts another text into the part.</param>
    public ListField List(string id, string label, string text, Func<TPart, string, TPart> change) =>
        new(id, label, text, Lift(change)) { Problem = Find(id) };

    /// <summary>A switch.</summary>
    /// <param name="id">The name that a problem with this field has.</param>
    /// <param name="label">What is so if the switch is on.</param>
    /// <param name="isOn">Whether it is on.</param>
    /// <param name="change">Sets it in the part.</param>
    public SwitchField Switch(string id, string label, bool isOn, Func<TPart, bool, TPart> change) =>
        new(id, label, isOn, Lift(change)) { Problem = Find(id) };

    /// <summary>A choice.</summary>
    /// <param name="id">The name that a problem with this field has.</param>
    /// <param name="label">What the options are about.</param>
    /// <param name="options">The names of the options.</param>
    /// <param name="selected">The index of the chosen option.</param>
    /// <param name="change">Puts another index into the part.</param>
    public ChoiceField Choice(
        string id, string label, ImmutableArray<string> options, int selected, Func<TPart, int, TPart> change) =>
        new(id, label, options, selected, Lift(change)) { Problem = Find(id) };

    /// <summary>A small table.</summary>
    /// <param name="id">The name that a problem with this field has.</param>
    /// <param name="label">What the table is about.</param>
    /// <param name="columns">The names of the columns with numbers.</param>
    /// <param name="rows">The name of each row and a number for each column.</param>
    /// <param name="change">Puts another number into a row and a column of the part.</param>
    public TableField Table(string id, string label, ImmutableArray<string> columns,
        ImmutableArray<(string Name, ImmutableArray<double> Values)> rows, Func<TPart, int, int, double, TPart> change) =>
        new(id, label, columns, rows, (latest, row, column, value) => _update(latest, part => change(part, row, column, value)))
        {
            Problem = Find(id),
        };

    private Func<StudyInputs, T, StudyInputs> Lift<T>(Func<TPart, T, TPart> change) =>
        (latest, value) => _update(latest, part => change(part, value));

    private string? Find(string id) => _problems.GetValueOrDefault(id);
}
