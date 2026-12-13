// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace D365Tools.OnPremises.Smoke;

/// <summary>Decodes the 8-bit RGB and RGBA PNG images the browser writes (no palette, no interlacing), for pixel checks.</summary>
internal sealed class PngPixels
{
    private readonly byte[] _pixels;
    private readonly int _channels;

    private PngPixels(int width, int height, int channels, byte[] pixels)
    {
        Width = width;
        Height = height;
        _channels = channels;
        _pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public static PngPixels Decode(byte[] png)
    {
        var data = new MemoryStream();
        int width = 0, height = 0, channels = 0;
        for (var offset = 8; offset < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            var body = png.AsSpan(offset + 8, length);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(body);
                height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                channels = body[9] == 6 ? 4 : body[9] == 2 ? 3 : throw new NotSupportedException("color type " + body[9]);
            }
            else if (type == "IDAT")
            {
                data.Write(body);
            }

            offset += length + 12;
        }

        data.Position = 0;
        using var inflated = new ZLibStream(data, CompressionMode.Decompress);
        var raw = new MemoryStream();
        inflated.CopyTo(raw);
        return new PngPixels(width, height, channels, Unfilter(raw.ToArray(), width, height, channels));
    }

    /// <summary>Gets the number of distinct colors (capped), to tell a rendered page from a blank one.</summary>
    public int DistinctColors(int cap = 1000)
    {
        var colors = new HashSet<int>();
        for (var index = 0; index < Width * Height && colors.Count < cap; index++)
        {
            colors.Add(Color(index));
        }

        return colors.Count;
    }

    /// <summary>Gets the share of pixels that are pure black.</summary>
    public double BlackShare() => Enumerable.Range(0, Width * Height).Count(index => Color(index) == 0) / (double)(Width * Height);

    private int Color(int index)
    {
        var at = index * _channels;
        return (_pixels[at] << 16) | (_pixels[at + 1] << 8) | _pixels[at + 2];
    }

    private static byte[] Unfilter(byte[] raw, int width, int height, int channels)
    {
        var stride = width * channels;
        var pixels = new byte[stride * height];
        for (var row = 0; row < height; row++)
        {
            var filter = raw[row * (stride + 1)];
            for (var column = 0; column < stride; column++)
            {
                var value = raw[(row * (stride + 1)) + 1 + column];
                var left = column >= channels ? pixels[(row * stride) + column - channels] : 0;
                var up = row > 0 ? pixels[((row - 1) * stride) + column] : 0;
                var upLeft = row > 0 && column >= channels ? pixels[((row - 1) * stride) + column - channels] : 0;
                pixels[(row * stride) + column] = (byte)(value + Predict(filter, left, up, upLeft));
            }
        }

        return pixels;
    }

    private static int Predict(byte filter, int left, int up, int upLeft) => filter switch
    {
        0 => 0,
        1 => left,
        2 => up,
        3 => (left + up) / 2,
        4 => Paeth(left, up, upLeft),
        _ => throw new NotSupportedException("filter " + filter),
    };

    private static int Paeth(int left, int up, int upLeft)
    {
        var estimate = left + up - upLeft;
        var toLeft = Math.Abs(estimate - left);
        var toUp = Math.Abs(estimate - up);
        var toUpLeft = Math.Abs(estimate - upLeft);
        return toLeft <= toUp && toLeft <= toUpLeft ? left : toUp <= toUpLeft ? up : upLeft;
    }
}
