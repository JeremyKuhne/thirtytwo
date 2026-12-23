// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Support;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.DirectWrite;

namespace Windows;

public partial class GraphControl
{
    /// <summary>
    ///  Owns a non-activating, monitor-bounded Direct2D hover popup.
    /// </summary>
    private sealed class HoverWindow : Window
    {
        private static readonly WindowClass s_hoverClass = new(className: "ThirtyTwoGraphHover");
        private readonly GraphControl _owner;
        private TextLayout? _text;
        private Size _size;
        private SolidColorBrush? _foreground;
        private GraphOptions _options = new();
        private float _scale = 1;
        private float _padding;
        private HMONITOR _monitor;
        private Size _workAreaSize;
        private string[]? _sourceLines;
        private TextFormat? _sourceFormat;

        internal HoverWindow(GraphControl owner)
            : base(
                bounds: new Rectangle(0, 0, 1, 1),
                style: WindowStyles.PopUp,
                extendedStyle: ExtendedWindowStyles.NoActivate | ExtendedWindowStyles.ToolWindow | ExtendedWindowStyles.Transparent,
                parentWindow: FromHandle(PInvoke.GetAncestor(owner.Handle, GET_ANCESTOR_FLAGS.GA_ROOT)),
                windowClass: s_hoverClass,
                features: Features.EnableDirect2d)
        {
            _owner = owner;
        }

        internal unsafe void ShowLines(string[] lines, Point anchor)
        {
            HMONITOR monitor = PInvoke.MonitorFromPoint(anchor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            MONITORINFO information = new() { cbSize = (uint)sizeof(MONITORINFO) };
            PInvoke.GetMonitorInfo(monitor, &information).ThrowLastErrorIfFalse();
            Rectangle workArea = information.rcWork;
            _options = _owner._history.Options;
            if (monitor != _monitor)
            {
                this.SetWindowPosition(WindowZOrder.TopMost, new Rectangle(workArea.Location, Size.Empty),
                    WindowPositionFlags.NoSize | WindowPositionFlags.NoActivate | WindowPositionFlags.NoOwnerZOrder);
                _monitor = monitor;
            }

            float scale = this.GetDpi() / 96f;
            TextFormat format = _owner.GetGraphTextFormat();
            if (!ReferenceEquals(lines, _sourceLines) || !ReferenceEquals(format, _sourceFormat)
                || _workAreaSize != workArea.Size || _scale != scale || _text is null)
            {
                _scale = scale;
                RebuildText(lines, format, workArea.Size);
                _sourceLines = lines;
                _sourceFormat = format;
                _workAreaSize = workArea.Size;
            }

            Rectangle bounds = GraphHoverPlacement.Place(anchor, _size, workArea, Math.Max(1, (int)Math.Ceiling(16 * _scale)));
            WindowPositionFlags flags = WindowPositionFlags.NoActivate | WindowPositionFlags.NoOwnerZOrder;
            if (PInvoke.IsWindowVisible(_owner.Handle))
            {
                flags |= WindowPositionFlags.ShowWindow;
            }

            this.SetWindowPosition(WindowZOrder.TopMost, bounds, flags);
            this.Invalidate();
        }

        private void RebuildText(string[] lines, TextFormat format, Size workArea)
        {
            float lineHeight = _owner.MeasureText("Ag").Height;
            _padding = Math.Min(8, Math.Min(workArea.Width, workArea.Height) / (4 * _scale));
            float availableWidth = Math.Max(0, (workArea.Width / _scale) - (2 * _padding));
            int maximumLines = Math.Max(1, (int)Math.Floor(((workArea.Height / _scale) - (2 * _padding)) / lineHeight));
            string[] expanded = lines.SelectMany(line => line.Split(["\r\n", "\r", "\n"], StringSplitOptions.None)).ToArray();
            List<string> visible = [];
            for (int i = 0; i < Math.Min(expanded.Length, maximumLines); i++)
            {
                string line = i == maximumLines - 1 && expanded.Length > maximumLines ? "..." : expanded[i];
                visible.Add(GraphLayoutBuilder.Elide(line, availableWidth, _owner.MeasureText));
            }

            string content = string.Join('\n', visible);
            float width = Math.Min(workArea.Width / _scale,
                visible.Max(line => _owner.MeasureText(line).Width) + (2 * _padding));
            float height = Math.Min(workArea.Height / _scale, (visible.Count * lineHeight) + (2 * _padding));
            TextLayout text = new(content, format,
                Math.Max(0.01f, width - (2 * _padding)), Math.Max(0.01f, height - (2 * _padding)));
            _text?.Dispose();
            _text = text;
            _size = new(Math.Max(1, (int)Math.Ceiling(width * _scale)), Math.Max(1, (int)Math.Ceiling(height * _scale)));
        }

        internal void InvalidateText()
        {
            _text?.Dispose();
            _text = null;
        }

        protected override void RenderTargetCreated()
        {
            _foreground?.Dispose();
            _foreground = null;
            base.RenderTargetCreated();
        }

        protected override void OnPaint()
        {
            RenderTarget.SetDpi(_scale * 96);
            ApplicationColorState state = Application.CurrentColorState;
            RenderTarget.Clear(GraphColors.TooltipBackground(state, _options));
            Color color = GraphColors.TooltipText(state, _options);
            if (_foreground is null)
            {
                _foreground = RenderTarget.CreateSolidColorBrush(color);
            }
            else
            {
                _foreground.Color = color;
            }

            if (_text is { } text)
            {
                RenderTarget.DrawTextLayout(new(_padding, _padding), text, _foreground, DrawTextOptions.Clip);
            }

            SizeF size = RenderTarget.Size();
            float inset = 0.5f / _scale;
            RenderTarget.DrawRectangle(new(inset, inset, Math.Max(0, size.Width - (2 * inset)),
                Math.Max(0, size.Height - (2 * inset))), _foreground, 1 / _scale);
            base.OnPaint();
        }

        protected override void OnColorModeChanged()
        {
            this.Invalidate();
            base.OnColorModeChanged();
        }

        protected override LRESULT WindowProcedure(HWND window, MessageType message, WPARAM wParam, LPARAM lParam)
        {
            if (message == MessageType.NonClientHitTest)
            {
                return (LRESULT)PInvoke.HTTRANSPARENT;
            }

            return base.WindowProcedure(window, message, wParam, lParam);
        }

        protected override void Dispose(bool disposing)
        {
            // As in GraphControl, destroy the window first so that it can't be painting on its own thread.
            base.Dispose(disposing);
            if (disposing)
            {
                _text?.Dispose();
                _text = null;
                _foreground?.Dispose();
                _foreground = null;
            }
        }
    }
}
