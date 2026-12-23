// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace IntegrationHost;

internal sealed unsafe class ScenarioReporter(EnvironmentScenario scenario)
{
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    internal void Write(string eventName, HWND window = default, string? message = null)
    {
        ScenarioEvent scenarioEvent = new(
            ScenarioArguments.GetName(scenario),
            eventName,
            DateTimeOffset.UtcNow,
            Environment.ProcessId,
            PInvoke.GetCurrentThreadId(),
            window.IsNull ? 0 : (long)window.Value,
            message);
        Console.Out.WriteLine(JsonSerializer.Serialize(scenarioEvent, s_jsonOptions));
        Console.Out.Flush();
    }

    /// <summary>
    ///  Reports that <paramref name="window"/> is ready, then waits for the harness to inspect it.
    /// </summary>
    internal void WriteReady(HWND window)
    {
        Write("ready", window);

        // The harness inspects the window when it sees this event, then writes a line to standard input. Without the
        // wait, scenarios that close their own window could do so first. Don't wait when run from a console.
        if (Console.IsInputRedirected)
        {
            Console.In.ReadLine();
        }
    }
}