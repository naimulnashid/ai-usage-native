using System.Security.Cryptography;

namespace UsageCore.Parsing;

/// <summary>A file's size and last write, which together say whether it has changed.</summary>
internal readonly record struct FileStamp(long Length, long WrittenTicks)
{
    /// <summary>Null when the file cannot be looked at, which reads as "changed".</summary>
    public static FileStamp? Of(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>
/// What each transcript said, kept between parses, so a refresh reads only the
/// files that changed.
/// </summary>
/// <remarks>
/// <para><b>Never a cached result.</b> It holds what <c>ReadFile</c> took from
/// one file and nothing worked out from it: no totals, no prices, no projects.
/// De-duplication, pricing, merging and the archive run in full on every
/// refresh, so a new price or merge rule reaches every number as before.</para>
/// <para><b>A file is taken from here only while its size and last write are
/// what they were just BEFORE it was read</b>, so a file written to during the
/// read is read again next time. One that gave a warning or an implausible
/// timestamp is never kept: those depend on the moment it was read.</para>
/// <para><b>Only the build that wrote it reads it</b> (<see cref="Build"/>), so
/// a parser change can never be answered with what the old parser saw.
/// A hash covers the whole file; anything wrong with it reads as no cache.</para>
/// <para>Numbers, model names, message ids, working directories and file paths.
/// No message content. Safe to delete at any time.</para>
/// </remarks>
internal static class TranscriptCache
{
    private static readonly byte[] Build = typeof(TranscriptCache).Module.ModuleVersionId.ToByteArray();

    /// <summary>
    /// Every file's records in the order given: from the cache where the stamp
    /// still matches, else read, in parallel. A null <paramref name="cacheFile"/>
    /// reads everything.
    /// </summary>
    /// <param name="stamp">The file's stamp, or null when it must be read whatever its stamp says.</param>
    /// <param name="keep">Whether what a read returned may be used again.</param>
    /// <param name="revive">Rebuilds the records of the file at an index; must read all that <paramref name="write"/> wrote.</param>
    public static T[] ReadAll<T>(
        string? cacheFile,
        IReadOnlyList<string> paths,
        Func<string, FileStamp?> stamp,
        Func<int, LineBuffer, T> read,
        Func<T, bool> keep,
        Action<CacheWriter, T> write,
        Func<CacheReader, int, T> revive) where T : class
    {
        var result = new T[paths.Count];
        var stamps = new FileStamp?[paths.Count];
        var stored = 0;
        if (cacheFile is not null)
        {
            for (var i = 0; i < stamps.Length; i++) stamps[i] = stamp(paths[i]);
            stored = Load(cacheFile, paths, stamps, result, revive);
        }

        // Largest first: a long file started last would leave the other workers idle.
        var changed = Enumerable.Range(0, result.Length).Where(i => result[i] is null).ToArray();
        if (changed.Length < result.Length) changed = [.. changed.OrderByDescending(i => stamps[i]?.Length ?? 0)];
        Parallel.For(0, changed.Length, () => new LineBuffer(), (n, _, buffer) =>
        {
            result[changed[n]] = read(changed[n], buffer);
            return buffer;
        }, _ => { });

        if (cacheFile is null) return result;
        var kept = Enumerable.Range(0, result.Length).Where(i => stamps[i] is not null && keep(result[i])).ToArray();
        // Nothing newly read that can be kept, and nothing gone: the file is already right.
        if (kept.Length != stored || changed.Any(i => stamps[i] is not null && keep(result[i]))) Save(cacheFile, paths, stamps, result, kept, write);
        return result;
    }

    /// <summary>Fills in every unchanged file, and returns how many entries the cache holds.</summary>
    private static int Load<T>(string cacheFile, IReadOnlyList<string> paths, FileStamp?[] stamps, T[] result, Func<CacheReader, int, T> revive) where T : class
    {
        try
        {
            if (!File.Exists(cacheFile)) return 0;
            var bytes = File.ReadAllBytes(cacheFile);
            var body = bytes.Length - SHA256.HashSizeInBytes;
            if (body < Build.Length || !bytes.AsSpan(0, Build.Length).SequenceEqual(Build)) return 0;
            if (!SHA256.HashData(bytes.AsSpan(0, body)).AsSpan().SequenceEqual(bytes.AsSpan(body))) return 0;

            using var stream = new MemoryStream(bytes, Build.Length, body - Build.Length);
            using var r = new CacheReader(stream);
            r.ReadStrings();
            var index = new Dictionary<string, int>(paths.Count, StringComparer.Ordinal);
            for (var i = 0; i < paths.Count; i++) index[paths[i]] = i;
            var count = r.ReadInt32();
            for (var n = 0; n < count; n++)
            {
                var path = r.ReadString();
                var was = new FileStamp(r.ReadInt64(), r.ReadInt64());
                var next = r.ReadInt32() + stream.Position;
                if (index.TryGetValue(path, out var i) && stamps[i] == was) result[i] = revive(r, i);
                stream.Position = next;
            }
            return count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            // Unreadable is the same as absent: every file is read.
            Array.Clear(result);
            return 0;
        }
    }

    private static void Save<T>(string cacheFile, IReadOnlyList<string> paths, FileStamp?[] stamps, T[] result, int[] kept, Action<CacheWriter, T> write)
    {
        // Two processes can save at once; each writes its own file and the last rename wins.
        var temp = $"{cacheFile}.{Environment.ProcessId}.tmp";
        try
        {
            using var entries = new MemoryStream();
            using var w = new CacheWriter(entries);
            w.Write(kept.Length);
            foreach (var i in kept)
            {
                w.Write(paths[i]);
                w.Write(stamps[i]!.Value.Length);
                w.Write(stamps[i]!.Value.WrittenTicks);
                var sizeAt = entries.Position;
                w.Write(0);
                write(w, result[i]);
                var end = entries.Position;
                entries.Position = sizeAt;
                w.Write((int)(end - sizeAt - sizeof(int)));
                entries.Position = end;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            using (var file = File.Create(temp))
            {
                void Put(ReadOnlySpan<byte> part)
                {
                    file.Write(part);
                    hash.AppendData(part);
                }
                Put(Build);
                Put(w.StringTable());
                Put(entries.GetBuffer().AsSpan(0, (int)entries.Length));
                file.Write(hash.GetHashAndReset());
            }
            File.Move(temp, cacheFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not saved: the next refresh reads more than it had to, and nothing else.
            try
            {
                File.Delete(temp);
            }
            catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}

/// <summary>Writes one file's records. A repeated string (a message id, a model) is written once.</summary>
internal sealed class CacheWriter(Stream stream) : BinaryWriter(stream)
{
    private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);

    public void Shared(string? value)
    {
        if (value is null)
        {
            Write7BitEncodedInt(0);
            return;
        }
        if (!_ids.TryGetValue(value, out var id)) _ids[value] = id = _ids.Count + 1;
        Write7BitEncodedInt(id);
    }

    public void Optional(long? value)
    {
        Write(value.HasValue);
        if (value is { } v) Write(v);
    }

    /// <summary>The shared strings in id order, to go ahead of the entries that name them.</summary>
    public byte[] StringTable()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(_ids.Count);
        foreach (var value in _ids.OrderBy(kv => kv.Value).Select(kv => kv.Key)) w.Write(value);
        w.Flush();
        return stream.ToArray();
    }
}

internal sealed class CacheReader(Stream stream) : BinaryReader(stream)
{
    private string[] _strings = [];

    public void ReadStrings()
    {
        _strings = new string[ReadInt32()];
        for (var i = 0; i < _strings.Length; i++) _strings[i] = ReadString();
    }

    public string? Shared() => Read7BitEncodedInt() is var id and > 0 ? _strings[id - 1] : null;

    public long? Optional() => ReadBoolean() ? ReadInt64() : null;
}
