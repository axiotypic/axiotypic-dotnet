// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Serialization;

/// <summary>Says what a saved file claims to hold, so that a program can choose the loader to call.</summary>
/// <remarks>
/// These values come from the start of the file. Nothing has checked the checksum, the arrays or the other fields, so
/// the file can still fail to load. Use the loader before you trust the content.
/// </remarks>
public sealed class SavedFileInfo
{
    internal SavedFileInfo(string format, int version, SavedTrainingData? trainingData, long length) =>
        (Format, Version, TrainingData, Length) = (format, version, trainingData, length);

    /// <summary>Gets the name of the format, such as <c>axiotypic.regression-fit</c>.</summary>
    /// <remarks>This is the text in the file, and it can be a format that this library does not know. Someone else may have
    /// written it, so do not put an unknown name in a log or a page without checking it.</remarks>
    public string Format { get; }

    /// <summary>Gets the version of the format, which is at least 1.</summary>
    /// <remarks>A version above the newest one that a loader reads comes from a newer library.</remarks>
    public int Version { get; }

    /// <summary>Gets what the file says it keeps from the training rows, or null if it does not say.</summary>
    /// <remarks>The files of an analysis plan and a public report have no such field. Every other format has one.</remarks>
    public SavedTrainingData? TrainingData { get; }

    /// <summary>Gets the length of the whole file in bytes.</summary>
    /// <remarks>The header gives this length. The files of an analysis plan and a public report have no header, so for these it is
    /// the number of bytes read.</remarks>
    public long Length { get; }

    /// <summary>Reads the start of a saved file of any format and version, and leaves the stream open.</summary>
    /// <remarks>
    /// The call reads the header and the manifest, with the limits and errors of a loader. It stops just after the manifest.
    /// An analysis plan or a public report is all manifest, so the call reads it to the end. Go back to the start of the file
    /// before you call a loader. If the stream cannot seek, copy it to memory or to a file first.
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The header or the manifest is damaged, the file is not a saved file, or it exceeds a
    /// limit. An unknown format, or a newer version of a format, is not an error. A newer version of the file layout is an
    /// error, because this library cannot read the rest of the file. Its message starts with <c>UnknownVersion</c>.</exception>
    public static SavedFileInfo Read(Stream source, SavedFileLimits? limits = null) =>
        SavedFile.Describe(source, limits ?? SavedFileLimits.Default);
}
