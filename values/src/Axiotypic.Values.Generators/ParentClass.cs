// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators;

internal sealed record ParentClass
{
    public ParentClass(string keyword, string name, ParentClass? child)
    {
        Keyword = keyword;
        Name = name;
        Child = child;
    }

    public ParentClass? Child { get; }
    public string Keyword { get; }
    public string Name { get; }
}
