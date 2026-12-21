using System;
using System.Text.Json.Nodes;

namespace Soenneker.OpenApi.Converter;

/// <summary>
/// Represents the open api converter.
/// </summary>
public sealed partial class OpenApiConverter
{
    private void RewriteRefsRecursively(JsonNode? node)
    {
        if (node == null)
            return;

        if (node is JsonObject jsonObject)
        {
            foreach ((string propertyName, JsonNode? childNode) in jsonObject)
            {
                if (string.Equals(propertyName, "$ref", StringComparison.Ordinal) &&
                    childNode is JsonValue jsonValue &&
                    jsonValue.TryGetValue(out string? reference) &&
                    !string.IsNullOrWhiteSpace(reference))
                {
                    string rewritten = RewriteRefString(reference);
                    if (!ReferenceEquals(rewritten, reference))
                        jsonObject[propertyName] = rewritten;
                    continue;
                }

                RewriteRefsRecursively(childNode);
            }
        }
        else if (node is JsonArray jsonArray)
        {
            for (int i = 0; i < jsonArray.Count; i++)
            {
                RewriteRefsRecursively(jsonArray[i]);
            }
        }
    }

    private string RewriteRefString(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith("#/", StringComparison.Ordinal))
            return value;

        if (value.StartsWith("#/definitions/", StringComparison.Ordinal))
            return string.Concat("#/components/schemas/", value.AsSpan("#/definitions/".Length));

        if (value.StartsWith("#/parameters/", StringComparison.Ordinal))
            return string.Concat("#/components/parameters/", value.AsSpan("#/parameters/".Length));

        if (value.StartsWith("#/responses/", StringComparison.Ordinal))
            return string.Concat("#/components/responses/", value.AsSpan("#/responses/".Length));

        if (value.StartsWith("#/securityDefinitions/", StringComparison.Ordinal))
            return string.Concat("#/components/securitySchemes/", value.AsSpan("#/securityDefinitions/".Length));

        return value;
    }

    private string RewriteRequestBodyRefString(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.StartsWith("#/", StringComparison.Ordinal))
            return value;

        if (value.StartsWith("#/parameters/", StringComparison.Ordinal))
            return string.Concat("#/components/requestBodies/", value.AsSpan("#/parameters/".Length));

        return RewriteRefString(value);
    }
}
