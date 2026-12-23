// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace CpuMonitorSample;

[JsonSerializable(typeof(DiagnosticReport))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal partial class DiagnosticJsonContext : JsonSerializerContext;
