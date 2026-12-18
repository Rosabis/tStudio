using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AssetStudio;

internal static class SerializationChecks
{
    public static void Run()
    {
        CheckBundles();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            foreach (bool large in new[] { false, true })
            foreach (bool big in new[] { false, true })
            {
                var manager = new AssetsManager { Game = GameManager.GetGame(GameType.Normal) };
                var original = Fixture(large, big);
                using var reader = new FileReader("fixture.assets", new MemoryStream(original), manager.Game);
                var file = new SerializedFile(reader, manager);
                if (large && !big)
                {
                    CheckGameLayout(file, GameType.CODM);
                    CheckGameLayout(file, GameType.DBLegends);
                    CheckCli(directory.FullName, original);
                }
                var prefix = Path.Combine(directory.FullName, $"{large}-{big}");
                file.SaveAs(prefix + ".copy");
                if (!File.ReadAllBytes(prefix + ".copy").SequenceEqual(original)) throw new Exception("Copy modified serialized data");
                long saved = reader.Position;
                using var replacement = new MemoryStream(new byte[15]);
                replacement.Position = 3;
                file.SaveAs(prefix, new Dictionary<long, Stream> { [1] = replacement });
                if (reader.Position != saved || replacement.Position != 3) throw new Exception("Source position changed");
                using var result = new FileReader(prefix);
                var reopened = new SerializedFile(result, manager);
                if (reopened.header.m_FileSize != result.Length || reopened.m_Objects[0].byteSize != 15 || reopened.m_Objects[1].byteStart != 272)
                    throw new Exception("Object table not relocated");
                var obj = new AssetStudio.Object(new ObjectReader(result, reopened, reopened.m_Objects[1], manager.Game));
                if ((string)obj.ToType()?["m_Name"] != "Test" || (int)obj.ToType()["m_MaxCullingGranularity"] != 7)
                    throw new Exception("Preserved VFX object not readable");
                try { file.SaveAs(prefix); throw new Exception("Existing output overwritten"); }
                catch (IOException) { }
                string missing = prefix + ".missing";
                try { file.SaveAs(missing, new Dictionary<long, Stream> { [100] = replacement }); throw new Exception("Unknown PathID accepted"); }
                catch (InvalidDataException) { }
                if (File.Exists(missing)) throw new Exception("Partial output was published");
            }
        }
        finally { directory.Delete(true); }
    }

    private static void CheckCli(string directory, byte[] fixture)
    {
        var publish = Environment.GetEnvironmentVariable("PUBLISH_DIR") ?? throw new Exception("Missing PUBLISH_DIR");
        var input = Path.Combine(directory, "cli.assets");
        File.WriteAllBytes(input, fixture);
        var output = Path.Combine(directory, "cli-output");
        var start = new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(Path.Combine(publish, "AssetStudio.CLI.exe")))
        {
            UseShellExecute = false, WorkingDirectory = directory
        };
        foreach (var arg in new[] { input, output, "--game", "Normal", "--structured", "--map_type", "JSON", "--types", "VFXManager" })
            start.ArgumentList.Add(arg);
        using var cli = System.Diagnostics.Process.Start(start);
        if (!cli.WaitForExit(30000)) { cli.Kill(true); cli.WaitForExit(); throw new Exception("CLI timeout"); }
        if (cli.ExitCode != 0) throw new Exception("CLI export failed");
        var root = Directory.GetDirectories(output, "assets-*").Single();
        using var list = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "assets.json")));
        var rows = list.RootElement.GetProperty("Assets");
        if (rows.GetArrayLength() != 2 || rows[1].GetProperty("Status").GetString() != "Exported" ||
            Directory.GetFiles(root, "*.dat", SearchOption.AllDirectories).Length != 1 ||
            Directory.GetFiles(root, "*.json", SearchOption.AllDirectories).Length != 2)
            throw new Exception("CLI structured conversion or raw fallback mismatch");
    }

    private static void CheckBundles()
    {
        var game = GameManager.GetGame(GameType.Normal);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        void I32(int value) => writer.Write(BinaryPrimitives.ReverseEndianness(value));
        var strings = Encoding.ASCII.GetBytes("5.x.x\02020.3.1f1\0");
        int size = 12 + strings.Length + 20 + 24;
        for (int i = 0; i < 2; i++)
        {
            writer.Write("UnityFS\0"u8);
            I32(6);
            writer.Write(strings);
            writer.Write(BinaryPrimitives.ReverseEndianness((long)size));
            I32(24); I32(24); I32(0xc0); // uncompressed directory in member footer
            writer.Write(new byte[24]); // hash, zero blocks, zero entries
        }
        buffer.Position = 0;
        using var file = new FileReader("sample.wmv", buffer, game, true).PreProcessing(game);
        if (file.FileType != FileType.BlockFile) throw new Exception("Concatenated UnityFS not detected");
        using var slice = new OffsetStream(buffer, 0);
        int count = 0;
        foreach (var offset in slice.GetOffsets(null))
        {
            if (offset != count * size || ++count > 2) throw new Exception("Incorrect bundle offset");
            using var member = new FileReader("member", slice, game, true);
            var bundle = new BundleFile(member, game);
            if (bundle.fileList.Count != 0 || member.Position != size) throw new Exception("Footer did not end at member boundary");
        }
        if (count != 2) throw new Exception("Missing second bundle");
        slice.Offset = size;
        if (slice.Seek(3, SeekOrigin.Current) != 3 || buffer.Position != size + 3) throw new Exception("Slice seek lost base offset");
        var prefix = "UnityFS\0stubUnityFS\0prefix"u8.ToArray();
        using var wrapped = new FileReader("wrapped", new MemoryStream(prefix.Concat(buffer.ToArray().Take(size)).ToArray()), game);
        using var unwrapped = ImportHelper.ParseFakeHeader(wrapped);
        if (unwrapped.Length != size || unwrapped.FileType != FileType.BundleFile) throw new Exception("Prefix handling mismatch");
    }

    private static void CheckGameLayout(SerializedFile file, GameType profile)
    {
        bool dbl = profile == GameType.DBLegends;
        file.SetVersion(dbl ? "6000.2.0f1" : "2020.3.1f1");
        var game = GameManager.GetGame(profile);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        using var binary = new EndianBinaryReader(buffer, EndianType.LittleEndian);
        ObjectReader Reader(ClassIDType type) => new(binary, file, new ObjectInfo
        {
            classID = (int)type, byteSize = (uint)buffer.Length,
            serializedType = new SerializedType { m_OldTypeHash = new byte[16] }
        }, game);

        writer.Write(new byte[12]); // GameObject pointer
        writer.Write(true);
        writer.Write(new byte[dbl ? 15 : 11]); // padded renderer flags
        if (dbl) writer.Write(new byte[8]); // aligned LOD and bias
        writer.Write(new byte[8]); // layer mask and priority
        writer.Write((ushort)7); writer.Write((ushort)0xffff);
        writer.Write(0.5f); writer.Write(new byte[dbl ? 28 : 12]);
        writer.Write(0); // materials
        writer.Write(new byte[4 + 3 * 12]); // batch, root, probe, volume
        writer.Write(new byte[dbl ? 12 : 8]); // sorting and mask
        writer.Write(0); writer.Write(42L);
        if (dbl) { writer.Write(0); writer.Write(43L); }
        var renderer = new MeshRenderer(Reader(ClassIDType.MeshRenderer));
        if (!renderer.m_Enabled || renderer.m_LightmapIndex != 7 || renderer.m_LightmapTilingOffset.X != 0.5f ||
            renderer.m_AdditionalVertexStreams.m_PathID != 42 || (dbl && renderer.m_EnlightenVertexStream?.m_PathID != 43) ||
            buffer.Position != buffer.Length) throw new Exception($"{profile} renderer layout mismatch");

        buffer.SetLength(0);
        buffer.Position = 0;
        writer.Write(new byte[dbl ? 8 : 12]); // empty name and texture flags
        writer.Write(1); writer.Write(1); writer.Write(4); writer.Write(0);
        writer.Write((int)TextureFormat.RGBA32); writer.Write(1);
        writer.Write(new byte[dbl ? 12 : 16]); // mip flags, group and game-specific streaming fields
        writer.Write(0); writer.Write(1); writer.Write(2); // priority, images, dimension
        writer.Write(new byte[24 + 8 + 4]); // sampler, lighting, color space and empty platform blob
        writer.Write(4); writer.Write(new byte[] { 1, 2, 3, 4 });
        if (dbl) writer.Write(new byte[16]);
        var texture = new Texture2D(Reader(ClassIDType.Texture2D));
        if (texture.m_Width != 1 || texture.m_ImageCount != 1 || !texture.image_data.GetData().SequenceEqual(new byte[] { 1, 2, 3, 4 }))
            throw new Exception($"{profile} inline texture mismatch");
        if (dbl)
        {
            buffer.Position = buffer.Length - 4;
            writer.Write(1000);
            try { _ = new Texture2D(Reader(ClassIDType.Texture2D)); throw new Exception("Oversized texture path accepted"); }
            catch (InvalidDataException) { }
        }
        buffer.SetLength(0);
        buffer.Position = 0;
        writer.Write(new byte[dbl ? 8 : 12]);
        writer.Write(0); writer.Write((int)GraphicsFormat.R8G8B8A8_UNorm);
        writer.Write(1); writer.Write(1); writer.Write(2); writer.Write(1); writer.Write(8);
        writer.Write(new byte[24 + 4 + 4]); // sampler, usage, readable flag and padding
        writer.Write(8); writer.Write(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var array = new Texture2DArray(Reader(ClassIDType.Texture2DArray));
        if (array.TextureList.Count != 2 || !array.TextureList[1].GetRawData().SequenceEqual(new byte[] { 5, 6, 7, 8 }))
            throw new Exception("Array layer read from incorrect payload offset");
        file.SetVersion("2020.3.1f1");
    }

    private static byte[] Fixture(bool large, bool big)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        void I32(int value) => writer.Write(big ? BinaryPrimitives.ReverseEndianness(value) : value);
        void I64(long value) => writer.Write(big ? BinaryPrimitives.ReverseEndianness(value) : value);
        int headerSize = large ? 48 : 20;
        buffer.Position = headerSize;
        writer.Write(Encoding.ASCII.GetBytes("2020.3.1f1\0"));
        I32((int)BuildTarget.StandaloneWindows64);
        writer.Write(false);
        I32(1);
        I32((int)ClassIDType.VFXManager);
        writer.Write(false);
        writer.Write((short)-1);
        writer.Write(new byte[16]);
        I32(2);
        for (int i = 0; i < 2; i++)
        {
            while (buffer.Position % 4 != 0) writer.Write((byte)0);
            I64(i + 1);
            if (large) I64(i * 8); else I32(i * 8);
            I32(i == 0 ? 8 : 20);
            I32(0);
        }
        I32(0); I32(0);
        if (large) I32(0);
        writer.Write((byte)0);
        int metadata = (int)buffer.Position - headerSize;
        buffer.Position = 256;
        I64(42);
        I32(4);
        writer.Write(Encoding.ASCII.GetBytes("Test"));
        I32(0); I32(0); I32(7);
        buffer.Position = 0;
        bool metadataBig = big;
        big = true;
        I32(large ? 0 : metadata);
        I32(large ? 0 : (int)buffer.Length);
        I32(large ? 22 : 17);
        I32(large ? 0 : 256);
        writer.Write(metadataBig);
        writer.Write(new byte[3]);
        if (large) { I32(metadata); I64(buffer.Length); I64(256); I64(0); }
        return buffer.ToArray();
    }
}
