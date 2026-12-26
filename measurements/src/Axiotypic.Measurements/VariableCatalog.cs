// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Axiotypic.Measurements;

/// <summary>An immutable snapshot of definitions in registration order, indexed by exact key and revision.</summary>
public sealed class VariableCatalog
{
    private readonly Dictionary<DefinitionId, IVariableDefinition> index;

    // Errors name the parameter of the public method that was called.
    private VariableCatalog(VariableCatalog? previous, IVariableDefinition[] additions,
        [CallerArgumentExpression(nameof(additions))] string? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(additions, parameter);
        index = previous is null ? [] : new(previous.index);
        // The first entry can fail. Reserve at most 64 references (512 bytes on a 64-bit system) for unchecked additions.
        int capacity = checked((previous?.Definitions.Count ?? 0) + Math.Min(additions.Length, 64));
        var definitions = ImmutableArray.CreateBuilder<IVariableDefinition>(capacity);
        if (previous is not null) definitions.AddRange(previous.Definitions);

        var copies = new DefinitionCopies();
        for (int i = 0; i < additions.Length; i++)
        {
            var definition = additions[i];
            if (definition is not ICatalogEntry)
            {
                throw new ArgumentException("Expected a definition created by Variable.", parameter);
            }

            if (index.TryAdd(definition.Id, definition))
            {
                definitions.Add(definition);
                continue;
            }

            var registered = index[definition.Id];
            if (!copies.NeedsComparison(registered, definition)) continue;

            // The report gives positions in its first argument, and the caller needs those in the rejected definition.
            var comparison = DefinitionCompatibility.Compare(definition, registered);
            if (!comparison.HasSameRepresentation)
            {
                throw new DefinitionConflictException(definition.Id, i, comparison, parameter);
            }
        }

        Definitions = definitions.DrainToImmutable();
    }

    /// <summary>Returns a catalog containing the supplied definitions.</summary>
    /// <exception cref="ArgumentException">A definition is null or was not created by <see cref="Variable"/>.</exception>
    /// <exception cref="DefinitionConflictException">Two definitions share an ID but differ in representation.</exception>
    public static VariableCatalog Create(params IVariableDefinition[] definitions) => new(null, definitions);

    /// <summary>Registered definitions, retaining the first presentation of each identifier.</summary>
    public IReadOnlyList<IVariableDefinition> Definitions { get; }

    /// <summary>Looks up an exact key and revision without requiring the stored type in advance.</summary>
    /// <returns>False for an unknown or default identifier.</returns>
    public bool TryGetDefinition(DefinitionId id, [NotNullWhen(true)] out IVariableDefinition? definition) =>
        index.TryGetValue(id, out definition);

    /// <summary>Returns a new snapshot with all compatible additions. A conflict rejects the entire addition.</summary>
    /// <exception cref="ArgumentException">A definition is null or was not created by <see cref="Variable"/>.</exception>
    /// <exception cref="DefinitionConflictException">Two definitions share an ID but differ in representation.</exception>
    public VariableCatalog WithDefinitions(params IVariableDefinition[] additions) => new(this, additions);

    /// <summary>Resolves a definition by exact ID and stored type.</summary>
    /// <exception cref="ArgumentException">The ID is the default value.</exception>
    /// <exception cref="KeyNotFoundException">The requested revision is absent.</exception>
    /// <exception cref="InvalidOperationException">The stored type differs from the requested type.</exception>
    public VariableDefinition<T> Resolve<T>(DefinitionId id) where T : notnull
    {
        if (TryResolve<T>(id, out var value, out var issue))
        {
            return value;
        }

        throw issue.Code == "UnknownDefinition"
            ? new KeyNotFoundException(issue.Message)
            : new InvalidOperationException(issue.Message);
    }

    /// <summary>Resolves a definition or reports UnknownDefinition or ValueTypeMismatch.</summary>
    /// <exception cref="ArgumentException">The ID is the default value.</exception>
    public bool TryResolve<T>(DefinitionId id, [NotNullWhen(true)] out VariableDefinition<T>? value,
        [NotNullWhen(false)] out ValidationIssue? issue) where T : notnull
    {
        DefinitionId.Validate(id);
        if (!index.TryGetValue(id, out var definition))
        {
            value = null;
            issue = new ValidationIssue("UnknownDefinition", "definition", "The requested revision is absent.", id);
            return false;
        }

        value = definition as VariableDefinition<T>;
        issue = value is null
            ? new ValidationIssue("ValueTypeMismatch", "valueType", "The stored type differs from the requested type.", id)
            : null;
        return value is not null;
    }
}
