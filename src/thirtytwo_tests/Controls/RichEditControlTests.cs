// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Windows.Controls;

[TestClass]
public class RichEditControlTests
{
    [TestMethod]
    [DataRow(null, true, 1)]
    [DataRow(null, false, 1)]
    [DataRow("Foo", true, 1)]
    [DataRow("Foo", false, 1)]
    [DataRow("Foo\nBar", true, 2)]
    [DataRow("Foo\nBar", false, 1)]
    [DataRow("Foo\r\nBar", true, 2)]
    [DataRow("Foo\r\nBar", false, 1)]
    [DataRow("Foo\rBar", true, 2)]
    [DataRow("Foo\rBar", false, 1)]
    public void LineCount(string? text, bool multiline, int expectedCount)
    {
        using Window window = new(Window.DefaultBounds);
        using RichEditControl edit = new(
            Window.DefaultBounds,
            text,
            editStyle: multiline ? RichEditControl.Styles.Left | RichEditControl.Styles.Multiline : RichEditControl.Styles.Left,
            parentWindow: window);

        edit.LineCount.Should().Be(expectedCount);
    }

    [TestMethod]
    [DataRow(null, 1, true, "")]
    [DataRow(null, 1, false, "")]
    [DataRow(null, 3, true, "")]
    [DataRow(null, 3, false, "")]
    [DataRow("Foo", 0, true, "Foo\r")]
    [DataRow("Foo", 0, false, "Foo\r")]
    [DataRow("Foo", 2, true, "")]
    [DataRow("Foo", 1, false, "")]
    [DataRow("Foo\r\nBar", 0, true, "Foo\r")]
    [DataRow("Foo\r\nBar", 0, false, "Foo\r")]
    [DataRow("Foo\r\nBar", 1, true, "Bar\r")]
    [DataRow("Foo\r\nBar", 1, false, "")]
    public void GetLine(string? text, int lineNumber, bool multiline, string? expectedLine)
    {
        // It isn't clear exactly what is going on with the RichEdit control's handling of EM_LINELENGTH and
        // EM_GETLINE. Why does '\r' get appended to every line? Is this configurable? Line numbers matter when
        // multi-line isn't set, which is also different than how the Edit control behaves (it ignores the line).

        using Window window = new(Window.DefaultBounds);
        using RichEditControl edit = new(
            Window.DefaultBounds,
            text,
            editStyle: multiline ? RichEditControl.Styles.Left | RichEditControl.Styles.Multiline : RichEditControl.Styles.Left,
            parentWindow: window);

        edit.GetLine(lineNumber).Should().Be(expectedLine);
    }

    [TestMethod]
    public void Selection_Modified_Undo()
    {
        using Window window = new(Window.DefaultBounds);
        using RichEditControl edit = new(Window.DefaultBounds, "Hello", parentWindow: window);

        edit.SetSelection(1, 3);
        edit.ReplaceSelection("i");

        edit.Text.Should().Be("Hilo");
        edit.Modified.Should().BeTrue();
        edit.CanUndo.Should().BeTrue();

        (int start, int end) = edit.GetSelection();
        start.Should().Be(2);
        end.Should().Be(2);

        edit.Undo().Should().BeTrue();
        edit.Text.Should().Be("Hello");

        edit.EmptyUndoBuffer();
        edit.CanUndo.Should().BeFalse();
        edit.Modified = false;
        edit.Modified.Should().BeFalse();
    }

