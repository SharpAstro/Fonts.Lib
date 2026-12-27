namespace SharpAstro.Fonts.IO;

/// <summary>
/// Where a path really leads: every link on the way, a linked folder (a junction too) as much as a linked file. What
/// may be mapped is decided by the drive the bytes are on, which the path of a link does not say.
/// </summary>
internal static class LinkedPath
{
    // More than any system follows: a longer chain is a loop.
    private const int MostLinks = 64;

    /// <summary>The path with no link in it that leads where <paramref name="fullPath"/> does.</summary>
    /// <exception cref="IOException">A part of the path is not there, or its links do not end.</exception>
    public static string Resolve(string fullPath) => Resolve(fullPath, LinkTargetOf);

    /// <inheritdoc cref="Resolve(string)"/>
    /// <param name="fullPath">A full path.</param>
    /// <param name="linkTargetOf">The full path a link leads to in one step; <see langword="null"/> for what is no link.</param>
    internal static string Resolve(string fullPath, Func<string, string?> linkTargetOf)
    {
        var path = fullPath;
        var links = 0;
        var start = Path.GetPathRoot(path)!.Length;
        while (start < path.Length)
        {
            var end = path.AsSpan(start).IndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            end = end < 0 ? path.Length : start + end;
            if (linkTargetOf(path[..end]) is not { } target)
            {
                start = end + 1;
                continue;
            }

            if (++links > MostLinks) throw new IOException($"Too many links in '{fullPath}'.");
            // The target may lie behind links of its own, so start over from its root.
            path = end < path.Length ? Path.Join(target, path.AsSpan(end + 1)) : target;
            start = Path.GetPathRoot(path)!.Length;
        }

        return path;
    }

    /// <summary>The full path a link leads to in one step; <see langword="null"/> for what is no link.</summary>
    internal static string? LinkTargetOf(string path)
    {
        // Throws for what is not there or may not be asked about, where FileSystemInfo.LinkTarget answers "no link".
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return null;
        // Null for a reparse point that is no link, such as a file kept in a cloud.
        return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: false)?.FullName;
    }
}
