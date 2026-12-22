// Copyright (c) Jeremy W. Kuhne. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.UI.Xaml;

namespace Windows.WinUI;

/// <summary>
///  Composes application resource dictionaries using WinUI merge precedence.
/// </summary>
/// <remarks>
///  <para>
///   Instances are bound to their construction thread; cross-thread member access throws.
///  </para>
///  <para>
///   Existing dictionaries already present in <see cref="ResourceDictionary.MergedDictionaries"/> are indexed during
///   construction in their current order.
///  </para>
///  <para>
///   Resource-key selection follows merge precedence: later dictionaries override earlier dictionaries for duplicate
///   keys.
///  </para>
/// </remarks>
public sealed class XamlResourceDictionaryRegistry
{
    private readonly XamlThreadAffinity _affinity = new();
    private readonly ResourceDictionary _applicationResources;
    private readonly List<ResourceDictionary> _dictionaries = [];
    private readonly HashSet<ResourceDictionary> _registered = new(ReferenceEqualityComparer.Instance);
    private Dictionary<object, ResourceDictionary> _resourceOwners = [];

    /// <summary>
    ///  Creates a registry over an application's resource dictionary and its existing merged dictionaries.
    /// </summary>
    /// <param name="applicationResources">The application-level resource dictionary to compose.</param>
    public XamlResourceDictionaryRegistry(ResourceDictionary applicationResources)
    {
        ArgumentNullException.ThrowIfNull(applicationResources);
        _applicationResources = applicationResources;

        foreach (ResourceDictionary dictionary in applicationResources.MergedDictionaries)
        {
            _dictionaries.Add(dictionary);
            _registered.Add(dictionary);
            KeyValuePair<object, object>[] resources = [.. dictionary];
            IndexResources(resources, dictionary, _resourceOwners);
        }
    }

    /// <summary>
    ///  Occurs when a later dictionary overrides a key from an earlier dictionary.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   The event payload provides the duplicate key, the earlier dictionary that previously owned the key, and the
    ///   later dictionary that becomes the winner.
    ///  </para>
    /// </remarks>
    public event EventHandler<XamlResourceCollisionEventArgs>? CollisionDetected;

    /// <summary>
    ///  Gets the number of registered dictionaries.
    /// </summary>
    public int Count
    {
        get
        {
            _affinity.VerifyAccess();
            return _dictionaries.Count;
        }
    }

    /// <summary>
    ///  Gets dictionaries in WinUI merge order.
    /// </summary>
    public IReadOnlyList<ResourceDictionary> Dictionaries
    {
        get
        {
            _affinity.VerifyAccess();
            return Array.AsReadOnly(_dictionaries.ToArray());
        }
    }

    /// <summary>
    ///  Gets the managed owner thread identifier.
    /// </summary>
    public int OwnerManagedThreadId => _affinity.ManagedThreadId;

    /// <summary>
    ///  Gets the native owner thread identifier.
    /// </summary>
    public uint OwnerNativeThreadId => _affinity.NativeThreadId;

    /// <summary>
    ///  Registers a dictionary. Registering the same instance more than once has no effect.
    /// </summary>
    /// <param name="dictionary">The resource dictionary to register and append to merged dictionaries.</param>
    /// <returns><see langword="true"/> when the dictionary was added.</returns>
    public bool Register(ResourceDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        _affinity.VerifyAccess();

        if (!_registered.Add(dictionary))
        {
            return false;
        }

        try
        {
            KeyValuePair<object, object>[] resources = [.. dictionary];
            ReportCollisions(dictionary, resources);

            Dictionary<object, ResourceDictionary> resourceOwners = new(_resourceOwners, _resourceOwners.Comparer);
            IndexResources(resources, dictionary, resourceOwners);

            _dictionaries.Add(dictionary);
            try
            {
                _applicationResources.MergedDictionaries.Add(dictionary);
                _resourceOwners = resourceOwners;
                return true;
            }
            catch
            {
                _dictionaries.Remove(dictionary);
                throw;
            }
        }
        catch
        {
            _registered.Remove(dictionary);
            throw;
        }
    }

    private void ReportCollisions(
        ResourceDictionary winningDictionary,
        IReadOnlyList<KeyValuePair<object, object>> resources)
    {
        if (CollisionDetected is null && !XamlHostEventSource.Log.IsEnabled())
        {
            return;
        }

        foreach (KeyValuePair<object, object> resource in resources)
        {
            if (_resourceOwners.TryGetValue(resource.Key, out ResourceDictionary? existing))
            {
                XamlHostEventSource.Log.ResourceCollision(resource.Key.ToString() ?? resource.Key.GetType().Name);
                CollisionDetected?.Invoke(
                    this,
                    new(resource.Key, existing, winningDictionary));
            }
        }
    }

    private static void IndexResources(
        IReadOnlyList<KeyValuePair<object, object>> resources,
        ResourceDictionary dictionary,
        Dictionary<object, ResourceDictionary> resourceOwners)
    {
        foreach (KeyValuePair<object, object> resource in resources)
        {
            resourceOwners[resource.Key] = dictionary;
        }
    }
}