    [TestMethod]
    public void SetFont_MixedFontsOnMultipleThreads_PreservesLineLayout()
    {
        const int ThreadCount = 8;
        ConcurrentBag<int> lineCounts = [];
        ConcurrentBag<Exception> exceptions = [];

        // Mix typefaces and sizes across the threads, as using the same font on every thread hides some failures.
        // LOGFONT limits names to 31 characters.
        using InstalledFontCollection fonts = new();
        string[] typefaces =
        [
            .. fonts.Families.Select(static family => family.Name).Where(static name => name.Length < 32)
        ];
        typefaces.Should().NotBeEmpty();

        for (int round = 0; round < typefaces.Length; round++)
        {
            using Barrier barrier = new(ThreadCount);
            Thread[] threads = new Thread[ThreadCount];
            for (int i = 0; i < threads.Length; i++)
            {
                string typeface = typefaces[(round + (i * 17)) % typefaces.Length];
                int pointSize = 10 + i;
                threads[i] = new(() =>
                {
                    try
                    {
                        using RichEditControl edit = new(
                            Window.DefaultBounds,
                            "Foo\r\nBar",
                            RichEditControl.Styles.Multiline);
                        barrier.SignalAndWait();
                        edit.SetFont(typeface, pointSize);
                        lineCounts.Add(edit.LineCount);
                    }
                    catch (Exception exception)
                    {
                        exceptions.Add(exception);
                        barrier.RemoveParticipant();
                    }
                });
                threads[i].Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }
        }

        exceptions.Should().BeEmpty();
        lineCounts.Should().HaveCount(ThreadCount * typefaces.Length).And.OnlyContain(static count => count == 2);
    }

    // Setting the font isn't synchronized when the parent is on another thread, so don't run this with other tests.
    [TestMethod]
    [DoNotParallelize]
    public void SetFont_ParentOnAnotherThreadSetsFontDuringNotification_DoesNotWait()
    {
        const int ChangeEvents = 0x0001;
        const int ChangeNotification = 0x0300;

        using ManualResetEventSlim parentReady = new();
        using ManualResetEventSlim finished = new();
        Window? parent = null;
        TimeSpan? siblingElapsed = null;
        Exception? parentException = null;
        Exception? childException = null;

        // Background threads so that a deadlock fails the test instead of hanging the process.
        Thread parentThread = new(() =>
        {
            try
            {
                using Window window = new(Window.DefaultBounds);
                using RichEditControl sibling = new(Window.DefaultBounds, "Sibling");

                // Load the typeface up front so that only waiting for the lock could take long below.
                sibling.SetFont("Consolas", 12);
                window.MessageHandler += (_, _, message, wParam, _) =>
                {
                    if (message == MessageType.Command && wParam.HIWORD == ChangeNotification)
                    {
                        long start = Stopwatch.GetTimestamp();
                        sibling.SetFont("Consolas", 14);
                        siblingElapsed = Stopwatch.GetElapsedTime(start);
                    }

                    return null;
                };

                parent = window;
                parentReady.Set();
                while (!finished.IsSet)
                {
                    // Dispatches messages sent from the child's thread.
                    PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);
                    Thread.Sleep(1);
                }
            }
            catch (Exception exception)
            {
                parentException = exception;
                parentReady.Set();
            }
        })
        { IsBackground = true };

        Thread childThread = new(() =>
        {
            try
            {
                using RichEditControl edit = new(
                    new(0, 0, 100, 100),
                    "Foo",
                    style: WindowStyles.Child,
                    parentWindow: parent);
                edit.SendMessage((MessageType)PInvoke.EM_SETEVENTMASK, default, (LPARAM)ChangeEvents);
                edit.SetFont("Courier New", 12);
            }
            catch (Exception exception)
            {
                childException = exception;
            }
        })
        { IsBackground = true };

        parentThread.Start();
        try
        {
            parentReady.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            parentException.Should().BeNull();
            childThread.Start();
            childThread.Join(TimeSpan.FromSeconds(10)).Should().BeTrue();
        }
        finally
        {
            finished.Set();
            parentThread.Join(TimeSpan.FromSeconds(10));
        }

        parentThread.IsAlive.Should().BeFalse();

        parentException.Should().BeNull();
        childException.Should().BeNull();

