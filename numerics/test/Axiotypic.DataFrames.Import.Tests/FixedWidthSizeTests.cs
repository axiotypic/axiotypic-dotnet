// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Text;
using System.Text;
using Axiotypic.Numerics;
using Axiotypic.Processes;

namespace Axiotypic.DataFrames.Import;

// Each test measures the memory of the whole process, so no other test may run at the same time.
[CollectionDefinition(nameof(FixedWidthSizeTests), DisableParallelization = true)]
[Collection(nameof(FixedWidthSizeTests))]
public sealed class FixedWidthSizeTests
{
    private const int RecordLength = 1_500;
    private const int Records = 1_000_000;

    // The columns hold 8, 4, 8 and 8 bytes for each row, and the text of each site is shared.
    private const int BytesPerRow = 28;

    // Set in the process that a test starts to measure memory.
    private const string OwnProcess = "AXIOTYPIC_SIZE_TEST_PROCESS";

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task AMillionLongRecordsGiveTheSameTotalsAndMemoryFollowsTheBatch()
    {
        // The whole file is 1.5 GB. The buffer of the reader and the four columns of a batch are all that is live.
        foreach (int batchSize in (int[])[1_000, 65_536, Records])
        {
            var (totals, peak) = await ReadAsync(Records, batchSize);
            Assert.Equal(new(Records, 500_000_500_000, 990_000, 48_510_000, 499_750_000, Records / 4), totals);
            Assert.InRange(peak, 0, (2L * BytesPerRow * batchSize) + 1_000_000);
        }
    }

    // This measures the first reads of a new process. In this one, an earlier test may already have grown a buffer that the
    // reader shares between reads. The new process also turns off the telemetry of the test platform. Its first report, about
    // 30 seconds after the process starts, loads the networking libraries, and they keep about 250 KB.
    [Fact]
    [Trait("Tier", "Functional")]
    public async Task AFileTenTimesAsLongNeedsNoMoreMemory()
    {
        if (Environment.GetEnvironmentVariable(OwnProcess) is null)
        {
            string program = Path.ChangeExtension(typeof(FixedWidthSizeTests).Assembly.Location, OperatingSystem.IsWindows() ? ".exe" : null);
            string test = $"{typeof(FixedWidthSizeTests).FullName}.{nameof(AFileTenTimesAsLongNeedsNoMoreMemory)}";
            var command = new ProcessCommand(program, ["--filter-method", test])
            {
                Environment = new Dictionary<string, string?> { [OwnProcess] = "1", ["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1" },
                Timeout = TimeSpan.FromMinutes(5),
            };

            // The platform also reports failure if the filter finds no test.
            var result = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess, result.StandardOutput + result.StandardError);
            return;
        }

        var (_, small) = await ReadAsync(Records / 10, 10_000);
        var (_, large) = await ReadAsync(Records, 10_000);
        Assert.InRange(large, 0, small + 200_000);
    }

    private static async Task<(Totals Totals, long Peak)> ReadAsync(int records, int batchSize)
    {
        var token = TestContext.Current.CancellationToken;
        var id = Col.Named<long>("id");
        var age = Col.Named<NaInt<int>>("age");
        var amount = Col.Named<double>("amount");
        var site = Col.Named<string>("site");
        var layout = FixedWidthLayout.Create(RecordLength)
            .Field(id, 1, 9)
            .Field(age, 700, 2, "99")
            .Field(amount, 1_000, 6)
            .Field(site, RecordLength, 1);
        using var input = new SyntheticFile(records);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        long peak = 0;
        var totals = new Totals(0, 0, 0, 0, 0, 0);
        await foreach (var batch in FixedWidthFrames.ReadBatchesAsync(input, layout, batchSize, token).ConfigureAwait(false))
        {
            long ids = 0;
            long present = 0;
            long ages = 0;
            double amounts = 0;
            long atA = 0;
            foreach (long value in batch.Column(id).AsReadOnlySpan())
            {
                ids += value;
            }

            foreach (var value in batch.Column(age).AsReadOnlySpan())
            {
                present += value.IsNa ? 0 : 1;
                ages += value.IsNa ? 0 : (int)value;
            }

            foreach (double value in batch.Column(amount).AsReadOnlySpan())
            {
                amounts += value;
            }

            foreach (string value in batch.Column(site).AsReadOnlySpan())
            {
                atA += value == "A" ? 1 : 0;
            }

            totals = new(totals.Rows + batch.RowCount, totals.Ids + ids, totals.PresentAges + present, totals.Ages + ages,
                totals.Amounts + amounts, totals.AtA + atA);
            if (totals.Rows % (10 * (long)batchSize) == 0 || totals.Rows == records)
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true) - before);
            }

            GC.KeepAlive(batch);
        }

        return (totals, peak);
    }

    private sealed record Totals(long Rows, long Ids, long PresentAges, long Ages, double Amounts, long AtA);

    // Makes each record when the reader asks for it. The ages run from 0 to 99, and 99 means missing.
    private sealed class SyntheticFile(int records) : Stream
    {
        private readonly byte[] _record = Encoding.ASCII.GetBytes(new string('.', RecordLength) + "\n");
        private int _made;
        private int _position = RecordLength + 1;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override int Read(Span<byte> buffer)
        {
            int written = 0;
            while (written < buffer.Length)
            {
                if (_position == _record.Length)
                {
                    if (_made == records)
                    {
                        break;
                    }

                    Make(++_made);
                    _position = 0;
                }

                int count = Math.Min(buffer.Length - written, _record.Length - _position);
                _record.AsSpan(_position, count).CopyTo(buffer[written..]);
                written += count;
                _position += count;
            }

            return written;
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private void Make(int id)
        {
            _ = Utf8Formatter.TryFormat(id, _record.AsSpan(0, 9), out _, new('D', 9));
            _ = Utf8Formatter.TryFormat(id % 100, _record.AsSpan(699, 2), out _, new('D', 2));
            _ = Utf8Formatter.TryFormat(id % 1_000, _record.AsSpan(999, 3), out _, new('D', 3));
            ".25"u8.CopyTo(_record.AsSpan(1_002));
            _record[RecordLength - 1] = (byte)('A' + (id % 4));
        }
    }
}
