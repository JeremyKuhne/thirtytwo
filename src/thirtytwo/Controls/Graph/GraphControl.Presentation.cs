// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using System.Globalization;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.DirectWrite;

namespace Windows;

public partial class GraphControl
{
    private CultureInfo _formatCulture = CultureInfo.ReadOnly((CultureInfo)CultureInfo.CurrentCulture.Clone());
    private TextFormat? _textFormat;
    private List<(GraphAnnotation Annotation, TextLayout Layout)> _annotationLayouts = [];
    private GraphLayout _layout = new(RectangleF.Empty, [], []);
    private GraphRange _range;
    private bool _presentationDirty = true;
    private bool _formatting;

    private TextFormat GetGraphTextFormat()
    {
        ObjectDisposedException.ThrowIf(Disposed || _closing || Handle.IsNull, this);
        return _textFormat ??= new(this.GetFontHandle(), DrawTextFormat.SingleLine, this.GetDpi());
    }

    private SizeF MeasureText(string text)
    {
        using TextLayout layout = new(text, GetGraphTextFormat(), 1_000_000, 1_000_000);
        SizeF size = layout.Measure();
        if (!float.IsFinite(size.Width) || !float.IsFinite(size.Height) || size.Width < 0 || size.Height < 0)
        {
            throw new InvalidOperationException("DirectWrite returned invalid graph text metrics.");
        }

        return size;
    }

    private void EnsurePresentation(RectangleF bounds, float scale)
    {
        if (!_presentationDirty)
        {
            return;
        }

        _formatting = true;
        try
        {
            GraphRange range = GraphMapping.ResolveRange(_history, out bool hasData);
            Dictionary<string, SizeF> measured = new(StringComparer.Ordinal);
            GraphLayout layout = GraphLayoutBuilder.Build(_history, _series, bounds, range, hasData,
                MeasureText("Ag").Height, scale, _formatCulture, Measure);
            List<(GraphAnnotation Annotation, TextLayout Layout)> textLayouts = [];
            try
            {
                foreach (GraphAnnotation annotation in layout.Annotations)
                {
                    textLayouts.Add((annotation, new TextLayout(annotation.Text, GetGraphTextFormat(), annotation.Bounds.Size)));
                }
            }
            catch
            {
                foreach (var item in textLayouts)
                {
                    item.Layout.Dispose();
                }

                throw;
            }

            DisposeAnnotationLayouts();
            _annotationLayouts = textLayouts;
            _geometryDirty |= layout.Plot != _layout.Plot;
            _layout = layout;
            _range = range;
            _presentationDirty = false;

            SizeF Measure(string text)
            {
                if (!measured.TryGetValue(text, out SizeF size))
                {
                    size = MeasureText(text);
                    measured.Add(text, size);
                }

                return size;
            }
        }
        finally
        {
            _formatting = false;
        }
    }

    private void DrawAnnotations()
    {
        foreach (var item in _annotationLayouts)
        {
            GraphAnnotation annotation = item.Annotation;
            if (annotation.SeriesIndex >= 0)
            {
                int index = annotation.SeriesIndex;
                float y = annotation.Bounds.Top + (annotation.Bounds.Height / 2);
                _strokes[index]!.DrawLine(RenderTarget,
                    new(annotation.Bounds.Left - 18, y), new(annotation.Bounds.Left - 4, y),
                    _lineBrushes[index]!, _series[index].StrokeWidth);
            }

            RenderTarget.DrawTextLayout(annotation.Bounds.Location, item.Layout, _textBrush!, DrawTextOptions.Clip);
        }
    }

    private void DisposeAnnotationLayouts()
    {
        foreach (var item in _annotationLayouts)
        {
            item.Layout.Dispose();
        }

        _annotationLayouts.Clear();
    }

    private void ResetTextFormat()
    {
        HideHover();
        _hoverWindow?.InvalidateText();
        DisposeAnnotationLayouts();
        _textFormat?.Dispose();
        _textFormat = null;
        _presentationDirty = true;
        _geometryDirty = true;
    }

    private void DisposePresentation()
    {
        _hoverWindow?.Dispose();
        _hoverWindow = null;
        DisposeAnnotationLayouts();
        _textFormat?.Dispose();
        _textFormat = null;
    }
}
