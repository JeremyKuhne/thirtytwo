// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32.Graphics.Direct2D;

namespace Windows.Controls;

[TestClass]
[DoNotParallelize]
public class GraphControlThemeTests
{
    [STATestMethod]
    public void ExistingGraph_RecreatesAppearanceAfterApplicationThemeChange()
    {
        ApplicationColorMode original = Application.ColorMode;
        try
        {
            Application.ColorMode = ApplicationColorMode.Light;
            using Window window = new(new Rectangle(0, 0, 320, 240));
            using GraphControl graph = new(new Rectangle(0, 0, 240, 120), window);
            graph.Configure(new(), [new() { Key = "auto" }, new() { Key = "custom", Color = Color.Red }]);
            graph.AppendFrame(DateTimeOffset.UnixEpoch, [25, 50]);
            graph.SendMessage(MessageType.Paint);
            dynamic accessor = graph.TestAccessor.Dynamic;
            Color light = ((SolidColorBrush?[])accessor._lineBrushes)[0]!.Color;
            Application.ColorMode = ApplicationColorMode.Dark;
            ((bool)accessor._appearanceDirty).Should().BeTrue();
            graph.SendMessage(MessageType.Paint);
            Color dark = ((SolidColorBrush?[])accessor._lineBrushes)[0]!.Color;
            if (!Application.CurrentColorState.IsHighContrast)
            {
                dark.Should().NotBe(light);
                ((SolidColorBrush?[])accessor._lineBrushes)[1]!.Color.ToArgb().Should().Be(Color.Red.ToArgb());
            }

            graph.FrameCount.Should().Be(1);
            ((bool)accessor._appearanceDirty).Should().BeFalse();
        }
        finally
        {
            Application.ColorMode = original;
        }
    }
}
