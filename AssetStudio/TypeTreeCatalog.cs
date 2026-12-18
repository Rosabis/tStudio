using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AssetStudio;

public static class TypeTreeCatalog
{
    private static IReadOnlyDictionary<string, TypeTree> trees = new Dictionary<string, TypeTree>();

    private static string Key(SerializedType type)
    {
        if (type.m_OldTypeHash is not { Length: 16 } hash || hash.All(x => x == 0)) return null;
        return $"{type.classID}:{Convert.ToHexString(hash)}:{Convert.ToHexString(type.m_ScriptID ?? Array.Empty<byte>())}";
    }

    public static TypeTree Resolve(SerializedType type)
    {
        if (Key(type) is string key && trees.TryGetValue(key, out var tree)) return tree;
        var provider = Plugin.PluginManager.Provider;
        if (provider == null) return null;
        try
        {
            var supplied = provider.FindTypeTree(type);
            if (supplied != null) Validate(supplied);
            return supplied;
        }
        catch (Exception ex)
        {
            Logger.Error($"Type tree provider failed for class {type.classID}: {ex.Message}");
            return null;
        }
    }

    public static int Save(string path, IEnumerable<SerializedType> types)
    {
        var result = new Dictionary<string, TypeTree>();
        foreach (var type in types)
            if (type.m_Type?.m_Nodes is { Count: > 1 } && Key(type) is string key)
                result.TryAdd(key, type.m_Type);
        if (result.Count == 0) throw new InvalidDataException("No type trees with a usable hash.");
        File.WriteAllText(path, JsonConvert.SerializeObject(result));
        return result.Count;
    }

    public static int Load(string path)
    {
        if (new FileInfo(path).Length > 64L * 1024 * 1024) throw new InvalidDataException("Type tree catalog exceeds 64 MiB.");
        var result = JsonConvert.DeserializeObject<Dictionary<string, TypeTree>>(File.ReadAllText(path));
        if (result == null || result.Count == 0) throw new InvalidDataException("Empty type tree catalog.");
        foreach (var tree in result.Values) Validate(tree);
        trees = result;
        return result.Count;
    }

    private static void Validate(TypeTree tree)
    {
        if (tree?.m_Nodes is not { Count: > 1 and <= 100000 } nodes || nodes[0]?.m_Level != 0)
            throw new InvalidDataException("Invalid type tree root.");
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (string.IsNullOrEmpty(node?.m_Type) || node.m_Name == null || node.m_Level > 128 ||
                (i > 0 && (node.m_Level < 1 || node.m_Level > nodes[i - 1].m_Level + 1)))
                throw new InvalidDataException("Invalid type tree node.");
        }
    }
}
