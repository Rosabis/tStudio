using System;
using System.Diagnostics;
using System.IO;

namespace AssetStudio
{
    public static class StreamExtensions
    {
        private const int BufferSize = 81920;

        public static void CopyTo(this Stream source, Stream destination, long size)
        {
            var buffer = new byte[BufferSize];
            for (var left = size; left > 0; left -= BufferSize)
            {
                int toRead = BufferSize < left ? BufferSize : (int)left;
                int read = source.Read(buffer, 0, toRead);
                destination.Write(buffer, 0, read);
                if (read != toRead)
                {
                    return;
                }
            }
        }

        public static void AlignStream(this Stream stream)
        {
            stream.AlignStream(4);
        }

        public static void AlignStream(this Stream stream, int alignment)
        {
            var pos = stream.Position;
            var mod = pos % alignment;
            if (mod != 0)
            {
                var rem = alignment - mod;
                for (int _ = 0; _ < rem; _++)
                {
                    if (!stream.CanWrite)
                    {
                        throw new IOException("End of stream");
                    }

                    stream.WriteByte(0);
                }
            }
        }

        public static void AlignStream(this Stream stream, int alignment, bool write)
        {
            var pos = stream.Position;
            var mod = pos % alignment;
            if (mod == 0)
                return;
            var rem = (int)(alignment - mod);
            if (write)
            {
                stream.Write(new byte[rem]);
            }
            else
            {
                stream.Position += rem;
            }
        }

        public static bool CheckedRead(this Stream stream, Span<byte> data)
        {
            var read = stream.Read(data);
            Debug.Assert(read == data.Length, "read == data.Length");
            return read == data.Length;
        }

        public static bool CheckedRead(this Stream stream, byte[] data, int index, int count)
        {
            var read = stream.Read(data, index, count);
            Debug.Assert(read == count, "read == count");
            return read == count;
        }

        public static bool CheckedRead(this System.IO.BinaryReader reader, Span<byte> data)
        {
            var read = reader.Read(data);
            Debug.Assert(read == data.Length, "read == data.Length");
            return read == data.Length;
        }

        public static bool CheckedRead(this System.IO.BinaryReader reader, byte[] data, int index, int count)
        {
            var read = reader.Read(data, index, count);
            Debug.Assert(read == count, "read == count");
            return read == count;
        }
    }
}
