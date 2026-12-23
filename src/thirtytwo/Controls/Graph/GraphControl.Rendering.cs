// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Win32.Graphics.Direct2D;

namespace Windows;

public partial class GraphControl
{
    private GraphPath?[] _linePaths = [];
    private GraphPath?[] _areaPaths = [];
    private GraphMesh?[] _areaMeshes = [];
    private GraphStroke?[] _strokes = [];
    private SolidColorBrush?[] _lineBrushes = [];
    private SolidColorBrush?[] _fillBrushes = [];
    private SolidColorBrush? _gridBrush;
    private SolidColorBrush? _borderBrush;
    private SolidColorBrush? _textBrush;
    private SolidColorBrush? _crosshairBrush;
    private bool _geometryDirty = true;
    private bool _appearanceDirty = true;

    /// <inheritdoc/>
    protected override void RenderTargetCreated()
    {
        DisposeBrushes();
        _appearanceDirty = true;
        if (_areaMeshes.Length > 0)
        {
            // Meshes belong to the previous target; paths belong to the factory and survive.
            DisposeArray(ref _areaMeshes);
            _geometryDirty = true;
        }

        RenderTarget.SetDpi(this.GetDpi());
        this.Invalidate();
        base.RenderTargetCreated();
    }

    /// <inheritdoc/>
    protected override void OnPaint()
    {
        if (Disposed || _closing || Handle.IsNull)
        {
            return;
        }

        StopRefreshTimer();
        _dataInvalidated = false;
        _nextRefresh = GetNextRefresh(Stopwatch.GetTimestamp(), _nextRefresh);
        ApplicationColorState state = Application.CurrentColorState;
        RenderTarget.Clear(GraphColors.Background(state, _history.Options));
        Size pixels = this.GetClientRectangle().Size;
        float scale = this.GetDpi() / 96f;
        RectangleF client = new(0.5f / scale, 0.5f / scale,
            Math.Max(0, pixels.Width - 1) / scale, Math.Max(0, pixels.Height - 1) / scale);
        if (client.Width <= 0 || client.Height <= 0)
        {
            HideHover();
            base.OnPaint();
            return;
        }

        EnsurePresentation(client, scale);
        if (Disposed || _closing || Handle.IsNull)
        {
            return;
        }

        RectangleF plot = _layout.Plot;
        if (_appearanceDirty)
        {
            RebuildAppearance(state);
        }

        if (_geometryDirty)
        {
            RebuildPaths(plot, Math.Max(1, (int)Math.Ceiling(plot.Width * scale)));
        }

        RenderTarget.PushAxisAlignedClip(plot);
        try
        {
            if (_history.Options.ShowGrid ?? _history.Options.Presentation == GraphPresentation.Full)
            {
                DrawGrid(plot, scale);
            }

            if (!state.IsHighContrast)
            {
                for (int i = 0; i < _series.Length; i++)
                {
                    if (_series[i].ShowFill)
                    {
                        _areaPaths[i]?.Fill(RenderTarget, _fillBrushes[i]!);
                        _areaMeshes[i]?.Fill(RenderTarget, _fillBrushes[i]!);
                    }
                }
            }

            for (int i = 0; i < _series.Length; i++)
            {
                if (_series[i].ShowLine)
                {
                    _linePaths[i]?.Draw(RenderTarget, _lineBrushes[i]!, _series[i].StrokeWidth, _strokes[i]!);
                }
            }
        }
        finally
        {
            RenderTarget.PopAxisAlignedClip();
        }

        if (_history.Options.ShowBorder)
        {
            RenderTarget.DrawRectangle(plot, _borderBrush!, 1 / scale);
        }

        DrawAnnotations();
        DrawHover(plot, scale);
        base.OnPaint();
    }

    private void DrawGrid(RectangleF plot, float scale)
    {
        int columns = Math.Max(1, (int)Math.Round(plot.Width / 48));
        for (int i = 1; i < columns; i++)
        {
            float x = Snap(plot.Left + (plot.Width * i / columns), scale);
            RenderTarget.DrawLine(new(x, plot.Top), new(x, plot.Bottom), _gridBrush!, 1 / scale);
        }

        foreach (GraphTick tick in _layout.Ticks)
        {
            if (tick.Position <= 0 || tick.Position >= 1)
            {
                continue;
            }

            float y = Snap(plot.Bottom - ((float)tick.Position * plot.Height), scale);
            RenderTarget.DrawLine(new(plot.Left, y), new(plot.Right, y), _gridBrush!, 1 / scale);
        }

        static float Snap(float coordinate, float dpiScale) => (MathF.Floor(coordinate * dpiScale) + 0.5f) / dpiScale;
    }

