using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Prism.Core.Data;

public static partial class JsonHelpers
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string? Str(this JsonNode? node, string key)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(key, out var val) || val is null)
            return null;
        return val switch
        {
            JsonValue jv when jv.TryGetValue<string>(out var s) => s,
            JsonValue jv when jv.TryGetValue<long>(out var l) => l.ToString(CultureInfo.InvariantCulture),
            JsonValue jv when jv.TryGetValue<double>(out var d) => d.ToString(CultureInfo.InvariantCulture),
            JsonValue jv when jv.TryGetValue<bool>(out var b) => b ? "true" : "false",
            _ => val.ToJsonString()
        };
    }

    public static int? Int(this JsonNode? node, string key)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(key, out var val) || val is null)
            return null;
        if (val is JsonValue jv)
        {
            if (jv.TryGetValue<int>(out var i)) return i;
            if (jv.TryGetValue<long>(out var l)) return (int)l;
            if (jv.TryGetValue<double>(out var d)) return (int)d;
            if (jv.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public static long? Long(this JsonNode? node, string key)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(key, out var val) || val is null)
            return null;
        if (val is JsonValue jv)
        {
            if (jv.TryGetValue<long>(out var l)) return l;
            if (jv.TryGetValue<int>(out var i)) return i;
            if (jv.TryGetValue<double>(out var d)) return (long)d;
            if (jv.TryGetValue<string>(out var s) && long.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public static double? Double(this JsonNode? node, string key)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(key, out var val) || val is null)
            return null;
        if (val is JsonValue jv)
        {
            if (jv.TryGetValue<double>(out var d)) return d;
            if (jv.TryGetValue<long>(out var l)) return l;
            if (jv.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public static bool? Bool(this JsonNode? node, string key)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(key, out var val) || val is null)
            return null;
        if (val is JsonValue jv)
        {
            if (jv.TryGetValue<bool>(out var b)) return b;
            if (jv.TryGetValue<int>(out var i)) return i != 0;
            if (jv.TryGetValue<string>(out var s))
            {
                if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
                if (s.Equals("false", StringComparison.OrdinalIgnoreCase) || s == "0") return false;
            }
        }
        return null;
    }

    public static JsonArray? Arr(this JsonNode? node, string key)
    {
        if (node is JsonObject obj && obj.TryGetPropertyValue(key, out var val) && val is JsonArray arr)
            return arr;
        return null;
    }

    public static JsonObject? Obj(this JsonNode? node, string key)
    {
        if (node is JsonObject obj && obj.TryGetPropertyValue(key, out var val) && val is JsonObject child)
            return child;
        return null;
    }

    public static string NormalizeBaseUrl(string? raw, string? defaultScheme = null)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var trimmed = raw.Trim().TrimEnd('/');
        trimmed = JacredRegex().Replace(trimmed, "jac.red");

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        if (!string.IsNullOrWhiteSpace(defaultScheme))
            return $"{defaultScheme}://{trimmed}";

        var hostPort = trimmed.Split('/')[0];
        var isLocalOrIp =
            hostPort.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ||
            hostPort.StartsWith("127.") ||
            hostPort.StartsWith("10.") ||
            hostPort.StartsWith("192.168.") ||
            Private172Regex().IsMatch(hostPort) ||
            Ipv4Regex().IsMatch(hostPort) ||
            hostPort.Contains(".local", StringComparison.OrdinalIgnoreCase) ||
            ExplicitPortRegex().IsMatch(hostPort);

        var scheme = isLocalOrIp ? "http" : "https";
        return $"{scheme}://{trimmed}";
    }

    [GeneratedRegex("jacred\\.xyz", RegexOptions.IgnoreCase)]
    private static partial Regex JacredRegex();

    [GeneratedRegex(@"^172\.(1[6-9]|2\d|3[01])\.")]
    private static partial Regex Private172Regex();

    [GeneratedRegex(@"^\d{1,3}(\.\d{1,3}){3}(:\d+)?$")]
    private static partial Regex Ipv4Regex();

    [GeneratedRegex(@":\d+$")]
    private static partial Regex ExplicitPortRegex();
}
