// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.FSharp

open System
open System.Collections.Generic
open Axiotypic.Numerics

/// Check frame metadata and read typed columns without copying their values.
[<RequireQualifiedAccess>]
module Frame =
    /// Get the existing series with this unique, case-sensitive name and exact type.
    val column: reference: ColumnRef<'T> -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T> when 'T :> IEquatable<'T>

    /// Get a series by name. A missing, duplicate or mistyped column raises ArgumentException.
    val columnNamed<'T when 'T :> IEquatable<'T>> : name: string -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T>

    /// Get a series by zero-based position, including an unnamed column. The element type must match.
    val columnAt<'T when 'T :> IEquatable<'T>> : index: int -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T>

    /// Copy the unique names and element types in field order. The fields can have different types.
    val schema: fields: IFrameField list -> FrameSchema

    /// Describe columns in frame order. Descriptions share category sets with their series.
    val describeColumns: frame: IReadOnlyDataFrame -> IReadOnlyList<ColumnDescription>

    /// Report all missing, ambiguous and mistyped fields. Ignore additional columns.
    val check: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameCheck

    /// Also report columns outside the schema.
    val checkExact: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameCheck

    /// Keep the selected series and their shared values. Bind again after replacing a column.
    val bind: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameBinding

    /// Bind the selected series and reject extra columns.
    val bindExact: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameBinding
