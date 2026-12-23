// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows;

/// <summary>
///  Describes one already-elided annotation and its clipping rectangle.
/// </summary>
/// <param name="Text">The display text.</param>
/// <param name="Bounds">The available text box in DIPs.</param>
/// <param name="SeriesIndex">The series whose stroke sample precedes the text, or minus one.</param>
internal sealed record GraphAnnotation(string Text, RectangleF Bounds, int SeriesIndex = -1);
