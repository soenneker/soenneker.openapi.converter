using Soenneker.OpenApi.Converter.Abstract;
using Soenneker.Tests.HostedUnit;

namespace Soenneker.OpenApi.Converter.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public sealed class OpenApiConverterTests : HostedUnitTest
{
    private readonly IOpenApiConverter _util;

    public OpenApiConverterTests(Host host) : base(host)
    {
        _util = Resolve<IOpenApiConverter>(true);
    }

    [Test]
    public async System.Threading.Tasks.Task PreservesMediaTypePrecedenceAndRewritesReferences()
    {
        const string swagger = """
        {
          "swagger": "2.0", "info": { "title": "Example", "version": "1" },
          "produces": ["application/json", "text/xml", "APPLICATION/JSON"],
          "definitions": { "Item": { "type": "object", "properties": { "id": { "type": "integer" } } } },
          "paths": {
            "/items": {
              "get": { "responses": { "200": { "description": "ok", "schema": { "$ref": "#/definitions/Item" } } } },
              "post": { "produces": ["text/plain"], "responses": { "200": { "description": "ok", "schema": { "type": "string" } } } }
            }
          }
        }
        """;

        var path = System.Text.Json.Nodes.JsonNode.Parse(await _util.Convert(swagger))!["paths"]!["/items"]!;
        var get = path["get"]!["responses"]!["200"]!["content"]!.AsObject();
        var post = path["post"]!["responses"]!["200"]!["content"]!.AsObject();
        if (get.Count != 2 || !get.ContainsKey("text/xml") ||
            get["application/json"]!["schema"]!["$ref"]!.GetValue<string>() != "#/components/schemas/Item" ||
            post.Count != 1 || !post.ContainsKey("text/plain"))
            throw new System.InvalidOperationException("Media type inheritance or reference rewriting changed.");
    }
}
