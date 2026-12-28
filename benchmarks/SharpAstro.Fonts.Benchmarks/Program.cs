using System.Globalization;
using BenchmarkDotNet.Running;
using SharpAstro.Fonts;
using SharpAstro.Fonts.Benchmarks;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping;

// Diagnostic: `dotnet run -- --lookups` prints how many GSUB/GPOS lookups the DejaVu `latn` plan
// enables — i.e. how many coverage probes per glyph the LookupRunner would do without the digest.
if (args.Length > 0 && args[0] == "--lookups")
{
    var dejaVu = ShapingFont.Create(OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.DejaVuSans)));
    var plan = dejaVu.GetPlan(new Tag("latn"), ShapeDirection.LeftToRight);
    Console.WriteLine($"DejaVu Sans 'latn' plan: {plan.SubstitutionLookups.Length} GSUB + " +
        $"{plan.PositioningLookups.Length} GPOS lookups = " +
        $"{plan.SubstitutionLookups.Length + plan.PositioningLookups.Length} coverage probes/glyph (pre-digest)");
    return;
}

// Diagnostic: `dotnet run -- --mtsdf [count]` times the MTSDF generator against the one from before FON65 over Latin
// and Chinese glyphs, `count` characters from each Chinese range (100 takes about a minute).
if (args.Length > 0 && args[0] == "--mtsdf")
{
    MtsdfDiagnostic.Run(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 100);
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
