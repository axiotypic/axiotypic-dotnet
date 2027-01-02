// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>What to do with a code that the file declares as missing.</summary>
public enum SpssMissingCodeHandling
{
    /// <summary>Make it a missing value, and put the reason in a second column.</summary>
    AddReasons = 0,

    /// <summary>Make it a missing value, and add no column.</summary>
    OmitReasons = 1,

    /// <summary>Keep it as an ordinary value. In a date column, a code such as 99 includes a time of day.
    /// The reader refuses it unless <see cref="SpssOptions.DropTimeFromDates"/> is set.</summary>
    Keep = 2,
}
