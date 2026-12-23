// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Drawing;
using Windows.Accessibility;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.System.WinRT;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Windows.Controls;

[TestClass]
public class GraphAccessibilityTests
{
    [STATestMethod]
    public unsafe void NativeAccessibilityClient_ReadsNameDescriptionAndReadOnlyChartRole()
    {
        PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_SINGLETHREADED).ThrowOnFailure();
        try
        {
            using Window window = new(new Rectangle(0, 0, 400, 300));
            using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window)
            {
                AccessibleName = "CPU utilization",
                AccessibleDescription = "System utilization over the last minute."
            };
            using ComScope<IAccessible> accessible = new();
            PInvoke.AccessibleObjectFromWindow(graph.Handle, unchecked((uint)OBJECT_IDENTIFIER.OBJID_CLIENT),
                IID.Get<IAccessible>(), accessible).ThrowOnFailure();
            using BSTR name = default;
            using BSTR description = default;
            VARIANT self = (VARIANT)(int)PInvoke.CHILDID_SELF;
            accessible.Pointer->get_accName(self, &name).ThrowOnFailure();
            accessible.Pointer->get_accDescription(self, &description).ThrowOnFailure();
            name.ToStringAndFree().Should().Be("CPU utilization");
            description.ToStringAndFree().Should().Be("System utilization over the last minute.");
            using VARIANT role = default;
            using VARIANT state = default;
            accessible.Pointer->get_accRole(self, &role).ThrowOnFailure();
            accessible.Pointer->get_accState(self, &state).ThrowOnFailure();
            ((int)role).Should().Be((int)ObjectRoles.Chart);
            (((ObjectState)(int)state) & ObjectState.ReadOnly).Should().Be(ObjectState.ReadOnly);
            using BSTR defaultAction = default;
            accessible.Pointer->get_accDefaultAction(self, &defaultAction).Should().Be(HRESULT.S_FALSE);
            accessible.Pointer->get_accChildCount(out int children).ThrowOnFailure();
            children.Should().Be(0);

            graph.AccessibleName = "Processor";
            accessible.Pointer->get_accName(self, &name).ThrowOnFailure();
            name.ToStringAndFree().Should().Be("Processor");
            graph.Dispose();
            state.Dispose();
            accessible.Pointer->get_accState(self, &state).ThrowOnFailure();
            (((ObjectState)(int)state) & ObjectState.Unavailable).Should().Be(ObjectState.Unavailable);
        }
        finally
        {
            PInvoke.RoUninitialize();
        }
    }

    [STATestMethod]
    public unsafe void AccessibleState_FollowsVisibilityAndEnabledChanges()
    {
        PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_SINGLETHREADED).ThrowOnFailure();
        try
        {
            using Window window = new(new Rectangle(0, 0, 400, 300));
            using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
            using ComScope<IAccessible> accessible = new();
            PInvoke.AccessibleObjectFromWindow(graph.Handle, unchecked((uint)OBJECT_IDENTIFIER.OBJID_CLIENT),
                IID.Get<IAccessible>(), accessible).ThrowOnFailure();
            IAccessible* pointer = accessible.Pointer;
            GetState(pointer).Should().Be(ObjectState.ReadOnly | ObjectState.Invisible);
            window.ShowWindow(ShowWindowCommand.NoActivate);
            GetState(pointer).Should().Be(ObjectState.ReadOnly);
            window.ShowWindow(ShowWindowCommand.Hide);
            GetState(pointer).Should().Be(ObjectState.ReadOnly | ObjectState.Invisible);
            window.ShowWindow(ShowWindowCommand.NoActivate);
            GetState(pointer).Should().Be(ObjectState.ReadOnly);
            graph.ShowWindow(ShowWindowCommand.Hide);
            GetState(pointer).Should().Be(ObjectState.ReadOnly | ObjectState.Invisible);
            graph.ShowWindow(ShowWindowCommand.NoActivate);
            GetState(pointer).Should().Be(ObjectState.ReadOnly);
            PInvoke.EnableWindow(graph.Handle, false);
            GetState(pointer).Should().Be(ObjectState.ReadOnly | ObjectState.Unavailable);
            PInvoke.EnableWindow(graph.Handle, true);
            GetState(pointer).Should().Be(ObjectState.ReadOnly);
        }
        finally
        {
            PInvoke.RoUninitialize();
        }

        static ObjectState GetState(IAccessible* accessible)
        {
            using VARIANT state = default;
            accessible->get_accState((VARIANT)(int)PInvoke.CHILDID_SELF, &state).ThrowOnFailure();
            return (ObjectState)(int)state;
        }
    }

    [STATestMethod]
    public unsafe void UnspecifiedAccessibleName_UsesConfiguredTitle()
    {
        PInvoke.RoInitialize(RO_INIT_TYPE.RO_INIT_SINGLETHREADED).ThrowOnFailure();
        try
        {
            using Window window = new(new Rectangle(0, 0, 400, 300));
            using GraphControl graph = new(new Rectangle(0, 0, 320, 240), window);
            graph.Configure(new() { Title = "Temperature" }, graph.Series);
            using ComScope<IAccessible> accessible = new();
            PInvoke.AccessibleObjectFromWindow(graph.Handle, unchecked((uint)OBJECT_IDENTIFIER.OBJID_CLIENT),
                IID.Get<IAccessible>(), accessible).ThrowOnFailure();
            using BSTR name = default;
            accessible.Pointer->get_accName((VARIANT)(int)PInvoke.CHILDID_SELF, &name).ThrowOnFailure();
            name.ToStringAndFree().Should().Be("Temperature");
            graph.Configure(graph.Options with { Title = "CPU temperature" }, graph.Series);
            accessible.Pointer->get_accName((VARIANT)(int)PInvoke.CHILDID_SELF, &name).ThrowOnFailure();
            name.ToStringAndFree().Should().Be("CPU temperature");
        }
        finally
        {
            PInvoke.RoUninitialize();
        }
    }
}
