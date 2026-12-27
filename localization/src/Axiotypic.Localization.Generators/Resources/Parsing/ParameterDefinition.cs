// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Generators.Resources.Parsing;

internal readonly record struct ParameterDefinition
{
    public ParameterDefinition(string name, string type)
    {
        Name = name;
        Type = type;
    }

    public string Name { get; }

    public string Type { get; }

    public override string ToString()
    {
        return $"{Type} {Name}";
    }

    public bool Equals(ParameterDefinition other)
    {
        // Parameters cannot be distinguished by type.
        return Name == other.Name;
    }

    public override int GetHashCode()
    {
        return Name.GetHashCode();
    }

    /// <summary>
    /// Constructs a parameter definition from a hole.
    /// </summary>
    public static ParameterDefinition FromHole(Hole hole)
    {
        if (hole is null)
        {
            throw new ArgumentNullException(nameof(hole));
        }

        if (hole.Type is null)
        {
            return new ParameterDefinition(hole.Name, GlobalTypes.ReadOnlySpanChar);
        }

        if (TypeConstraints.Lookup.TryGetValue(hole.Type, out var type))
        {
            return new ParameterDefinition(hole.Name, type);
        }

        if (hole.Type.EndsWith("?", StringComparison.Ordinal))
        {
            var underlying = hole.Type.Substring(0, hole.Type.Length - 1).TrimEnd();
            if (underlying == "dynamic")
            {
                return new ParameterDefinition(hole.Name, "dynamic?");
            }

            if (TypeConstraints.Lookup.TryGetValue(underlying, out var alias) && alias != GlobalTypes.ReadOnlySpanChar)
            {
                return new ParameterDefinition(hole.Name, $"{alias}?");
            }
        }

        return new ParameterDefinition(hole.Name, hole.Type);
    }
}
