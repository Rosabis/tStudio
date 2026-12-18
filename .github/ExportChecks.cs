using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AssetStudio;
using AssetStudio.GUI;
using AssetStudio.Plugin;
using SixLabors.ImageSharp.PixelFormats;
using Bitmap = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Bgra32>;

internal sealed class ExportChecks : IImported
{
    public ImportedFrame RootFrame { get; } = new() { Name = "root", LocalScale = Vector3.One };
    public List<ImportedMesh> MeshList { get; } = new();
    public List<ImportedMaterial> MaterialList { get; } = new();
    public List<ImportedTexture> TextureList { get; } = new();
    public List<ImportedMorph> MorphList { get; } = new();
    public List<ImportedKeyframedAnimation> AnimationList { get; } = new();

    public static void Run(string temp)
    {
        var extraction = Path.Combine(temp, "extract");
        var files = new List<StreamFile>
        {
            new() { path = "../sample.bin", stream = new MemoryStream(new byte[] { 1 }) },
            new() { path = "../sample.bin", stream = new MemoryStream(new byte[] { 2 }) }
        };
        if (ExportPaths.Extract(extraction, files) != 1 || File.Exists(Path.Combine(temp, "sample.bin")) ||
            File.ReadAllBytes(Path.Combine(extraction, "_", "sample.bin"))[0] != 1 || ExportPaths.FileName("CON.txt") == "CON.txt")
            throw new Exception("Archive output escaped its directory or overwrote data");
        using var colors = new Bitmap(1, 1);
        using var mask = new Bitmap(2, 1);
        colors[0, 0] = new Bgra32(12, 34, 56, 255);
        mask[1, 0] = new Bgra32(99, 0, 1, 255);
        SpriteHelper.ApplySplitAlpha(colors, mask, 1, 0);
        if (colors[0, 0].R != 12 || colors[0, 0].A != 99) throw new Exception("Split alpha channel or crop mismatch");
        var restore = typeof(SpriteHelper).GetMethod("RestoreSize", BindingFlags.NonPublic | BindingFlags.Static);
        using var canvas = (Bitmap)restore.Invoke(null, new object[] { colors.Clone(), 3, 4, new Vector2(1, 1) });
        if (canvas[1, 2].A != 99 || canvas[1, 1].A != 0) throw new Exception("Sprite canvas offset mismatch");

        var model = new ExportChecks();
        var child = new ImportedFrame { Name = "mesh", LocalScale = Vector3.One, LocalPosition = new Vector3(2, 3, 4) };
        model.RootFrame.AddChild(new ImportedFrame { Name = "mesh" });
        model.RootFrame.AddChild(child);
        if (child.Path != "root/mesh_1" || model.RootFrame.FindFrameByPath(child.Path) != child) throw new Exception("Sibling collision");
        var face = new ImportedFace { VertexIndices = new[] { 0, 1, 2 } };
        model.MeshList.Add(new ImportedMesh
        {
            Path = child.Path,
            VertexList = new() { new(), new(), new() { Vertex = new Vector3(1, 0, 0) }, new() { Vertex = new Vector3(0, 1, 0) } },
            SubmeshList = new() { new() { Material = "skin", BaseVertex = 1, FaceList = new() { face } } }
        });
        const string unsafeName = "../outside.png";
        using var png = colors.ConvertToStream(ImageFormat.Png);
        model.TextureList.Add(new ImportedTexture(png, unsafeName));
        model.MaterialList.Add(new ImportedMaterial
        {
            Name = "skin", Diffuse = new Color(1, 0.5f, 0, 1),
            Textures = new() { new() { Name = unsafeName, PropertyName = "_MainTex", Scale = new Vector2(1, 1) } }
        });
        string dir = Path.Combine(temp, "obj");
        ModelExporter.ExportObj(dir, model);
        string obj = File.ReadAllText(Path.Combine(dir, "model.obj"));
        string mtl = File.ReadAllText(Path.Combine(dir, "model.mtl"));
        if (!obj.Contains("v 3 3 4") || !obj.Contains("f 2/2 3/3 4/4") || !mtl.Contains("Kd 1 0.5 0") ||
            !mtl.Contains("texture_0.png") || !File.Exists(Path.Combine(dir, "texture_0.png")) || File.Exists(Path.Combine(temp, "outside.png")))
            throw new Exception("OBJ coordinates, indices or material output mismatch");
        try { ModelExporter.ExportObj(dir, model); throw new Exception("OBJ directory overwritten"); }
        catch (IOException) { }
        face.VertexIndices[2] = 100;
        try { ModelExporter.ExportObj(dir + "-bad", model); throw new Exception("Bad face accepted"); }
        catch (InvalidDataException) { }
        if (Directory.Exists(dir + "-bad")) throw new Exception("Partial OBJ directory published");

        var gui = typeof(AssetItem).Assembly;
        var bridge = gui.GetType("AssetStudio.GUI.BlenderBridge", true);
        bridge.GetMethod("WriteMaterials", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { model, temp });
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(temp, "assetstudio-materials.json")));
        var map = json.RootElement.GetProperty("materials")[0].GetProperty("channels").GetProperty("albedo");
        if (map.GetProperty("file").GetString() != "texture_0.png") throw new Exception("Blender texture mapping mismatch");

        var manager = new AssetsManager { Game = GameManager.GetGame(GameType.Normal) };
        foreach (string name in new[] { "a.assets", "b.assets" })
        {
            var file = (SerializedFile)RuntimeHelpers.GetUninitializedObject(typeof(SerializedFile));
            file.fileName = name;
            file.assetsManager = manager;
            file.m_Externals = new();
            file.ObjectsDic = new() { [7] = new Texture2D { assetsFile = file, m_PathID = 7 } };
            manager.assetsFileList.Add(file);
        }
        var source = manager.assetsFileList[0];
        source.m_Externals.Add(new FileIdentifier { fileName = "b.assets" });
        var resolve = gui.GetType("AssetStudio.GUI.RelatedAssets", true).GetMethod("Resolve", BindingFlags.Static | BindingFlags.NonPublic);
        var pointer = new OrderedDictionary { ["m_FileID"] = 1, ["m_PathID"] = 7L };
        if (resolve.Invoke(null, new object[] { source.ObjectsDic[7], pointer }) != manager.assetsFileList[1].ObjectsDic[7])
            throw new Exception("Cross-file reference resolved to the wrong PathID");

        var dll = typeof(SmokePlugin).Assembly.Location;
        try
        {
            if (PluginManager.Load(dll, _ => null) != 0 || PluginManager.Provider != null) throw new Exception("Canceled plugin registered");
            if (PluginManager.Load(dll, _ => "fixture") != 1 || TypeTreeCatalog.Resolve(new SerializedType()) == null)
                throw new Exception("Type tree provider not active");
            var open = typeof(PluginManager).GetMethod("Open", BindingFlags.Static | BindingFlags.NonPublic);
            using var reader = (FileReader)open.Invoke(null, new object[] { Path.Combine(dir, "model.obj"), manager.Game, null });
            if (reader.FileType != FileType.BundleFile) throw new Exception("Loader stream not recognized");
        }
        finally { PluginManager.Clear(); }
        if (TypeTreeCatalog.Resolve(new SerializedType()) != null) throw new Exception("Plugin still active");
    }
}

public sealed class SmokePlugin : FileLoader, ITypeTreeProvider
{
    public string Name => "fixture";
    public bool IsLoaded { get; private set; }
    public int TypeCount => 1;
    public bool Load(string path) => IsLoaded = path == Name;
    public TypeTree FindTypeTree(SerializedType type) => new()
    {
        m_Nodes = new() { new("Example", "Base", 0, false), new("int", "value", 1, false) }
    };
    public override bool CanProcessFile(Stream file, string filename) => file.ReadByte() == 'm';
    public override Stream ProcessFile(Stream file, string filename) => file.Position == 0
        ? new MemoryStream("UnityFS\0"u8.ToArray()) : throw new Exception("Loader probe did not rewind");
}
