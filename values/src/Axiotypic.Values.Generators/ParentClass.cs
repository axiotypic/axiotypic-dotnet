// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators;

internal sealed record ParentClass
{
    public ParentClass(string declaration, ParentClass? child)
    {
        Declaration = declaration;
        Child = child;
    }

    public ParentClass? Child { get; }
    public string Declaration { get; }
}
