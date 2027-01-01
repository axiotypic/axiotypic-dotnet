// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic
open Axiotypic.Plot

/// Makes and changes the scales that turn numbers into the colors of points. Give a layer its numbers with
/// Mark.withColorValues and a panel its scale with Panel.withColorScale.
[<RequireQualifiedAccess>]
module ColorScale =
    /// A scale whose colors stand out more from the page as the numbers rise. It takes its limits from the data.
    val lowToHigh: ColorScale

    /// A scale from low to high with fixed limits. A number outside them gets the color of the nearer limit.
    /// Raises ArgumentException for an empty range or an infinite limit.
    val lowToHighBetween: domain: Range<'T> -> ColorScale when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A scale with one color below a middle value, another above it and gray at it. It takes its limits from the data
    /// and always includes the middle. Use the type of the numbers. Raises ArgumentException for a middle that is not finite.
    val around: middle: 'T -> ColorScale when 'T :> INumber<'T>

    /// A scale around a middle value with fixed limits, which can lie at different distances from it. Preparation reports
    /// limits that leave it out. Raises ArgumentException for a middle that is not finite, an empty range or an infinite limit.
    val aroundBetween: middle: 'T -> domain: Range<'T> -> ColorScale when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// The scale with a title beside its color bar. Use an empty string to hide a title taken from the columns.
    val withTitle: title: string -> scale: ColorScale -> ColorScale

    /// The scale with this text in its key for missing values. The default is "Missing". Raises ArgumentException for
    /// a label with no text.
    val withMissingLabel: label: string -> scale: ColorScale -> ColorScale
