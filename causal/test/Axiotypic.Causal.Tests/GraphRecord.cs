// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Causal;

/// <summary>A variable, and whether it is latent.</summary>
internal sealed record VariableRecord(string Name, bool Latent);

/// <summary>An arrow between two variables.</summary>
internal sealed record ArrowRecord(string From, string To);

/// <summary>
/// A graph as plain data, so that the oracles use no type from the library. It must have no directed cycle.
/// </summary>
/// <remarks>
/// The oracles refer to a variable by its position in <see cref="Variables"/>. A set of variables is a whole number in
/// which bit <c>i</c> says whether the set holds variable <c>i</c>.
/// </remarks>
internal sealed record GraphRecord(IReadOnlyList<VariableRecord> Variables, IReadOnlyList<ArrowRecord> Arrows)
{
    /// <summary>Gets the set of all variables.</summary>
    public int All => (1 << Variables.Count) - 1;

    /// <summary>Gets the set of the variables that are not latent.</summary>
    public int Observed => SetOf(Variables.Where(variable => !variable.Latent).Select(variable => variable.Name));

    /// <summary>Gets each pair of variables once, in the order of the variables.</summary>
    public IEnumerable<(int First, int Second)> Pairs =>
        from first in Enumerable.Range(0, Variables.Count)
        from second in Enumerable.Range(first + 1, Variables.Count - first - 1)
        select (first, second);

    /// <summary>Enumerates all 1,024 graphs whose arrows follow the order A to E. The number encodes the arrows.</summary>
    public static IEnumerable<(int Number, GraphRecord Graph)> FiveNodeGraphs()
    {
        VariableRecord[] variables = [.. "ABCDE".Select(name => new VariableRecord($"{name}", Latent: false))];
        ArrowRecord[] arrows = [.. new GraphRecord(variables, []).Pairs
            .Select(pair => new ArrowRecord(variables[pair.First].Name, variables[pair.Second].Name))];

        foreach (var kept in Subsets((1 << arrows.Length) - 1))
        {
            yield return (kept, new GraphRecord(variables, [.. Members(kept).Select(i => arrows[i])]));
        }
    }

    public int IndexOf(string name)
    {
        for (var i = 0; i < Variables.Count; i++)
        {
            if (Variables[i].Name == name)
            {
                return i;
            }
        }

        throw new ArgumentException($"The graph has no variable '{name}'.", nameof(name));
    }

    public int SetOf(IEnumerable<string> names)
    {
        var set = 0;

        foreach (var name in names)
        {
            var member = 1 << IndexOf(name);
            Assert.True((set & member) == 0, $"The set names '{name}' twice.");
            set |= member;
        }

        return set;
    }

    /// <summary>Gets every subset of a set, including the empty set and the set itself.</summary>
    public static IEnumerable<int> Subsets(int set)
    {
        // Subtracting the set adds one to the bits inside it, and the carry skips the bits outside it.
        var subset = 0;

        do
        {
            yield return subset;
            subset = (subset - set) & set;
        }
        while (subset != 0);
    }

    /// <summary>Gets the positions of the members of a set.</summary>
    public static IEnumerable<int> Members(int set)
    {
        for (; set != 0; set &= set - 1)
        {
            yield return BitOperations.TrailingZeroCount(set);
        }
    }

    /// <summary>Writes a set with the names of its members.</summary>
    public string Describe(int set)
    {
        return $"{{{string.Join(", ", Members(set).Select(i => Variables[i].Name))}}}";
    }

    public override string ToString()
    {
        return string.Join(", ", Arrows.Select(arrow => $"{arrow.From} -> {arrow.To}"));
    }
}
