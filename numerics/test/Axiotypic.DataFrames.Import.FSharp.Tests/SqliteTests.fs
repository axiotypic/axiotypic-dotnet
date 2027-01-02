// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Import.FSharp.Tests.SqliteTests

open System
open System.Globalization
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.Numerics
open Microsoft.Data.Sqlite
open Xunit

let private execute (connection: SqliteConnection) sql =
    use command = connection.CreateCommand(CommandText = sql)
    command.ExecuteNonQuery() |> ignore

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``a SQLite query gives the grouped results of the worked example`` hoursAtB =
    task {
        let ct = TestContext.Current.CancellationToken
        use connection = new SqliteConnection("Data Source=:memory:")
        connection.Open()
        execute
            connection
            """
            create table visits ("case" text not null, site text not null, hours real, cost text) strict;
            insert into visits values
                ('001', ' A ', 0, '0.00'),
                ('002', ' B ', 2, '12.50'),
                ('003', 'B', 0, null),
                ('004', 'A', 2, '7.50'),
                ('005', 'A', null, '0.00');
            """
        if not hoursAtB then execute connection "update visits set hours = null where trim(site) = 'B'"

        // SQLite has no decimal type, so the table stores each amount as text.
        let site = Col.Named<string>("site")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let parse (text: string) = NaValue<decimal>.op_Implicit(Decimal.Parse(text, CultureInfo.InvariantCulture))
        let schema = FrameSchema.Create(site, hours.NullAs(nan), fee.From("cost").ConvertFrom<string>(parse))
        use command = connection.CreateCommand(CommandText = "select cost, hours, site from visits order by \"case\"")
        use! reader = command.ExecuteReaderAsync(ct)
        let! result = reader.ReadWithReportAsync(schema, ct)
        Assert.Equal(0, result.RejectedCount)

        let clean = result.Frame.WithColumn(site.Trim())
        let summary =
            clean
                .GroupByColumns(site)
                .Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit))
        Assert.Equal<string>([| "A"; "B" |], summary.Column(site))
        Assert.Equal<int>([| 3; 2 |], summary.Column<int>("count"))
        Assert.Equal<int>([| 2; (if hoursAtB then 2 else 0) |], summary.Column<int>("hours_present"))
        Assert.Equal<float>([| 1.; (if hoursAtB then 1. else nan) |], summary.Column<float>("hours_mean"))
        let fees = clean.DropMissing(fee).Column(fee) |> Seq.map _.Value
        Assert.Equal(5.00M, Seq.average fees)
    }

[<Fact>]
let ``a frame saved to SQLite comes back unchanged`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        let site = Col.Named<string>("site")
        let hours = Col.Named<float>("hours")
        let visits = Col.Named<NaInt<int>>("visits")
        let frame =
            ReadOnlyDataFrame.Create(
                ReadOnlySeries<string>([| "A"; "B"; "B" |], "site"),
                ReadOnlySeries<float>([| 0.; 2.5; nan |], "hours"),
                ReadOnlySeries<NaInt<int>>([| NaInt<int>.Na; NaInt<int> 3; NaInt<int> 0 |], "visits")
            )
        use connection = new SqliteConnection("Data Source=:memory:")
        connection.Open()
        execute connection "create table saved (site text not null, hours real, visits integer) strict"

        use rows = frame.AsDataReader()
        use insert = connection.CreateCommand(CommandText = "insert into saved values ($site, $hours, $visits)")

        for i in 0 .. rows.FieldCount - 1 do
            insert.Parameters.AddWithValue("$" + rows.GetName(i), DBNull.Value) |> ignore

        while! rows.ReadAsync(ct) do
            for i in 0 .. rows.FieldCount - 1 do
                insert.Parameters[i].Value <- rows.GetValue(i)

            let! count = insert.ExecuteNonQueryAsync(ct)
            Assert.Equal(1, count)

        // SQLite returns each whole number as a long.
        let narrow (value: int64) = NaInt<int>(Checked.int value)
        let schema = FrameSchema.Create(site, hours.NullAs(nan), visits.Import().ConvertFrom<int64>(narrow))
        use query = connection.CreateCommand(CommandText = "select * from saved order by rowid")
        use! reader = query.ExecuteReaderAsync(ct)
        let! saved = reader.ReadFrameAsync(schema, ct)
        Assert.Equal<string>(frame.Column(site), saved.Column(site))
        Assert.Equal<float>(frame.Column(hours), saved.Column(hours))
        Assert.Equal<NaInt<int>>(frame.Column(visits), saved.Column(visits))
    }

[<Fact>]
let ``a reader gives NaN only if the caller asks for it`` () =
    let frame = ReadOnlyDataFrame.Create(ReadOnlySeries<float>([| nan |], "hours"))
    use standard = frame.AsDataReader()
    use keeping = frame.AsDataReader(keepNaN = true)
    Assert.True(standard.Read() && standard.IsDBNull(0))
    Assert.True(keeping.Read() && not (keeping.IsDBNull(0)))
    Assert.Equal(nan, keeping.GetDouble(0))
