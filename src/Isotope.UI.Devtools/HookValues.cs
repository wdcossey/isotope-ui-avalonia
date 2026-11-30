using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using Isotope.UI.Core.Diagnostics;

namespace Isotope.UI.Devtools;

/// <summary>
/// A hook's value for JSON, as upstream's state tool shapes it (spec 024 §12): primitives, strings and decimals as JSON
/// values, enums by name, a collection by its count only (never enumerated: a lazy sequence may be endless or have side
/// effects), and any other object by <c>{ $type, $shape }</c>, its public properties' names and types, not their values:
/// the devtools are no way to dump an app's data in one call.
/// </summary>
internal static class HookValues
{
    public static JsonNode? Shape(object? value)
    {
        switch (value)
        {
            case null: return null;
            case string s: return JsonValue.Create(s);
            case bool b: return JsonValue.Create(b);
            case char c: return JsonValue.Create(c.ToString());
            case byte v: return JsonValue.Create(v);
            case sbyte v: return JsonValue.Create(v);
            case short v: return JsonValue.Create(v);
            case ushort v: return JsonValue.Create(v);
            case int v: return JsonValue.Create(v);
            case uint v: return JsonValue.Create(v);
            case long v: return JsonValue.Create(v);
            case ulong v: return JsonValue.Create(v);
            case float v: return float.IsFinite(v) ? JsonValue.Create(v) : JsonValue.Create(v.ToString(System.Globalization.CultureInfo.InvariantCulture));
            case double v: return double.IsFinite(v) ? JsonValue.Create(v) : JsonValue.Create(v.ToString(System.Globalization.CultureInfo.InvariantCulture));
            case decimal v: return JsonValue.Create(v);
        }
        var type = value.GetType();
        if (type.IsEnum) return JsonValue.Create(value.ToString());
        if (value is IEnumerable)
        {
            return new JsonObject
            {
                ["$type"] = TypeName(type),
                ["$shape"] = new JsonObject { ["kind"] = "collection", ["count"] = DiagnosticText.TryCount(value) is { } n ? JsonValue.Create(n) : null },
            };
        }
        var shape = new JsonObject();
        foreach (var p in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            if (p.GetIndexParameters().Length == 0) shape[p.Name] = p.PropertyType.Name;
        return new JsonObject { ["$type"] = TypeName(type), ["$shape"] = shape };
    }

    public static string TypeName(Type type) => type.FullName ?? type.Name;
}
