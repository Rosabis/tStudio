using System;
using System.Collections.Generic;

namespace AssetStudio
{
    public partial class ModelConverter
    {
        private static Quaternion NormalizeQuaternion(Quaternion q)
        {
            var len = (float)Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            if (len < 1e-8f)
            {
                return new Quaternion(0, 0, 0, 1);
            }
            return new Quaternion(q.X / len, q.Y / len, q.Z / len, q.W / len);
        }

        private static Matrix4x4 GetFrameWorldMatrix(ImportedFrame frame)
        {
            var matrix = Matrix4x4.Identity;
            while (frame != null)
            {
                matrix = Matrix4x4.TRS(frame.LocalPosition, NormalizeQuaternion(frame.LocalRotation), frame.LocalScale) * matrix;
                frame = frame.Parent;
            }
            return matrix;
        }

        public static IEnumerable<(Vector3 Position, Vector3 Normal)> WorldVertices(IImported model, ImportedMesh mesh)
        {
            var world = GetFrameWorldMatrix(model.RootFrame?.FindFrameByPath(mesh.Path));
            var normals = Matrix4x4.TryInvert(world, out var inverse) ? inverse.Transpose() : world;
            foreach (var vertex in mesh.VertexList)
                yield return (world.MultiplyPoint3x4(vertex.Vertex), SafeNormalize(normals.MultiplyVector(vertex.Normal)));
        }

        private static Matrix4x4 GetTransformWorldMatrix(Transform transform)
        {
            var matrix = Matrix4x4.Identity;
            var seen = new HashSet<Transform>();
            while (transform != null && seen.Add(transform))
            {
                var local = Matrix4x4.TRS(transform.m_LocalPosition, NormalizeQuaternion(transform.m_LocalRotation), transform.m_LocalScale);
                matrix = local * matrix;
                transform = transform.m_Father.TryGet(out var father) ? father : null;
            }
            return matrix;
        }

        private static Vector3 SafeNormalize(Vector3 v)
        {
            var length = v.Length();
            return length > 1e-12f ? v / length : v;
        }

        private void FixSkinBindPoses()
        {
            if (RootFrame == null)
                return;

            var skins = new List<(ImportedMesh mesh, Matrix4x4 meshWorld, Matrix4x4 meshWorldInv, Matrix4x4?[] boneWorlds)>();
            foreach (var iMesh in MeshList)
            {
                if (iMesh.BoneList == null || iMesh.BoneList.Count == 0 || iMesh.Path == null)
                    continue;
                var meshFrame = RootFrame.FindFrameByPath(iMesh.Path);
                if (meshFrame == null)
                    continue;
                var meshWorld = GetFrameWorldMatrix(meshFrame);
                if (!Matrix4x4.TryInvert(meshWorld, out var meshWorldInv))
                    continue;
                var boneWorlds = new Matrix4x4?[iMesh.BoneList.Count];
                for (int i = 0; i < iMesh.BoneList.Count; i++)
                {
                    var bonePath = iMesh.BoneList[i].Path;
                    var boneFrame = bonePath == null ? null : RootFrame.FindFrameByPath(bonePath);
                    if (boneFrame != null)
                    {
                        boneWorlds[i] = GetFrameWorldMatrix(boneFrame);
                    }
                }
                skins.Add((iMesh, meshWorld, meshWorldInv, boneWorlds));
            }
            if (skins.Count == 0)
                return;

            // Is every bind pose already consistent with the exported skeleton?
            var needsFix = false;
            foreach (var (iMesh, meshWorld, meshWorldInv, boneWorlds) in skins)
            {
                var tolerance = GetMeshTolerance(iMesh);
                for (int i = 0; i < boneWorlds.Length && !needsFix; i++)
                {
                    if (boneWorlds[i] == null)
                        continue;
                    var skinMatrix = meshWorldInv * boneWorlds[i].Value * GetBindPose(iMesh.BoneList[i]);
                    needsFix = !IsNearIdentity(skinMatrix, tolerance);
                }
                if (needsFix)
                    break;
            }
            if (!needsFix)
                return;

            foreach (var (iMesh, meshWorld, meshWorldInv, boneWorlds) in skins)
            {
                RebindMesh(iMesh, meshWorld, meshWorldInv, boneWorlds);
            }
        }

        // FBX stores the translation in the last row, unlike the TRS math here.
        private static Matrix4x4 GetBindPose(ImportedBone bone) => bone.Matrix.Transpose();

        private static void SetBindPose(ImportedBone bone, Matrix4x4 bindPose) => bone.Matrix = bindPose.Transpose();

