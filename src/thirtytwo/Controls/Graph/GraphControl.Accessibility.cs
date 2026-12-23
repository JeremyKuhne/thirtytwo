// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;

namespace Windows;

public partial class GraphControl
{
    private string _accessibleName = string.Empty;
    private string _accessibleDescription = string.Empty;
    private AccessibleGraph? _accessibleGraph;

    /// <summary>
    ///  Gets or sets the read-only graph's accessible name. An empty name uses the configured title.
    /// </summary>
    public string AccessibleName
    {
        get
        {
            VerifyUsable();
            return _accessibleName;
        }
        set
        {
            VerifyUsable();
            ArgumentNullException.ThrowIfNull(value);
            _accessibleName = value;
            NotifyAccessibleMetadataChanged(PInvoke.EVENT_OBJECT_NAMECHANGE);
        }
    }

    /// <summary>
    ///  Gets or sets the graph's accessible description. Historical point/value navigation is not exposed.
    /// </summary>
    public string AccessibleDescription
    {
        get
        {
            VerifyUsable();
            return _accessibleDescription;
        }
        set
        {
            VerifyUsable();
            ArgumentNullException.ThrowIfNull(value);
            _accessibleDescription = value;
            NotifyAccessibleMetadataChanged(PInvoke.EVENT_OBJECT_DESCRIPTIONCHANGE);
        }
    }

    private void NotifyAccessibleMetadataChanged(uint eventId)
    {
        UpdateAccessibleMetadata();
        PInvoke.NotifyWinEvent(eventId, Handle, (int)OBJECT_IDENTIFIER.OBJID_CLIENT, (int)PInvoke.CHILDID_SELF);
    }

    private void UpdateAccessibleMetadata()
    {
        if (_accessibleGraph is not { } accessible)
        {
            return;
        }

        if (_closing || Disposed || Handle.IsNull)
        {
            accessible.Disconnect();
            return;
        }

        accessible.Update(_accessibleName.Length == 0 ? _history.Options.Title : _accessibleName,
            _accessibleDescription, Handle);
    }

    private unsafe LRESULT GetAccessibleObject(WPARAM wParam)
    {
        _accessibleGraph ??= new();
        UpdateAccessibleMetadata();
        using ComScope<IAccessible> accessible = new(_accessibleGraph.GetComPointer<IAccessible>());
        LRESULT result = PInvoke.LresultFromObject(IID.Get<IAccessible>(), wParam, (IUnknown*)accessible.Pointer);
        if (result.Value < 0)
        {
            new HRESULT(checked((int)result.Value)).ThrowOnFailure();
        }
        else if (result.Value == 0)
        {
            throw new InvalidOperationException("The graph accessibility object could not be marshaled.");
        }

        return result;
    }
}
