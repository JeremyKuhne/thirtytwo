// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Describes one shared position and one nullable value per graph series.
/// </summary>
/// <param name="Timestamp">Required in time mode; must be absent in sample mode.</param>
/// <param name="Values">Values in series order. Null means missing; nonfinite values are invalid.</param>
/// <remarks>
///  <para>
///   Ingestion copies values. Do not mutate their backing storage concurrently with ingestion.
///  </para>
/// </remarks>
public readonly record struct GraphFrame(DateTimeOffset? Timestamp, ReadOnlyMemory<double?> Values);
