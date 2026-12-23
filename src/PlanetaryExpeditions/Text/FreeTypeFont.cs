using System.Runtime.InteropServices;
using System.Text;

namespace PlanetaryExpeditions;

/// <summary>
/// One glyph as FreeType drew it: 8-bit coverage, row by row from the top. Left and Top place it from the pen on the
/// baseline, in pixels. Advance is in 1/64 pixel. Index 0 is the font's own "missing glyph" shape.
/// </summary>
internal sealed record TextGlyph(uint Index, int Advance, int Left, int Top, int Width, int Rows, byte[] Coverage);

/// <summary>
/// A font file read by the native FreeType 2.14.3 in Ahwoo.Brutal.FreeType. That package has no C# API, so the few
/// calls needed are declared here, from the headers it ships. One thread at a time.
/// </summary>
internal sealed unsafe class FreeTypeFont : IDisposable
{
    private const int KerningFlag = 1 << 6; // FT_FACE_FLAG_KERNING
    private const int LoadAndRender = 1 << 2; // FT_LOAD_RENDER, with the default 8-bit target
    private const byte GrayPixels = 2; // FT_PIXEL_MODE_GRAY

    private GCHandle file; // FreeType reads from these bytes for as long as the face is open
    private nint library;
    private nint face;

    public FreeTypeFont(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || new FileInfo(full).Length > 32*1024*1024) throw new InvalidDataException("Choose a local font under 32 MiB.");
        var bytes = File.ReadAllBytes(full);
        if (bytes.Length > 32*1024*1024) throw new InvalidDataException("Font grew past 32 MiB.");
        file = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            Check(FT_Init_FreeType(out library), "start");
            Check(FT_New_Memory_Face(library, file.AddrOfPinnedObject(), new CLong(bytes.Length), new CLong(0), out face), $"read {path}");
            HasKerning = (((FaceHead*)face)->FaceFlags.Value & KerningFlag) != 0;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Whether the font has a 'kern' table. This FreeType build ignores kerning kept only in GPOS.</summary>
    public bool HasKerning { get; }

    public TextGlyph Rasterize(Rune character, int pixels)
    {
        SetSize(pixels);
        var index = FT_Get_Char_Index(face, new CULong((uint)character.Value));
        Check(FT_Load_Glyph(face, index, LoadAndRender), $"draw U+{character.Value:X4}");
        var slot = (GlyphSlotHead*)((FaceHead*)face)->Glyph;
        var bitmap = slot->Bitmap;
        var (width, rows) = ((int)bitmap.Width, (int)bitmap.Rows);
        if (width < 0 || rows < 0 || width > 1024 || rows > 1024 || (long)width*rows>262144) throw new InvalidDataException("Glyph coverage exceeds the prototype budget.");
        var coverage = new byte[width * rows];
        if (coverage.Length > 0)
        {
            if (bitmap.PixelMode != GrayPixels || bitmap.Pitch < width || bitmap.Buffer == 0)
            {
                throw new InvalidDataException($"FreeType drew U+{character.Value:X4} in pixel mode {bitmap.PixelMode}, pitch {bitmap.Pitch}");
            }

            for (var row = 0; row < rows; row++)
            {
                new ReadOnlySpan<byte>((byte*)bitmap.Buffer + (row * bitmap.Pitch), width).CopyTo(coverage.AsSpan(row * width));
            }
        }

        return new TextGlyph(index, (int)slot->AdvanceX.Value, slot->Left, slot->Top, width, rows, coverage);
    }

    /// <summary>How far to move the right glyph of a pair, in 1/64 pixel.</summary>
    public int Kerning(uint left, uint right, int pixels)
    {
        if (!HasKerning || left == 0 || right == 0)
        {
            return 0;
        }

        SetSize(pixels);
        Check(FT_Get_Kerning(face, left, right, 0, out var move), "kern");
        return (int)move.X.Value;
    }

    public void Dispose()
    {
        if (face != 0)
        {
            _ = FT_Done_Face(face);
            face = 0;
        }

        if (library != 0)
        {
            _ = FT_Done_FreeType(library);
            library = 0;
        }

        if (file.IsAllocated)
        {
            file.Free();
        }
    }

    private void SetSize(int pixels)
    {
        ObjectDisposedException.ThrowIf(face == 0, this);
        Check(FT_Set_Pixel_Sizes(face, 0, (uint)pixels), $"use {pixels} px");
    }

    private static void Check(int error, string action)
    {
        if (error != 0)
        {
            throw new InvalidDataException($"FreeType could not {action} (error {error})");
        }
    }

    // The start of FT_FaceRec and FT_GlyphSlotRec, in the order of freetype.h. C's long is 32-bit on Windows and
    // 64-bit elsewhere: CLong follows it.
    [StructLayout(LayoutKind.Sequential)]
    private struct FaceHead
    {
        public CLong FaceCount, FaceIndex, FaceFlags, StyleFlags, GlyphCount;
        public nint FamilyName, StyleName;
        public int SizeCount;
        public nint Sizes;
        public int CharmapCount;
        public nint Charmaps;
        public nint GenericData, GenericFinalizer;
        public CLong MinX, MinY, MaxX, MaxY;
        public ushort UnitsPerEm;
        public short Ascender, Descender, Height, MaxAdvanceWidth, MaxAdvanceHeight, UnderlinePosition, UnderlineThickness;
        public nint Glyph;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlyphSlotHead
    {
        public nint Library, Face, Next;
        public uint GlyphIndex;
        public nint GenericData, GenericFinalizer;
        public CLong Width, Height, BearingX, BearingY, HoriAdvance, VertBearingX, VertBearingY, VertAdvance;
        public CLong LinearHoriAdvance, LinearVertAdvance;
        public CLong AdvanceX, AdvanceY;
        public int Format;
        public BitmapRecord Bitmap;
        public int Left, Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapRecord
    {
        public uint Rows, Width;
        public int Pitch;
        public nint Buffer;
        public ushort GrayLevels;
        public byte PixelMode, PaletteMode;
        public nint Palette;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vector
    {
        public CLong X, Y;
    }

    [DllImport("freetype")]
    private static extern int FT_Init_FreeType(out nint library);

    [DllImport("freetype")]
    private static extern int FT_Done_FreeType(nint library);

    [DllImport("freetype")]
    private static extern int FT_New_Memory_Face(nint library, nint bytes, CLong size, CLong index, out nint face);

    [DllImport("freetype")]
    private static extern int FT_Done_Face(nint face);

    [DllImport("freetype")]
    private static extern int FT_Set_Pixel_Sizes(nint face, uint width, uint height);

    [DllImport("freetype")]
    private static extern uint FT_Get_Char_Index(nint face, CULong character);

    [DllImport("freetype")]
    private static extern int FT_Load_Glyph(nint face, uint index, int flags);

    [DllImport("freetype")]
    private static extern int FT_Get_Kerning(nint face, uint left, uint right, uint mode, out Vector move);
}
