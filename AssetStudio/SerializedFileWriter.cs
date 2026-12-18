using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AssetStudio;

public static class SerializedFileWriter
{
    // Preserve the original type trees, dependencies and unknown metadata verbatim.
    public static void SaveAs(this SerializedFile file, string path, IReadOnlyDictionary<long, Stream> replacements = null)
    {
        var header = file.header;
        if (header.m_Version < SerializedFileFormatVersion.Unknown_9 || header.m_Version > SerializedFileFormatVersion.LargeFilesSupport)
            throw new NotSupportedException("Only serialized file versions 9 through 22 support rewriting.");
        bool large = header.m_Version == SerializedFileFormatVersion.LargeFilesSupport;
        int headerSize = large ? 48 : 20;
        var input = file.reader.BaseStream;
        if (header.m_Endianess > 1 || header.m_DataOffset < headerSize + (long)header.m_MetadataSize ||
            header.m_DataOffset > header.m_FileSize || header.m_FileSize != input.Length)
            throw new InvalidDataException("Invalid serialized file header.");
        if (File.Exists(path)) throw new IOException("Choose a new file. Existing files are never replaced.");
        var destination = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(destination), Path.GetRandomFileName());
        long saved = input.Position;
        bool created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                var buffer = new byte[81920];
                void Copy(Stream source, long length)
                {
                    while (length > 0)
                    {
                        int n = source.Read(buffer, 0, (int)Math.Min(length, buffer.Length));
                        if (n == 0) throw new EndOfStreamException();
                        output.Write(buffer, 0, n);
                        length -= n;
                    }
                }
                void Patch(long position, long value, bool wide, bool bigEndian)
                {
                    long end = output.Position;
                    Span<byte> bytes = stackalloc byte[8];
                    if (wide)
                    {
                        if (bigEndian) BinaryPrimitives.WriteInt64BigEndian(bytes, value);
                        else BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
                    }
                    else
                    {
                        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes, checked((uint)value));
                        else BinaryPrimitives.WriteUInt32LittleEndian(bytes, checked((uint)value));
                    }
                    output.Position = position;
                    output.Write(bytes[..(wide ? 8 : 4)]);
                    output.Position = end;
                }

                input.Position = 0;
                Copy(input, header.m_DataOffset);
                var applied = new HashSet<long>();
                foreach (var obj in file.m_Objects.OrderBy(o => o.byteStart).ThenBy(o => o.byteSize))
                {
                    if (obj.locationField < headerSize || obj.locationField > header.m_DataOffset - (large ? 12 : 8) ||
                        obj.byteStart < input.Position || obj.byteStart > header.m_FileSize - obj.byteSize)
                        throw new InvalidDataException($"Invalid or overlapping object {obj.m_PathID}.");
                    Copy(input, obj.byteStart - input.Position);
                    if (output.Position != obj.byteStart)
                        Patch(obj.locationField, output.Position - header.m_DataOffset, large, header.m_Endianess != 0);
                    if (replacements == null || !replacements.TryGetValue(obj.m_PathID, out var replacement))
                    {
                        Copy(input, obj.byteSize);
                        continue;
                    }
                    if (!applied.Add(obj.m_PathID) || replacement == null || !replacement.CanRead || !replacement.CanSeek || ReferenceEquals(input, replacement))
                        throw new InvalidDataException($"Invalid replacement for object {obj.m_PathID}.");
                    uint size = checked((uint)replacement.Length);
                    if (size == 0) throw new InvalidDataException("Empty replacement object.");
                    Patch(obj.locationField + (large ? 8 : 4), size, false, header.m_Endianess != 0);
                    long position = replacement.Position;
                    try { replacement.Position = 0; Copy(replacement, size); }
                    finally { replacement.Position = position; }
                    input.Position += obj.byteSize;
                    // Preserve following offsets modulo eight, including the original gaps.
                    while ((output.Position & 7) != (input.Position & 7)) output.WriteByte(0);
                }
                if (applied.Count != (replacements?.Count ?? 0)) throw new InvalidDataException("Replacement PathID not found.");
                Copy(input, header.m_FileSize - input.Position);
                Patch(large ? 24 : 4, output.Position, large, true);
                output.Flush(true);
            }
            File.Move(temp, destination);
            created = false;
        }
        finally
        {
            input.Position = saved;
            if (created) File.Delete(temp);
        }
    }
}
