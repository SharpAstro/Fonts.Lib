// One colour type for the stack: RGBAColor32 (SharpAstro.Codecs.Abstractions, namespace SharpAstro.Raster) since
// Codecs 4.0, which removed the scene's Rgba32. Fonts.Lib had its own of the same shape (SharpAstro.Fonts.Color.Rgba32)
// until 2.0 and used the scene's until 3.0. Only RGBAColor32 is in this namespace here (the Raster package is not
// referenced), so importing it clashes with nothing.
global using SharpAstro.Raster;
