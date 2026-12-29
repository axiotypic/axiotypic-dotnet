// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// The bin width to use when resampling a time series.
/// </summary>
public enum ResamplingFrequency
{
    /// <summary>One bin per calendar day.</summary>
    Daily,

    /// <summary>One bin per calendar week starting on Sunday.</summary>
    Weekly,

    /// <summary>One bin per calendar month.</summary>
    Monthly,

    /// <summary>
    /// One bin per year, which starts in January unless <see cref="ResamplingOptions.FirstMonthOfYear"/> says otherwise.
    /// </summary>
    Yearly,

    /// <summary>
    /// One bin per three months, counted from January unless <see cref="ResamplingOptions.FirstMonthOfYear"/> says
    /// otherwise.
    /// </summary>
    Quarterly,
}
