using System.Collections.Concurrent;
using System.Security.Cryptography;
using SpanDraft.Core.Sections;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// Contours that were read and completely checked while the program runs. The key is the SHA-256 of the exact JSON text of a
/// geometry, so only a definition that is written the same to the last digit is reused, never a similar one, and reading it
/// again could give nothing else. Definitions are immutable and can be shared by libraries and versions. It holds a limited
/// amount, is never stored, and dropping any part of it only costs a new check.
/// </summary>
internal sealed class ContourReuse(long capacity = ContourReuse.DefaultCapacity)
{
    /// <summary>Of JSON text; about a million elements.</summary>
    internal const long DefaultCapacity = 48L * 1024 * 1024;
    internal static readonly ContourReuse Shared = new();

    private sealed record Entry(Lazy<ContourSectionDefinition> Definition, long Size) { public long Used; }

    private readonly ConcurrentDictionary<UInt256Key, Entry> _entries = new();
    private readonly object _trim = new();
    private long _size, _clock, _computed;

    /// <summary>How often a definition was really read and checked.</summary>
    internal long Computed => Interlocked.Read(ref _computed);
    internal long Size => Interlocked.Read(ref _size);

    /// <summary>The known definition of this text, or the one <paramref name="read"/> gives. At the same time, one text is read once.</summary>
    internal ContourSectionDefinition GetOrRead(ReadOnlySpan<byte> json, Func<ContourSectionDefinition> read)
    {
        var key = UInt256Key.Of(json);
        if (!_entries.TryGetValue(key, out var entry))
        {
            var created = new Entry(new(() => { Interlocked.Increment(ref _computed); return read(); }), json.Length);
            entry = _entries.GetOrAdd(key, created);
            if (ReferenceEquals(entry, created) && Interlocked.Add(ref _size, created.Size) > capacity) Trim(key);
        }
        Volatile.Write(ref entry.Used, Interlocked.Increment(ref _clock));
        try { return entry.Definition.Value; }
        catch
        {
            // An invalid geometry is no known definition; the next reader gets its own error.
            if (_entries.TryRemove(new KeyValuePair<UInt256Key, Entry>(key, entry))) Interlocked.Add(ref _size, -entry.Size);
            throw;
        }
    }

    /// <summary>Forgets everything, as after a program start.</summary>
    internal void Clear()
    {
        foreach (var entry in _entries.ToArray())
            if (_entries.TryRemove(entry)) Interlocked.Add(ref _size, -entry.Value.Size);
    }

    /// <summary>Drops the definitions that were not used for the longest time, down to three quarters of the capacity.</summary>
    private void Trim(UInt256Key keep)
    {
        lock (_trim)
        {
            if (Size <= capacity) return;
            foreach (var old in _entries.Where(e => e.Key != keep).OrderBy(e => Volatile.Read(ref e.Value.Used)).ToArray())
            {
                if (Size <= capacity * 3 / 4) break;
                if (_entries.TryRemove(old)) Interlocked.Add(ref _size, -old.Value.Size);
            }
        }
    }

    private readonly record struct UInt256Key(UInt128 High, UInt128 Low)
    {
        internal static UInt256Key Of(ReadOnlySpan<byte> json)
        {
            Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
            SHA256.HashData(json, hash);
            return new(System.Buffers.Binary.BinaryPrimitives.ReadUInt128BigEndian(hash), System.Buffers.Binary.BinaryPrimitives.ReadUInt128BigEndian(hash[16..]));
        }
    }
}
