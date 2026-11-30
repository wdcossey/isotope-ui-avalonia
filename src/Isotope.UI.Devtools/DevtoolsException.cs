using System.Text.Json.Nodes;

namespace Isotope.UI.Devtools;

/// <summary>
/// A tool's failure, as upstream's <c>McpToolException</c>: a stable <see cref="Code"/> an agent can branch on
/// (<c>unknown-selector</c>, <c>ambiguous-selector</c>, <c>gone</c>, …), a message, and details (the candidates of an
/// ambiguous selector, the window ids to choose from). The tool returns it as an error result, and the server goes on.
/// </summary>
internal sealed class DevtoolsException(string code, string message, JsonObject? details = null) : Exception(message)
{
    /// <summary>The error's code.</summary>
    public string Code { get; } = code;

    /// <summary>What else the agent needs to act on it, or <c>null</c>.</summary>
    public JsonObject? Details { get; } = details;

    /// <summary>The error as the tool result's JSON: <c>{ "error": { "code", "message", …details } }</c>.</summary>
    public JsonObject ToJson()
    {
        var error = new JsonObject { ["code"] = Code, ["message"] = Message };
        if (Details is not null)
            foreach (var (key, value) in Details) error[key] = value?.DeepClone();
        return new JsonObject { ["error"] = error };
    }

    public static DevtoolsException InvalidArgument(string message) => new("invalid-argument", message);

    public static DevtoolsException NotReady(string message) => new("not-ready", message);

    public static DevtoolsException NoPattern(string pattern, string message) =>
        new("no-pattern", message, new JsonObject { ["pattern"] = pattern });
}
