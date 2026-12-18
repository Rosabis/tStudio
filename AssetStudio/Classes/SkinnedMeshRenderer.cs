using System.Collections.Generic;

namespace AssetStudio
{
    public sealed class SkinnedMeshRenderer : Renderer
    {
        public PPtr<Mesh> m_Mesh;
        public List<PPtr<Transform>> m_Bones;
        public float[] m_BlendShapeWeights;
        public PPtr<Transform> m_RootBone;
        public AABB m_AABB;
        public bool m_DirtyAABB;

        private static bool MatchesLayout(ObjectReader reader, long end, bool rootFirst)
        {
            long start = reader.Position;
            bool ReadPointer()
            {
                if (end - reader.Position < 12) return false;
                int file = reader.ReadInt32();
                reader.Position += 8;
                return file >= -1 && file <= reader.assetsFile.m_Externals.Count;
            }
            try
            {
                if (rootFirst && !ReadPointer()) return false;
                if (end - reader.Position < 4) return false;
                int count = reader.ReadInt32();
                if (count < 0 || count > 10000) return false;
                for (int i = 0; i < count; i++)
                    if (!ReadPointer()) return false;
                if (rootFirst) return true;
                if (end - reader.Position < 4) return false;
                int weights = reader.ReadInt32();
                // Root pointer, bounding box, and padded dirty flag occupy 40 bytes.
                if (weights < 0 || weights > 100000 || end - reader.Position != weights * 4L + 40)
                    return false;
                reader.Position += weights * 4L;
                return ReadPointer();
            }
            finally
            {
                reader.Position = start;
            }
        }

        public SkinnedMeshRenderer(ObjectReader reader) : base(reader)
        {
            int m_Quality = reader.ReadInt32();
            var m_UpdateWhenOffscreen = reader.ReadBoolean();
            var m_SkinNormals = reader.ReadBoolean(); //3.1.0 and below
            reader.AlignStream();

            if (version[0] == 2 && version[1] < 6) //2.6 down
            {
                var m_DisableAnimationWhenOffscreen = new PPtr<Animation>(reader);
            }

            m_Mesh = new PPtr<Mesh>(reader);

            bool unity6 = version[0] >= 6000 && !reader.Game.Type.IsZZZ() && !reader.Game.Type.IsGIGroup();
            long end = reader.byteStart + reader.byteSize;
            var nodes = reader.serializedType?.m_Type?.m_Nodes;
            int rootIndex = nodes?.FindIndex(n => n.m_Level == 1 && n.m_Name == "m_RootBone") ?? -1;
            int bonesIndex = nodes?.FindIndex(n => n.m_Level == 1 && n.m_Name == "m_Bones") ?? -1;
            bool rootFirst = rootIndex >= 0 && rootIndex < bonesIndex;
            if (unity6 && (rootFirst || !MatchesLayout(reader, end, false)))
            {
                if (!MatchesLayout(reader, end, true))
                    throw new System.IO.InvalidDataException("Invalid Unity 6 skinned mesh layout");
                m_RootBone = new PPtr<Transform>(reader);
            }
            var numBones = reader.ReadInt32();

            m_Bones = new List<PPtr<Transform>>();
            for (int b = 0; b < numBones; b++)
            {
                m_Bones.Add(new PPtr<Transform>(reader));
            }

            if (unity6 && m_RootBone != null)
            {
                m_BlendShapeWeights = System.Array.Empty<float>();
                reader.Position = end; // Root-first variants have an undocumented tail.
                return;
            }

            //ported from ZZZ_Studio
            if (reader.Game.Type.IsZZZ())
            {
                var m_SortingFudge = reader.ReadSingle();
            }

            if (version[0] > 4 || (version[0] == 4 && version[1] >= 3)) //4.3 and up
            {
                m_BlendShapeWeights = reader.ReadSingleArray();
            }

            if (unity6 || reader.Game.Type.IsGIGroup() || reader.Game.Type.IsZZZ())
            {
                m_RootBone = new PPtr<Transform>(reader);
                m_AABB = new AABB(reader);
                m_DirtyAABB = reader.ReadBoolean();
                reader.AlignStream();
            }
        }
    }
}
