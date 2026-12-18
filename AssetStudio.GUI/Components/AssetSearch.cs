using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AssetStudio.GUI;

internal static class AssetSearch
{
    public static Predicate<AssetItem> Compile(string input)
    {
        if (input.StartsWith("query:", StringComparison.OrdinalIgnoreCase))
        {
            var terms = input[6..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Term).ToArray();
            if (terms.Length == 0) throw new ArgumentException("Example: query:type=Texture2D;width=2048;-name=icon");
            return asset => terms.All(test => test(asset));
        }

        // Unprefixed searches remain regexes. Keep negative PathIDs searchable.
        bool exclude = input.Length > 1 && input[0] == '-' && !char.IsDigit(input[1]);
        if (exclude) input = input[1..];
        bool literal = input.StartsWith("text:", StringComparison.OrdinalIgnoreCase);
        if (literal) input = input[5..];
        else if (input.StartsWith("regex:", StringComparison.OrdinalIgnoreCase)) input = input[6..];
        var regex = literal ? null : new Regex(input, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(250));
        bool Match(string value) => value != null && (regex?.IsMatch(value) ?? value.Contains(input, StringComparison.OrdinalIgnoreCase));
        return x => exclude != (Match(x.Text) || Match(x.Container) || Match(x.TypeString) || Match(x.m_PathID.ToString()) ||
            Match(x.SourceFile?.fileName) || Match(x.SourceFile?.originalPath) || Match(x.FullSize.ToString()) ||
            (x.Asset is Texture2D texture && Match($"{texture.m_Width}x{texture.m_Height} {texture.m_TextureFormat}")));
    }

    private static Predicate<AssetItem> Term(string term)
    {
        bool exclude = term.StartsWith('-');
        if (exclude) term = term[1..];
        int separator = term.IndexOf('=');
        if (separator <= 0 || separator == term.Length - 1) throw new ArgumentException($"Expected field=value: {term}");
        string value = term[(separator + 1)..].Trim();
        if (value.Length == 0) throw new ArgumentException("Empty search value");
        bool Contains(string text) => text?.Contains(value, StringComparison.OrdinalIgnoreCase) == true;
        Predicate<AssetItem> match = term[..separator].Trim().ToLowerInvariant() switch
        {
            "name" => x => Contains(x.Text),
            "type" => x => string.Equals(x.TypeString, value, StringComparison.OrdinalIgnoreCase),
            "container" => x => Contains(x.Container),
            "source" => x => Contains(x.SourceFile?.fileName) || Contains(x.SourceFile?.originalPath),
            "format" => x => x.Asset is Texture2D t && Contains(t.m_TextureFormat.ToString()),
            "id" when long.TryParse(value, out var id) => x => x.m_PathID == id,
            "width" when int.TryParse(value, out var width) => x => x.Asset is Texture2D t && t.m_Width == width,
            "height" when int.TryParse(value, out var height) => x => x.Asset is Texture2D t && t.m_Height == height,
            "minsize" when long.TryParse(value, out var min) => x => x.FullSize >= min,
            "maxsize" when long.TryParse(value, out var max) => x => x.FullSize <= max,
            _ => throw new ArgumentException($"Unknown field or invalid value: {term}")
        };
        return exclude ? x => !match(x) : match;
    }
}
