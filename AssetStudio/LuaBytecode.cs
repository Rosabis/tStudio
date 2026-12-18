using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Security.Cryptography;

namespace AssetStudio;

public static class LuaBytecode
{
    private const string ArchiveHash = "0E1CA37CE4D5AE060D87C6575A2C298C74719F44A143D97DDF7B3C5B2A39FF9D";
    private static string ToolsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tStudio", "Lua", ArchiveHash);

    public static void InstallTools(string archive)
    {
        using var source = File.OpenRead(archive);
        if (Convert.ToHexString(SHA256.HashData(source)) != ArchiveHash)
            throw new InvalidDataException("Select the original AssetStudio-xzonn.zip used for this build.");
        source.Position = 0;
        using var zip = new ZipArchive(source, ZipArchiveMode.Read);
        const string prefix = "AssetStudio-master/AssetStudio/Dependencies/";
        string dest = ToolsPath;
        if (Directory.Exists(dest)) return;
        string stage = Directory.CreateDirectory(dest + "." + Guid.NewGuid().ToString("N")).FullName;
        try
        {
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.Name.Length == 0) continue;
                string name = entry.FullName[prefix.Length..];
                if (!name.StartsWith("python/") && !name.StartsWith("ljd/") && !name.StartsWith("luadec/")) continue;
                string path = Path.GetFullPath(Path.Combine(stage, name));
                if (!path.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid Lua tools path.");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                entry.ExtractToFile(path, false);
            }
            foreach (var file in new[] { "python/python.exe", "ljd/main.py", "luadec/lua51/luadec.exe", "luadec/lua52/luadec.exe", "luadec/lua53/luadec.exe" })
                if (!File.Exists(Path.Combine(stage, file))) throw new InvalidDataException($"Missing {file}");
            Directory.Move(stage, dest);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    public static string Identify(byte[] data)
    {
        if (data is [0x1b, 0x4c, 0x4a, 1 or 2, ..]) return "LuaJIT";
        if (data is [0x1b, 0x4c, 0x75, 0x61, 0x51 or 0x52 or 0x53, ..]) return $"Lua 5.{data[4] - 0x50}";
        return null;
    }

    private static async System.Threading.Tasks.Task<string> ReadSource(StreamReader reader)
    {
        var result = new StringBuilder();
        var buffer = new char[8192];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            if (result.Length + count > 16 * 1024 * 1024) return null;
            result.Append(buffer, 0, count);
        }
        return result.ToString();
    }

    public static string Decompile(byte[] data)
    {
        string kind = Identify(data);
        if (kind == null) return null;
        string root = Directory.Exists(ToolsPath) ? ToolsPath : Path.Combine(AppContext.BaseDirectory, "Dependencies");
        bool jit = kind == "LuaJIT";
        string tool = jit ? Path.Combine(root, "python", "python.exe") : Path.Combine(root, "luadec", $"lua{data[4]:X2}", "luadec.exe");
        string script = Path.Combine(root, "ljd", "main.py");
        if (!File.Exists(tool) || (jit && !File.Exists(script))) return null;
        string temp = Directory.CreateTempSubdirectory("tStudio-").FullName;
        try
        {
            string input = Path.Combine(temp, "input.luac");
            File.WriteAllBytes(input, data);
            var start = new ProcessStartInfo(tool)
            {
                WorkingDirectory = temp, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false, CreateNoWindow = true
            };
            if (jit) start.ArgumentList.Add(script);
            else { start.ArgumentList.Add("-se"); start.ArgumentList.Add("UTF8"); }
            start.ArgumentList.Add(input);
            using var process = Process.Start(start);
            var clock = Stopwatch.StartNew();
            try
            {
                string result = ReadSource(process.StandardOutput).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
                int remaining = Math.Max(0, 15000 - (int)clock.ElapsedMilliseconds);
                return !string.IsNullOrWhiteSpace(result) && process.WaitForExit(remaining) && process.ExitCode == 0 ? result : null;
            }
            finally
            {
                if (!process.HasExited) { process.Kill(true); process.WaitForExit(2000); }
            }
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or TimeoutException)
        {
            Logger.Error(ex.Message);
            return null;
        }
        finally
        {
            try { Directory.Delete(temp, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.Warn(ex.Message); }
        }
    }
}
