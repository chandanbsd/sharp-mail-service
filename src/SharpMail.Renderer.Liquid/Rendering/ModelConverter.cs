using System.Collections;
using System.Reflection;
using SharpMail.Data.Models;

namespace SharpMail.Renderer.Liquid.Rendering;

/// <summary>Turns a host model into the dictionaries, lists and scalars Liquid navigates.</summary>
internal static class ModelConverter
{
    private const int MaxDepth = 16;

    public static Dictionary<string, object?> Convert(IReadOnlyDictionary<string, object?> model, out bool hasSensitive)
    {
        var found = false;
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in model) result[entry.Key] = ConvertValue(entry.Value, 0, ref found);
        hasSensitive = found;
        return result;
    }

    private static object? ConvertValue(object? value, int depth, ref bool hasSensitive)
    {
        if (depth > MaxDepth) throw new ArgumentException($"A template model may not nest deeper than {MaxDepth} levels.");
        switch (value)
        {
            case null or string or bool or char or sbyte or byte or short or ushort or int or uint or long or ulong
                or float or double or decimal or DateTime or DateTimeOffset:
                return value;
            case SensitiveValue:
                hasSensitive = true;
                return value;
            case Guid or Uri or Enum or DateOnly or TimeOnly or TimeSpan:
                return value.ToString();
            case IDictionary dictionary:
                return Entries(dictionary.Keys.Cast<object>().Select(k => (k.ToString()!, dictionary[k])), depth, ref hasSensitive);
            case IReadOnlyDictionary<string, object?> readOnly:
                return Entries(readOnly.Select(e => (e.Key, e.Value)), depth, ref hasSensitive);
            case IEnumerable sequence:
                var list = new List<object?>();
                foreach (var item in sequence) list.Add(ConvertValue(item, depth + 1, ref hasSensitive));
                return list;
            default:
                var properties = value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.CanRead && p.GetIndexParameters().Length == 0);
                return Entries(properties.Select(p => (p.Name, p.GetValue(value))), depth, ref hasSensitive);
        }
    }

    private static Dictionary<string, object?> Entries(IEnumerable<(string Key, object? Value)> entries, int depth, ref bool hasSensitive)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, entry) in entries) result[key] = ConvertValue(entry, depth + 1, ref hasSensitive);
        return result;
    }
}
