// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Pipelines;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Axiotypic.Processes;

/// <summary>Reads a program's output on a thread of its own, and holds it until the run asks for it.</summary>
/// <remarks>
/// <para>
/// This is for Windows. An asynchronous read ends on a thread of the thread pool. On a busy computer, Windows can make that
/// thread wait for a processor each time, for 60 to 220 milliseconds. The program waits too, because Windows holds little of
/// what it writes. So a run took minutes to read 16 MB. Windows lets a thread that waits for its own read go on at once.
/// </para>
/// <para>The run has to wait for a processor too, but it then gets all that the thread has read since.</para>
/// </remarks>
internal sealed partial class ReadThread : IAsyncDisposable
{
    /// <summary>How much is held before the thread stops reading, so that a slow run makes the program wait.</summary>
    public const int BufferSize = 1024 * 1024;

    /// <summary>The most bytes that are read at a time.</summary>
    public const int ReadSize = 64 * 1024;

    private static readonly TimeSpan s_retryInterval = TimeSpan.FromMilliseconds(10);

    private readonly Pipe _pipe = new(new PipeOptions(
        pauseWriterThreshold: BufferSize, resumeWriterThreshold: BufferSize / 2, minimumSegmentSize: ReadSize, useSynchronizationContext: false));

    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action _interrupt;
    private volatile bool _isStopping;

    // Set before the pipe ends. The pipe would throw it at once, and lose what it still holds.
    private Exception? _failure;

    /// <param name="stream">What to read. It stays open.</param>
    /// <param name="interrupt">Ends a read that is going on, if there is one.</param>
    public ReadThread(Stream stream, Action interrupt)
    {
        _interrupt = interrupt;
        Output = new HeldStream(this, _pipe.Reader.AsStream(leaveOpen: true));
        // The caller's code never runs on it, and it must not keep this program running.
        new Thread(() => Read(stream)) { IsBackground = true, Name = "Axiotypic.Processes output" }.Start();
    }

    /// <summary>What the thread has read. An exception from the stream comes after everything before it.</summary>
    public Stream Output { get; }

    /// <summary>Starts to read the output or the error of a program.</summary>
    [SupportedOSPlatform("windows")]
    public static ReadThread Start(StreamReader reader)
    {
        var stream = (FileStream)reader.BaseStream;
        return new ReadThread(stream, () => _ = CancelIoEx(stream.SafeFileHandle, 0));
    }

    /// <summary>Stops the thread, even in the middle of a read, and waits for its end.</summary>
    public async ValueTask DisposeAsync()
    {
        _isStopping = true;
        // The thread may be waiting for room.
        await _pipe.Reader.CompleteAsync().ConfigureAwait(false);
        while (!_end.Task.IsCompleted)
        {
            // The thread can be just about to read, and then there is nothing to interrupt yet.
            _interrupt();
            try
            {
                await _end.Task.WaitAsync(s_retryInterval).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Try again.
            }
        }
    }

    private void Read(Stream stream)
    {
        try
        {
            while (!_isStopping && stream.Read(_pipe.Writer.GetSpan(ReadSize)[..ReadSize]) is > 0 and var count)
            {
                _pipe.Writer.Advance(count);
                // This waits if there is no room. The thread has nothing else to do.
                if (_pipe.Writer.FlushAsync().AsTask().GetAwaiter().GetResult().IsCompleted)
                {
                    break;
                }
            }
        }
#pragma warning disable CA1031 // The run gets it with the output. On this thread, it would end the process.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _failure = exception;
        }

        _pipe.Writer.Complete();
        _end.SetResult();
    }

    // This ends a read that waits on another thread too. .NET has no method for it.
    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool CancelIoEx(SafeHandle handle, nint overlapped);

    /// <summary>Gives what the thread has read, and then the exception that ended it, if there was one.</summary>
    private sealed class HeldStream(ReadThread thread, Stream held) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await held.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count is 0 && !buffer.IsEmpty && thread._failure is { } failure)
            {
                ExceptionDispatchInfo.Throw(failure);
            }

            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
