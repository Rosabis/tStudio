using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using AssetStudio;
using AssetStudio.GUI;

static void Check(bool success, string message)
{
    if (!success) throw new InvalidDataException(message);
}

SerializationChecks.Run();
var matrix = Matrix4x4.TRS(new Vector3(3, -2, 1), new Quaternion(0, 0, 0, 1), new Vector3(2, 4, 8));
var point = new Vector3(1, 2, 3);
Check(matrix.MultiplyPoint3x4(point) == new Vector3(5, 6, 25) && matrix.MultiplyVector(point) == new Vector3(2, 8, 24), "Point/vector transform mismatch");
Check(Matrix4x4.TryInvert(matrix, out var inverse) && inverse.MultiplyPoint3x4(matrix.MultiplyPoint3x4(point)) == point, "Matrix inverse failed");
Check(!Matrix4x4.TryInvert(default, out _), "Singular transform accepted");

foreach (var game in GameManager.GetGames())
    Check(GameManager.GetGame(game.Type).Type == game.Type, $"Game profile mismatch: {game.Type}");

var file = (SerializedFile)RuntimeHelpers.GetUninitializedObject(typeof(SerializedFile));
file.game = GameManager.GetGame(GameType.Normal);
file.fileName = "sample.assets";
file.fullName = "sample.assets";
var item = new AssetItem(new Texture2D
{
    assetsFile = file, type = ClassIDType.Texture2D, m_Name = "test[1]", m_PathID = -42,
    m_Width = 128, m_Height = 32, m_TextureFormat = TextureFormat.RGBA32, byteSize = 1024
});
var gui = typeof(AssetItem).Assembly;
var compile = gui.GetType("AssetStudio.GUI.AssetSearch", true).GetMethod("Compile");
bool Matches(string query) => ((Predicate<AssetItem>)compile.Invoke(null, new object[] { query }))(item);
Check(Matches("query:source=sample;type=texture2d;width=128;format=rgba;minsize=1024;-name=icon"), "Combined search failed");
Check(!Matches("query:height=32;maxsize=1023") && !Matches("-regex:test"), "Search exclusion failed");
Check(Matches("text:test[1]") && Matches("-42"), "Literal or negative PathID search failed");

var manifest = gui.GetType("AssetStudio.GUI.Studio", true).GetMethod("WriteManifest", BindingFlags.NonPublic | BindingFlags.Static);
var temp = Directory.CreateTempSubdirectory();
try
{
    ExportChecks.Run(temp.FullName);
    var listPath = Path.Combine(temp.FullName, "AI", "version-index.json");
    var refresh = typeof(AIVersionManager).GetMethod("Refresh", BindingFlags.NonPublic | BindingFlags.Static);
    using var handler = new IndexHandler();
    using var client = new HttpClient(handler);
    Task RefreshList() => (Task)refresh.Invoke(null, new object[] { client, "version-index.json", listPath });
    await RefreshList();
    Check(handler.Requests == 1 && AIVersionManager.GetVersions()[0].Item1 == "1.0", "AI list required a commit lookup");
    handler.Status = HttpStatusCode.Forbidden;
    await RefreshList();
    handler.Status = HttpStatusCode.OK;
    handler.Body = "[]";
    await RefreshList();
    Check(File.ReadAllText(listPath) == IndexHandler.List && AIVersionManager.GetVersions()[0].Item1 == "1.0", "AI cache lost on refresh failure");
    string badArchive = Path.Combine(temp.FullName, "bad.zip");
    File.WriteAllBytes(badArchive, new byte[4]);
    try { LuaBytecode.InstallTools(badArchive); throw new Exception("Unexpected Lua archive accepted"); }
    catch (InvalidDataException) { }
    foreach (var format in new[] { ExportListType.JSON, ExportListType.XML })
        manifest.Invoke(null, new object[] { temp.FullName, new List<AssetItem> { item }, format, new[] { ("things/Texture2D/000001", "Exported") } });
    using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(temp.FullName, "assets.json")));
    var row = json.RootElement.GetProperty("Assets")[0];
    var xml = XDocument.Load(Path.Combine(temp.FullName, "assets.xml")).Root.Element("Asset");
    Check(row.GetProperty("Name").GetString() == item.Text && xml.Element("Name").Value == item.Text, "Manifest name mismatch");
    Check(xml.Element("Status").Value == "Exported" && row.GetProperty("Directory").GetString() == "things/Texture2D/000001", "Manifest result mismatch");
}
finally { temp.Delete(true); }

var shader = (Shader)RuntimeHelpers.GetUninitializedObject(typeof(Shader));
shader.assetsFile = file;
shader.version = new[] { 2018, 4, 0, 0 };
using var table = new MemoryStream();
using var writer = new BinaryWriter(table);
// An empty 28-byte program followed by a deliberately invalid, unreferenced entry.
foreach (int number in new[] { 2, 0, 28, 29, 100 }) writer.Write(number);
table.Position = 0;
using var reader = new EndianBinaryReader(table, EndianType.LittleEndian);
var program = new ShaderProgram(reader, shader);
typeof(ShaderProgram).GetMethod("SetSegment", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(program, new object[] { 0, new byte[28] });
var first = program.GetSubProgram(0);
Check(first == program.GetSubProgram(0) && program.m_SubPrograms[1] == null, "Shader lazy loading failed");
try { program.GetSubProgram(1); throw new Exception("Invalid shader range accepted"); }
catch (InvalidDataException) { }

sealed class IndexHandler : HttpMessageHandler
{
    public const string List = """[{"Version":"1.0","MappedPath":"mapped/test.json"}]""";
    public string Body = List;
    public HttpStatusCode Status = HttpStatusCode.OK;
    public int Requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (++Requests > 1 && request.Headers.IfNoneMatch.ToString() != "\"test\"")
            throw new InvalidOperationException("Missing AI cache validator");
        var response = new HttpResponseMessage(Status) { Content = new StringContent(Body) };
        response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"test\"");
        return Task.FromResult(response);
    }
}
