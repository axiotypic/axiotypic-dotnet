// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>A picture needs more than the renderer allows, or has geometry that it cannot draw.</summary>
/// <remarks>
/// <para>
/// Rendering the same picture again at the same scale fails again. The <see cref="Reason"/> says what to change first. Discard
/// any partial output and start the next attempt with a new stream or buffer.
/// </para>
/// <para>
/// An invalid argument, cancellation, a calculation that overflows and a stream that fails each throw their own exception
/// and not this one. An image with too many pixels counts as an invalid argument.
/// </para>
/// </remarks>
public sealed class RasterizationException : InvalidOperationException
{
    internal RasterizationException(RasterizationFailureReason reason, long? limit, string message)
        : base(message)
    {
        Reason = reason;
        Limit = limit;
    }

    /// <summary>Gets why the picture could not be rendered.</summary>
    public RasterizationFailureReason Reason { get; }

    /// <summary>Gets the most that the renderer allows of what ran out, or null if no fixed number applies.</summary>
    /// <remarks>
    /// The README gives the unit of each limit. Use the number in a report to the user. A later version can change it.
    /// </remarks>
    public long? Limit { get; }
}
