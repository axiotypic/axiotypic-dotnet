// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Generators.Resources.Parsing;

// Several token names in a resource can map to the same C# parameter name.
internal sealed class Hole(string name, string tokenName, string? type)
{
    public string Name { get; } = name;

    public string TokenName { get; } = tokenName;

    public string? Type { get; } = type;
}
