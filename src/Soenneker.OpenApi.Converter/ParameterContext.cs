using System.Text.Json.Nodes;

namespace Soenneker.OpenApi.Converter;

internal readonly struct ParameterContext
{
    public ParameterContext(JsonObject original, JsonObject effective)
    {
        Original = original;
        Effective = effective;
    }

    public JsonObject Original { get; }
    public JsonObject Effective { get; }
}
