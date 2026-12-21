using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Telaelus.Imaging;

/// <summary>
/// An RGB picture drawn pixel by pixel and written as a PNG: one filter byte (none) per row, the
/// rows deflated with zlib, and the chunk CRCs computed here, so no tool needs an image library.
/// The survey's maps and the arena's trails draw with it.
/// </summary>
public sealed class Png
{
    private readonly byte[] _pixels;

    public Png(int width, int height, (byte R, byte G, byte B) background)
    {
        Width = width;
        Height = height;
        _pixels = new byte[width * height * 3];
        Fill(0, 0, width, height, background);
    }

    public int Width { get; }

    public int Height { get; }

    public void Set(int x, int y, (byte R, byte G, byte B) color)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return;
        }
        int i = (y * Width + x) * 3;
        _pixels[i] = color.R;
        _pixels[i + 1] = color.G;
        _pixels[i + 2] = color.B;
    }

    public void Fill(int x, int y, int width, int height, (byte R, byte G, byte B) color)
    {
        for (int dy = 0; dy < height; dy++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                Set(x + dx, y + dy, color);
            }
        }
    }

    /// <summary>A one-pixel line from one point to another (Bresenham's), both ends drawn.</summary>
    public void Line(int x0, int y0, int x1, int y1, (byte R, byte G, byte B) color)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        while (true)
        {
            Set(x0, y0, color);
            if (x0 == x1 && y0 == y1)
            {
                return;
            }
            int twice = 2 * error;
            if (twice >= dy)
            {
                error += dy;
                x0 += sx;
            }
            if (twice <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }

    /// <summary>An X of a half size in pixels, two pixels thick.</summary>
    public void Cross(int cx, int cy, int half, (byte R, byte G, byte B) color)
    {
        for (int offset = 0; offset < 2; offset++)
        {
            Line(cx - half + offset, cy - half, cx + half + offset, cy + half, color);
            Line(cx - half + offset, cy + half, cx + half + offset, cy - half, color);
        }
    }

    /// <summary>A color part way from one to another (0 the first, 1 the second).</summary>
    public static (byte R, byte G, byte B) Mix((byte R, byte G, byte B) from, (byte R, byte G, byte B) to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return ((byte)Math.Round(from.R + (to.R - from.R) * t),
            (byte)Math.Round(from.G + (to.G - from.G) * t),
            (byte)Math.Round(from.B + (to.B - from.B) * t));
    }

    /// <summary>A filled disc with a ring of another color.</summary>
    public void Disc(int cx, int cy, int radius, (byte R, byte G, byte B) fill, (byte R, byte G, byte B) ring)
    {
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int d = dx * dx + dy * dy;
                if (d <= radius * radius)
                {
                    Set(cx + dx, cy + dy, d > (radius - 2) * (radius - 2) ? ring : fill);
                }
            }
        }
    }

    /// <summary>Writes text in the 3 x 5 font, each font pixel drawn <paramref name="scale"/> pixels wide; returns the x after it.</summary>
    public int Text(int x, int y, string text, (byte R, byte G, byte B) color, int scale = 2)
    {
        foreach (char c in text.ToUpperInvariant())
        {
            if (Glyphs.TryGetValue(c, out string? glyph))
            {
                for (int row = 0; row < 5; row++)
                {
                    for (int col = 0; col < 3; col++)
                    {
                        if (glyph[row * 3 + col] == '#')
                        {
                            Fill(x + col * scale, y + row * scale, scale, scale, color);
                        }
                    }
                }
            }
            x += 4 * scale;
        }
        return x;
    }

    public void Save(string path)
    {
        using var file = File.Create(path);
        file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)Width);
        WriteBigEndian(header, 4, (uint)Height);
        header[8] = 8;
        header[9] = 2;
        WriteChunk(file, "IHDR", header);
        using (var raw = new MemoryStream())
        {
            using (var zlib = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            {
                for (int y = 0; y < Height; y++)
                {
                    zlib.WriteByte(0);
                    zlib.Write(_pixels, y * Width * 3, Width * 3);
                }
            }
            WriteChunk(file, "IDAT", raw.ToArray());
        }
        WriteChunk(file, "IEND", Array.Empty<byte>());
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        stream.Write(length);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        uint crc = Crc(Crc(0xFFFFFFFFu, typeBytes), data) ^ 0xFFFFFFFFu;
        var crcBytes = new byte[4];
        WriteBigEndian(crcBytes, 0, crc);
        stream.Write(crcBytes);
    }

    private static void WriteBigEndian(byte[] into, int at, uint value)
    {
        into[at] = (byte)(value >> 24);
        into[at + 1] = (byte)(value >> 16);
        into[at + 2] = (byte)(value >> 8);
        into[at + 3] = (byte)value;
    }

    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }

    private static uint Crc(uint crc, byte[] data)
    {
        foreach (byte b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    // Each glyph is 5 rows of 3 cells, '#' lit.
    private static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = ".#.#.#####.##.#",
        ['B'] = "##.#.###.#.###.",
        ['C'] = ".###..#..#...##",
        ['D'] = "##.#.##.##.###.",
        ['E'] = "####..##.#..###",
        ['F'] = "####..##.#..#..",
        ['G'] = ".###..#.##.#.##",
        ['H'] = "#.##.#####.##.#",
        ['I'] = "###.#..#..#.###",
        ['J'] = "..#..#..##.#.#.",
        ['K'] = "#.##.###.#.##.#",
        ['L'] = "#..#..#..#..###",
        ['M'] = "#.########.##.#",
        ['N'] = "##.#.##.##.##.#",
        ['O'] = ".#.#.##.##.#.#.",
        ['P'] = "##.#.###.#..#..",
        ['Q'] = ".#.#.##.#.#...#",
        ['R'] = "##.#.###.#.##.#",
        ['S'] = ".###...#...###.",
        ['T'] = "###.#..#..#..#.",
        ['U'] = "#.##.##.##.####",
        ['V'] = "#.##.##.##.#.#.",
        ['W'] = "#.##.########.#",
        ['X'] = "#.##.#.#.#.##.#",
        ['Y'] = "#.##.#.#..#..#.",
        ['Z'] = "###..#.#.#..###",
        ['0'] = "####.##.##.####",
        ['1'] = ".#.##..#..#.###",
        ['2'] = "###..#####..###",
        ['3'] = "###..####..####",
        ['4'] = "#.##.####..#..#",
        ['5'] = "####..###..####",
        ['6'] = "####..####.####",
        ['7'] = "###..#..#..#..#",
        ['8'] = "####.#####.####",
        ['9'] = "####.####..####",
        [':'] = "....#.....#....",
        ['.'] = ".............#.",
        [','] = "..........#.#..",
        ['-'] = "......###......",
        ['('] = ".#.#..#..#...#.",
        [')'] = ".#...#..#..#.#.",
        ['/'] = "..#..#.#.#..#..",
        ['+'] = "....#.###.#....",
        ['='] = "...###...###...",
        [' '] = "..............."
    };
}
