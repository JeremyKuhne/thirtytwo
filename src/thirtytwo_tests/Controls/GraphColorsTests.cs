// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;

namespace Windows.Controls;

[TestClass]
public class GraphColorsTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DefaultSeries_HaveRequiredContrastAgainstDefaultBackground(bool dark)
    {
        ApplicationColorState state = State(dark);
        GraphSeriesOptions series = new() { Key = "value" };
        Color background = GraphColors.Background(state, new());
        for (int i = 0; i < 8; i++)
        {
            Color stroke = GraphColors.Series(state, series, i);
            double first = Luminance(stroke);
            double second = Luminance(background);
            double contrast = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
            contrast.Should().BeGreaterThanOrEqualTo(3);
        }
    }

    [TestMethod]
    public void HighContrast_OverridesColorsWithoutMutatingSettings()
    {
        GraphOptions options = new() { BackgroundColor = Color.Red, GridColor = Color.Green, BorderColor = Color.Blue };
        GraphSeriesOptions series = new() { Key = "value", Color = Color.Purple };
        ApplicationColorState highContrast = State(false, highContrast: true);
        GraphColors.Background(highContrast, options).Should().Be(highContrast.Palette.WindowBackground);
        GraphColors.Grid(highContrast, options).Should().Be(highContrast.Palette.WindowForeground);
        GraphColors.Border(highContrast, options).Should().Be(highContrast.Palette.Border);
        GraphColors.Series(highContrast, series, 0).Should().Be(highContrast.Palette.WindowForeground);

        ApplicationColorState light = State(false);
        GraphColors.Background(light, options).Should().Be(Color.Red);
        GraphColors.Grid(light, options).Should().Be(Color.Green);
        GraphColors.Border(light, options).Should().Be(Color.Blue);
        GraphColors.Series(light, series, 0).Should().Be(Color.Purple);
    }

    [TestMethod]
    public void AutomaticColors_ChangeWithThemeWhileOverridesStayFixed()
    {
        GraphSeriesOptions automatic = new() { Key = "automatic" };
        GraphSeriesOptions custom = new() { Key = "custom", Color = Color.Orange };
        GraphColors.Series(State(false), automatic, 0).Should().NotBe(GraphColors.Series(State(true), automatic, 0));
        GraphColors.Series(State(false), custom, 0).Should().Be(Color.Orange);
        GraphColors.Series(State(true), custom, 0).Should().Be(Color.Orange);
    }

    private static ApplicationColorState State(bool dark, bool highContrast = false)
        => new(ApplicationColorMode.System, dark, highContrast, false, false, 1,
            ApplicationColorPalette.Create(dark, highContrast));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TextAndHoverRoles_HaveRequiredDefaultContrast(bool dark)
    {
        ApplicationColorState state = State(dark);
        GraphOptions options = new();
        double text = Contrast(GraphColors.Text(state, options), GraphColors.Background(state, options));
        double popup = Contrast(GraphColors.TooltipText(state, options), GraphColors.TooltipBackground(state, options));
        double crosshair = Contrast(GraphColors.Crosshair(state, options), GraphColors.Background(state, options));
        text.Should().BeGreaterThanOrEqualTo(4.5);
        popup.Should().BeGreaterThanOrEqualTo(4.5);
        crosshair.Should().BeGreaterThanOrEqualTo(3);

        static double Contrast(Color first, Color second)
        {
            double a = Luminance(first);
            double b = Luminance(second);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }
    }

    [TestMethod]
    public void HighContrast_OverridesTextAndHoverRoles()
    {
        ApplicationColorState state = State(false, highContrast: true);
        GraphOptions options = new()
        {
            TextColor = Color.Red,
            CrosshairColor = Color.Green,
            TooltipTextColor = Color.Blue,
            TooltipBackgroundColor = Color.Purple
        };
        GraphColors.Text(state, options).Should().Be(state.Palette.WindowForeground);
        GraphColors.Crosshair(state, options).Should().Be(state.Palette.WindowForeground);
        GraphColors.TooltipText(state, options).Should().Be(state.Palette.ControlForeground);
        GraphColors.TooltipBackground(state, options).Should().Be(state.Palette.ControlBackground);
    }

    private static double Luminance(Color color)
    {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));

        static double Channel(byte channel)
        {
            double value = channel / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
