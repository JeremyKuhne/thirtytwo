// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace CpuMonitorSample;

internal static class ElevationRelay
{
    private const string Prefix = "ThirtyTwo.CpuMonitor.";

    internal static bool IsElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static bool IsValidPipeName(string name)
        => name.StartsWith(Prefix, StringComparison.Ordinal) && name.Length == Prefix.Length + 64
            && name.AsSpan(Prefix.Length).IndexOfAnyExcept("0123456789ABCDEF".AsSpan()) < 0;

    internal static async Task<RelaunchResult> RelaunchAsync(SampleOptions options, CancellationToken cancellationToken)
    {
        if (IsElevated())
        {
            return new(false, "This instance is already elevated; no relaunch loop is permitted.");
        }

        if (Environment.ProcessPath is not { } executable || !Path.IsPathFullyQualified(executable)
            || string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, "Run the sample's apphost or published executable before requesting elevated relaunch.");
        }

        string pipeName = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using NamedPipeServerStream pipe = new(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        ProcessStartInfo start = new(executable) { UseShellExecute = true, Verb = "runas" };
        foreach (string argument in options.RelaunchArguments(pipeName))
        {
            start.ArgumentList.Add(argument);
        }

        RelaunchResult? failure = TryStart(start, Process.Start, out Process? child);
        if (failure is not null)
        {
            return failure;
        }

        using (child)
        using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                return await WaitForReadyAsync(pipe, child!.Id, () => child.HasExited, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new(false, "Elevated startup was not confirmed within 30 seconds; the original remains open.");
            }
            catch (IOException error)
            {
                return new(false, $"Elevated startup confirmation failed: {error.Message}");
            }
            catch (Win32Exception error)
            {
                return new(false, $"Elevated startup verification failed ({error.NativeErrorCode}): {error.Message}");
            }
        }
    }

    internal static RelaunchResult? TryStart(ProcessStartInfo start, Func<ProcessStartInfo, Process?> launch, out Process? child)
    {
        child = null;
        try
        {
            child = launch(start);
            return child is null
                ? new(false, "Windows did not return a child process; the original instance remains open.")
                : null;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            return new(false, "Elevation was canceled. This instance is still running.");
        }
        catch (Win32Exception error)
        {
            return new(false, $"Elevated relaunch failed ({error.NativeErrorCode}): {error.Message}");
        }
    }

    internal static async Task<RelaunchResult> WaitForReadyAsync(
        NamedPipeServerStream pipe, int expectedProcessId, Func<bool> hasExited, CancellationToken token)
    {
        await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
        VerifyClient(pipe, expectedProcessId);
        byte[] message = new byte[6];
        await pipe.ReadExactlyAsync(message, token).ConfigureAwait(false);
        if (!message.AsSpan().SequenceEqual("READY\n"u8))
        {
            return new(false, "The replacement sent an invalid startup confirmation; the original remains open.");
        }

        return hasExited()
            ? new(false, "The replacement exited during startup; the original remains open.")
            : new(true, "The elevated replacement confirmed successful startup.");
    }

    internal static async Task ConfirmReadyAsync(string pipeName, CancellationToken cancellationToken)
    {
        if (!IsValidPipeName(pipeName) || !IsElevated())
        {
            throw new InvalidOperationException("Startup confirmation requires an elevated replacement and a valid pipe name.");
        }

        await SendReadyAsync(pipeName, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task SendReadyAsync(string pipeName, CancellationToken cancellationToken)
    {
        using NamedPipeClientStream pipe = CreateReadyClient(pipeName);
        await pipe.ConnectAsync(10000, cancellationToken).ConfigureAwait(false);
        await pipe.WriteAsync(Encoding.ASCII.GetBytes("READY\n"), cancellationToken).ConfigureAwait(false);

        // Stay connected until the original has read the message. It verifies this process just before reading.
        try
        {
            await Task.Run(pipe.WaitForPipeDrain, cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The original closes its end as soon as it has read the message, or if it rejected this process or
            // stopped waiting. It reports those failures itself and stays open.
        }
    }

    /// <summary>
    ///  Creates the replacement's end of the startup confirmation pipe.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   <see cref="PipeOptions.CurrentUserOnly"/> can't be used here. It requires the pipe's owner to match this
    ///   process's default owner, which differs between the elevated and unelevated processes of one user. The
    ///   original's end still allows only the current user. Anonymous impersonation keeps whoever created the pipe
    ///   from acting as this elevated process.
    ///  </para>
    /// </remarks>
    internal static NamedPipeClientStream CreateReadyClient(string pipeName)
        => new(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);

    private static unsafe void VerifyClient(NamedPipeServerStream pipe, int expectedProcessId)
    {
        uint processId;
        HANDLE handle = new((void*)pipe.SafePipeHandle.DangerousGetHandle());
        if (!PInvoke.GetNamedPipeClientProcessId(handle, &processId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        GC.KeepAlive(pipe);
        if (processId != checked((uint)expectedProcessId))
        {
            throw new IOException("Startup confirmation came from a different process.");
        }
    }
}
