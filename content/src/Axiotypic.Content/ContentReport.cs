// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>
/// A report that a reader can follow while the program runs, and that keeps its sections in the order that suits a document.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two orders.</b> The live view gets each block once, when the program writes it. The document has the sections in the order of
/// the calls to <see cref="AddSection"/>, whatever the order in which the program filled them. A section with no content appears in
/// neither.
/// </para>
/// <para>
/// <b>Paragraphs.</b> A live view of text shows each line as soon as it ends. Any other live writer keeps a paragraph until it ends,
/// so call <see cref="ContentWriter.EndParagraph"/> on the section to show it. If the output of the live writer has a buffer, flush
/// that output too.
/// </para>
/// <para>
/// <b>The document.</b> Give the report to any writer, such as with <c>page.Write(report)</c> in the function that you pass to a
/// <c>Save</c> method. You can save it several times, and add to it in between.
/// </para>
/// <para>
/// <b>Values.</b> A value describes itself once, when the program writes it, with the options of the live writer. So the live view
/// and each document show the same numbers. A formatter in the options of another writer does not see the value.
/// </para>
/// <para>An instance is not safe for use by several threads at once, and nor are its sections.</para>
/// </remarks>
public sealed class ContentReport : IContentSource
{
    private const int TitleLevel = 1;
    private const int SectionLevel = 2;

    private readonly RichText _title;
    private readonly ContentWriter _live;
    private readonly List<Section> _sections = [];

    // The section with the last heading in the live view.
    private Section? _shown;

