// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Windows;

/// <summary>
///  Describes a finite raw tick value and its normalized vertical position.
/// </summary>
/// <param name="Value">The raw axis value.</param>
/// <param name="Position">Zero at the minimum and one at the maximum.</param>
internal readonly record struct GraphTick(double Value, double Position);
