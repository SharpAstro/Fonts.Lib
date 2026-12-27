using SharpAstro.Fonts.IO;

namespace SharpAstro.Fonts.Tests;

/// <summary>Links are followed wherever they are in a path. The links are made up, so this runs where none can be made.</summary>
public class LinkedPathTests
{
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;

    private static string At(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Resolve(string path, params (string Link, string Target)[] links)
        => LinkedPath.Resolve(path, p => links.FirstOrDefault(l => l.Link == p).Target);

    [Fact]
    public void APathWithNoLink_IsItself()
        => Resolve(At("fonts", "a.ttf")).ShouldBe(At("fonts", "a.ttf"));

    [Fact]
    public void ALinkedFile_IsItsTarget()
        => Resolve(At("fonts", "a.ttf"), (At("fonts", "a.ttf"), At("nas", "a.ttf"))).ShouldBe(At("nas", "a.ttf"));

    [Fact]
    public void ALinkedFolder_IsFollowed_AndSoIsWhatItsTargetLiesBehind()
        => Resolve(At("fonts", "usb", "a.ttf"),
                (At("fonts", "usb"), At("mounts", "stick")),
                (At("mounts"), At("media")))
            .ShouldBe(At("media", "stick", "a.ttf"));

    [Fact]
    public void LinksThatDoNotEnd_Throw()
        => Should.Throw<IOException>(() => Resolve(At("a"), (At("a"), At("b")), (At("b"), At("a"))));
}
