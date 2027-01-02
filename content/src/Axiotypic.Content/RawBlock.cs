// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>Markup for one format, with other content for the rest.</summary>
/// <remarks>
/// <b>No writer escapes the markup.</b> If it holds a value that somebody else may have written, escape that value for the
/// format first. Otherwise it can change the page around it, or run a script there.
/// </remarks>
public sealed class RawBlock : Block
{
    /// <param name="mediaType">The format of the markup, such as <c>text/markdown</c> or <c>text/html</c>.</param>
    /// <param name="markup">The markup. No writer escapes it.</param>
    /// <param name="otherwise">What a writer for any other format writes. Text and a terminal always use this.</param>
    /// <exception cref="ArgumentException">The format is empty.</exception>
    public RawBlock(string mediaType, string markup, RichContent otherwise)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaType);
        ArgumentNullException.ThrowIfNull(markup);
        ArgumentNullException.ThrowIfNull(otherwise);
        (MediaType, Markup, Fallback) = (mediaType, markup, otherwise);
    }

    /// <summary>The format of the markup.</summary>
    public string MediaType { get; }

    /// <summary>The markup. Nothing has escaped it.</summary>
    public string Markup { get; }

    /// <summary>What a writer for any other format writes.</summary>
    public RichContent Fallback { get; }

    /// <summary>The same as <see cref="Fallback"/>, which replaces it.</summary>
    [Obsolete("Use Fallback instead. It is the same content.")]
    public RichContent Otherwise => Fallback;

    /// <summary>Whether the markup has this format. The case does not matter, and nor does a parameter such as the character set.</summary>
    internal bool IsOfType(string mediaType) =>
        MediaType.AsSpan(0, MediaType.IndexOf(';', StringComparison.Ordinal) is >= 0 and var end ? end : MediaType.Length)
            .Trim().Equals(mediaType, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the alternative in order, stopping at markup the writer understands.</summary>
    /// <remarks>
    /// It checks the token before each block, also one that it does not return. A small result can hold a great many raw
    /// blocks with nothing in them, because alternatives can share content.
    /// </remarks>
    internal IEnumerable<Block> Alternatives(string? mediaType = null, CancellationToken cancellationToken = default)
    {
        var pending = new Stack<ImmutableArray<Block>.Enumerator>();
        var blocks = Fallback.Blocks.GetEnumerator();
        do
        {
            while (blocks.MoveNext())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (blocks.Current is RawBlock raw && (mediaType is null || !raw.IsOfType(mediaType)))
                {
                    pending.Push(blocks);
                    blocks = raw.Fallback.Blocks.GetEnumerator();
                }
                else
                {
                    yield return blocks.Current;
                }
            }
        }
        while (pending.TryPop(out blocks));
    }
}
