// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Security;
using System.Security.Principal;
using System.Text;
using CpuMonitorSample;

namespace Windows.Controls;

[TestClass]
public class CpuMonitorElevationTests
{
    [TestMethod]
    public async Task Readiness_RequiresExpectedProcessAndExactMessage()
    {
        RelaunchResult ready = await Run("READY\n", Environment.ProcessId, hasExited: false);
        ready.Ready.Should().BeTrue();
        RelaunchResult invalid = await Run("OTHER\n", Environment.ProcessId, hasExited: false);
        invalid.Ready.Should().BeFalse();
        RelaunchResult exited = await Run("READY\n", Environment.ProcessId, hasExited: true);
        exited.Ready.Should().BeFalse();
        Func<Task> mismatch = async () => await Run("READY\n", Environment.ProcessId + 1, hasExited: false);
        await mismatch.Should().ThrowAsync<IOException>();
    }

    [TestMethod]
    public async Task ReadyClient_CannotBeImpersonatedByThePipeServer()
    {
        string name = "ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N");
        using NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using NamedPipeClientStream client = ElevationRelay.CreateReadyClient(name);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        Task connected = server.WaitForConnectionAsync(timeout.Token);
        await client.ConnectAsync(timeout.Token);
        await connected;
        Task written = client.WriteAsync(new byte[1], timeout.Token).AsTask();
        await server.ReadExactlyAsync(new byte[1], timeout.Token);
        await written;
        Action open = () => server.RunAsClient(() => WindowsIdentity.GetCurrent().Dispose());

        // Windows does not let a server open an anonymous client's token.
        open.Should().Throw<SecurityException>();
    }

    [TestMethod]
    public async Task SendReady_StaysConnectedUntilTheServerReads()
    {
        string name = "ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N");
        using NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, inBufferSize: 64, outBufferSize: 0);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        Task sending = ElevationRelay.SendReadyAsync(name, timeout.Token);
        await server.WaitForConnectionAsync(timeout.Token);
        await Task.Delay(200, timeout.Token);
        sending.IsCompleted.Should().BeFalse();
        await server.ReadExactlyAsync(new byte[6], timeout.Token);
        await sending;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SendReady_AllowsTheServerToCloseFirst(bool read)
    {
        for (int i = 0; i < 10; i++)
        {
            string name = "ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N");
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            Task sending;
            using (NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, inBufferSize: 64, outBufferSize: 0))
            {
                sending = ElevationRelay.SendReadyAsync(name, timeout.Token);
                await server.WaitForConnectionAsync(timeout.Token);
                await server.ReadExactlyAsync(new byte[read ? 6 : 1], timeout.Token);
            }

            await sending;
        }
    }

    [TestMethod]
    public void WaitForReady_DoesNotResumeThroughTheCallersContext()
    {
        // Closing the window stops its dispatcher, whose context then throws from Post.
        SynchronizationContext? original = SynchronizationContext.Current;
        CountingContext context = new();
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            using NamedPipeServerStream server = new("ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N"),
                PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using CancellationTokenSource closing = new();
            Task<RelaunchResult> waiting = ElevationRelay.WaitForReadyAsync(
                server, Environment.ProcessId, () => false, closing.Token);
            closing.Cancel();
            Action wait = () => waiting.Wait(TimeSpan.FromSeconds(5));
            wait.Should().Throw<AggregateException>().WithInnerException<OperationCanceledException>();
            context.Posts.Should().Be(0);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
    }

    [TestMethod]
    public async Task MissingReadiness_CanBeCanceledWithoutReportingSuccess()
    {
        string name = "ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N");
        using NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        Func<Task> wait = () => ElevationRelay.WaitForReadyAsync(server, Environment.ProcessId, () => false, canceled.Token);
        await wait.Should().ThrowAsync<OperationCanceledException>();
    }

    private sealed class CountingContext : SynchronizationContext
    {
        private int _posts;

        internal int Posts => Volatile.Read(ref _posts);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            Interlocked.Increment(ref _posts);
            base.Post(callback, state);
        }
    }

    private static async Task<RelaunchResult> Run(string message, int expectedProcess, bool hasExited)
    {
        string name = "ThirtyTwo.CpuMonitor.Test." + Guid.NewGuid().ToString("N");
        using NamedPipeServerStream server = new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using NamedPipeClientStream client = ElevationRelay.CreateReadyClient(name);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        Task<RelaunchResult> waiting = ElevationRelay.WaitForReadyAsync(server, expectedProcess, () => hasExited, timeout.Token);
        await client.ConnectAsync(timeout.Token);
        if (expectedProcess != Environment.ProcessId)
        {
            return await waiting;
        }

        await client.WriteAsync(Encoding.ASCII.GetBytes(message), timeout.Token);
        return await waiting;
    }
}
