// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Buffers.Binary;
using D365Tools.Runtime.Errors;

namespace D365Tools.Browser.Images;

/// <summary>Reads the size of a PNG image and plans how far to scale it down to fit a byte budget.</summary>
public static class PngImage
{
    /// <summary>The smallest longer edge a scaled image may have.</summary>
    public const int MinimumEdge = 64;

    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Header = "IHDR"u8.ToArray();

    /// <summary>Reads width and height from the header chunk.</summary>
    /// <param name="png">The image.</param>
    /// <returns>The size in pixels.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.ImageInvalid"/>.</exception>
    public static (int Width, int Height) Size(ReadOnlySpan<byte> png)
    {
        if (png.Length < 24 || !png[..8].SequenceEqual(Signature) || !png[12..16].SequenceEqual(Header))
        {
            throw new D365Exception(BrowserErrorKeys.ImageInvalid);
        }

        return (BinaryPrimitives.ReadInt32BigEndian(png[16..20]), BinaryPrimitives.ReadInt32BigEndian(png[20..24]));
    }

    /// <summary>
    /// The next scale factor: the encoded size shrinks roughly with the pixel count, so the edge scales with the square
    /// root of the ratio, with ten percent to spare.
    /// </summary>
    /// <param name="factor">The current factor (1 is the full size).</param>
    /// <param name="bytes">The size of the image at the current factor.</param>
    /// <param name="budget">The largest allowed size.</param>
    /// <returns>The smaller factor.</returns>
    public static double NextFactor(double factor, int bytes, int budget) => factor * Math.Sqrt((double)budget / bytes) * 0.9;

    /// <summary>Returns whether an image scaled by the factor still has a usable size.</summary>
    /// <param name="width">The full width.</param>
    /// <param name="height">The full height.</param>
    /// <param name="factor">The factor.</param>
    /// <returns><see langword="true"/> when the longer edge stays at or above <see cref="MinimumEdge"/>.</returns>
    public static bool Usable(int width, int height, double factor) => Math.Max(width, height) * factor >= MinimumEdge;
}
