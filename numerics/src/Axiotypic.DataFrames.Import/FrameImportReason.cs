// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

/// <summary>Why a field failed validation. A failed record can have several field errors.</summary>
public enum FrameImportReason
{
    /// <summary>The source supplied null or a missing token without a missing-value rule.</summary>
    Missing,

    /// <summary>The input parser or explicit conversion rejected the format.</summary>
    InvalidFormat,

    /// <summary>A conversion overflowed or a present integer was reserved for NA. This also covers any
    /// <see cref="ArgumentOutOfRangeException"/> from a converter for a <see cref="Numerics.NaInt{T}"/> column.</summary>
    OutOfRange,

    /// <summary>The value is outside the declared category set.</summary>
    UnknownCategory,

    /// <summary>A string or decoded field exceeds the configured field length limit.</summary>
    FieldTooLong,

    /// <summary>The record has more or fewer fields than its header.</summary>
    WrongFieldCount,

    /// <summary>A database value has a different type from the one that the reader reported for its column.</summary>
    WrongType,

    /// <summary>A fixed-width record is shorter or longer than its layout says.</summary>
    WrongRecordLength,
}
