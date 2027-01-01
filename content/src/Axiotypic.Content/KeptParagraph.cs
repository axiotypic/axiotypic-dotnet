// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A paragraph that a <see cref="ContentWriter"/> keeps until it ends.</summary>
internal sealed class KeptParagraph
{
    public List<RichText> Lines { get; } = [];

    /// <summary>Whether the writer failed to write the paragraph, and then left it out.</summary>
    public bool IsRejected { get; set; }
}
