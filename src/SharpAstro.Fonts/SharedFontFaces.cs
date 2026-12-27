using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SharpAstro.Fonts.IO;

namespace SharpAstro.Fonts;

/// <summary>
/// The faces <see cref="OpenTypeFont.LoadShared"/> has handed out in this process.
///
/// <para>A file is one entry, keyed by its full path with the links followed (<see cref="LinkedPath"/>; ignoring case on
/// Windows only), length and last write time, so a file that was replaced is another file. Where the links cannot be followed
/// the key is the full path as given, and the file is read. An entry holds its mapping strongly for the life of the process (see
/// <see cref="MappedFontFile"/>: it is never unmapped, so there is nothing to gain by forgetting it) and each parsed
/// face weakly, per face index, so managed memory goes with the last holder. The bytes of a file that was read instead
/// of mapped are held weakly too; the faces keep them alive. A failed load is not remembered.</para>
/// </summary>
internal static class SharedFontFaces
{
    private static readonly ConcurrentDictionary<Key, Entry> Files = new(new KeyComparer());

    public static OpenTypeFont Get(string path, int faceIndex)
        => Get(path, faceIndex, MappedFontFile.DriveTypeOf);

    /// <inheritdoc cref="Get(string, int)"/>
    /// <param name="path">The font file, or a link to it.</param>
    /// <param name="faceIndex">The face of a collection.</param>
    /// <param name="driveTypeOf">What kind of drive a path is on.</param>
    /// <param name="linkTargetOf">Where a link leads in one step; <see langword="null"/> asks the file system.</param>
    internal static OpenTypeFont Get(string path, int faceIndex, Func<string, DriveType> driveTypeOf,
        Func<string, string?>? linkTargetOf = null)
    {
        var fullPath = Path.GetFullPath(path);
        Key key;
        try
        {
            if (TargetOf(fullPath, linkTargetOf ?? LinkedPath.LinkTargetOf) is { } target)
            {
                key = new Key(target.FullName, target.Length, target.LastWriteTimeUtc.Ticks);
            }
            else
            {
                // Still one face, but read, never mapped: the drive it is on is not known.
                key = KeyByOpening(fullPath);
                driveTypeOf = static _ => DriveType.Unknown;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not there, a folder, or not to be opened: throw what LoadFromFile throws.
            return OpenTypeFont.LoadFromFile(path, faceIndex);
        }

        return Files.GetOrAdd(key, static _ => new Entry()).Face(key.Path, faceIndex, driveTypeOf);
    }

    /// <summary>
    /// The file a path leads to. The key, the drive rule and the file opened are all the target's: a link's length and
    /// time do not change when its target is replaced, and its drive may not be the target's.
    /// <see langword="null"/> where that cannot be told, though the system may open the path all the same: a volume
    /// mounted into a folder on Windows, whose target .NET gives as a path that is not there, or a folder on the way
    /// that may not be asked about.
    /// </summary>
    private static FileInfo? TargetOf(string fullPath, Func<string, string?> linkTargetOf)
    {
        try
        {
            var target = new FileInfo(LinkedPath.Resolve(fullPath, linkTargetOf));
            return target.Exists ? target : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Asks the opened file for its length and time: asked by path, a link answers with its own.
    private static Key KeyByOpening(string fullPath)
    {
        using var file = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new Key(fullPath, RandomAccess.GetLength(file), File.GetLastWriteTimeUtc(file).Ticks);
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

        public OpenTypeFont Face(string fullPath, int faceIndex, Func<string, DriveType> driveTypeOf)
        {
            lock (_lock)
            {
                if (_faces.TryGetValue(faceIndex, out var held) && held.TryGetTarget(out var face))
                    return face;

                face = OpenTypeFont.Load(Data(fullPath, driveTypeOf), faceIndex);
                _faces[faceIndex] = new WeakReference<OpenTypeFont>(face);
                return face;
            }
        }

        private ReadOnlyMemory<byte> Data(string fullPath, Func<string, DriveType> driveTypeOf)
        {
            if (!_mapped.IsEmpty) return _mapped;
            if (_read is not null && _read.TryGetTarget(out var bytes)) return bytes;

            var data = MappedFontFile.Open(fullPath, driveTypeOf);
            // An array was read and is the faces' to keep alive; anything else is a mapping, which stays.
            if (MemoryMarshal.TryGetArray(data, out var array))
                _read = new WeakReference<byte[]>(array.Array!);
            else
                _mapped = data;
            return data;
        }
    }
}
