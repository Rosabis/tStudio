using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using static AssetStudio.GUI.Studio;

namespace AssetStudio.GUI;

partial class MainForm
{
    private async void ExportCheckedObj(object sender, EventArgs args)
    {
        var roots = new List<GameObject>();
        GetSelectedParentNode(sceneTreeView.Nodes, roots);
        if (roots.Count == 0) { StatusStripUpdate("Check a model in Scene Hierarchy first."); return; }
        var dialog = new OpenFolderDialog { InitialFolder = saveDirectoryBackup };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        saveDirectoryBackup = dialog.Folder;
        string path = Path.Combine(dialog.Folder, $"OBJ-{Guid.NewGuid():N}");
        try
        {
            Enabled = false;
            await Task.Run(() => Exporter.ExportGameObjectMerge(roots, path, new List<AssetItem>(), obj: true));
            StatusStripUpdate($"Exported static model to {path}");
            if (Properties.Settings.Default.openAfterExport) OpenFolderInExplorer(path);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "OBJ"); }
        finally { Enabled = true; }
    }

    private async void ExportRelatedAssets(bool scene, bool selected)
    {
        var roots = selected ? GetSelectedAssets().Select(i => i.Asset).ToList()
            : assetsManager.assetsFileList.SelectMany(f => f.Objects).ToList();
        if (roots.Count == 0) { StatusStripUpdate("No assets in this selection."); return; }
        var dialog = new OpenFolderDialog { InitialFolder = saveDirectoryBackup };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        saveDirectoryBackup = dialog.Folder;
        var folder = Path.Combine(dialog.Folder, $"{(scene ? "Lightmaps" : "Arknights")}-{Guid.NewGuid():N}");
        try
        {
            Enabled = false;
            var export = new RelatedAssets(folder);
            await Task.Run(() => export.Write(roots, scene, selected));
            StatusStripUpdate($"Exported {export.Written} files; {export.Errors} errors. {folder}");
            if (export.Written > 0 && Properties.Settings.Default.openAfterExport) OpenFolderInExplorer(folder);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export"); }
        finally { Enabled = true; }
    }
}

internal sealed class RelatedAssets
{
    private readonly string folder;
    private readonly List<object> renderers = new();
    public int Written { get; private set; }
    public int Errors { get; private set; }

    public RelatedAssets(string folder) => this.folder = folder;

