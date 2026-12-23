// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Support;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Windows;

public partial class GraphControl
{
    private Point? _hoverClientPoint;
    private int _hoverFrame = -1;
    private string[] _hoverLines = [];
    private bool _hoverDirty = true;
    private bool _trackingMouse;
    private HoverWindow? _hoverWindow;

    private unsafe void HandleHoverMessage(MessageType message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case MessageType.MouseMove when _history.Options.EnableHover:
                _hoverClientPoint = new Point(unchecked((short)lParam.LOWORD), unchecked((short)lParam.HIWORD));
                if (!_trackingMouse)
                {
                    TRACKMOUSEEVENT tracking = new()
                    {
                        cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                        dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                        hwndTrack = Handle
                    };
                    PInvoke.TrackMouseEvent(&tracking).ThrowLastErrorIfFalse();
                    _trackingMouse = true;
                }

                this.Invalidate();
                break;

            case MessageType.MouseLeave:
                _trackingMouse = false;
                HideHover();
                this.Invalidate();
                break;

            case MessageType.Move:
            case MessageType.ShowWindow when wParam.Value == 0:
            case MessageType.Enable when wParam.Value == 0:
                if (_hoverClientPoint is not null)
                {
                    // Erase the crosshair.
                    this.Invalidate();
                }

                HideHover();
                break;

            case MessageType.Destroy:
                HideHover();
                break;
        }
    }

    private void HideHover(bool clearPointer = true)
    {
        if (clearPointer)
        {
            _hoverClientPoint = null;
        }

        _hoverFrame = -1;
        _hoverDirty = true;
        _hoverLines = [];
        if (_hoverWindow is { Handle.IsNull: false } hover)
        {
            hover.ShowWindow(ShowWindowCommand.Hide);
        }
    }

    private void DrawHover(RectangleF plot, float scale)
    {
        if (!_history.Options.EnableHover || _hoverClientPoint is not { } pixels || _history.Count == 0
            || plot.Width <= 0 || plot.Height <= 0)
        {
            HideHover(clearPointer: false);
            return;
        }

        PointF point = new(pixels.X / scale, pixels.Y / scale);
        if (!plot.Contains(point))
        {
            HideHover(clearPointer: false);
            return;
        }

        int frame = GraphMapping.FindNearestVisibleFrame(_history, (point.X - plot.Left) / plot.Width);
        if (frame < 0)
        {
            HideHover(clearPointer: false);
            return;
        }

        if (_hoverDirty || frame != _hoverFrame)
        {
            _formatting = true;
            try
            {
                _hoverLines = GraphFormatting.Hover(_history, _series, frame, _formatCulture);
                _hoverFrame = frame;
                _hoverDirty = false;
            }
            finally
            {
                _formatting = false;
            }
        }

        if (Disposed || _closing || Handle.IsNull)
        {
            return;
        }

        float x = plot.Left + ((float)GraphMapping.GetHorizontalPosition(_history, frame) * plot.Width);
        RenderTarget.DrawLine(new(x, plot.Top), new(x, plot.Bottom), _crosshairBrush!, 1 / scale);
        RenderTarget.DrawLine(new(plot.Left, point.Y), new(plot.Right, point.Y), _crosshairBrush!, 1 / scale);

        Point anchor = pixels;
        if (!this.ClientToScreen(ref anchor))
        {
            Error.GetLastError().ThrowThirtyTwoException();
        }

        if (_hoverWindow is null or { Handle.IsNull: true })
        {
            // Windows destroys the popup along with its owner, which this graph can outlive if it is reparented.
            _hoverWindow?.Dispose();
            _hoverWindow = new(this);
        }

        _hoverWindow.ShowLines(_hoverLines, anchor);
    }
}
