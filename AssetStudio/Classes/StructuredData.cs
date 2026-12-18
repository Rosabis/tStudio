using System;
using System.Collections.Specialized;
using System.IO;
using System.Text;

namespace AssetStudio;

internal static class StructuredData
{
    // These are the compact named layouts from the dzw fork, not generic Unity schemas.
    public static OrderedDictionary TryRead(ObjectReader reader)
    {
        if (reader.byteSize < 8 || reader.platform == BuildTarget.NoTarget || reader.byteStart < 0 ||
            reader.byteStart > reader.Length - reader.byteSize) return null;
        long saved = reader.Position;
        long end = reader.byteStart + reader.byteSize;
        bool wide = reader.m_Version >= SerializedFileFormatVersion.Unknown_14;
        int pointerSize = wide ? 12 : 8;
        object Pointer()
        {
            int file = reader.ReadInt32();
            if (file < 0 || file > reader.assetsFile.m_Externals.Count) throw new InvalidDataException();
            return new { m_FileID = file, m_PathID = wide ? reader.ReadInt64() : reader.ReadInt32() };
        }
        try
        {
            reader.Reset();
            int length = reader.ReadInt32();
            if (length <= 0 || length > 4096 || length > end - reader.Position) return null;
            string name = new UTF8Encoding(false, true).GetString(reader.ReadBytes(length));
            if (name.IndexOf('\0') >= 0) return null;
            reader.AlignStream();
            long remaining = end - reader.Position;
            var fields = new OrderedDictionary { ["m_Name"] = name };
            switch (reader.type)
            {
                case ClassIDType.PrefabInstance when remaining == 2 * pointerSize + 8:
                    fields["m_SourcePrefab"] = Pointer();
                    fields["m_RootGameObject"] = Pointer();
                    fields["m_ModificationHash"] = reader.ReadInt64();
                    break;
                case ClassIDType.VisualEffect when remaining == pointerSize + 4:
                    fields["m_VFXAsset"] = Pointer();
                    int flag = reader.ReadByte();
                    if (flag > 1) return null;
                    fields["m_CompileOnStartup"] = flag == 1;
                    reader.AlignStream();
                    break;
                case ClassIDType.VisualEffectAsset when remaining >= 4:
                    int size = reader.ReadInt32();
                    if (size < 0 || size > 64 * 1024 * 1024 || size != remaining - 4) return null;
                    fields["m_VFXData"] = reader.ReadBytes(size);
                    break;
                case ClassIDType.VFXManager when remaining == 12:
                    fields["m_StopCullingDistance"] = reader.ReadSingle();
                    fields["m_StartCullingDistance"] = reader.ReadSingle();
                    fields["m_MaxCullingGranularity"] = reader.ReadInt32();
                    break;
                case ClassIDType.Tilemap when remaining >= pointerSize + 28:
                    fields["m_Grid"] = Pointer();
                    foreach (var key in new[] { "m_OriginX", "m_OriginY", "m_OriginZ", "m_SizeX", "m_SizeY", "m_SizeZ" })
                        fields[key] = reader.ReadInt32();
                    int count = reader.ReadInt32();
                    if (count < 0 || count > 1000000 || end - reader.Position != count * (12L + pointerSize)) return null;
                    var tiles = new object[count];
                    for (int i = 0; i < count; i++)
                        tiles[i] = new { m_X = reader.ReadInt32(), m_Y = reader.ReadInt32(), m_Z = reader.ReadInt32(), m_Tile = Pointer() };
                    fields["m_Tiles"] = tiles;
                    break;
                default:
                    return null;
            }
            return reader.Position == end ? fields : null;
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or DecoderFallbackException)
        {
            return null;
        }
        finally { reader.Position = saved; }
    }
}
