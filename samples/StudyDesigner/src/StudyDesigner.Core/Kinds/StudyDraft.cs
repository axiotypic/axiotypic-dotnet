// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// The study that a person works on, and what they entered for the other kinds. It never changes: each edit gives a new draft.
/// </summary>
public sealed class StudyDraft
{
    private readonly ImmutableArray<StudyKind> _all;
    private readonly ImmutableDictionary<StudyKind, StudyInputs> _others;
    private readonly SharedParts _parts;

    /// <summary>Starts a study of the first kind.</summary>
    /// <param name="kinds">The kinds that the app offers.</param>
    /// <exception cref="ArgumentException">There is no kind, or a person cannot start with the first one.</exception>
    public StudyDraft(ImmutableArray<StudyKind> kinds)
        : this(kinds, kinds is [var first, ..] ? first.CreateInputs() : null,
            ImmutableDictionary<StudyKind, StudyInputs>.Empty, SharedParts.Empty)
    {
    }

    private StudyDraft(ImmutableArray<StudyKind> all, StudyInputs? inputs, ImmutableDictionary<StudyKind, StudyInputs> others,
        SharedParts parts)
    {
        _all = all;
        Inputs = inputs ?? throw new ArgumentException("The first kind needs inputs to start with.", nameof(all));
        (_others, _parts) = (others, parts);
        Kinds = [.. all.Where(kind => Find(kind) is not null)];
    }

    /// <summary>The inputs of the study.</summary>
    public StudyInputs Inputs { get; }

    /// <summary>The kinds that a person can choose now. One that needs another page appears after that page handed over a study.</summary>
    public ImmutableArray<StudyKind> Kinds { get; }

    /// <summary>Changes the inputs.</summary>
    /// <param name="change">Gives the new inputs of the same kind.</param>
    public StudyDraft Change(Func<StudyInputs, StudyInputs> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var changed = change(Inputs);
        return changed == Inputs ? this : new(_all, changed, _others, _parts);
    }

    /// <summary>Goes to another kind. It has what a person entered there before, and the latest version of each shared part.</summary>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    public StudyDraft Choose(StudyKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (kind == Inputs.Kind)
        {
            return this;
        }

        var inputs = Find(kind) ?? throw new ArgumentException("Another page has to hand over this study first.", nameof(kind));
        return Open(inputs.Take(Inputs.Share(_parts)));
    }

    /// <summary>Goes to a study that another page hands over.</summary>
    /// <param name="inputs">Its inputs.</param>
    public StudyDraft Open(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return new(_all, inputs, _others.SetItem(Inputs.Kind, Inputs), Inputs.Share(_parts));
    }

    /// <summary>The latest version of a part that several kinds share.</summary>
    /// <typeparam name="T">The type of the part.</typeparam>
    /// <param name="fallback">The result if no study had such a part yet.</param>
    public T GetPart<T>(T fallback)
        where T : notnull => Inputs.Share(_parts).Get(fallback);

    private StudyInputs? Find(StudyKind kind) =>
        kind == Inputs.Kind ? Inputs : _others.GetValueOrDefault(kind) ?? kind.CreateInputs();
}
