using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;
using Newtonsoft.Json;
using static AssetStudio.GUI.Studio;

namespace AssetStudio.GUI;

partial class MainForm
{
    private void AddAssetTools()
    {
        miscToolStripMenuItem.DropDownItems.Add("Open preview window", null, (_, _) =>
        {
            var form = new Form { Width = 900, Height = 650, Text = lastSelectedItem?.Text ?? "Preview" };
            try
            {
                if (fontPreviewBox.Visible)
                    form.Controls.Add(new RichTextBox { Dock = DockStyle.Fill, Rtf = fontPreviewBox.Rtf });
                else if (FMODpanel.Visible && lastSelectedItem?.Asset is AudioClip audio)
                {
                    var converter = new AudioClipConverter(audio);
                    var wav = converter.IsSupport ? converter.ConvertToWav() : null;
                    if (wav == null) throw new InvalidDataException("This clip cannot be converted to WAV.");
                    var stream = new MemoryStream(wav, false);
                    var player = new System.Media.SoundPlayer(stream);
                    form.Disposed += (_, _) => { player.Dispose(); stream.Dispose(); };
                    var controls = new FlowLayoutPanel { Dock = DockStyle.Fill };
                    var play = new Button { Text = "Play" };
                    var stop = new Button { Text = "Stop" };
                    play.Click += (_, _) =>
                    {
                        try { player.Play(); }
                        catch (Exception ex) { MessageBox.Show(form, ex.Message); }
                    };
                    stop.Click += (_, _) => player.Stop();
                    controls.Controls.Add(play);
                    controls.Controls.Add(stop);
                    form.Controls.Add(controls);
                    form.Height = 115;
                    form.Width = 380;
                }
                else if (glControl.Visible && vertexData is { Length: > 0 } && indiceData is { Length: >= 3 })
                    form.Controls.Add(new MeshPreview(vertexData, indiceData));
                else if (textPreviewBox.Visible)
                    form.Controls.Add(new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, Text = textPreviewBox.Text });
                else if (imageTexture?.Bitmap != null)
                {
                    var copy = new System.Drawing.Bitmap(imageTexture.Bitmap);
                    form.Controls.Add(new PictureBox { Dock = DockStyle.Fill, Image = copy, SizeMode = PictureBoxSizeMode.Zoom });
                    form.Disposed += (_, _) => copy.Dispose();
                }
                else
                {
                    form.Dispose();
                    StatusStripUpdate("Select an image, font, audio, mesh or text preview first.");
                    return;
                }
                LocalizeWindow(form);
                if (ThemeManager.CurrentTheme == AppTheme.Dark) ThemeManager.Apply(form, AppTheme.Dark);
                form.Show(this);
            }
            catch (Exception ex)
            {
                form.Dispose();
                MessageBox.Show(this, ex.Message, "Preview", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        });
        debugMenuItem.DropDownItems.Add("Recent GUI messages", null, (_, _) =>
        {
            var form = new Form { Width = 900, Height = 600, Text = "GUI log" };
            var log = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, Text = logger.Snapshot() };
            var refresh = new Button { Dock = DockStyle.Bottom, Text = "Refresh" };
            refresh.Click += (_, _) => log.Text = logger.Snapshot();
            form.Controls.Add(log);
            form.Controls.Add(refresh);
            LocalizeWindow(form);
            if (ThemeManager.CurrentTheme == AppTheme.Dark) ThemeManager.Apply(form, AppTheme.Dark);
            form.Show(this);
        });
        exportToolStripMenuItem.DropDownItems.Add("Save serialized file as…", null, (_, _) => SaveSerialized(false));
        exportToolStripMenuItem.DropDownItems.Add("Replace raw object and save as…", null, (_, _) => SaveSerialized(true));
        miscToolStripMenuItem.DropDownItems.Add("Load plugin…", null, (_, _) =>
        {
            using var dll = new OpenFileDialog { Filter = "Trusted .NET plugin (*.dll)|*.dll" };
            if (dll.ShowDialog(this) != DialogResult.OK) return;
            if (MessageBox.Show(this, $"Run this plugin inside tStudio?\n{dll.FileName}", "Load plugin", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                int count = Plugin.PluginManager.Load(dll.FileName, name =>
                {
                    using var data = new OpenFileDialog { Title = name };
                    return data.ShowDialog(this) == DialogResult.OK ? data.FileName : null;
                });
                if (count > 0) StatusStripUpdate($"Loaded {count} plugins. Reopen assets to apply.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.GetBaseException().Message, "Plugin"); }
        });
        miscToolStripMenuItem.DropDownItems.Add("Disable plugins", null, (_, _) =>
        {
            Plugin.PluginManager.Clear();
            StatusStripUpdate("Plugins disabled for subsequent loads.");
        });
        miscToolStripMenuItem.DropDownItems.Add("Install Lua tools…", null, (_, _) =>
        {
            using var zip = new OpenFileDialog { Filter = "AssetStudio-xzonn.zip|*.zip" };
            if (zip.ShowDialog(this) != DialogResult.OK) return;
            if (MessageBox.Show(this, "Install LuaDec and Python/LJD for preview and export? These tools run locally when Lua bytecode is converted.",
                "Lua", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                LuaBytecode.InstallTools(zip.FileName);
                StatusStripUpdate("Lua tools installed.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lua"); }
        });
        void Add(string title, bool save, Action<string> run)
        {
            miscToolStripMenuItem.DropDownItems.Add(title, null, (_, _) =>
            {
                using FileDialog dialog = save ? new SaveFileDialog() : new OpenFileDialog();
                dialog.Title = title;
                dialog.Filter = "JSON (*.json)|*.json";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { run(dialog.FileName); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            });
        }
        Add("Save type trees", true, path =>
        {
            int count = TypeTreeCatalog.Save(path, assetsManager.assetsFileList.SelectMany(file => file.m_Types));
            StatusStripUpdate($"Saved {count} type trees.");
        });
        Add("Load type trees", false, path =>
        {
            int count = TypeTreeCatalog.Load(path);
            StatusStripUpdate($"Loaded {count} type trees. Reopen assets to apply.");
        });
        Add("Save object hashes", true, path =>
        {
            var hashes = ObjectHashes();
            File.WriteAllText(path, JsonConvert.SerializeObject(hashes, Formatting.Indented));
            StatusStripUpdate($"Saved SHA-256 hashes for {hashes.Count} objects.");
        });
        Add("Compare object hashes", false, path =>
        {
            var previous = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
            if (previous == null || previous.Count == 0 || previous.Values.Any(v => v?.Length != 64 || !v.All(Uri.IsHexDigit)))
                throw new InvalidDataException("Select a saved object hash list.");
            var current = ObjectHashes();
            var rows = current.Keys.Union(previous.Keys).OrderBy(k => k)
                .Select(k => new { Object = k, Change = !previous.ContainsKey(k) ? "Added" : !current.ContainsKey(k) ? "Removed" : previous[k] != current[k] ? "Modified" : "Unchanged" })
                .Where(row => row.Change != "Unchanged").ToList();
            var form = new Form { Text = $"Object changes: {rows.Count}", Width = 900, Height = 600 };
            form.Controls.Add(new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, DataSource = rows });
            if (ThemeManager.CurrentTheme == AppTheme.Dark) ThemeManager.Apply(form, AppTheme.Dark);
            form.Show(this);
        });
    }

    private void SaveSerialized(bool replace)
    {
        var selected = GetSelectedAssets();
        if (selected.Count != 1 || selected[0].Type == ClassIDType.Texture2DArrayImage)
        {
            StatusStripUpdate("Select one serialized object, not a virtual texture layer.");
            return;
        }
        var item = selected[0];
        using var source = new OpenFileDialog { Title = "Select a complete raw Unity object, not a converted file", Filter = "Raw object (*.dat)|*.dat|All files|*.*" };
        if (replace && source.ShowDialog(this) != DialogResult.OK) return;
        if (replace && MessageBox.Show(this, Properties.Settings.Default.ChineseUI
            ? $"将替换 {item.Type}（PathID {item.m_PathID}）。请确认原始对象的类型和版本相同，程序无法验证其内部结构。继续另存为？"
            : $"Replace {item.Type} (PathID {item.m_PathID}) in a new copy? The raw object must match the type and version. Its internal layout cannot be verified.",
            "tStudio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        using var target = new SaveFileDialog { FileName = Path.GetFileName(item.SourceFile.fileName) + ".copy.assets", Filter = "Serialized file|*.assets", OverwritePrompt = false };
        if (target.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var replacement = replace ? File.OpenRead(source.FileName) : null;
            item.SourceFile.SaveAs(target.FileName, replace ? new Dictionary<long, Stream> { [item.m_PathID] = replacement } : null);
            StatusStripUpdate($"Saved {target.FileName}");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Save serialized file"); }
    }

    private static Dictionary<string, string> ObjectHashes()
    {
        var result = new Dictionary<string, string>();
        var buffer = new byte[65536];
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in assetsManager.assetsFileList)
        foreach (var obj in file.Objects)
        {
            var reader = obj.reader;
            var position = reader.Position;
            try
            {
                reader.Reset();
                long remaining = obj.byteSize;
                while (remaining > 0)
                {
                    int count = reader.BaseStream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (count == 0) throw new EndOfStreamException(file.fileName);
                    sha.AppendData(buffer, 0, count);
                    remaining -= count;
                }
                string key = $"{file.fileName}:{obj.type}:{obj.m_PathID}";
                if (!result.TryAdd(key, Convert.ToHexString(sha.GetHashAndReset())))
                    throw new InvalidDataException($"Duplicate object key: {key}. Load each bundle separately.");
            }
            finally { reader.Position = position; }
        }
        if (result.Count == 0) throw new InvalidOperationException("Load assets first.");
        return result;
    }
}
