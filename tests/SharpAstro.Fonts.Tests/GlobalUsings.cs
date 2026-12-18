global using Shouldly;
global using SharpAstro.Fonts;
global using SharpAstro.Fonts.Color;
global using Xunit;
// The colour type is RGBAColor32 (namespace SharpAstro.Raster) since Fonts.Lib 3.0 / Codecs 4.0; the scene's Rgba32 is gone.
// Only RGBAColor32 is in that namespace here, so importing it clashes with nothing.
global using SharpAstro.Raster;
