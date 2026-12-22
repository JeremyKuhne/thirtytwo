// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Support;
using Windows.Win32.UI.Controls.RichEdit;

namespace Windows;

/// <summary>
///  <see href="https://learn.microsoft.com/windows/win32/controls/about-rich-edit-controls#rich-edit-version-41">RichEdit 4.1</see> control wrapper.
/// </summary>
public partial class RichEditControl : EditBase
{
    private static readonly WindowClass s_richEditClass;

    // RichEdit isn't safe when multiple threads set fonts at once. Controls can lose their text layout and report no
    // lines, and the process can crash. SetFontSynchronized uses this to set one font at a time where it can.
    private static readonly Mutex s_setFontMutex = new();

    // Setting a font normally takes far less time than this, but can take longer in documents with millions of
    // characters. Waiting threads then continue without the lock. See SetFontSynchronized for why the wait is limited.
    private const uint SetFontTimeoutMilliseconds = 1000;

    static RichEditControl()
    {
        // Ensure RichEdit 4.1 is loaded
        if (PInvoke.LoadLibrary("Msftedit.dll").IsNull)
        {
            Error.GetLastError().ThrowThirtyTwoException();
        }

        s_richEditClass = new("RICHEDIT50W");
    }

    /// <summary>
    ///  Initializes a RichEdit 4.1 control.
    /// </summary>
    /// <param name="bounds">The control bounds in parent client coordinates.</param>
    /// <param name="text">The initial control text.</param>
    /// <param name="editStyle">The native edit style flags.</param>
    /// <param name="style">The base window style flags.</param>
    /// <param name="extendedStyle">The extended window style flags.</param>
    /// <param name="parentWindow">The parent window that owns this control.</param>
    /// <param name="parameters">Additional creation parameters passed as <c>lpParam</c>.</param>
    public RichEditControl(
        Rectangle bounds,
        string? text = default,
        Styles editStyle = Styles.Left,
        WindowStyles style = WindowStyles.Overlapped,
        ExtendedWindowStyles extendedStyle = ExtendedWindowStyles.Default,
        Window? parentWindow = default,
        nint parameters = default) : base(
            bounds,
            s_richEditClass,
            style |= (WindowStyles)editStyle,
            text,
            extendedStyle,
            parentWindow,
            parameters)
    {
        ApplyApplicationColors();
    }

    /// <inheritdoc/>
    protected override LRESULT WindowProcedure(HWND window, MessageType message, WPARAM wParam, LPARAM lParam)
        => message == MessageType.SetFont
            ? SetFontSynchronized(window, wParam, lParam)
            : base.WindowProcedure(window, message, wParam, lParam);

    private LRESULT SetFontSynchronized(HWND window, WPARAM wParam, LPARAM lParam)
    {
        // RichEdit can synchronously call its parent while setting the font, such as to notify it or to paint behind a
        // transparent control. If the parent is on another thread that is waiting for the lock that would deadlock, so
        // don't take the lock. Code that the parent runs on this thread could also wait for another thread, so limit
        // the wait and continue without the lock rather than risk never returning.
        //
        // Managed waits dispatch sent messages on an STA thread. If one of those set this control's font, the older
        // font would then replace the newer one. Wait on the native handle, as that doesn't dispatch messages.
        bool lockTaken = !IsParentOnAnotherThread(window)
            && PInvoke.WaitForSingleObject(
                (HANDLE)s_setFontMutex.SafeWaitHandle.DangerousGetHandle(),
                SetFontTimeoutMilliseconds) is WAIT_EVENT.WAIT_OBJECT_0 or WAIT_EVENT.WAIT_ABANDONED;
        try
        {
            return base.WindowProcedure(window, MessageType.SetFont, wParam, lParam);
        }
        finally
        {
            if (lockTaken)
            {
                s_setFontMutex.ReleaseMutex();
            }
        }
    }

    private static unsafe bool IsParentOnAnotherThread(HWND window)
    {
        // Unlike GetParent, this also returns the owner of an overlapped window, which RichEdit treats as its parent.
        HWND parent = (HWND)window.GetWindowLong(WINDOW_LONG_PTR_INDEX.GWLP_HWNDPARENT);
        return !parent.IsNull
            && PInvoke.GetWindowThreadProcessId(parent, null) != PInvoke.GetWindowThreadProcessId(window, null);
    }

    /// <inheritdoc/>
    protected override void OnColorModeChanged()
    {
        ApplyApplicationColors();
        base.OnColorModeChanged();
    }

    private unsafe void ApplyApplicationColors()
    {
        ApplicationColorState state = Application.CurrentColorState;
        ApplyApplicationDarkModeTheme(
            darkSubAppName: null,
            darkSubIdList: "DarkMode_Explorer::ScrollBar");

        Color background = state.Palette.ControlBackground;
        this.SendMessage(
            (MessageType)PInvoke.EM_SETBKGNDCOLOR,
            (WPARAM)(BOOL)state.IsHighContrast,
            (LPARAM)(nint)((COLORREF)background).Value);

        CHARFORMAT2W characterFormat = new();
        characterFormat.Base.cbSize = (uint)sizeof(CHARFORMAT2W);
        characterFormat.Base.dwMask = CFM_MASK.CFM_COLOR;
        characterFormat.Base.dwEffects = state.IsHighContrast ? CFE_EFFECTS.CFE_AUTOCOLOR : default;
        characterFormat.Base.crTextColor = (COLORREF)state.Palette.ControlForeground;

        this.SendMessage(
            (MessageType)PInvoke.EM_SETCHARFORMAT,
            default,
            (LPARAM)(nint)(&characterFormat));
        this.SendMessage(
            (MessageType)PInvoke.EM_SETCHARFORMAT,
            (WPARAM)PInvoke.SCF_ALL,
            (LPARAM)(nint)(&characterFormat));
    }
}