        private static float GetMeshTolerance(ImportedMesh iMesh)
        {
            float maxExtent = 0f;
            foreach (var v in iMesh.VertexList)
            {
                maxExtent = Math.Max(maxExtent, Math.Max(Math.Abs(v.Vertex.X), Math.Max(Math.Abs(v.Vertex.Y), Math.Abs(v.Vertex.Z))));
            }
            return 1e-3f * Math.Max(1f, maxExtent);
        }

        private static bool IsNearIdentity(Matrix4x4 m, float translationTolerance)
        {
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    var expected = row == col ? 1f : 0f;
                    if (Math.Abs(m[row, col] - expected) > 1e-3f)
                        return false;
                }
                if (Math.Abs(m[row, 3]) > translationTolerance)
                    return false;
            }
            return true;
        }

        private void RebindMesh(ImportedMesh iMesh, Matrix4x4 meshWorld, Matrix4x4 meshWorldInv, Matrix4x4?[] boneWorlds)
        {
            var boneCount = iMesh.BoneList.Count;
            // Maps a vertex from the mesh's original bind space into the mesh's space in the exported pose
            var skinMatrices = new Matrix4x4?[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                if (boneWorlds[i] != null)
                {
                    skinMatrices[i] = meshWorldInv * boneWorlds[i].Value * GetBindPose(iMesh.BoneList[i]);
                }
            }

            var vertexMatrices = new Matrix4x4?[iMesh.VertexList.Count];
            for (int j = 0; j < iMesh.VertexList.Count; j++)
            {
                var vertex = iMesh.VertexList[j];
                if (vertex.BoneIndices == null || vertex.Weights == null)
                    continue;
                var blended = new Matrix4x4();
                float totalWeight = 0f;
                for (int k = 0; k < Math.Min(vertex.BoneIndices.Length, vertex.Weights.Length); k++)
                {
                    var boneIndex = vertex.BoneIndices[k];
                    var weight = vertex.Weights[k];
                    if (!float.IsFinite(weight) || weight <= 0f || boneIndex < 0 || boneIndex >= boneCount || skinMatrices[boneIndex] == null)
                        continue;
                    blended = blended + skinMatrices[boneIndex].Value * weight;
                    totalWeight += weight;
                }
                if (totalWeight <= 0f)
                    continue;
                blended = blended * (1f / totalWeight);
                vertexMatrices[j] = blended;

                vertex.Vertex = blended.MultiplyPoint3x4(vertex.Vertex);
                Matrix4x4 normalMatrix = blended;
                if (Matrix4x4.TryInvert(blended, out var blendedInv))
                {
                    normalMatrix = blendedInv.Transpose();
                }
                if (iMesh.hasNormal)
                {
                    vertex.Normal = SafeNormalize(normalMatrix.MultiplyVector(vertex.Normal));
                }
                if (iMesh.hasTangent)
                {
                    var t = SafeNormalize(blended.MultiplyVector(new Vector3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z)));
                    vertex.Tangent = new Vector4(t.X, t.Y, t.Z, vertex.Tangent.W);
                }
            }

            // Blend shapes are stored as absolute positions plus normal/tangent deltas
            foreach (var morph in MorphList)
            {
                if (morph.Path != iMesh.Path)
                    continue;
                foreach (var channel in morph.Channels)
                {
                    foreach (var keyframe in channel.KeyframeList)
                    {
                        foreach (var morphVertex in keyframe.VertexList)
                        {
                            var index = (int)morphVertex.Index;
                            if (index < 0 || index >= vertexMatrices.Length || vertexMatrices[index] == null)
                                continue;
                            var m = vertexMatrices[index].Value;
                            var v = morphVertex.Vertex;
                            v.Vertex = m.MultiplyPoint3x4(v.Vertex);
                            if (keyframe.hasNormals || keyframe.hasTangents)
                            {
                                var normalMatrix = Matrix4x4.TryInvert(m, out var mInv) ? mInv.Transpose() : m;
                                if (keyframe.hasNormals)
                                    v.Normal = normalMatrix.MultiplyVector(v.Normal);
                                if (keyframe.hasTangents)
                                {
                                    var t = m.MultiplyVector(new Vector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z));
                                    v.Tangent = new Vector4(t.X, t.Y, t.Z, v.Tangent.W);
                                }
                            }
                        }
                    }
                }
            }

            // The new bind pose is the exported pose itself
            for (int i = 0; i < boneCount; i++)
            {
                if (boneWorlds[i] != null && Matrix4x4.TryInvert(boneWorlds[i].Value, out var boneWorldInv))
                {
                    SetBindPose(iMesh.BoneList[i], boneWorldInv * meshWorld);
                }
            }
        }
    }
}
