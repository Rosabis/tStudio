using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AssetStudio
{
    public static class AIVersionManager
    {
        private const string BaseUrl = "https://raw.githubusercontent.com/14eyes/gi-asset-indexes/master/";
        private const string VersionIndexName = "version-index.json";
        private static readonly string BaseAIFolder = Path.Combine(Environment.CurrentDirectory, "AI");
        private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(2) };
        private static Dictionary<string, VersionIndex> Versions = new();

        private static string GetPath(string remotePath) => Path.Combine(BaseAIFolder, Path.GetFileName(remotePath));

        public static List<(string, bool)> GetVersions() => Versions.Values
            .Select(v => (v.Version, File.Exists(GetPath(v.MappedPath)))).ToList();

        public static async Task<bool> FetchVersions()
        {
            var path = GetPath(VersionIndexName);
            if (Versions.Count == 0 && File.Exists(path))
            {
                try { Versions = ParseVersions(File.ReadAllText(path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
                {
                    Logger.Warning($"Cannot read cached AI versions: {ex.Message}");
                }
            }
            await Refresh(Client, VersionIndexName, path);
            return Versions.Count > 0;
        }

        public static async Task<string> FetchAI(string version)
        {
            if (!Versions.TryGetValue(version, out var entry)) return "";
            var path = GetPath(entry.MappedPath);
            await Refresh(Client, entry.MappedPath, path);
            return File.Exists(path) ? path : "";
        }

        private static Dictionary<string, VersionIndex> ParseVersions(string json)
        {
            var entries = JsonConvert.DeserializeObject<List<VersionIndex>>(json);
            var result = new Dictionary<string, VersionIndex>();
            if (entries == null || entries.Count == 0) throw new InvalidDataException("Empty AI version list.");
            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry?.MappedPath);
                if (string.IsNullOrWhiteSpace(entry?.Version) || string.IsNullOrEmpty(name) ||
                    !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    name.Equals(VersionIndexName, StringComparison.OrdinalIgnoreCase) || name.Equals("versions.json", StringComparison.OrdinalIgnoreCase) ||
                    !result.TryAdd(entry.Version, entry))
                    throw new InvalidDataException("Invalid or duplicate AI version entry.");
            }
            return result;
        }

        private static async Task Refresh(HttpClient client, string remotePath, string path)
        {
            var folder = Path.GetDirectoryName(path);
            var metadata = Path.Combine(folder, "versions.json");
            bool isList = remotePath == VersionIndexName;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + remotePath);
                // Older versions.json files contain commit hashes, not HTTP entity tags.
                if (File.Exists(path) && (!isList || Versions.Count > 0) && LoadTags(metadata).TryGetValue(remotePath, out var value) &&
                    EntityTagHeaderValue.TryParse(value, out var tag))
                    request.Headers.IfNoneMatch.Add(tag);

                using var timeout = new CancellationTokenSource(isList ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2));
                using var response = await client.SendAsync(request, timeout.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotModified) return;
                response.EnsureSuccessStatusCode();
                var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
                if (isList)
                    Versions = ParseVersions(Encoding.UTF8.GetString(bytes));
                else
                    ValidateIndex(bytes);

                Directory.CreateDirectory(folder);
                await SaveCache(path, bytes);
                var tags = LoadTags(metadata);
                if (response.Headers.ETag is { } etag) tags[remotePath] = etag.ToString();
                else tags.Remove(remotePath);
                await SaveCache(metadata, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(tags, Formatting.Indented)));
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or
                UnauthorizedAccessException or InvalidDataException or JsonException or System.Text.Json.JsonException)
            {
                Logger.Warning($"Cannot refresh {remotePath}: {ex.Message}");
            }
        }

        private static void ValidateIndex(byte[] bytes)
        {
            var reader = new System.Text.Json.Utf8JsonReader(bytes);
            if (!reader.Read() || reader.TokenType != System.Text.Json.JsonTokenType.StartObject)
                throw new InvalidDataException("Invalid AI index.");
            reader.Skip();
            if (reader.Read()) throw new InvalidDataException("Unexpected data after AI index.");
        }

        private static Dictionary<string, string> LoadTags(string path)
        {
            try
            {
                if (File.Exists(path))
                    return JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Logger.Warning($"Cannot read AI cache metadata: {ex.Message}");
            }
            return new();
        }

        private static async Task SaveCache(string path, byte[] bytes)
        {
            var temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            try
            {
                await File.WriteAllBytesAsync(temp, bytes);
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }

        internal record VersionIndex
        {
            public string MappedPath = "";
            public string RawPath = "";
            public string Version = "";
            public double Coverage = 0;
        }
    }
}
