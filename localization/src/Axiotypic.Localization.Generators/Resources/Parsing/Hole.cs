// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Generators.Resources.Parsing;

// One entry per C# parameter, in order of first use. Translations can use any spelling in the neutral text.
internal sealed class Hole(string name, string tokenName, string? type)
{
    private List<string>? _aliases;

    public string Name { get; } = name;

    public string TokenName { get; } = tokenName;

    public string? Type { get; } = type;

    public IEnumerable<string> Aliases => _aliases?.Distinct(StringComparer.Ordinal) ?? [];

    public void AddAlias(string alias)
    {
        if (alias != TokenName)
        {
            (_aliases ??= []).Add(alias);
        }
    }
}
