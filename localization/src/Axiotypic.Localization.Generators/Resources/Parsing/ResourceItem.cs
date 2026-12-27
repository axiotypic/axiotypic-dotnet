// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;

namespace Axiotypic.Localization.Generators.Resources.Parsing;

internal sealed class ResourceItem(string key, string methodName, ReadOnlyCollection<Hole> holes)
{
    public string Key { get; } = key;

    public string MethodName { get; } = methodName;

    public ReadOnlyCollection<Hole> Holes { get; } = holes;
}
