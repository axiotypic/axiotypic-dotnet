// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Collections.Immutable
open System.Numerics.Tensors
open Axiotypic.Plot

/// Makes columns. Only ofImmutableArray shares the input array. If the values are objects, the column keeps the
/// same objects, so do not change them while it is in use.
[<RequireQualifiedAccess>]
module Column =
    /// Copies an array. A later change to the array does not change the column.
    val ofArray: values: 'T array -> Column<'T> when 'T: not null

    /// Keeps the storage of an immutable array, with no copy.
    val ofImmutableArray: values: ImmutableArray<'T> -> Column<'T> when 'T: not null

    /// Copies an array of category keys and the order of the categories. List every category once, including any that no
    /// row has. Layers on one axis need the same categories in the same order. A key that is missing, such as null or NaN,
    /// stays in its row as a missing value and cannot be a category. Raises ArgumentException for a repeated or missing
    /// category and for a value outside the categories. For a name, labels or a comparer, use Column.FromSeries.
    /// For text of type (string | null) array, call Column.Categorical(values, categories), which treats a null as missing.
    val ofCategorical: categories: 'T array -> values: 'T array -> Column<'T> when 'T: not null and 'T :> IEquatable<'T>

    /// Copies an array, with a flag for each value that is true if it is present. A value with a false flag is
    /// copied, but comparing and plotting the column ignore it. A value such as NaN is missing even with a true flag. Raises
    /// ArgumentException for different lengths.
    val ofMasked: present: bool array -> values: 'T array -> Column<'T> when 'T: not null

    /// Copies an array of options. None is a missing value.
    val ofOptions: values: 'T option array -> Column<'T> when 'T: not null

    /// Copies an array of value options. ValueNone is a missing value.
    val ofValueOptions: values: 'T voption array -> Column<'T> when 'T: not null

    /// Copies a one-dimensional tensor in order, even if it skips or repeats storage. Also accepts an empty tensor
    /// of rank zero. Raises ArgumentException for any other shape or more values than an array can hold.
    val ofTensor: values: inref<ReadOnlyTensorSpan<'T>> -> Column<'T> when 'T: not null
