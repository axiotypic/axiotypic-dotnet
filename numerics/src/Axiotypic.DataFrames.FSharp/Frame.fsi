// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.FSharp

open System
open System.Collections.Generic
open Axiotypic.DataFrames

/// Bind typed columns, transform frames and summarize groups in a pipeline.
[<RequireQualifiedAccess>]
module Frame =
    /// Get the existing series with this unique, case-sensitive name and exact type.
    val column: reference: ColumnRef<'T> -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T> when 'T :> IEquatable<'T>

    /// Get the existing series, or None only if no column has this name. A duplicate or mistyped column raises
    /// ArgumentException. A column whose values are all missing is present.
    val tryColumn:
        reference: ColumnRef<'T> -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T> option when 'T :> IEquatable<'T>

    /// Get a series by name. A missing, duplicate or mistyped column raises ArgumentException.
    val columnNamed<'T when 'T :> IEquatable<'T>> : name: string -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T>

    /// Get a series by zero-based position, including an unnamed column. The element type must match.
    val columnAt<'T when 'T :> IEquatable<'T>> : index: int -> frame: IReadOnlyDataFrame -> IReadOnlySeries<'T>

    /// Copy the unique names and element types in field order. The fields can have different types.
    val schema: fields: IFrameField list -> FrameSchema

    /// Describe columns in frame order. Descriptions share category sets with their series.
    val describeColumns: frame: IReadOnlyDataFrame -> IReadOnlyList<ColumnDescription>

    /// Scan each column for missing, present and distinct present counts, in frame order.
    val profile: frame: IReadOnlyDataFrame -> IReadOnlyList<ColumnProfile>

    /// Report all missing, ambiguous and mistyped fields. Ignore additional columns.
    val check: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameCheck

    /// Also report columns outside the schema.
    val checkExact: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameCheck

    /// Keep the selected series and their shared values. Bind again after replacing a column.
    val bind: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameBinding

    /// Bind the selected series and reject extra columns.
    val bindExact: schema: FrameSchema -> frame: IReadOnlyDataFrame -> FrameBinding

    /// Return columns in the given order. Built-in series share their values.
    val selectColumns: columns: ColumnRef list -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Remove the named columns. A frame with rows must keep at least one.
    val dropColumns: columns: ColumnRef list -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Give a column a new name in the result only.
    val renameColumn: column: ColumnRef -> name: string -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Give a column a new name by zero-based position.
    val renameColumnAt: index: int -> name: string -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Evaluate the expression on the input and replace its output name or append it.
    val withColumn: expression: ColumnExpression -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Replace or append a named series. Its length must match any existing columns.
    val withSeries: column: IReadOnlySeries<'T> -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Record the positions of matching rows for use with the frame or aligned arrays.
    val selectRows: predicate: RowPredicate -> frame: IReadOnlyDataFrame -> RowSelection

    /// Record the true positions in a mask with one entry per row.
    val selectMask: mask: bool array -> frame: IReadOnlyDataFrame -> RowSelection

    /// Copy the selected rows, their categories and their labels.
    val takeRows: selection: RowSelection -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy rows by zero-based position in the requested order. Positions may repeat.
    val takeIndices: indices: int array -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy the matching rows in input order.
    val filterRows: predicate: RowPredicate -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy rows whose mask entry is true. Supply one entry per row.
    val filterMask: mask: bool array -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Return a contiguous range. Built-in series share values and categories with the input.
    val sliceRows: start: int -> length: int -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy all values, categories and labels.
    val snapshot: frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy rows with present values in all the named columns.
    val dropMissing: columns: ColumnRef list -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Copy rows in stable key order. Specify missing placement for each key.
    val sortRows: order: RowSort list -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Keep the first or last row per key in order of first occurrence.
    val distinctRows: keep: DuplicateRetention -> keys: ColumnRef list -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Group observed keys once. Keep the source series stable while using the groups.
    val groupByColumns: keys: ColumnRef list -> frame: IReadOnlyDataFrame -> FrameGroups

    /// Select every input position belonging to a repeated key, including its first occurrence.
    val duplicateRows: groups: FrameGroups -> RowSelection

    /// Select a zero-based group's input positions in source order.
    val members: group: int -> groups: FrameGroups -> RowSelection

    /// Return the keys followed by one result column per summary.
    val summarize: summaries: GroupSummary list -> groups: FrameGroups -> ReadOnlyDataFrame

    /// Append the second frame in the first frame's column order. Match names, types and metadata.
    val appendRows: second: IReadOnlyDataFrame -> frame: IReadOnlyDataFrame -> ReadOnlyDataFrame

    /// Count matching pairs and select rows with and without a match on each side. Missing keys never match.
    /// The selections own their positions in input order. Use joinWithPositions to pair the rows.
    val reconcileKeys:
        relationship: JoinRelationship ->
        leftKey: ColumnRef<'T> ->
        rightKey: ColumnRef<'T> ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            KeyReconciliation
            when 'T :> IEquatable<'T>

    /// Reconcile one or more key pairs. Incomplete keys neither match nor count as duplicates.
    /// Each selection owns its positions in input order. Use joinOnWithPositions to pair the rows.
    val reconcileKeysOn:
        relationship: JoinRelationship ->
        keys: (ColumnRef * ColumnRef) list ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            KeyReconciliation

    /// Check present key uniqueness and limit the row count before copying rows. Missing keys never match.
    /// Full adds unmatched right rows after the left join. Right keeps every right row in place, with matches in
    /// left input order. Both use the right key for a right-only row and require matching metadata in that case.
    val join:
        kind: JoinKind ->
        relationship: JoinRelationship ->
        maxRows: int ->
        leftKey: ColumnRef<'T> ->
        rightKey: ColumnRef<'T> ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            ReadOnlyDataFrame
            when 'T :> IEquatable<'T>

    /// Also return positions in the original inputs. The absent side has position -1, even when Right sets the order.
    val joinWithPositions:
        kind: JoinKind ->
        relationship: JoinRelationship ->
        maxRows: int ->
        leftKey: ColumnRef<'T> ->
        rightKey: ColumnRef<'T> ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            FrameJoin
            when 'T :> IEquatable<'T>

    /// Match every pair. A key with any missing part never matches or counts as a duplicate.
    /// Full appends unmatched right rows. Right keeps every right row in place, with matches in left input order.
    /// If a right-only row supplies key parts, the key metadata must agree as for appendRows.
    val joinOn:
        kind: JoinKind ->
        relationship: JoinRelationship ->
        maxRows: int ->
        keys: (ColumnRef * ColumnRef) list ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            ReadOnlyDataFrame

    /// Join on one or more pairs and return positions in the original inputs. The absent side has position -1.
    val joinOnWithPositions:
        kind: JoinKind ->
        relationship: JoinRelationship ->
        maxRows: int ->
        keys: (ColumnRef * ColumnRef) list ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            FrameJoin

    /// Join each left row to the latest right row of the same group at or before its time. Each time column must hold
    /// DateTimeOffset or NaValue<DateTimeOffset>. If any left row has no match, every right column except the keys must
    /// be able to store a gap, including the time. Call AllowMissing() on it first. An empty key list puts all rows on
    /// one timeline. TimeSpan.MaxValue sets no age limit. If several right rows share the latest time, the last one
    /// matches. Every left row stays once in input order, with right position -1 if nothing matches. Times that go back
    /// within a group raise ArgumentException.
    val joinAsOf:
        exactTimes: ExactTimes ->
        maxAge: TimeSpan ->
        maxRows: int ->
        leftTime: ColumnRef ->
        rightTime: ColumnRef ->
        keys: (ColumnRef * ColumnRef) list ->
        right: IReadOnlyDataFrame ->
        left: IReadOnlyDataFrame ->
            FrameJoin

    /// Stack the selected columns in row order, then selection order, and repeat all other columns.
    val pivotLonger:
        namesTo: string ->
        valuesTo: string ->
        columns: ColumnRef<'T> list ->
        frame: IReadOnlyDataFrame ->
            ReadOnlyDataFrame
            when 'T :> IEquatable<'T>

    /// Spread distinct names into columns. Count identifiers in the width limit. Repeated cells fail.
    val pivotWider:
        namesFrom: ColumnRef<string> ->
        valuesFrom: ColumnRef<'T> ->
        maxColumns: int ->
        frame: IReadOnlyDataFrame ->
            ReadOnlyDataFrame
            when 'T :> IEquatable<'T>
