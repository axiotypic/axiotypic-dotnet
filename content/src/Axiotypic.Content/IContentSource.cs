// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A value that describes itself, so that a <see cref="ContentWriter"/> can write it in any format.</summary>
public interface IContentSource
{
    /// <summary>Describes the value.</summary>
    /// <param name="options">The culture and the limits to follow. Pass them on to each part of the value.</param>
    /// <returns>The description. Number its headings from 1, because the writer nests them.</returns>
    RichContent ToContent(ContentOptions options);
}
