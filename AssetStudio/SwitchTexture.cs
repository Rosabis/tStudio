using System;
using System.Buffers.Binary;

namespace AssetStudio;

public static class SwitchTexture
{
    // Switch block-linear textures use 64-byte by 8-row groups of bytes (GOBs).
    public static byte[] Unswizzle(byte[] input, int size, int width, int height, TextureFormat format, byte[] metadata)
    {
        if (input == null || size < 512 || size > input.Length || metadata is not { Length: >= 12 } || width <= 0 || height <= 0)
            return null;
        int exponent = BinaryPrimitives.ReadInt32LittleEndian(metadata.AsSpan(8));
        if ((uint)exponent > 5) return null;
        int groupHeight = 1 << exponent;
        var (block, bytes) = format switch
        {
            TextureFormat.Alpha8 or TextureFormat.R8 => (1, 1),
            TextureFormat.ARGB4444 or TextureFormat.RGB565 or TextureFormat.R16 or TextureFormat.RGBA4444 or TextureFormat.RG16 => (1, 2),
            TextureFormat.RGBA32 or TextureFormat.ARGB32 or TextureFormat.BGRA32 => (1, 4),
            TextureFormat.DXT1 or TextureFormat.BC4 => (4, 8),
            TextureFormat.DXT5 or TextureFormat.BC5 or TextureFormat.BC6H or TextureFormat.BC7 => (4, 16),
            TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 => (4, 16),
            TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 => (5, 16),
            TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 => (6, 16),
            TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 => (8, 16),
            TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 => (10, 16),
            TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 => (12, 16),
            _ => (0, 0)
        };
        if (block == 0) return null;
        long rowSize = ((width - 1L) / block + 1) * bytes;
        int rows = (height - 1) / block + 1;
        long columns = (rowSize + 63) / 64;
        int groups = (rows - 1) / (8 * groupHeight) + 1;
        if (columns * groupHeight * 512 > size / groups) return null;

        // Copy only the base mip and discard padding before passing it to a linear decoder.
        int stride = (int)rowSize;
        var output = new byte[stride * rows];
        for (int y = 0; y < rows; y++)
        {
            int groupRow = y / (8 * groupHeight);
            int gobRow = y / 8 % groupHeight;
            for (int x = 0; x < stride; x += 16)
            {
                int gob = (groupRow * (int)columns + x / 64) * groupHeight + gobRow;
                int offset = gob * 512 + (x & 32) * 8 + (y & 6) * 32 + (x & 16) * 2 + (y & 1) * 16;
                Buffer.BlockCopy(input, offset, output, y * stride + x, Math.Min(16, stride - x));
            }
        }
        return output;
    }
}
