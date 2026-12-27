// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

// Use one per snapshot, where each ID has one fixed definition and the first conflict stops construction.
// Comparing a copy can visit every category. Remember the first copy without allocating a set.
internal struct DefinitionCopies
{
    private IVariableDefinition? first;
    private HashSet<IVariableDefinition>? others;

    internal bool NeedsComparison(IVariableDefinition registered, IVariableDefinition candidate)
    {
        if (ReferenceEquals(candidate, registered) || ReferenceEquals(candidate, first)) return false;
        if (first is null)
        {
            first = candidate;
            return true;
        }

        others ??= new(ReferenceEqualityComparer.Instance);
        return others.Add(candidate);
    }
}
