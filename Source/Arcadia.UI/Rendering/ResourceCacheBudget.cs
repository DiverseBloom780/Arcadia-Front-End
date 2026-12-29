using System;
using System.Collections.Generic;

namespace Arcadia.UI.Rendering;

/// <summary>A small byte-budgeted least-recently-used owner for disposable graphics resources.</summary>
public sealed class ResourceCacheBudget<TKey, TResource> : IDisposable
    where TKey : notnull
    where TResource : IDisposable
{
    private sealed class Entry
    {
        public required TResource Resource { get; init; }
        public required long Bytes { get; init; }
        public required long LastUse { get; set; }
    }

    private readonly Dictionary<TKey, Entry> _entries;
    private long _clock;
    private bool _disposed;

    public long CapacityBytes { get; }
    public long UsedBytes { get; private set; }
    public int Count => _entries.Count;

    public ResourceCacheBudget(long capacityBytes, IEqualityComparer<TKey>? comparer = null)
    {
        CapacityBytes = Math.Max(1, capacityBytes);
        _entries = new Dictionary<TKey, Entry>(comparer);
    }

    public bool TryGet(TKey key, out TResource? resource)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            entry.LastUse = ++_clock;
            resource = entry.Resource;
            return true;
        }
        resource = default;
        return false;
    }

    public bool TryAdd(TKey key, TResource resource, long bytes)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (bytes <= 0 || bytes > CapacityBytes) return false;
        if (_entries.Remove(key, out var existing))
        {
            UsedBytes -= existing.Bytes;
            existing.Resource.Dispose();
        }

        while (UsedBytes + bytes > CapacityBytes)
            EvictLeastRecentlyUsed();

        _entries.Add(key, new Entry { Resource = resource, Bytes = bytes, LastUse = ++_clock });
        UsedBytes += bytes;
        return true;
    }

    private void EvictLeastRecentlyUsed()
    {
        TKey? oldestKey = default;
        Entry? oldest = null;
        foreach (var pair in _entries)
        {
            if (oldest == null || pair.Value.LastUse < oldest.LastUse)
            {
                oldestKey = pair.Key;
                oldest = pair.Value;
            }
        }
        if (oldest == null || oldestKey is null) return;
        _entries.Remove(oldestKey);
        UsedBytes -= oldest.Bytes;
        oldest.Resource.Dispose();
    }

    public void Clear()
    {
        foreach (var entry in _entries.Values) entry.Resource.Dispose();
        _entries.Clear();
        UsedBytes = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
    }
}
