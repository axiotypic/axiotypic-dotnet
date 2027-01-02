// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>
/// A value that can leave out columns before it reads and formats them. A writer asks for the preview only if it follows
/// <see cref="ContentOptions.MaxColumns"/> itself and keeps no content that another writer could show with a larger limit.
/// </summary>
internal interface IPreviewSource : IContentSource
{
    /// <summary>Describes the value for one writer with these options. The writer shows the same as it would for the whole content.</summary>
    /// <param name="options">The options of the writer.</param>
    /// <returns>The description. A table in it can lack columns, and then says so in <see cref="TableBlock.MissingColumns"/>.</returns>
    RichContent ToPreview(ContentOptions options);
}
