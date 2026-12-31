// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>How a <see cref="MarkdownContentWriter"/> writes a <see cref="CalloutBlock"/>.</summary>
public enum CalloutForm
{
    /// <summary>A quotation that starts with a bold word, such as <c>&gt; **Note:** Read this.</c> Every reader shows it.</summary>
    Quotation,

    /// <summary>An alert of GitHub, which starts with <c>&gt; [!NOTE]</c>. Quarto shows it as a quotation.</summary>
    GitHub,

    /// <summary>A callout of Quarto, which starts with <c>::: {.callout-note}</c>. GitHub shows that line as text.</summary>
    Quarto,
}
