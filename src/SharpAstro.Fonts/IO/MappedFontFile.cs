using System.Buffers;
using System.IO.MemoryMappedFiles;

namespace SharpAstro.Fonts.IO;

/// <summary>
/// A font file mapped read-only into memory, as a <see cref="Memory{T}"/> the parsers can hold like any array. The
/// pages are the file's own, so a font of many megabytes costs only what is read of it.
///
/// <para><b>It is never unmapped</b>: there is no finalizer and no <c>Dispose</c> that lets the view go. The parsers
/// work on spans, and a span does not keep its <see cref="MemoryManager{T}"/> alive, so nothing can know that the last
/// one is gone. A read of an unmapped page in the middle of a render ends the process, with nothing to catch. The view
/// therefore lives as long as the process does (the pointer acquired below holds its handle open).</para>
/// </summary>
internal sealed unsafe class MappedFontFile : MemoryManager<byte>
{
    private readonly byte* _pointer;
    private readonly int _length;

    private MappedFontFile(byte* pointer, int length)
    {
        _pointer = pointer;
        _length = length;
    }

    /// <summary>
    /// The bytes of the file at <paramref name="fullPath"/>: mapped where that is safe (<see cref="MayMap(string)"/>),
    /// otherwise read into an array. A file that cannot be mapped is read too, so what is thrown for one that cannot be
    /// opened is what <see cref="File.ReadAllBytes(string)"/> throws.
    /// </summary>
    public static ReadOnlyMemory<byte> Open(string fullPath) => Open(fullPath, DriveTypeOf);

    /// <inheritdoc cref="Open(string)"/>
    /// <param name="fullPath">The file's full path, with no link in it (<see cref="LinkedPath.Resolve(string)"/>).</param>
    /// <param name="driveTypeOf">What kind of drive a path is on.</param>
    internal static ReadOnlyMemory<byte> Open(string fullPath, Func<string, DriveType> driveTypeOf)
        => MayMap(fullPath, driveTypeOf) && TryMap(fullPath) is { } mapped ? mapped.Memory : File.ReadAllBytes(fullPath);

    /// <summary>
    /// Whether the file may be mapped. A page of a mapped file that cannot be fetched (the share went away, the drive
    /// was pulled out) ends the process instead of throwing, so only a file on a fixed or RAM drive is mapped.
    /// <para>This goes by what .NET reports. A USB hard disk reports fixed on Windows, and so does an ext4 or exFAT USB
    /// drive on Linux, where the answer goes by the file system's name: such a drive is not detected.</para>
    /// </summary>
    internal static bool MayMap(string fullPath) => MayMap(fullPath, DriveTypeOf);

    /// <inheritdoc cref="MayMap(string)"/>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="driveTypeOf">What kind of drive a path is on.</param>
    internal static bool MayMap(string fullPath, Func<string, DriveType> driveTypeOf)
    {
        if (OperatingSystem.IsBrowser() || OperatingSystem.IsWasi()) return false;
        // A UNC path names no drive to ask about.
        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal) || fullPath.StartsWith("//", StringComparison.Ordinal))
            return false;
        try
        {
            return driveTypeOf(fullPath) is DriveType.Fixed or DriveType.Ram;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Windows answers for a drive letter; elsewhere the file system is the one the file itself is on.
    internal static DriveType DriveTypeOf(string fullPath)
        => new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(fullPath)! : fullPath).DriveType;

    private static MappedFontFile? TryMap(string fullPath)
    {
        try
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            // The file's length, not the view's capacity, which is rounded up to a whole page.
            var length = stream.Length;
            if (length is 0 or > int.MaxValue) return null;

            // The view keeps the mapping, so the map and the stream are closed once it exists.
            using var map = MemoryMappedFile.CreateFromFile(stream, mapName: null, capacity: 0,
                MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
            var view = map.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
            byte* pointer = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            return new MappedFontFile(pointer + view.PointerOffset, (int)length);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public override Span<byte> GetSpan() => new(_pointer, _length);

    /// <inheritdoc/>
    public override MemoryHandle Pin(int elementIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)elementIndex, (uint)_length);
        return new MemoryHandle(_pointer + elementIndex);
    }

    /// <summary>Nothing to undo: the view never moves.</summary>
    public override void Unpin()
    {
    }

    /// <summary>Does nothing, on purpose: see the type.</summary>
    protected override void Dispose(bool disposing)
    {
    }
}
