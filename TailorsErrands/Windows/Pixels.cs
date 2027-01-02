using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Threading.Tasks;

namespace TailorsErrands.Windows;

/// <summary>A picture in memory: red, green, blue and alpha, one byte each.</summary>
public sealed record Pixels(byte[] Data, int Width, int Height)
{
    public Pixels(int width, int height)
        : this(new byte[width * height * 4], width, height)
    {
    }

    /// <summary>Reads the PNG files the plugin has: 8 bits for each colour, with alpha, not interlaced.</summary>
    public static Pixels ReadPng(Stream stream)
    {
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        var picture = new Pixels(Number(16), Number(20));
        if (file[24] != 8 || file[25] != 6 || file[28] != 0)
            throw new NotSupportedException("Not a PNG file with 8 bits, alpha and no interlacing");

        // The parts with the pixels are moved together at the start of the file, so nothing this large is needed twice.
        var length = 0;
        for (int at = 8, next; at < file.Length; at = next)
        {
            next = at + Number(at) + 12;
            if (!file.AsSpan(at + 4, 4).SequenceEqual("IDAT"u8))
                continue;
            var part = file.AsSpan((at + 8)..(next - 4));
            part.CopyTo(file.AsSpan(length));
            length += part.Length;
        }

        using var unpacked = new ZLibStream(new MemoryStream(file, 0, length), CompressionMode.Decompress);
        var stride = picture.Width * 4;
        var above = new byte[stride + 4]; // starts with an empty pixel, like every line
        var line = new byte[stride + 4];
        for (var y = 0; y < picture.Height; y++)
        {
            var filter = unpacked.ReadByte();
            unpacked.ReadExactly(line, 4, stride);
            for (var x = 4; x < line.Length; x++)
            {
                int left = line[x - 4], up = above[x], corner = above[x - 4];
                line[x] += (byte)(filter switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => Closest(left, up, corner) });
            }

            line.AsSpan(4).CopyTo(picture.Data.AsSpan(y * stride));
            (above, line) = (line, above);
        }

        return picture;

        int Number(int at) => BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));

        static int Closest(int left, int up, int corner)
        {
            int a = Math.Abs(up - corner), b = Math.Abs(left - corner), c = Math.Abs(left + up - (2 * corner));
            return a <= b && a <= c ? left : b <= c ? up : corner;
        }
    }

    /// <summary>Copies a picture into this one.</summary>
    public void Paste(Pixels other, int x, int y)
    {
        for (var row = 0; row < other.Height; row++)
            other.Data.AsSpan(row * other.Width * 4, other.Width * 4).CopyTo(this.Data.AsSpan((((y + row) * this.Width) + x) * 4));
    }

    /// <summary>
    /// A part of this picture in another size, as sharp as it can be. The part belongs somewhere in a larger picture, and what comes back lies exactly on
    /// the pixels of that larger picture after scaling, so parts that were cut out of it fit back in without a seam.
    /// </summary>
    /// <param name="place">Where the part belongs in the larger picture.</param>
    /// <returns>The scaled part, and where it belongs in the scaled larger picture.</returns>
    public (Pixels Picture, int X, int Y) Scale(float scale, int fromX, int fromY, int width, int height, Vector2 place)
    {
        var columns = Steps(width, place.X, scale, out var x);
        var rows = Steps(height, place.Y, scale, out var y);
        var narrow = ArrayPool<Vector4>.Shared.Rent(columns.Count * height); // the largest thing in here, and there is one for each part
        Parallel.For(0, height, row =>
        {
            for (var column = 0; column < columns.Count; column++)
            {
                var (first, weights) = columns[column];
                var at = (((fromY + row) * this.Width) + fromX + first) * 4;
                var sum = Vector4.Zero;
                foreach (var weight in weights)
                {
                    // What is transparent must not lend its colour to its neighbours.
                    float alpha = this.Data[at + 3];
                    sum += new Vector4(new Vector3(this.Data[at], this.Data[at + 1], this.Data[at + 2]) * (alpha / 255), alpha) * weight;
                    at += 4;
                }

                narrow[(row * columns.Count) + column] = sum;
            }
        });

        var result = new Pixels(columns.Count, rows.Count);
        Parallel.For(0, rows.Count, row =>
        {
            var (first, weights) = rows[row];
            for (var column = 0; column < columns.Count; column++)
            {
                var sum = Vector4.Zero;
                for (var i = 0; i < weights.Length; i++)
                    sum += narrow[((first + i) * columns.Count) + column] * weights[i];
                if (sum.W < 0.5f)
                    continue;
                var at = ((row * columns.Count) + column) * 4;
                var solid = 255 / sum.W;
                result.Data[at] = Byte(sum.X * solid);
                result.Data[at + 1] = Byte(sum.Y * solid);
                result.Data[at + 2] = Byte(sum.Z * solid);
                result.Data[at + 3] = Byte(sum.W);
            }
        });
        ArrayPool<Vector4>.Shared.Return(narrow);
        return (result, x, y);

        static byte Byte(float value) => (byte)Math.Clamp(value + 0.5f, 0, 255);
    }

    // For every pixel of the scaled picture: the pixels it is made of, and how much of each.
    private static List<(int First, float[] Weights)> Steps(int length, float place, float scale, out int from)
    {
        var reach = MathF.Max(1, 1 / scale);
        from = (int)MathF.Floor(place * scale);
        var to = (int)MathF.Ceiling((place + length) * scale);
        var steps = new List<(int, float[])>(to - from);
        for (var pixel = from; pixel < to; pixel++)
        {
            var centre = ((pixel + 0.5f) / scale) - place - 0.5f;
            int first = (int)MathF.Ceiling(centre - (2 * reach)), last = (int)MathF.Floor(centre + (2 * reach));
            var sum = 0f;
            for (var i = first; i <= last; i++)
                sum += Curve((i - centre) / reach);
            int start = Math.Clamp(first, 0, length - 1), end = Math.Clamp(last, 0, length - 1);
            var weights = new float[end - start + 1];
            for (var i = start; i <= end; i++)
                weights[i - start] = i >= first && i <= last ? Curve((i - centre) / reach) / sum : 0; // outside of the part there is nothing
            steps.Add((start, weights));
        }

        return steps;
    }

    // Catmull-Rom
    private static float Curve(float x)
    {
        x = MathF.Abs(x);
        return x < 1 ? (((1.5f * x) - 2.5f) * x * x) + 1 : x < 2 ? (((((-0.5f * x) + 2.5f) * x) - 4) * x) + 2 : 0;
    }
}
