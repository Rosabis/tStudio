using System;
using System.Collections.Generic;
using System.IO;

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

        private const int PPtrSize = 12;
        private const int MaxBones = 10000;
        private const int MaxBlendWeights = 100000;

        private sealed class LayoutAInfo
        {
            public bool Valid;
            public int BoneCount;
            public int BonesEnd;
            public int RemainingBytes;
            public bool RootPPtrPlausible;
            public bool AllBonePPtrsPlausible;
        }

        private static LayoutAInfo AnalyzeLayoutA(byte[] raw)
        {
            var r = new LayoutAInfo();
            if (raw == null || raw.Length < 16) return r;
            r.RootPPtrPlausible = IsPPtrPlausible(raw, 0);
            int numBones = ReadInt32LE(raw, 12);
            r.BoneCount = numBones;
            if (numBones < 0 || numBones > MaxBones) return r;
            long bonesEnd = 16L + (long)numBones * PPtrSize;
            if (bonesEnd > raw.Length) return r;
            r.BonesEnd = (int)bonesEnd;
            bool all = true;
            for (int i = 0; i < numBones; i++)
                if (!IsPPtrPlausible(raw, 16 + i * PPtrSize)) { all = false; break; }
            r.AllBonePPtrsPlausible = all;
            r.RemainingBytes = raw.Length - r.BonesEnd;
            // Known Unity 6 tails are 4-byte aligned but vary in size (44, 48, 52, ...).
            if ((r.RemainingBytes & 3) != 0) return r;
            r.Valid = r.RootPPtrPlausible && r.AllBonePPtrsPlausible;
            return r;
        }

        private sealed class LayoutBInfo
        {
            public bool Valid;
            public bool ExactEnd;
            public int BoneCount;
            public int BlendCount;
            public int FinalOffset;
            public bool RootPPtrPlausible;
            public bool AllBonePPtrsPlausible;
        }

        private static LayoutBInfo AnalyzeLayoutB(byte[] raw)
        {
            var r = new LayoutBInfo();
            if (raw == null || raw.Length < 4) return r;
            int cursor = 0;
            int numBones = ReadInt32LE(raw, cursor);
            r.BoneCount = numBones;
            cursor += 4;
            if (numBones < 0 || numBones > MaxBones) return r;
            long bonesEnd = cursor + (long)numBones * PPtrSize;
            if (bonesEnd > raw.Length) return r;
            bool all = true;
            for (int i = 0; i < numBones; i++)
                if (!IsPPtrPlausible(raw, cursor + i * PPtrSize)) { all = false; break; }
            r.AllBonePPtrsPlausible = all;
            cursor = (int)bonesEnd;
            if (!CanRead(raw, cursor, 4)) return r;
            int blendCount = ReadInt32LE(raw, cursor);
            r.BlendCount = blendCount;
            cursor += 4;
            if (blendCount < 0 || blendCount > MaxBlendWeights) return r;
            long blendEnd = cursor + (long)blendCount * 4;
            if (blendEnd > raw.Length) return r;
            cursor = (int)blendEnd;
            if (!CanRead(raw, cursor, PPtrSize)) return r;
            r.RootPPtrPlausible = IsPPtrPlausible(raw, cursor);
            cursor += PPtrSize;
            if (!CanRead(raw, cursor, 24)) return r; // AABB
            cursor += 24;
            if (!CanRead(raw, cursor, 1)) return r; // DirtyAABB
            cursor++;
            cursor = (cursor + 3) & ~3;
            if (cursor > raw.Length) return r;
            r.FinalOffset = cursor;
            r.ExactEnd = cursor == raw.Length;
            r.Valid = r.RootPPtrPlausible && r.AllBonePPtrsPlausible;
            return r;
        }

        private static bool IsPPtrPlausible(byte[] data, int offset)
        {
            if (!CanRead(data, offset, 4)) return false;
            int fileId = ReadInt32LE(data, offset);
            return fileId >= -1 && fileId <= 100000;
        }

        private static bool CanRead(byte[] data, int offset, int count)
        {
            return data != null && offset >= 0 && count >= 0 && (long)offset + count <= data.Length;
        }

        private static int Align4(int value) => (value + 3) & ~3;

        private static uint ReadUInt32LE(byte[] data, int offset) =>
            (uint)data[offset] | ((uint)data[offset + 1] << 8) | ((uint)data[offset + 2] << 16) | ((uint)data[offset + 3] << 24);

        private static int ReadInt32LE(byte[] data, int offset) => unchecked((int)ReadUInt32LE(data, offset));

        private static byte[] ReadRange(ObjectReader reader, long start, long end)
        {
            if (end < start || end - start > int.MaxValue)
                throw new InvalidDataException("Invalid SkinnedMeshRenderer payload range.");
            var result = new byte[(int)(end - start)];
            long saved = reader.Position;
            try
            {
                reader.Position = start;
                for (int i = 0; i < result.Length; i++) result[i] = reader.ReadByte();
            }
            finally { reader.Position = saved; }
            return result;
        }

        public SkinnedMeshRenderer(ObjectReader reader) : base(reader)
        {
            int m_Quality = reader.ReadInt32();
            reader.ReadBoolean(); // m_UpdateWhenOffscreen
            reader.ReadBoolean(); // legacy skin normals / skinned motion vectors
            reader.AlignStream();

            if (version[0] == 2 && version[1] < 6)
                _ = new PPtr<Animation>(reader);

            m_Mesh = new PPtr<Mesh>(reader);

            bool unity6 = version[0] >= 6000 && !reader.Game.Type.IsZZZ() && !reader.Game.Type.IsGIGroup();
            long end = reader.byteStart + reader.byteSize;
            if (unity6)
            {
                long payloadStart = reader.Position;
                if (payloadStart > end)
                    throw new InvalidDataException("Invalid SkinnedMeshRenderer bounds.");
                byte[] raw = ReadRange(reader, payloadStart, end);
                var a = AnalyzeLayoutA(raw);
                var b = AnalyzeLayoutB(raw);
                bool useB = b.Valid && b.ExactEnd && b.RootPPtrPlausible && b.AllBonePPtrsPlausible;
                bool useA = a.Valid && a.RootPPtrPlausible && a.AllBonePPtrsPlausible;

                // An embedded TypeTree is authoritative about field order; prefer A when it
                // places m_RootBone before m_Bones, even if B happens to fit structurally.
                var nodes = reader.serializedType?.m_Type?.m_Nodes;
                int rootIndex = nodes?.FindIndex(n => n.m_Level == 1 && n.m_Name == "m_RootBone") ?? -1;
                int bonesIndex = nodes?.FindIndex(n => n.m_Level == 1 && n.m_Name == "m_Bones") ?? -1;
                bool rootFirst = rootIndex >= 0 && rootIndex < bonesIndex;

                if (useA && rootFirst)
                {
                    reader.Position = payloadStart;
                    ParseUnity6LayoutA(reader, end);
                    return;
                }
                if (useB)
                {
                    reader.Position = payloadStart;
                    ParseUnity6LayoutB(reader, end);
                    return;
                }
                if (useA)
                {
                    reader.Position = payloadStart;
                    ParseUnity6LayoutA(reader, end);
                    return;
                }
                throw new InvalidDataException($"Unable to determine Unity 6 SkinnedMeshRenderer layout. A bones={a.BoneCount}, tail={a.RemainingBytes}; B bones={b.BoneCount}, blend={b.BlendCount}, end={b.FinalOffset}/{raw.Length}.");
            }

            // Legacy Unity: keep the original field order exactly.
            int numBones = reader.ReadInt32();
            if (numBones < 0 || numBones > MaxBones)
                throw new InvalidDataException("Invalid SkinnedMeshRenderer bone count.");
            m_Bones = new List<PPtr<Transform>>(numBones);
            for (int b = 0; b < numBones; b++) m_Bones.Add(new PPtr<Transform>(reader));

            if (reader.Game.Type.IsZZZ())
                _ = reader.ReadSingle(); // m_SortingFudge

            if (version[0] > 4 || (version[0] == 4 && version[1] >= 3))
                ParseLegacyWeights(reader);

            if (reader.Game.Type.IsGIGroup() || reader.Game.Type.IsZZZ())
            {
                m_RootBone = new PPtr<Transform>(reader);
                m_AABB = new AABB(reader);
                m_DirtyAABB = reader.ReadBoolean();
                reader.AlignStream();
            }
        }

        private void ParseLegacyWeights(ObjectReader reader)
        {
            int blendCount = reader.ReadInt32();
            if (blendCount < 0 || blendCount > MaxBlendWeights)
                throw new InvalidDataException("Invalid SkinnedMeshRenderer blend shape count.");
            m_BlendShapeWeights = new float[blendCount];
            for (int i = 0; i < blendCount; i++) m_BlendShapeWeights[i] = reader.ReadSingle();
        }

        private void ParseUnity6LayoutA(ObjectReader reader, long objectEnd)
        {
            m_RootBone = new PPtr<Transform>(reader);
            int numBones = reader.ReadInt32();
            if (numBones < 0 || numBones > MaxBones)
                throw new InvalidDataException("Invalid Unity 6 Layout A bone count.");
            m_Bones = new List<PPtr<Transform>>(numBones);
            for (int i = 0; i < numBones; i++) m_Bones.Add(new PPtr<Transform>(reader));
            if (reader.Position > objectEnd)
                throw new InvalidDataException("Unity 6 Layout A exceeded ObjectEnd.");
            // Layout A has a variable, undocumented tail. Preserve proven data and consume the object.
            m_BlendShapeWeights = Array.Empty<float>();
            reader.Position = objectEnd;
        }

        private void ParseUnity6LayoutB(ObjectReader reader, long objectEnd)
        {
            int numBones = reader.ReadInt32();
            if (numBones < 0 || numBones > MaxBones)
                throw new InvalidDataException("Invalid Unity 6 Layout B bone count.");
            m_Bones = new List<PPtr<Transform>>(numBones);
            for (int i = 0; i < numBones; i++) m_Bones.Add(new PPtr<Transform>(reader));
            int blendCount = reader.ReadInt32();
            if (blendCount < 0 || blendCount > MaxBlendWeights)
                throw new InvalidDataException("Invalid Unity 6 Layout B blend count.");
            m_BlendShapeWeights = new float[blendCount];
            for (int i = 0; i < blendCount; i++) m_BlendShapeWeights[i] = reader.ReadSingle();
            m_RootBone = new PPtr<Transform>(reader);
            m_AABB = new AABB(reader);
            m_DirtyAABB = reader.ReadBoolean();
            reader.AlignStream();
            if (reader.Position != objectEnd)
                throw new InvalidDataException("Unity 6 Layout B did not close at ObjectEnd.");
        }

    }
}
