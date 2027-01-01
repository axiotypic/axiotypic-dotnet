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
    /// If the live writer throws an error for a block, such as a figure that fails, the error reaches you and the document does
    /// not get the block.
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

        // The lines of the open paragraph, which the live view already has.
        private readonly List<RichText> _lines = [];

        public RichText Heading => heading;

        /// <summary>Whether the live view has shown the heading.</summary>
        public bool IsStarted { get; set; }

        /// <summary>Adds the heading and the content, if there is any. An open paragraph stays open.</summary>
        public void AddTo(List<Block> blocks)
        {
            EndOpenLine();
            if (_blocks.Count + _lines.Count is 0)
            {
                return;
            }

            blocks.Add(new HeadingBlock(SectionLevel, heading));
            blocks.AddRange(_blocks);
            if (_lines.Count > 0)
            {
                blocks.Add(new ParagraphBlock([.. _lines]));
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
            if (report.Show(this))
            {
                if (isFirst)
                {
                    // The program can also write to the live view itself. Its paragraph is not part of this one.
                    report._live.EndParagraph();
                }

                report._live.WriteLine(line);
            }

            _lines.Add(line);
        }

        private protected override void WriteParagraphEnd()
        {
            // If the live view has moved on to another section, the open paragraph there is not this one. If it has ended, it must
            // get nothing more, because it may have released what it needs to write.
            if (report._shown == this && !report._live.IsDisposed)
            {
                report._live.EndParagraph();
            }

            if (_lines.Count > 0)
            {
                _blocks.Add(new ParagraphBlock([.. _lines]));
                _lines.Clear();
            }
        }

        private static bool IsEmpty(Block block) => block switch
        {
            ListBlock list => list.Items.IsEmpty,
            ParagraphBlock paragraph => paragraph.Lines.All(line => line.Runs.IsEmpty),
            _ => false,
        };
    }
}
