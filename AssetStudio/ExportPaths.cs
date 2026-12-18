using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AssetStudio;

public static class ExportPaths
{
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    private static readonly Regex Device = new(@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string FileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "_";
        if (value.Length > 240) return Path.GetRandomFileName();
        string name = value.TrimEnd(' ', '.');
        foreach (char c in Invalid) name = name.Replace(c, '_');
        return name.Length == 0 || Device.IsMatch(name) ? "_" + name : name;
    }

    public static string ContainerFolder(string root, string container)
    {
        string folder = Path.HasExtension(container) ? Path.GetDirectoryName(container) : container;
        return string.IsNullOrEmpty(folder) ? root : Under(root, folder);
    }

    private static string Under(string root, string relative)
    {
        if (string.IsNullOrEmpty(relative)) return root;
        string path = root;
        foreach (var part in relative.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            path = Path.Combine(path, FileName(part));
            if ((Directory.Exists(path) || File.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Export would follow a filesystem link: {path}");
        }
        return path;
    }

    public static int Extract(string root, List<StreamFile> files)
    {
        int count = 0;
        try
        {
            foreach (var file in files)
            {
                string path = Under(root, file.path);
                if (path == root || File.Exists(path) || Directory.Exists(path)) continue;
                string parent = Directory.CreateDirectory(Path.GetDirectoryName(path)).FullName;
                string temp = Path.Combine(parent, Path.GetRandomFileName());
                using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                try
                {
                    file.stream.CopyTo(output);
                    output.Close();
                    File.Move(temp, path);
                    count++;
                }
                catch
                {
                    output.Dispose();
                    File.Delete(temp);
                    throw;
                }
            }
            return count;
        }
        finally
        {
            foreach (var file in files) file.stream?.Dispose();
        }
    }
}
