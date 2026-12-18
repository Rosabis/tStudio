using System.Collections.Generic;

namespace AssetStudio
{
    public sealed class Texture2DArray : Texture
    {
        public int m_Width;
        public int m_Height;
        public int m_Depth;
        public GraphicsFormat m_Format;
        public int m_MipCount;
        public uint m_DataSize;
        public GLTextureSettings m_TextureSettings;
        public int m_ColorSpace;
        public ResourceReader image_data;
        public StreamingInfo m_StreamData;
        public List<Texture2D> TextureList;

        public Texture2DArray(ObjectReader reader) : base(reader)
        {
            m_ColorSpace = reader.ReadInt32();
            m_Format = (GraphicsFormat)reader.ReadInt32();
            m_Width = reader.ReadInt32();
            m_Height = reader.ReadInt32();
            m_Depth = reader.ReadInt32();
            m_MipCount = reader.ReadInt32();
            m_DataSize = reader.ReadUInt32();
            m_TextureSettings = new GLTextureSettings(reader);
            if (version[0] > 2020 || (version[0] == 2020 && version[1] >= 2)) //2020.2 and up
            {
                var m_UsageMode = reader.ReadInt32();
            }
            var m_IsReadable = reader.ReadBoolean();
            reader.AlignStream(); 

            var image_data_size = reader.ReadInt32();
            if (m_Width < 0 || m_Height < 0 || m_Depth < 0 || m_Depth > 65536 || image_data_size < 0 ||
                image_data_size > reader.byteStart + reader.byteSize - reader.Position)
                throw new System.IO.InvalidDataException("Invalid texture array dimensions or payload.");
            if (image_data_size == 0)
            {
                m_StreamData = new StreamingInfo(reader);
            }

            if (!string.IsNullOrEmpty(m_StreamData?.path))
            {
                image_data = new ResourceReader(m_StreamData.path, assetsFile, m_StreamData.offset, m_StreamData.size);
            }
            else
            {
                image_data = new ResourceReader(reader, reader.BaseStream.Position, image_data_size);
            }

            TextureList = new List<Texture2D>();
            long available = string.IsNullOrEmpty(m_StreamData?.path) ? image_data_size : (long)m_StreamData.size;
            if (available == 0 || m_Depth == 0) return;
            if (m_DataSize == 0) m_DataSize = (uint)available;
            if (m_DataSize > available || m_DataSize % m_Depth != 0 || m_DataSize / m_Depth > int.MaxValue)
            {
                Logger.Warn($"Cannot split texture array {m_Name}: inconsistent layer sizes.");
                return;
            }
            for (int layer = 0; layer < m_Depth; layer++) TextureList.Add(new Texture2D(this, layer));
        }
    }
}