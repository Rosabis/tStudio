using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AssetStudio.GUI
{
    partial class MainForm
    {
        private async void ExportToBlender(object sender, EventArgs args)
        {
            var roots = new List<GameObject>();
            Studio.GetSelectedParentNode(sceneTreeView.Nodes, roots);
            if (roots.Count == 0)
            {
                Studio.StatusStripUpdate("Check a model in Scene Hierarchy first.");
                return;
            }
            var item = (ToolStripItem)sender;
            item.Enabled = false;
            try
            {
                var receiver = BlenderBridge.SelectReceiver(this);
                if (receiver == null) return;
                var job = await Task.Run(() => BlenderBridge.Send(roots, receiver));
                Studio.StatusStripUpdate("Waiting for Blender (Object Mode)…");
                var result = Path.Combine(job, "result.json");
                for (int i = 0; i < 120 && !File.Exists(result); i++)
                    await Task.Delay(500);
                if (!File.Exists(result))
                {
                    Studio.StatusStripUpdate($"Blender has not replied. Job: {job}");
                    return;
                }
                var receipt = JObject.Parse(File.ReadAllText(result));
                if (receipt["failed"] is not JArray errors || errors.Count != 0 || receipt["imported"] is not JArray imports || imports.Count == 0)
                    throw new InvalidDataException(receipt.ToString());
                Studio.StatusStripUpdate("Imported into Blender.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Blender export", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { item.Enabled = true; }
        }
    }

    internal static class BlenderBridge
    {
        private static string Root => Environment.GetEnvironmentVariable("ASSETSTUDIO_BLENDER_BRIDGE") is { Length: > 0 } path
            ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AssetStudio", "BlenderBridge");

        internal record Receiver(string Id, string Scene, string Version)
        {
            public override string ToString() => $"Blender {Version} · {Scene} · {Id[..8]}";
        }

        internal static Receiver SelectReceiver(Form owner)
        {
            var receivers = Path.Combine(Root, "receivers");
            var live = new List<Receiver>();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (Directory.Exists(receivers))
            {
                foreach (var path in Directory.GetFiles(receivers, "*.json"))
                {
                    try
                    {
                        var info = JObject.Parse(File.ReadAllText(path));
                        var id = (string)info["receiver"];
                        if (info.Value<int?>("version") == 1 && Guid.TryParseExact(id, "N", out _) &&
                            Math.Abs(now - (info.Value<double?>("time") ?? 0)) <= 10)
                            live.Add(new Receiver(id, (string)info["scene"], (string)info["blender"]));
                    }
                    catch (Exception ex) when (ex is IOException or JsonException or FormatException or InvalidCastException or OverflowException)
                    {
                        Logger.Verbose($"Ignored Blender receiver: {ex.Message}");
                    }
                }
            }
            if (live.Count == 0) throw new InvalidOperationException("Open Blender 5.3+ with Resources/assetstudio_bridge.zip enabled.");
            if (live.Count == 1) return live[0];
            using var dialog = new Form { Text = "Select Blender scene", Width = 500, Height = 260, StartPosition = FormStartPosition.CenterParent };
            var list = new ListBox { Dock = DockStyle.Fill, DataSource = live };
            var send = new Button { Dock = DockStyle.Bottom, Text = "Export", DialogResult = DialogResult.OK };
            dialog.Controls.Add(list);
            dialog.Controls.Add(send);
            dialog.AcceptButton = send;
            MainForm.LocalizeWindow(dialog);
            if (ThemeManager.CurrentTheme == AppTheme.Dark) ThemeManager.Apply(dialog, AppTheme.Dark);
            return dialog.ShowDialog(owner) == DialogResult.OK ? list.SelectedItem as Receiver : null;
        }

        internal static string Send(List<GameObject> roots, Receiver receiver)
        {
            string root = Root;
            var job = Directory.CreateDirectory(Path.Combine(root, "jobs", Guid.NewGuid().ToString("N"))).FullName;
            var path = Path.Combine(job, "Model.fbx");
            Exporter.ExportGameObjectMerge(roots, path, blender: true);
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                throw new IOException("FBX export failed.");
            var request = new { version = 1, receiver = receiver.Id, models = new[] { "Model.fbx" } };
            var temp = Path.Combine(job, "request.tmp");
            File.WriteAllText(temp, JsonConvert.SerializeObject(request));
            File.Move(temp, Path.Combine(job, "request.ready.json"));
            return job;
        }

        private static readonly Dictionary<string, string[]> MapSuffixes = new()
        {
            ["albedo"] = new[] { "", "_albedo", "_diffuse", "_basecolor", "_d" },
            ["normal"] = new[] { "_normal", "_normalmap", "_n" },
            ["specular"] = new[] { "_specular", "_spec", "_s", "_metallic" },
            ["occlusion"] = new[] { "_ao", "_occlusion" },
            ["emission"] = new[] { "_emission", "_emissive", "_e" }
        };

        internal static void WriteMaterials(IImported model, string directory)
        {
            var files = new Dictionary<string, string>();
            foreach (var texture in model.TextureList)
            {
                var ext = Path.GetExtension(texture.Name).ToLowerInvariant();
                if (ext is not (".png" or ".bmp" or ".jpg" or ".jpeg" or ".tga"))
                    throw new InvalidDataException("Select PNG as the export image format.");
                string file = $"texture_{files.Count}{ext}";
                files.Add(texture.Name, file);
                texture.Name = file;
                File.WriteAllBytes(Path.Combine(directory, file), texture.Data);
            }
            var catalog = Studio.assetsManager.assetsFileList.SelectMany(f => f.Objects).OfType<Texture2D>()
                .Where(t => !string.IsNullOrWhiteSpace(t.m_Name)).ToLookup(t => t.m_Name, StringComparer.OrdinalIgnoreCase);
            var recovered = new Dictionary<Texture2D, string>();
            var materials = new List<object>();
            foreach (var material in model.MaterialList)
            {
                var channels = new Dictionary<string, object>();
                foreach (var texture in material.Textures)
                {
                    if (!files.TryGetValue(texture.Name, out var file)) continue;
                    texture.Name = file;
                    string channel = texture.PropertyName switch
                    {
                        "_BaseMap" or "_MainTex" or "_AlbedoMap" => "albedo",
                        "_BumpMap" or "_NormalMap" => "normal",
                        "_EmissionMap" => "emission",
                        "_OcclusionMap" => "occlusion",
                        "_SpecGlossMap" or "_MetallicGlossMap" => "specular",
                        _ => texture.Dest switch { 0 => "albedo", 1 or 3 => "normal", 2 => "specular", _ => null }
                    };
                    if (channel != null)
                        channels.TryAdd(channel, new { file, scale = new[] { texture.Scale.X, texture.Scale.Y }, offset = new[] { texture.Offset.X, texture.Offset.Y } });
                }
                var workflow = material.Textures.Any(t => t.PropertyName == "_MetallicGlossMap") ? "metallic" : "specular";
                var unresolved = new List<string>();
                var stem = Path.GetFileNameWithoutExtension(material.Name);
                foreach (var (channel, suffixes) in MapSuffixes)
                {
                    if (channels.ContainsKey(channel)) continue;
                    // A name alone cannot disambiguate textures from different loaded bundles.
                    var found = suffixes.SelectMany(suffix => catalog[stem + suffix]).Take(2).ToArray();
                    if (found.Length != 1)
                    {
                        if (channel == "albedo" || found.Length > 1) unresolved.Add(channel);
                        continue;
                    }
                    var texture = found[0];
                    if (!recovered.TryGetValue(texture, out var file))
                    {
                        try
                        {
                            using var png = texture.ConvertToStream(ImageFormat.Png, true);
                            if (png == null) { unresolved.Add(channel); continue; }
                            file = $"catalog_{recovered.Count}.png";
                            File.WriteAllBytes(Path.Combine(directory, file), png.ToArray());
                            recovered.Add(texture, file);
                        }
                        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
                        {
                            Logger.Info($"Skipping {texture.m_Name}: {ex.Message}");
                            unresolved.Add(channel);
                            continue;
                        }
                    }
                    if (channel == "specular" && texture.m_Name.EndsWith("_metallic", StringComparison.OrdinalIgnoreCase)) workflow = "metallic";
                    channels.Add(channel, new { file, source = "catalog" });
                }
                var color = material.Diffuse;
                var colors = new { _Color = new[] { color.R, color.G, color.B, color.A } };
                materials.Add(new { name = material.Name, fbx_name = material.Name, workflow, channels, colors, unresolved });
            }
            var manifest = new { version = 1, game = "facepunch-rust", materials };
            File.WriteAllText(Path.Combine(directory, "assetstudio-materials.json"), JsonConvert.SerializeObject(manifest));
        }
    }
}