    public void Write(List<Object> roots, bool scene, bool selected)
    {
        Progress.Reset();
        var seen = new HashSet<Object>();
        for (int i = 0; i < roots.Count; i++)
        {
            var root = roots[i];
            try
            {
                if (scene)
                {
                    var renderer = root as MeshRenderer ?? (root as GameObject)?.m_MeshRenderer;
                    if (renderer != null && seen.Add(renderer)) AddRenderer(renderer);
                    if (root.type == ClassIDType.LightmapSettings) WriteLightmaps(root, i);
                }
                else if (root is MonoBehaviour || (selected && root is GameObject or Material or Sprite))
                {
                    var path = Path.Combine(folder, $"{i + 1:D6}-{Exporter.FixFileName(root.Name ?? "asset").TrimEnd('.', ' ')}");
                    WriteCharacter(root, path);
                }
            }
            catch (Exception ex)
            {
                Errors++;
                Logger.Error($"{root.assetsFile.fileName}:{root.m_PathID}: {ex.Message}");
            }
            Progress.Report(i + 1, roots.Count);
        }
        if (scene && renderers.Count != 0)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "renderers.json"), JsonConvert.SerializeObject(renderers, Formatting.Indented));
            Written++;
        }
    }

    private void AddRenderer(MeshRenderer renderer)
    {
        if (!renderer.m_Enabled || !renderer.m_GameObject.TryGet(out var go) || go.m_MeshFilter == null ||
            !go.m_MeshFilter.m_Mesh.TryGet(out var mesh)) return;
        var batch = renderer.m_StaticBatchInfo;
        var uv = renderer.m_LightmapTilingOffset;
        renderers.Add(new
        {
            Source = renderer.assetsFile.fileName, Renderer = renderer.m_PathID, Object = go.Name,
            MeshSource = mesh.assetsFile.fileName, Mesh = mesh.m_PathID, MeshName = mesh.Name,
            Lightmap = renderer.m_LightmapIndex, ScaleOffset = new[] { uv.X, uv.Y, uv.Z, uv.W },
            FirstSubMesh = batch?.firstSubMesh ?? 0, SubMeshCount = batch?.subMeshCount ?? 0, Subset = renderer.m_SubsetIndices
        });
    }

    private void WriteLightmaps(Object settings, int index)
    {
        if (settings.ToType()?["m_Lightmaps"] is not IList maps) return;
        for (int i = 0; i < maps.Count; i++)
        {
            if (maps[i] is not OrderedDictionary map) continue;
            foreach (var key in new[] { "m_Lightmap", "m_LightmapColor", "m_DirLightmap", "m_LightmapDir", "m_ShadowMask" })
                if (Resolve(settings, map[key]) is Texture2D texture)
                    WriteImage(Path.Combine(folder, $"{index + 1:D6}-{settings.m_PathID}"), $"{i}-{key}", texture.ConvertToImage(true));
        }
    }

    // PathIDs are local to a serialized file. Resolve external references via Unity's file table.
    internal static Object Resolve(Object owner, object value)
    {
        if (value is not OrderedDictionary pointer || pointer["m_FileID"] is not int file || file < 0 ||
            pointer["m_PathID"] is not (int or long)) return null;
        long id = Convert.ToInt64(pointer["m_PathID"]);
        if (id == 0) return null;
        return new PPtr<Object>(file, id, owner.assetsFile).TryGet(out var obj) ? obj : null;
    }

    // The Arknights fork routes Spine assets into Battle/Building folders by container,
    // treats GameObjects named "Front"/"Back" as the two battle faces, and separates
    // "illust_" prefabs. Reproduce those entry points while keeping the generic walk.
    private static string CharacterCategory(Object obj)
    {
        if (obj is GameObject go)
        {
            var name = go.Name ?? "";
            if (name == "Front") return "Battle-Front";
            if (name == "Back") return "Battle-Back";
            if (name.StartsWith("illust_", StringComparison.OrdinalIgnoreCase)) return "Illust";
        }
        var container = obj.assetsFile?.originalPath ?? "";
        if (container.Contains("/battle/") || container.Contains("\\battle\\")) return "Battle";
        if (container.Contains("/building/") || container.Contains("\\building\\")) return "Building";
        return "";
    }

    private void WriteCharacter(Object root, string path)
    {
        var visited = new HashSet<(Object, string)>();
        var queue = new Queue<(Object, string)>();
        queue.Enqueue((root, CharacterCategory(root)));
        while (queue.TryDequeue(out var entry))
        {
            var (obj, side) = entry;
            if (!visited.Add(entry)) continue;
            var dir = Path.Combine(path, side);
            void Follow(object field, string direction)
            {
                if (Resolve(obj, field) is Object target) queue.Enqueue((target, direction));
            }
            switch (obj)
            {
                case GameObject go:
                    foreach (var component in go.m_Components)
                        if (component.TryGet<MonoBehaviour>(out var script)) queue.Enqueue((script, side));
                    break;
                case MonoBehaviour scriptAsset:
                    var fields = obj.ToType();
                    if (fields == null && assemblyLoader.Loaded) fields = obj.ToType(scriptAsset.ConvertToTypeTree(assemblyLoader));
                    if (fields == null) break;
                    foreach (var key in new[] { "skeletonDataAsset", "skeletonJSON", "atlasFile", "skeleton", "m_Sprite", "m_Material" })
                        Follow(fields[key], side);
                    foreach (var key in new[] { "atlasAssets", "materials" })
                        if (fields[key] is IList refs) foreach (var pointer in refs) Follow(pointer, side);
                    foreach (var key in new[] { "_front", "_back" })
                        if (fields[key] is OrderedDictionary face)
                            Follow(face["skeleton"] ?? face, key == "_front" ? "Battle-Front" : "Battle-Back");
                    break;
                case TextAsset text:
                    using (var stream = Create(dir, text.Name, text.m_PathID)) stream.Write(text.m_Script);
                    Written++;
                    break;
                case Material material:
                    WriteMaterial(dir, material);
                    break;
                case Sprite sprite:
                    WriteImage(dir, sprite.Name, sprite.GetImage(Properties.Settings.Default.KeepSpriteSize));
                    break;
            }
        }
    }

    private void WriteMaterial(string dir, Material material)
    {
        Texture2D Find(string name)
        {
            var ptr = material.m_SavedProperties.m_TexEnvs.FirstOrDefault(e => e.Key == name).Value?.m_Texture;
            return ptr != null && ptr.TryGet<Texture2D>(out var texture) ? texture : null;
        }
        var main = Find("_MainTex") ?? Find("_BaseMap");
        if (main == null) return;
        using var image = main.ConvertToImage(true);
        if (image == null) throw new InvalidDataException($"Cannot decode {main.Name}");
        using var alpha = Find("_AlphaTex")?.ConvertToImage(true);
        if (alpha != null)
        {
            if (alpha.Width != image.Width || alpha.Height != image.Height) alpha.Mutate(x => x.Resize(image.Width, image.Height));
            SpriteHelper.ApplySplitAlpha(image, alpha);
        }
        using (var stream = Create(dir, PngName(main.Name), main.m_PathID)) image.WriteToStream(stream, ImageFormat.Png);
        Written++;
    }

    private static string PngName(string name) => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name : name + ".png";

    private void WriteImage(string dir, string name, SixLabors.ImageSharp.Image<Bgra32> image)
    {
        if (image == null) throw new InvalidDataException($"Cannot decode {name}");
        using (image)
        using (var stream = Create(dir, PngName(name), Written)) image.WriteToStream(stream, ImageFormat.Png);
        Written++;
    }

    private static FileStream Create(string dir, string name, long id)
    {
        Directory.CreateDirectory(dir);
        string leaf = Exporter.FixFileName(name ?? "").TrimEnd(' ', '.');
        string path = Path.Combine(dir, leaf);
        if (leaf.Length == 0 || File.Exists(path) || Directory.Exists(path)) path = Path.Combine(dir, $"{id}-{leaf}");
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }
}
