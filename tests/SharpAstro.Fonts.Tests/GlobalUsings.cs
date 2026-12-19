global using Shouldly;
global using SharpAstro.Fonts;
global using SharpAstro.Fonts.Color;
global using Xunit;
// The colour type is RGBAColor32 (namespace SharpAstro.Raster) since Fonts.Lib 3.0 / Codecs 4.0; the scene's Rgba32 is gone.
// SharpAstro.Raster's raster types are in it too (SharpAstro.Fonts draws with its PolygonRasterizer), and none shares a name with
// anything here, so importing it clashes with nothing.
global using SharpAstro.Raster;