    /// <summary>Starts a report, and writes its title to the live view.</summary>
    /// <param name="title">The title, which becomes a heading of level 1.</param>
    /// <param name="live">
    /// Gets each block as the program writes it, usually a <see cref="ConsoleContentWriter"/>. The report never disposes of it.
    /// After you do, only the document gets what the sections write.
    /// </param>
    /// <exception cref="ObjectDisposedException">The writer has ended.</exception>
    public ContentReport(RichText title, ContentWriter live)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(live);
        (_title, _live) = (title, live);
        live.WriteHeading(TitleLevel, title);
    }

    /// <summary>Adds a section after the others in the document. The live view shows its heading with its first block.</summary>
    /// <param name="heading">
    /// The heading, which has level 2. Start the headings that you write in the section at level 3. The headings of a value go
    /// below the last one, as in any writer.
    /// </param>
    /// <returns>
    /// The section. Write to it at any time. If the live view has shown another section since, it repeats the heading and says that
    /// the section continues. You need not dispose of the section, and it takes no more content if you do.
    /// </returns>
    /// <remarks>
    /// <para>
    /// If the live writer throws an error for a block, such as a figure that fails, the error reaches you and the document does
    /// not get the block.
    /// </para>
    /// <para>
    /// Some live writers, such as an <see cref="HtmlContentWriter"/>, keep a paragraph until it ends. The error then comes from the
    /// call that ends the paragraph, which can be a call to another section or a save. If the live view already has the start of the
    /// paragraph, before the content of another section, the document keeps that part.
    /// </para>
    /// <para>
    /// A call to another section that gets the error writes nothing of its own. The open line of that section is lost too, so write
    /// the whole line again, with the text from each earlier call to <c>Write</c>. A save ends the open line of each section, so the
    /// same applies to the section whose line it was ending.
    /// </para>
    /// <para>
    /// If the live writer fails to write its last paragraph while you dispose of it, the document keeps the paragraph.
    /// </para>
    /// </remarks>
    public ContentWriter AddSection(RichText heading)
    {
        ArgumentNullException.ThrowIfNull(heading);
        var section = new Section(this, heading);
        _sections.Add(section);
        return section;
    }

    /// <summary>
    /// The title, then each section that has content, in the order of the document. A line that a section has not ended ends here,
    /// so that the live view has it too.
    /// </summary>
    /// <param name="options">Not used, because each value has already described itself.</param>
    /// <returns>The content so far. It does not change if the program writes more.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        List<Block> blocks = [new HeadingBlock(TitleLevel, _title)];
        foreach (var section in _sections)
        {
            section.AddTo(blocks);
        }

        return RichContent.Create([.. blocks]);
    }

    /// <summary>Makes a section the last one in the live view. Gives <see langword="false"/> if the live view has ended.</summary>
    private bool Show(Section section)
    {
        if (_live.IsDisposed)
        {
            return false;
        }

        if (_shown != section)
        {
            _live.WriteHeading(SectionLevel, section.IsStarted ? section.Heading + " (continued)" : section.Heading);
            section.IsStarted = true;
            _shown = section;
        }

        return true;
    }

    /// <summary>Keeps what the program writes to it, and passes it on to the live view first.</summary>
    private sealed class Section(ContentReport report, RichText heading) : ContentWriter(report._live.Options, SectionLevel)
    {
        private readonly List<Block> _blocks = [];

        // The lines of the open paragraph, each with the paragraph of the live view that has it. That one can end first, in a call
        // to another section or to the live writer, and can then fail. It is null if the live view had ended.
        private readonly List<(RichText Text, KeptParagraph? Shown)> _lines = [];

        // The paragraph that failed while this section ended, if any.
        private KeptParagraph? _failedAtEnd;

        public RichText Heading => heading;

        /// <summary>Whether the live view has shown the heading.</summary>
        public bool IsStarted { get; set; }

        /// <summary>That of the live view, which decides what becomes of the lines if this section is itself a live view.</summary>
        internal override KeptParagraph OpenParagraph => report._live.OpenParagraph;

        /// <summary>A report that this section shows goes on without it, so it keeps what fails while the section ends.</summary>
        internal override bool Rejected(KeptParagraph paragraph) => paragraph != _failedAtEnd && report._live.Rejected(paragraph);

        /// <summary>Adds the heading and the content, if there is any. An open paragraph stays open.</summary>
        public void AddTo(List<Block> blocks)
        {
            EndOpenLine();
            RemoveRejectedLines();
            if (_blocks.Count + _lines.Count is 0)
            {
                return;
            }

            blocks.Add(new HeadingBlock(SectionLevel, heading));
            blocks.AddRange(_blocks);
            if (_lines.Count > 0)
            {
                blocks.Add(ToParagraph());
            }
        }

        protected override void WriteCore(Block block)
        {
            // An empty block must not bring the heading with it.
            if (IsEmpty(block))
            {
                return;
            }

            // The live view can fail, so the document gets the block only after it.
            if (report.Show(this))
            {
                report._live.WriteBlock(block);
            }

            _blocks.Add(block);
        }

        private protected override void WriteParagraphLine(RichText line, bool isFirst)
        {
            KeptParagraph? shown = null;
            var isShown = report.Show(this);

            // If the live view rejected the lines before this one, this one is the first.
            RemoveRejectedLines();
            if (isShown)
            {
                if (_lines.Count is 0)
                {
                    // The program can also write to the live view itself. Its paragraph is not part of this one.
                    report._live.EndParagraph();
                }

                report._live.WriteLine(line);
                shown = report._live.OpenParagraph;
            }

            _lines.Add((line, shown));
        }

        private protected override void WriteParagraphEnd()
        {
            try
            {
                // If the live view has moved on to another section, the open paragraph there is not this one. If it has ended, it
                // must get nothing more, because it may have released what it needs to write.
                if (report._shown == this && !report._live.IsDisposed)
                {
                    report._live.EndParagraph();
                }
            }
            catch when (IsEnding)
            {
                _failedAtEnd = _lines is [.., var last] ? last.Shown : null;
                throw;
            }
            finally
            {
                // The paragraph has ended here, also after an error. The document keeps the lines that the live view has.
                RemoveRejectedLines();
                if (_lines.Count > 0)
                {
                    _blocks.Add(ToParagraph());
                    _lines.Clear();
                }
            }
        }

        /// <summary>
        /// Removes the lines that the live view failed to write. They are always the last ones, because this runs before each new
        /// line. So it need not look at the others, and a long paragraph takes no longer for each line.
        /// </summary>
        private void RemoveRejectedLines()
        {
            while (_lines is [.., { Shown: { } shown }] && report._live.Rejected(shown))
            {
                _lines.RemoveAt(_lines.Count - 1);
            }
        }

        private ParagraphBlock ToParagraph() => new([.. _lines.Select(line => line.Text)]);

        private static bool IsEmpty(Block block) => block switch
        {
            ListBlock list => list.Items.IsEmpty,
            ParagraphBlock paragraph => paragraph.Lines.All(line => line.Runs.IsEmpty),
            _ => false,
        };
    }
}
