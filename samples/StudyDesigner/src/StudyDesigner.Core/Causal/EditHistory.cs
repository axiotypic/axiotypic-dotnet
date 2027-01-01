// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>A value with the values before it and after it, for Undo and Redo. A history never changes. Each call returns one.</summary>
/// <typeparam name="T">The value.</typeparam>
public sealed class EditHistory<T>
{
    private readonly ImmutableStack<T> _before;
    private readonly ImmutableStack<T> _after;
    private readonly string? _open;

    /// <summary>Starts a history.</summary>
    /// <param name="value">The first value.</param>
    public EditHistory(T value) : this(value, [], [], null)
    {
    }

    private EditHistory(T value, ImmutableStack<T> before, ImmutableStack<T> after, string? open) =>
        (Value, _before, _after, _open) = (value, before, after, open);

    /// <summary>The value now.</summary>
    public T Value { get; }

    /// <summary>Whether there is an edit to undo.</summary>
    public bool CanUndo => !_before.IsEmpty;

    /// <summary>Whether there is an undone edit to do again.</summary>
    public bool CanRedo => !_after.IsEmpty;

    /// <summary>Changes the value.</summary>
    /// <param name="value">The new value.</param>
    /// <param name="action">
    /// Names an action with many small edits, such as one drag. The edits that follow each other with one name are undone together,
    /// until <see cref="Finish"/>.
    /// </param>
    public EditHistory<T> Edit(T value, string? action = null) =>
        new(value, action is not null && action == _open ? _before : _before.Push(Value), [], action);

    /// <summary>Ends an action with many edits.</summary>
    public EditHistory<T> Finish() => _open is null ? this : new(Value, _before, _after, null);

    /// <summary>Goes back to the value before an action with many edits, if it has not ended. Redo does not bring it back.</summary>
    /// <param name="action">The name of the action.</param>
    public EditHistory<T> Cancel(string action) => _open == action ? new(_before.Peek(), _before.Pop(), [], null) : this;

    /// <summary>Goes back to the value before the last edit.</summary>
    public EditHistory<T> Undo() => CanUndo ? new(_before.Peek(), _before.Pop(), _after.Push(Value), null) : this;

    /// <summary>Repeats the last undone edit.</summary>
    public EditHistory<T> Redo() => CanRedo ? new(_after.Peek(), _before.Push(Value), _after.Pop(), null) : this;
}
