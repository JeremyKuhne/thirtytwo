// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Windows;

namespace CpuMonitorSample;

internal sealed record SampleOptions(
    SampleMode Mode = SampleMode.Live,
    ApplicationColorMode Theme = ApplicationColorMode.System,
    string Culture = "en-US",
    bool CustomColors = false,
    bool Paused = false,
    string? ReadyPipe = null,
    string? Report = null,
    bool Probe = false,
    bool SmokeTest = false,
    int? RunSeconds = null)
{
    internal static SampleOptions Parse(string[] arguments)
    {
        SampleOptions result = new();
        for (int i = 0; i < arguments.Length; i++)
        {
            string argument = arguments[i];
            switch (argument)
            {
                case "--mode":
                    result = result with { Mode = ParseEnum<SampleMode>(Next()) };
                    break;
                case "--theme":
                    result = result with { Theme = ParseEnum<ApplicationColorMode>(Next()) };
                    break;
                case "--culture":
                    string culture = Next();
                    _ = CultureInfo.GetCultureInfo(culture);
                    if (culture is not ("en-US" or "fr-FR" or "de-DE"))
                    {
                        throw new ArgumentException("The sample culture selector supports en-US, fr-FR, and de-DE.");
                    }
                    result = result with { Culture = culture };
                    break;
                case "--custom-colors":
                    result = result with { CustomColors = true };
                    break;
                case "--paused":
                    result = result with { Paused = true };
                    break;
                case "--ready-pipe":
                    string pipe = Next();
                    if (!ElevationRelay.IsValidPipeName(pipe))
                    {
                        throw new ArgumentException("Invalid elevated-startup pipe name.");
                    }

                    result = result with { ReadyPipe = pipe };
                    break;
                case "--report":
                    result = result with { Report = Path.GetFullPath(Next()) };
                    break;
                case "--probe":
                    result = result with { Probe = true };
                    break;
                case "--smoke-test":
                    result = result with { SmokeTest = true };
                    break;
                case "--run-seconds":
                    if (!int.TryParse(Next(), CultureInfo.InvariantCulture, out int seconds) || seconds is < 2 or > 60)
                    {
                        throw new ArgumentException("--run-seconds must be between 2 and 60.");
                    }

                    result = result with { RunSeconds = seconds };
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {argument}");
            }

            string Next()
            {
                if (++i >= arguments.Length)
                {
                    throw new ArgumentException($"{argument} requires a value.");
                }

                return arguments[i];
            }
        }

        if ((result.Probe ? 1 : 0) + (result.SmokeTest ? 1 : 0) + (result.RunSeconds.HasValue ? 1 : 0) > 1)
        {
            throw new ArgumentException("Choose only one of --probe, --smoke-test, and --run-seconds.");
        }

        if ((result.Probe || result.SmokeTest || result.RunSeconds.HasValue) && result.Report is null)
        {
            throw new ArgumentException("Diagnostic modes require --report <new-file.json>.");
        }

        return result;
    }

    internal string[] RelaunchArguments(string pipe)
    {
        if (!ElevationRelay.IsValidPipeName(pipe))
        {
            throw new ArgumentException("Invalid elevated-startup pipe name.", nameof(pipe));
        }

        List<string> arguments = ["--mode", Mode.ToString(), "--theme", Theme.ToString(), "--culture", Culture, "--ready-pipe", pipe];
        if (CustomColors)
        {
            arguments.Add("--custom-colors");
        }

        if (Paused)
        {
            arguments.Add("--paused");
        }

        return arguments.ToArray();
    }

    private static T ParseEnum<T>(string text) where T : struct, Enum
        => Enum.TryParse(text, ignoreCase: true, out T value) && Enum.IsDefined(value)
            ? value
            : throw new ArgumentException($"Unknown {typeof(T).Name}: {text}");
}
