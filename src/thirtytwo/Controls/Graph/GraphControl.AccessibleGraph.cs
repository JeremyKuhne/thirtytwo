// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Windows.Accessibility;

namespace Windows;

public partial class GraphControl
{
    /// <summary>
    ///  Exposes only read-only chart metadata, without sending messages to the window from COM callbacks.
    /// </summary>
    private sealed class AccessibleGraph : LegacyAccessibleBase
    {
        private string _name = string.Empty;
        private string _description = string.Empty;
        private nint _window;

        public override string Name => Volatile.Read(ref _name);

        public override string Description => Volatile.Read(ref _description);

        public override ObjectRoles Role => ObjectRoles.Chart;

        public override ObjectState State
        {
            get
            {
                HWND window = (HWND)Volatile.Read(ref _window);
                ObjectState state = ObjectState.ReadOnly;

                // Read the state when asked. A graph isn't notified when its parent is hidden or shown.
                if (!PInvoke.IsWindowVisible(window))
                {
                    state |= ObjectState.Invisible;
                }

                if (window.IsNull || !PInvoke.IsWindowEnabled(window))
                {
                    state |= ObjectState.Unavailable;
                }

                return state;
            }
        }

        internal void Update(string name, string description, HWND window)
        {
            Volatile.Write(ref _name, name);
            Volatile.Write(ref _description, description);
            Volatile.Write(ref _window, (nint)window);
        }

        internal void Disconnect() => Volatile.Write(ref _window, 0);
    }
}
