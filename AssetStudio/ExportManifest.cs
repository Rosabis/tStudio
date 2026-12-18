using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using Newtonsoft.Json;

namespace AssetStudio;

public sealed record ExportManifest(string Name, string Container, ClassIDType Type, long PathID, string Source,
    long Size, string Directory, string Status)
{
    public static string RelativeFolder(ClassIDType type, int id) => $"things/{type}/{id:D6}";

    public static void Write(string folder, ExportListType format, IEnumerable<ExportManifest> items, bool overwrite = false)
    {
        string name = format switch
        {
            ExportListType.JSON => "assets.json",
            ExportListType.XML => "assets.xml",
            _ => throw new ArgumentException("Select JSON or XML for a manifest.")
        };
        System.IO.Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            if (format == ExportListType.JSON)
            {
                var document = new
                {
                    createdAtUTC = DateTime.UtcNow,
                    Assets = items.Select((item, index) => new
                    {
                        ID = index + 1, item.Name, item.Container,
                        Type = new { id = (int)item.Type, name = item.Type.ToString() },
                        item.PathID, item.Source, item.Size, item.Directory, item.Status
                    })
                };
                using var text = new StreamWriter(output);
                new JsonSerializer { Formatting = Newtonsoft.Json.Formatting.Indented }.Serialize(text, document);
            }
            else
            {
                using var writer = XmlWriter.Create(output, new XmlWriterSettings { Indent = true });
                writer.WriteStartDocument();
                writer.WriteStartElement("Assets");
                writer.WriteAttributeString("filename", path);
                writer.WriteAttributeString("createdAt", DateTime.UtcNow.ToString("s"));
                int id = 0;
                foreach (var item in items)
                {
                    writer.WriteStartElement("Asset");
                    writer.WriteAttributeString("ID", (++id).ToString());
                    if (item.Directory != null)
                    {
                        writer.WriteElementString("Directory", item.Directory);
                        writer.WriteElementString("Status", item.Status);
                    }
                    writer.WriteElementString("Name", item.Name);
                    writer.WriteElementString("Container", item.Container);
                    writer.WriteStartElement("Type");
                    writer.WriteAttributeString("id", ((int)item.Type).ToString());
                    writer.WriteValue(item.Type.ToString());
                    writer.WriteEndElement();
                    writer.WriteElementString("PathID", item.PathID.ToString());
                    writer.WriteElementString("Source", item.Source);
                    writer.WriteElementString("Size", item.Size.ToString());
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                writer.WriteEndDocument();
            }
            output.Close();
            File.Move(temp, path, overwrite);
        }
        catch
        {
            output.Dispose();
            File.Delete(temp);
            throw;
        }
    }
}
