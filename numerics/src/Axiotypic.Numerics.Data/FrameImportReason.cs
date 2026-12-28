// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data;

/// <summary>Why a field failed validation. A failed record can have several field errors.</summary>
public enum FrameImportReason
{
    /// <summary>The source supplied null without a missing-value rule.</summary>
    Missing,

    /// <summary>The explicit conversion threw a format exception.</summary>
    InvalidFormat,

    /// <summary>The conversion overflowed, or a present integer would collide with the NA sentinel.</summary>
    OutOfRange,

    /// <summary>The value is outside the declared category set.</summary>
    UnknownCategory,

    /// <summary>A string exceeds the configured field length limit.</summary>
    FieldTooLong,
}
