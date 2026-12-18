using System;
using System.Collections.Generic;

namespace AssetStudio;
public static class TypeFlags
{
    private static Dictionary<ClassIDType, (bool, bool)> Types;

    public static void SetTypes(Dictionary<ClassIDType, (bool, bool)> types)
    {
        AddStructuredTypes(types);
        Types = types;
    }

    public static void SetType(ClassIDType type, bool parse, bool export)
    {
        Types ??= new Dictionary<ClassIDType, (bool, bool)>();
        Types[type] = (parse, export);
    }

    public static readonly ClassIDType[] StructuredTypes =
    {
        ClassIDType.Tilemap, ClassIDType.PrefabInstance, ClassIDType.VisualEffect,
        ClassIDType.VisualEffectAsset, ClassIDType.VFXManager
    };

    public static void AddStructuredTypes(Dictionary<ClassIDType, (bool, bool)> types)
    {
        if (types != null && types.TryGetValue(ClassIDType.Texture2D, out var texture))
            types.TryAdd(ClassIDType.Texture2DArray, texture);
        foreach (var type in StructuredTypes)
            types?.TryAdd(type, (true, true));
    }

    public static bool CanParse(this ClassIDType type)
    {
        if (Types == null)
        {
            return true;
        }
        else if (Types.TryGetValue(type, out var param))
        {
            return param.Item1;
        }

        return false;
    }

    public static bool CanExport(this ClassIDType type)
    {
        if (Types == null)
        {
            return true;
        }
        else if (Types.TryGetValue(type, out var param))
        {
            return param.Item2;
        }

        return false;
    }
}

[Flags]
public enum TypeFlag
{
    None,
    Parse,
    Export,
    Both = Parse | Export,
}