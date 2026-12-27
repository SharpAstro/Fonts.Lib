using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SharpAstro.Fonts.IO;

namespace SharpAstro.Fonts;

/// <summary>
/// The faces <see cref="OpenTypeFont.LoadShared"/> has handed out in this process.
///
/// <para>A file is one entry, keyed by its full path (ignoring case on Windows only), length and last write time, so a
/// file that was replaced is another file. An entry holds its mapping strongly for the life of the process (see
/// <see cref="MappedFontFile"/>: it is never unmapped, so there is nothing to gain by forgetting it) and each parsed
/// face weakly, per face index, so managed memory goes with the last holder. The bytes of a file that was read instead
/// of mapped are held weakly too; the faces keep them alive. A failed load is not remembered.</para>
/// </summary>
internal static class SharedFontFaces
{
    private static readonly ConcurrentDictionary<Key, Entry> Files = new(new KeyComparer());

    public static OpenTypeFont Get(string path, int faceIndex)
    {
        var fullPath = Path.GetFullPath(path);
        var file = new FileInfo(fullPath);
        // A link's own length and time do not change when its target is replaced, so ask the target.
        if (file.LinkTarget is not null && file.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target)
            file = target;
        // Not there: throw what LoadFromFile throws.
        if (!file.Exists) return OpenTypeFont.LoadFromFile(path, faceIndex);

        var key = new Key(fullPath, file.Length, file.LastWriteTimeUtc.Ticks);
        return Files.GetOrAdd(key, static _ => new Entry()).Face(fullPath, faceIndex);
    }

    private readonly record struct Key(string Path, long Length, long LastWriteTicks);

    private sealed class KeyComparer : IEqualityComparer<Key>
    {
        private static readonly StringComparer Paths =
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        public bool Equals(Key x, Key y)
            => x.Length == y.Length && x.LastWriteTicks == y.LastWriteTicks && Paths.Equals(x.Path, y.Path);

        public int GetHashCode(Key key) => HashCode.Combine(Paths.GetHashCode(key.Path), key.Length, key.LastWriteTicks);
    }

    private sealed class Entry
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<int, WeakReference<OpenTypeFont>> _faces = [];
        private ReadOnlyMemory<byte> _mapped;
        private WeakReference<byte[]>? _read;

        public OpenTypeFont Face(string fullPath, int faceIndex)
        {
            lock (_lock)
            {
                if (_faces.TryGetValue(faceIndex, out var held) && held.TryGetTarget(out var face))
                    return face;

                face = OpenTypeFont.Load(Data(fullPath), faceIndex);
                _faces[faceIndex] = new WeakReference<OpenTypeFont>(face);
                return face;
            }
        }

        private ReadOnlyMemory<byte> Data(string fullPath)
        {
            if (!_mapped.IsEmpty) return _mapped;
            if (_read is not null && _read.TryGetTarget(out var bytes)) return bytes;

            var data = MappedFontFile.Open(fullPath);
            // An array was read and is the faces' to keep alive; anything else is a mapping, which stays.
            if (MemoryMarshal.TryGetArray(data, out var array))
                _read = new WeakReference<byte[]>(array.Array!);
            else
                _mapped = data;
            return data;
        }
    }
}
