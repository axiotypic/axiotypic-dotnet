// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Serialization;

/// <summary>The place of a value in a saved file: the place of its parent, then an index, a field name or both.</summary>
/// <remarks>
/// A hostile file can have millions of fields below long names. Each place therefore refers to its parent, and
/// <see cref="ToString"/> builds the text only when an error needs it. The depth limit bounds its recursion.
/// </remarks>
internal sealed class SavedPath(SavedPath? parent, int index, string? member)
{
    /// <summary>Creates the start of every path below one object, such as <c>$.content</c>.</summary>
    public SavedPath(string root) : this(null, -1, root)
    {
    }

    public override string ToString()
    {
        if (parent is null)
        {
            return member ?? "";
        }

        var place = index < 0 ? parent.ToString() : FormattableString.Invariant($"{parent}[{index}]");
        return member is null ? place : place + "." + member;
    }
}
