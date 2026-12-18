using System.Collections.Generic;
using System.IO;

namespace AssetStudio
{
    public class PrefabInstance : NamedObject
    {
        public PPtr<Object> m_SourcePrefab; //PPtr<Prefab>
        public PPtr<GameObject> m_RootGameObject;
        public long m_ModificationHash;

        public PrefabInstance(ObjectReader reader) : base(reader)
        {
            m_SourcePrefab = new PPtr<Object>(reader);
            m_RootGameObject = new PPtr<GameObject>(reader);
            m_ModificationHash = reader.ReadInt64();
        }
    }

    public class TileInfo : NamedObject
    {
        public int m_X;
        public int m_Y;
        public int m_Z;
        public PPtr<TileBase> m_Tile;

        // Tile records carry no name field, so skip NamedObject's reader constructor.
        public TileInfo(ObjectReader reader) : base()
        {
            m_X = reader.ReadInt32();
            m_Y = reader.ReadInt32();
            m_Z = reader.ReadInt32();
            m_Tile = new PPtr<TileBase>(reader);
        }
    }

    public class Tilemap : NamedObject
    {
        public PPtr<Grid> m_Grid;
        public int m_OriginX;
        public int m_OriginY;
        public int m_OriginZ;
        public int m_SizeX;
        public int m_SizeY;
        public int m_SizeZ;
        public List<TileInfo> m_Tiles = new List<TileInfo>();

        public Tilemap(ObjectReader reader) : base(reader)
        {
            m_Grid = new PPtr<Grid>(reader);
            m_OriginX = reader.ReadInt32();
            m_OriginY = reader.ReadInt32();
            m_OriginZ = reader.ReadInt32();
            m_SizeX = reader.ReadInt32();
            m_SizeY = reader.ReadInt32();
            m_SizeZ = reader.ReadInt32();

            int tileCount = reader.ReadInt32();
            int pointerSize = reader.m_Version >= SerializedFileFormatVersion.Unknown_14 ? 12 : 8;
            long remaining = reader.byteStart + (long)reader.byteSize - reader.Position;
            if (tileCount < 0 || tileCount > remaining / (12 + pointerSize))
                throw new InvalidDataException();

            for (int i = 0; i < tileCount; i++)
                m_Tiles.Add(new TileInfo(reader));
        }
    }

    public class TileBase : NamedObject
    {
        public TileBase(ObjectReader reader) : base(reader) { }
    }

    public class Grid : NamedObject
    {
        public float m_CellSizeX;
        public float m_CellSizeY;
        public float m_CellSizeZ;
        public int m_CellLayout;
        public int m_CellSwizzle;

        public Grid(ObjectReader reader) : base(reader)
        {
            m_CellSizeX = reader.ReadSingle();
            m_CellSizeY = reader.ReadSingle();
            m_CellSizeZ = reader.ReadSingle();
            m_CellLayout = reader.ReadInt32();
            m_CellSwizzle = reader.ReadInt32();
        }
    }

    public class VFXManager : NamedObject
    {
        public float m_StopCullingDistance;
        public float m_StartCullingDistance;
        public int m_MaxCullingGranularity;

        public VFXManager(ObjectReader reader) : base(reader)
        {
            m_StopCullingDistance = reader.ReadSingle();
            m_StartCullingDistance = reader.ReadSingle();
            m_MaxCullingGranularity = reader.ReadInt32();
        }
    }

    public class VisualEffect : NamedObject
    {
        public PPtr<VisualEffectAsset> m_VFXAsset;
        public bool m_CompileOnStartup;

        public VisualEffect(ObjectReader reader) : base(reader)
        {
            m_VFXAsset = new PPtr<VisualEffectAsset>(reader);
            m_CompileOnStartup = reader.ReadBoolean();
            reader.AlignStream();
        }
    }

    public class VisualEffectAsset : NamedObject
    {
        public byte[] m_VFXData;

        public VisualEffectAsset(ObjectReader reader) : base(reader)
        {
            int dataSize = reader.ReadInt32();
            long remaining = reader.byteStart + (long)reader.byteSize - reader.Position;
            if (dataSize < 0 || dataSize > remaining)
                throw new InvalidDataException();
            if (dataSize > 0)
                m_VFXData = reader.ReadBytes(dataSize);
        }
    }
}
