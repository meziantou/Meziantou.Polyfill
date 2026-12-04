using System.Threading.Tasks;
using System.Threading;
using System.Reflection;
using System.Diagnostics;
using System;

static partial class PolyfillExtensions
{
    public static async Task WaitForExitAsync(this Process target, CancellationToken cancellationToken = default)
    {
        // https://source.dot.net/#System.Diagnostics.Process/System/Diagnostics/Process.cs,b6a5b00714a61f06
        // Because the process has already started by the time this method is called,
        // we're in a race against the process to set up our exit handlers before the process
        // exits. As a result, there are several different flows that must be handled:
        //
        // CASE 1: WE ENABLE EVENTS
        // This is the "happy path". In this case we enable events.
        //
        // CASE 1.1: PROCESS EXITS OR IS CANCELED AFTER REGISTERING HANDLER
        // This case continues the "happy path". The process exits or waiting is canceled after
        // registering the handler and no special cases are needed.
        //
        // CASE 1.2: PROCESS EXITS BEFORE REGISTERING HANDLER
        // It's possible that the process can exit after we enable events but before we reigster
        // the handler. In that case we must check for exit after registering the handler.
        //
        //
        // CASE 2: PROCESS EXITS BEFORE ENABLING EVENTS
        // The process may exit before we attempt to enable events. In that case EnableRaisingEvents
        // will throw an exception like this:
        //     System.InvalidOperationException : Cannot process request because the process (42) has exited.
        // In this case we catch the InvalidOperationException. If the process has exited, our work
        // is done and we return. If for any reason (now or in the future) enabling events fails
        // and the process has not exited, bubble the exception up to the user.
        //
        //
        // CASE 3: USER ALREADY ENABLED EVENTS
        // In this case the user has already enabled raising events. Re-enabling events is a no-op
        // as the value hasn't changed. However, no-op also means that if the process has already
        // exited, EnableRaisingEvents won't throw an exception.
        //
        // CASE 3.1: PROCESS EXITS OR IS CANCELED AFTER REGISTERING HANDLER
        // (See CASE 1.1)
        //
        // CASE 3.2: PROCESS EXITS BEFORE REGISTERING HANDLER
        // (See CASE 1.2)
        if (!target.HasExited)
        {
            // Early out for cancellation before doing more expensive work
            cancellationToken.ThrowIfCancellationRequested();
        }
        try
        {
            // CASE 1: We enable events
            // CASE 2: Process exits before enabling events (and throws an exception)
            // CASE 3: User already enabled events (no-op)
            target.EnableRaisingEvents = true;
        }
        catch (InvalidOperationException)
        {
            // CASE 2: If the process has exited, our work is done, otherwise bubble the
            // exception up to the user
            if (target.HasExited)
            {
                // Wait until output streams have been drained
                await WaitUntilOutputEOF(target, cancellationToken).ConfigureAwait(false);
                return;
            }
            throw;
        }
        var tcs = new TaskCompletionSourceWithCancellation<bool>();
        void Handler(object? s, EventArgs e) => tcs.TrySetResult(true);
        target.Exited += Handler;
        try
        {
            // CASE 1.2 & CASE 3.2: Handle race where the process exits before registering the handler
            if (!target.HasExited)
            {
                // CASE 1.1 & CASE 3.1: Process exits or is canceled here
                await tcs.WaitWithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }

            // Wait until output streams have been drained
            await WaitUntilOutputEOF(target, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            target.Exited -= Handler;
        }

        // .NET Framework has no public way to await the end of output.
        // A pool thread blocks in WaitForExit(), and the token can still cancel the wait.
        static async Task WaitUntilOutputEOF(Process target, CancellationToken cancellationToken)
        {
            // Like .NET, finish at once when no output is left to read
            if (!ProcessOutputReaders.HasPendingOutput(target))
            {
                return;
            }

            var eof = new TaskCompletionSourceWithCancellation<bool>();
            _ = Task.Run(() => target.WaitForExit()).ContinueWith(
                static (task, state) =>
                {
                    var source = (TaskCompletionSource<bool>)state!;
                    if (task.Exception is not null)
                    {
                        source.TrySetException(task.Exception.InnerExceptions);
                    }
                    else
                    {
                        source.TrySetResult(true);
                    }
                },
                eof,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            await eof.WaitWithCancellationAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

file static class ProcessOutputReaders
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    // .NET Framework names the readers output and error, .NET uses _output and _error
    private static readonly FieldInfo? OutputField = typeof(Process).GetField("output", Flags) ?? typeof(Process).GetField("_output", Flags);
    private static readonly FieldInfo? ErrorField = typeof(Process).GetField("error", Flags) ?? typeof(Process).GetField("_error", Flags);

    // .NET Framework sets eofEvent at the end of output, .NET completes its EOF task
    private static readonly FieldInfo? EofEventField = OutputField?.FieldType.GetField("eofEvent", Flags);
    private static readonly PropertyInfo? EofProperty = OutputField?.FieldType.GetProperty("EOF", Flags);

    public static bool HasPendingOutput(Process process)
    {
        // Assume output is pending when the readers can't be found
        if (OutputField is null || ErrorField is null || (EofEventField is null && EofProperty is null))
        {
            return true;
        }

        return IsPending(OutputField.GetValue(process)) || IsPending(ErrorField.GetValue(process));
    }

    private static bool IsPending(object? reader)
    {
        if (reader is null)
        {
            return false;
        }

        if (EofEventField is not null)
        {
            // WaitForExit() closes and clears the event once output has ended
            try
            {
                return EofEventField.GetValue(reader) is ManualResetEvent eofEvent && !eofEvent.WaitOne(0);
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        return EofProperty?.GetValue(reader) is not Task { IsCompleted: true };
    }
}

file sealed class TaskCompletionSourceWithCancellation<T> : TaskCompletionSource<T>
{
    private CancellationToken _cancellationToken;
    public TaskCompletionSourceWithCancellation() : base(TaskCreationOptions.RunContinuationsAsynchronously)
    {
    }
    private void OnCancellation()
    {
        TrySetCanceled(_cancellationToken);
    }
#if NETCOREAPP3_1_OR_GREATER
    public async ValueTask<T> WaitWithCancellationAsync(CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        await using (cancellationToken.UnsafeRegister(s => ((TaskCompletionSourceWithCancellation<T>)s!).OnCancellation(), this))
        {
            return await Task.ConfigureAwait(false);
        }
    }
#else
        public async Task<T> WaitWithCancellationAsync(CancellationToken cancellationToken)
        {
            _cancellationToken = cancellationToken;
            using (cancellationToken.Register(s => ((TaskCompletionSourceWithCancellation<T>)s!).OnCancellation(), this))
            {
                return await Task.ConfigureAwait(false);
            }
        }
#endif
}