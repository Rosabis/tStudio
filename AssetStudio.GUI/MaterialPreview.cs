using System;
using System.Collections.Generic;
using System.Linq;
using OpenTK.Graphics.OpenGL;
using SixLabors.ImageSharp.PixelFormats;
using GLVector = OpenTK.Mathematics.Vector3;

namespace AssetStudio.GUI;

partial class MainForm
{
    private readonly Dictionary<string, int> previewTextures = new();
    private readonly List<(int Start, int Count, ImportedMaterial Material, ImportedMaterialTexture Map, int Texture)> previewParts = new();
    private GLVector[] previewUV;

    private void ClearPreviewMaterials()
    {
        if (previewTextures.Count > 0)
        {
            glControl.MakeCurrent();
            foreach (int name in previewTextures.Values) GL.DeleteTexture(name);
            previewTextures.Clear();
        }
        previewParts.Clear();
        previewUV = null;
    }

    private void PreparePreviewMaterials(ModelConverter model)
    {
        ClearPreviewMaterials();
        glControl.MakeCurrent();
        previewUV = model.MeshList.SelectMany(m => m.VertexList).Select(v =>
            v.UV is { Length: > 0 } && v.UV[0] is { Length: >= 2 } uv ? new GLVector(uv[0], uv[1], 0) : GLVector.Zero).ToArray();
        int start = 0;
        foreach (var mesh in model.MeshList)
        foreach (var part in mesh.SubmeshList)
        {
            var material = model.MaterialList.Find(m => m.Name == part.Material);
            var map = material?.Textures?.FirstOrDefault(t => t.Dest == 0 || t.PropertyName == "_BaseMap");
            int texture = 0;
            if (mesh.hasUV is { Length: > 0 } && mesh.hasUV[0] && map?.Name != null && !previewTextures.TryGetValue(map.Name, out texture))
            {
                var data = model.TextureList.Find(t => t.Name == map.Name)?.Data;
                if (data != null)
                {
                    try
                    {
                        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(data);
                        var pixels = new byte[checked(image.Width * image.Height * 4)];
                        image.CopyPixelDataTo(pixels);
                        texture = GL.GenTexture();
                        GL.BindTexture(TextureTarget.Texture2D, texture);
                        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
                        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
                        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, image.Width, image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
                        previewTextures.Add(map.Name, texture);
                    }
                    catch (Exception ex)
                    {
                        if (texture != 0) GL.DeleteTexture(texture);
                        texture = 0;
                        Logger.Info($"Preview without {map.Name}: {ex.Message}");
                    }
                }
            }
            int count = part.FaceList.Sum(f => f.VertexIndices.Length);
            previewParts.Add((start, count, material, map, texture));
            start += count;
        }
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }

    private static void LinkPreviewProgram(int program)
    {
        // All three programs share a VAO; inactive attributes can otherwise change the assigned slots.
        GL.BindAttribLocation(program, 0, "vertexPosition");
        GL.BindAttribLocation(program, 1, "normalDirection");
        GL.BindAttribLocation(program, 2, "vertexColor");
        GL.BindAttribLocation(program, 3, "textureUV");
        GL.LinkProgram(program);
        GL.GetProgram(program, GetProgramParameterName.LinkStatus, out int linked);
        if (linked == 0) throw new InvalidOperationException(GL.GetProgramInfoLog(program));
    }

    private void UsePreviewProgram(int program)
    {
        GL.UseProgram(program);
        GL.UniformMatrix4(GL.GetUniformLocation(program, "modelMatrix"), false, ref modelMatrixData);
        GL.UniformMatrix4(GL.GetUniformLocation(program, "viewMatrix"), false, ref viewMatrixData);
        GL.UniformMatrix4(GL.GetUniformLocation(program, "projMatrix"), false, ref projMatrixData);
    }

    private void DrawPreviewSurface()
    {
        UsePreviewProgram(shadeMode == 1 ? pgmColorID : pgmID);
        GL.PolygonMode(MaterialFace.FrontAndBack, PolygonMode.Fill);
        int tint = GL.GetUniformLocation(pgmID, "tint");
        int textured = GL.GetUniformLocation(pgmID, "textured");
        if (shadeMode == 1 || shadeMode == 2 || previewParts.Count == 0)
        {
            if (shadeMode != 1)
            {
                GL.Uniform4(tint, 1f, 1f, 1f, 1f);
                GL.Uniform1(textured, 0);
            }
            GL.DrawElements(PrimitiveType.Triangles, indiceData.Length, DrawElementsType.UnsignedInt, 0);
            return;
        }
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.Uniform1(GL.GetUniformLocation(pgmID, "albedo"), 0);
        int transform = GL.GetUniformLocation(pgmID, "uvTransform");
        foreach (var part in previewParts)
        {
            var color = part.Material?.Diffuse;
            GL.Uniform4(tint, color?.R ?? 1f, color?.G ?? 1f, color?.B ?? 1f, color?.A ?? 1f);
            GL.Uniform1(textured, part.Texture == 0 ? 0 : 1);
            if (part.Texture != 0)
            {
                GL.BindTexture(TextureTarget.Texture2D, part.Texture);
                GL.Uniform4(transform, part.Map.Scale.X, part.Map.Scale.Y, part.Map.Offset.X, part.Map.Offset.Y);
            }
            GL.DrawElements(PrimitiveType.Triangles, part.Count, DrawElementsType.UnsignedInt, (IntPtr)(part.Start * sizeof(int)));
        }
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }
}
