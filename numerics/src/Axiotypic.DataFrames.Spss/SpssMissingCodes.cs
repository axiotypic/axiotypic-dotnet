// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>What to do with a code that the file declares as missing.</summary>
public enum SpssMissingCodes
{
    /// <summary>Make it a missing value, and put the reason in a second column.</summary>
    AddReasons = 0,

    /// <summary>Make it a missing value, and add no column.</summary>
    OmitReasons = 1,

    /// <summary>Keep it as an ordinary value. In a column of dates, a code such as 99 is then a value that is not a date,
    /// and the reader refuses the file.</summary>
    Keep = 2,
}