        // Waiting for the lock would take a second.
        siblingElapsed.Should().NotBeNull();
        siblingElapsed!.Value.Should().BeLessThan(TimeSpan.FromMilliseconds(750));
    }

    // Holds up setting fonts on other threads, so don't run this with other tests.
    [TestMethod]
    [DoNotParallelize]
    public void SetFont_NotificationHandlerWaitsForAnotherThreadToSetFont_DoesNotDeadlock()
    {
        const int ChangeEvents = 0x0001;
        const int ChangeNotification = 0x0300;

        bool? siblingCompleted = null;
        Exception? exception = null;

        // Background threads so that a deadlock fails the test instead of hanging the process.
        Thread thread = new(() =>
        {
            try
            {
                using Window window = new(Window.DefaultBounds);
                using RichEditControl edit = new(
                    new(0, 0, 100, 100),
                    "Foo",
                    style: WindowStyles.Child,
                    parentWindow: window);
                edit.SendMessage((MessageType)PInvoke.EM_SETEVENTMASK, default, (LPARAM)ChangeEvents);

                window.MessageHandler += (_, _, message, wParam, _) =>
                {
                    if (message == MessageType.Command && wParam.HIWORD == ChangeNotification)
                    {
                        Thread siblingThread = new(static () =>
                        {
                            using RichEditControl sibling = new(Window.DefaultBounds, "Sibling");
                        })
                        { IsBackground = true };

                        // Creating the control sets its default font.
                        siblingThread.Start();
                        siblingCompleted = siblingThread.Join(TimeSpan.FromSeconds(10));
                    }

                    return null;
                };

                edit.SetFont("Courier New", 12);
            }
            catch (Exception e)
            {
                exception = e;
            }
        })
        { IsBackground = true };

        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30)).Should().BeTrue();

        exception.Should().BeNull();
        siblingCompleted.Should().BeTrue();
    }

    // Holds up setting fonts on other threads, so don't run this with other tests.
    [STATestMethod]
    [DoNotParallelize]
    public void SetFont_WaitingForAnotherThread_DoesNotDispatchMessages()
    {
        const int ChangeEvents = 0x0001;
        const int ChangeNotification = 0x0300;
        const MessageType TestMessage = (MessageType)0x8123;

        using ManualResetEventSlim holding = new();
        using ManualResetEventSlim release = new();
        Exception? holderException = null;

        // Stays inside setting a font until released.
        Thread holderThread = new(() =>
        {
            try
            {
                using Window window = new(Window.DefaultBounds);
                using RichEditControl edit = new(
                    new(0, 0, 100, 100),
                    "Foo",
                    style: WindowStyles.Child,
                    parentWindow: window);
                edit.SendMessage((MessageType)PInvoke.EM_SETEVENTMASK, default, (LPARAM)ChangeEvents);
                window.MessageHandler += (_, _, message, wParam, _) =>
                {
                    if (message == MessageType.Command && wParam.HIWORD == ChangeNotification)
                    {
                        holding.Set();
                        release.Wait(TimeSpan.FromSeconds(10));
                    }

                    return null;
                };

                edit.SetFont("Courier New", 12);
            }
            catch (Exception e)
            {
                holderException = e;
                holding.Set();
            }
        })
        { IsBackground = true };

        using Window target = new(Window.DefaultBounds);
        using RichEditControl waiting = new(Window.DefaultBounds, "Waiting");
        bool settingFont = false;
        bool? receivedWhileSettingFont = null;
        target.MessageHandler += (_, _, message, _, _) =>
        {
            if (message == TestMessage)
            {
                receivedWhileSettingFont = settingFont;
            }

            return null;
        };

        HWND targetHandle = target.Handle;
        Thread senderThread = new(() => targetHandle.SendMessage(TestMessage)) { IsBackground = true };

        holderThread.Start();
        try
        {
            holding.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            senderThread.Start();

            // The other thread holds the lock until this gives up waiting, which gives the message time to arrive.
            settingFont = true;
            waiting.SetFont("Consolas", 14);
            settingFont = false;
        }
        finally
        {
            release.Set();
            holderThread.Join(TimeSpan.FromSeconds(10));
        }

        long start = Stopwatch.GetTimestamp();
        while (receivedWhileSettingFont is null && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(10))
        {
            // Dispatches the message sent from the other thread.
            PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);
            Thread.Sleep(1);
        }

        holderException.Should().BeNull();
        receivedWhileSettingFont.Should().BeFalse();
        senderThread.Join(TimeSpan.FromSeconds(10)).Should().BeTrue();
    }
}