    private void RebuildPaths(RectangleF plot, int pixelWidth)
    {
        GraphSeriesGeometry[] geometry = GraphGeometry.Build(_history, plot, pixelWidth, _range);
        GraphPath?[] lines = new GraphPath?[_series.Length];
        GraphPath?[] areas = new GraphPath?[_series.Length];
        GraphMesh?[] meshes = new GraphMesh?[_series.Length];
        try
        {
            for (int i = 0; i < _series.Length; i++)
            {
                if (_series[i].ShowLine && geometry[i].Lines.Count > 0)
                {
                    lines[i] = GraphPath.Create(geometry[i].Lines, filled: false);
                }

                if (!_series[i].ShowFill || geometry[i].Areas.Count == 0)
                {
                    continue;
                }

                // Meshes are aliased. Use one where a solid line covers the edge, or where the edge is only noise.
                bool lineCoversEdge = _series[i] is { ShowLine: true, DashStyle: GraphDashStyle.Solid, StrokeWidth: >= 1 };
                if (GraphMesh.IsJagged(geometry[i].Areas, plot.Width)
                    || (lineCoversEdge && GraphMesh.IsDense(geometry[i].Areas, pixelWidth)))
                {
                    meshes[i] = GraphMesh.Create(RenderTarget, geometry[i].Areas);
                }
                else
                {
                    areas[i] = GraphPath.Create(geometry[i].Areas, filled: true);
                }
            }
        }
        catch
        {
            DisposeArray(ref lines);
            DisposeArray(ref areas);
            DisposeArray(ref meshes);
            throw;
        }

        DisposeArray(ref _linePaths);
        DisposeArray(ref _areaPaths);
        DisposeArray(ref _areaMeshes);
        _linePaths = lines;
        _areaPaths = areas;
        _areaMeshes = meshes;
        _geometryDirty = false;
    }

    private void RebuildAppearance(ApplicationColorState state)
    {
        DisposeBrushes();
        DisposeArray(ref _strokes);
        _lineBrushes = new SolidColorBrush?[_series.Length];
        _fillBrushes = new SolidColorBrush?[_series.Length];
        _strokes = new GraphStroke?[_series.Length];
        for (int i = 0; i < _series.Length; i++)
        {
            Color color = GraphColors.Series(state, _series[i], i);
            _lineBrushes[i] = RenderTarget.CreateSolidColorBrush(color);
            _fillBrushes[i] = RenderTarget.CreateSolidColorBrush(
                Color.FromArgb((int)Math.Round(color.A * _series[i].FillOpacity), color));
            GraphDashStyle dash = state.IsHighContrast ? (GraphDashStyle)(i % 5) : _series[i].DashStyle;
            _strokes[i] = GraphStroke.Create(dash);
        }

        _gridBrush = RenderTarget.CreateSolidColorBrush(GraphColors.Grid(state, _history.Options));
        _borderBrush = RenderTarget.CreateSolidColorBrush(GraphColors.Border(state, _history.Options));
        _textBrush = RenderTarget.CreateSolidColorBrush(GraphColors.Text(state, _history.Options));
        _crosshairBrush = RenderTarget.CreateSolidColorBrush(GraphColors.Crosshair(state, _history.Options));
        _appearanceDirty = false;
    }

    /// <inheritdoc/>
    protected override void OnColorModeChanged()
    {
        _appearanceDirty = true;
        if (_hoverWindow is { } hover)
        {
            hover.Invalidate();
        }

        this.Invalidate();
        base.OnColorModeChanged();
    }

    /// <inheritdoc/>
    protected override void OnSize(Size size)
    {
        _geometryDirty = true;
        _presentationDirty = true;
        _hoverDirty = true;
        this.Invalidate();
        base.OnSize(size);
    }

    /// <inheritdoc/>
    protected override void OnDpiChanged(uint oldDpi, uint newDpi)
    {
        ResetTextFormat();
        if (IsDirect2dEnabled())
        {
            RenderTarget.SetDpi(newDpi);
        }

        _geometryDirty = true;
        this.Invalidate();
        base.OnDpiChanged(oldDpi, newDpi);
    }

    private void DisposeBrushes()
    {
        DisposeArray(ref _lineBrushes);
        DisposeArray(ref _fillBrushes);
        _gridBrush?.Dispose();
        _gridBrush = null;
        _borderBrush?.Dispose();
        _borderBrush = null;
        _textBrush?.Dispose();
        _textBrush = null;
        _crosshairBrush?.Dispose();
        _crosshairBrush = null;
    }

    private void DisposeDrawingResources()
    {
        DisposePresentation();
        DisposeBrushes();
        DisposeArray(ref _strokes);
        DisposeArray(ref _linePaths);
        DisposeArray(ref _areaPaths);
        DisposeArray(ref _areaMeshes);
    }

    private static void DisposeArray<T>(ref T?[] items) where T : class, IDisposable
    {
        foreach (T? item in items)
        {
            item?.Dispose();
        }

        items = [];
    }
}
