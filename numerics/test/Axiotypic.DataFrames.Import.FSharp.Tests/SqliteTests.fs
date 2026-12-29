// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Import.FSharp.Tests.SqliteTests

open System
open System.Globalization
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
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
        let summary = clean.GroupByColumns(site).Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(Missing.Omit))
        Assert.Equal<string>([| "A"; "B" |], summary.Column(site))
        Assert.Equal<int>([| 3; 2 |], summary.Column<int>("count"))
        Assert.Equal<int>([| 2; (if hoursAtB then 2 else 0) |], summary.Column<int>("hours_present"))
        Assert.Equal<float>([| 1.; (if hoursAtB then 1. else nan) |], summary.Column<float>("hours_mean"))
        let fees = clean.DropMissing(fee).Column(fee) |> Seq.map _.Value
        Assert.Equal(5.00M, Seq.average fees)
    }
