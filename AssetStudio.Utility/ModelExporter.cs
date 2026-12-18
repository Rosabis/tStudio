using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static System.FormattableString;

namespace AssetStudio
{
    public static class ModelExporter
    {
        public static void ExportObj(string directory, IImported model)
        {
            if (model.MeshList.Count == 0) throw new InvalidDataException("Model has no meshes.");
            string output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Choose a new OBJ output directory.");
            string stage = Directory.CreateDirectory(output + "." + Guid.NewGuid().ToString("N")).FullName;
            try
            {
                WriteObj(stage, model);
                Directory.Move(stage, output);
            }
            catch
            {
                Directory.Delete(stage, true);
                throw;
            }
        }

        private static void WriteObj(string directory, IImported model)
        {
            using var obj = File.CreateText(Path.Combine(directory, "model.obj"));
            using var mtl = File.CreateText(Path.Combine(directory, "model.mtl"));
            obj.WriteLine("mtllib model.mtl");
            mtl.WriteLine("newmtl fallback");
            mtl.WriteLine("Kd 1 1 1");
            var textures = new Dictionary<string, string>();
            for (int i = 0; i < model.MaterialList.Count; i++)
            {
                var material = model.MaterialList[i];
                var color = material.Diffuse;
                mtl.WriteLine($"newmtl material_{i}");
                mtl.WriteLine(Invariant($"Kd {color.R} {color.G} {color.B}"));
                mtl.WriteLine(Invariant($"d {color.A}"));
                if (material.Textures == null) continue;
                var written = new HashSet<string>();
                foreach (var map in material.Textures)
                {
                    string kind = map.PropertyName switch
                    {
                        "_BaseMap" or "_AlbedoMap" or "_MainTex" => "map_Kd",
                        "_EmissionMap" => "map_Ke",
                        _ => map.Dest switch { 0 => "map_Kd", 1 or 3 => "map_Bump", 2 => "map_Ks", _ => null }
                    };
                    if (kind == null || map.Name == null || written.Contains(kind)) continue;
                    if (!textures.TryGetValue(map.Name, out var file))
                    {
                        var texture = model.TextureList.Find(t => t.Name == map.Name);
                        if (texture?.Data == null) continue;
                        var extension = Path.GetExtension(map.Name).ToLowerInvariant();
                        if (extension is not (".png" or ".bmp" or ".jpeg" or ".jpg" or ".tga")) continue;
                        file = $"texture_{textures.Count}{extension}";
                        File.WriteAllBytes(Path.Combine(directory, file), texture.Data);
                        textures.Add(map.Name, file);
                    }
                    mtl.WriteLine(Invariant($"{kind} -s {map.Scale.X} {map.Scale.Y} 1 -o {map.Offset.X} {map.Offset.Y} 0 {file}"));
                    written.Add(kind);
                }
            }
            int start = 1;
            foreach (var mesh in model.MeshList)
            {
                obj.WriteLine($"o mesh_{start}");
                int next = 0;
                foreach (var (position, normal) in ModelConverter.WorldVertices(model, mesh))
                {
                    obj.WriteLine(Invariant($"v {position.X} {position.Y} {position.Z}"));
                    var uv = mesh.VertexList[next++].UV?.FirstOrDefault();
                    obj.WriteLine(uv is { Length: >= 2 } ? Invariant($"vt {uv[0]} {uv[1]}") : "vt 0 0");
                    obj.WriteLine(Invariant($"vn {normal.X} {normal.Y} {normal.Z}"));
                }
                foreach (var part in mesh.SubmeshList)
                {
                    int material = model.MaterialList.FindIndex(m => m.Name == part.Material);
                    obj.WriteLine(material < 0 ? "usemtl fallback" : $"usemtl material_{material}");
                    foreach (var face in part.FaceList)
                    {
                        if (face.VertexIndices.Length != 3) throw new InvalidDataException("Expected triangular mesh.");
                        obj.Write('f');
                        foreach (int index in face.VertexIndices)
                        {
                            int local = checked(part.BaseVertex + index);
                            if ((uint)local >= mesh.VertexList.Count) throw new InvalidDataException("OBJ vertex index out of bounds.");
                            int id = checked(start + local);
                            obj.Write(mesh.hasNormal ? $" {id}/{id}/{id}" : $" {id}/{id}");
                        }
                        obj.WriteLine();
                    }
                }
                start = checked(start + mesh.VertexList.Count);
            }
        }

        public static void ExportFbx(string path, IImported imported, Fbx.ExportOptions exportOptions)
        {
            Fbx.Exporter.Export(path, imported, exportOptions);
        }
    }
}
