using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;

/// <summary>Draws what ImGui made to a PNG file. The same as in Island Steward.</summary>
internal static unsafe class Renderer
{
    private static readonly ParallelOptions FewThreads = new() { MaxDegreeOfParallelism = 2 }; // several of these programs can run at once

    private static readonly uint[] CrcOf = [.. Enumerable.Range(0, 256).Select(number =>
    {
        var crc = (uint)number;
        for (var k = 0; k < 8; k++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        return crc;
    })];

    public static (nint Pixels, int Width, int Height) Atlas(ImFontAtlasPtr fonts, int index)
    {
        byte* pixels;
        int width, height, bytes;
        fonts.GetTexDataAsRGBA32(index, &pixels, &width, &height, &bytes);
        fonts.SetTexID(index, new ImTextureID((nint)index + 1));
        return ((nint)pixels, width, height);
    }

    /// <summary>A small software version of ImGui's renderer: triangles, clip rectangles, one texture.</summary>
    public static byte[] Raster(ImDrawDataPtr data, int width, int height, IReadOnlyList<(nint Pixels, int Width, int Height)> atlas)
    {
        var image = new float[width * height * 3];
        for (var l = 0; l < data.CmdListsCount; l++)
        {
            var list = new ImDrawListPtr(data.CmdLists[l]);
            for (var c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = list.CmdBuffer[c];
                var clip = cmd.ClipRect;
                var (pixels, tw, th) = atlas[(int)cmd.TextureId.Handle - 1];
                var texture = (byte*)pixels;
                for (var e = 0; e < cmd.ElemCount; e += 3)
                {
                    ImDrawVert V(int i) => list.VtxBuffer[(int)(cmd.VtxOffset + list.IdxBuffer[(int)cmd.IdxOffset + e + i])];
                    Triangle(V(0), V(1), V(2), clip, texture, tw, th);
                }
            }
        }

        var result = new byte[image.Length];
        for (var i = 0; i < result.Length; i++)
            result[i] = (byte)Math.Clamp((image[i] * 255) + .5f, 0, 255);
        return result;

        void Triangle(ImDrawVert a, ImDrawVert b, ImDrawVert c, Vector4 clip, byte* texture, int tw, int th)
        {
            // Like a graphics card: corners on a fine grid and exact sums, so an edge never misses a pixel here and there.
            (a.Pos, b.Pos, c.Pos) = (Snap(a.Pos), Snap(b.Pos), Snap(c.Pos));
            var area = Cross(a.Pos, b.Pos, c.Pos);
            if (area == 0)
                return;
            var x0 = (int)Math.Max(Math.Max(0, clip.X), MathF.Floor(Math.Min(a.Pos.X, Math.Min(b.Pos.X, c.Pos.X))));
            var x1 = (int)Math.Min(Math.Min(width, clip.Z), MathF.Ceiling(Math.Max(a.Pos.X, Math.Max(b.Pos.X, c.Pos.X))));
            var y0 = (int)Math.Max(Math.Max(0, clip.Y), MathF.Floor(Math.Min(a.Pos.Y, Math.Min(b.Pos.Y, c.Pos.Y))));
            var y1 = (int)Math.Min(Math.Min(height, clip.W), MathF.Ceiling(Math.Max(a.Pos.Y, Math.Max(b.Pos.Y, c.Pos.Y))));
            var isPlain = a.Col == b.Col && b.Col == c.Col;
            var plain = Rgba(a.Col);
            if (isPlain && plain.W == 0)
                return;
            if ((x1 - x0) * (y1 - y0) > 5000)
                Parallel.For(y0, y1, FewThreads, Row);
            else
                for (var y = y0; y < y1; y++)
                    Row(y);

            void Row(int y)
            {
                for (var x = x0; x < x1; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    float wa = (float)(Cross(b.Pos, c.Pos, p) / area), wb = (float)(Cross(c.Pos, a.Pos, p) / area), wc = (float)(Cross(a.Pos, b.Pos, p) / area);
                    if (!Inside(wa, b.Pos, c.Pos) || !Inside(wb, c.Pos, a.Pos) || !Inside(wc, a.Pos, b.Pos))
                        continue;
                    var uv = (a.Uv * wa) + (b.Uv * wb) + (c.Uv * wc);
                    var color = (isPlain ? plain : (Rgba(a.Col) * wa) + (Rgba(b.Col) * wb) + (Rgba(c.Col) * wc)) * Sample(uv, texture, tw, th);
                    var alpha = color.W;
                    if (alpha == 0)
                        continue;
                    var o = ((y * width) + x) * 3;
                    image[o] += (color.X - image[o]) * alpha;
                    image[o + 1] += (color.Y - image[o + 1]) * alpha;
                    image[o + 2] += (color.Z - image[o + 2]) * alpha;
                }
            }

            // Pixels exactly on a shared edge must belong to one triangle only.
            bool Inside(float w, Vector2 from, Vector2 to)
            {
                if (w != 0)
                    return w > 0;
                var edge = area > 0 ? to - from : from - to;
                return edge.Y < 0 || (edge.Y == 0 && edge.X > 0);
            }
        }

        static Vector4 Sample(Vector2 uv, byte* texture, int tw, int th)
        {
            float x = Math.Clamp((uv.X * tw) - .5f, 0, tw - 1), y = Math.Clamp((uv.Y * th) - .5f, 0, th - 1);
            int ix = (int)x, iy = (int)y, jx = Math.Min(ix + 1, tw - 1), jy = Math.Min(iy + 1, th - 1);
            float fx = x - ix, fy = y - iy;
            Vector4 A(int px, int py) => Rgba(((uint*)texture)[(py * tw) + px]);
            return (((A(ix, iy) * (1 - fx)) + (A(jx, iy) * fx)) * (1 - fy)) + (((A(ix, jy) * (1 - fx)) + (A(jx, jy) * fx)) * fy);
        }

        static double Cross(Vector2 a, Vector2 b, Vector2 c) => (((double)b.X - a.X) * ((double)c.Y - a.Y)) - (((double)b.Y - a.Y) * ((double)c.X - a.X));
        static Vector2 Snap(Vector2 place) => new(MathF.Round(place.X * 256) / 256, MathF.Round(place.Y * 256) / 256);
        static Vector4 Rgba(uint c) => new Vector4(c & 255, c >> 8 & 255, c >> 16 & 255, c >> 24) / 255;
    }

    public static void Png(string file, byte[] rgb, int width, int height)
    {
        using var output = File.Create(file);
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 2);
        Chunk("IHDR", header);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgb, y * width * 3, width * 3);
            }
        }

        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);

        void Chunk(string type, byte[] body)
        {
            var all = System.Text.Encoding.ASCII.GetBytes(type).Concat(body).ToArray();
            var number = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
            output.Write(number);
            output.Write(all);
            var crc = uint.MaxValue;
            foreach (var b in all)
                crc = (crc >> 8) ^ CrcOf[(crc ^ b) & 255];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            output.Write(number);
        }
    }
}
