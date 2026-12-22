using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using Soenneker.OpenApi.Converter.Abstract;
using Soenneker.Utils.File.Abstract;
using Soenneker.Utils.MemoryStream.Abstract;
using Soenneker.Extensions.String;

namespace Soenneker.OpenApi.Converter;

/// <inheritdoc cref="IOpenApiConverter" />
public sealed partial class OpenApiConverter : IOpenApiConverter
{
    private const string _defaultBodyMediaType = "application/json";
    private const string _multipartMediaType = "multipart/form-data";
    private const string _urlEncodedMediaType = "application/x-www-form-urlencoded";

    private static readonly string[] _httpMethods = ["get", "put", "post", "delete", "options", "head", "patch"];

    private readonly IFileUtil _fileUtil;
    private readonly IMemoryStreamUtil _memoryStreamUtil;

    public OpenApiConverter(IFileUtil fileUtil, IMemoryStreamUtil memoryStreamUtil)
    {
        _fileUtil = fileUtil;
        _memoryStreamUtil = memoryStreamUtil;
    }

    public async ValueTask<string> Convert(string swaggerJson, CancellationToken cancellationToken = default)
    {
        if (swaggerJson is null)
            throw new ArgumentNullException(nameof(swaggerJson));

        swaggerJson.ThrowIfNullOrWhiteSpace();

        cancellationToken.ThrowIfCancellationRequested();

        JsonObject sourceRoot = ParseSwaggerJson(swaggerJson);
        ValidateSwagger2Document(sourceRoot);

        JsonObject targetRoot = BuildRootOpenApiDocument(sourceRoot, cancellationToken);
        RewriteRefsRecursively(targetRoot);

        OpenApiDocument document = await BuildOpenApiDocument(targetRoot, cancellationToken)
            .NoSync();
        return SerializeOpenApiDocument(document);
    }

    public async ValueTask<string> ConvertFile(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
    {
        sourcePath.ThrowIfNullOrWhiteSpace();
        targetPath.ThrowIfNullOrWhiteSpace();

        cancellationToken.ThrowIfCancellationRequested();

        string swaggerJson = await _fileUtil.Read(sourcePath, cancellationToken: cancellationToken)
                                            .NoSync();
        string convertedJson = await Convert(swaggerJson, cancellationToken)
            .NoSync();

        if (convertedJson.IsNullOrWhiteSpace())
            throw new InvalidOperationException("Conversion completed without producing OpenAPI 3 JSON.");

        await _fileUtil.Write(targetPath, convertedJson, cancellationToken: cancellationToken)
                       .NoSync();

        return convertedJson;
    }

    private static JsonObject ParseSwaggerJson(string swaggerJson)
    {
        try
        {
            JsonNode? node = JsonNode.Parse(swaggerJson);

            if (node is not JsonObject jsonObject)
                throw new InvalidOperationException("Swagger JSON must contain a JSON object as the root document.");

            return jsonObject;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Swagger JSON is invalid.", ex);
        }
    }

    private static void ValidateSwagger2Document(JsonObject sourceRoot)
    {
        if (!TryGetSwaggerVersion(sourceRoot, out string? swaggerVersion))
            throw new InvalidOperationException("Swagger JSON is missing the required 'swagger' field.");

        if (!IsSwagger2Version(swaggerVersion))
            throw new NotSupportedException($"Only Swagger 2.0 documents are supported. Found '{swaggerVersion}'.");
    }

    private async ValueTask<OpenApiDocument> BuildOpenApiDocument(JsonObject targetRoot, CancellationToken cancellationToken)
    {
        using MemoryStream stream = await _memoryStreamUtil.Get(cancellationToken).NoSync();
        using (var writer = stream is IBufferWriter<byte> bufferWriter
                   ? new Utf8JsonWriter(bufferWriter)
                   : new Utf8JsonWriter(stream))
            targetRoot.WriteTo(writer);
        stream.Position = 0;
        ReadResult readResult = await OpenApiDocument.LoadAsync(stream, OpenApiConstants.Json, new OpenApiReaderSettings())
                                                     .NoSync();

        if (readResult.Document == null)
            throw new InvalidOperationException("Failed to build an OpenAPI 3 document from the converted JSON.");

        return readResult.Document;
    }

    // OpenApiJsonWriter needs a TextWriter. Keep one bounded buffer, never the writer or its culture.
    private static StringBuilder? _serializationBuffer;

    private static string SerializeOpenApiDocument(OpenApiDocument document)
    {
        StringBuilder buffer = Interlocked.Exchange(ref _serializationBuffer, null) ?? new StringBuilder(4096);
        try
        {
            using var stringWriter = new StringWriter(buffer);
            var writer = new OpenApiJsonWriter(stringWriter);
            document.SerializeAsV3(writer);

            return stringWriter.ToString();
        }
        finally
        {
            if (buffer.Capacity <= 32_768)
            {
                buffer.Clear();
                Interlocked.CompareExchange(ref _serializationBuffer, buffer, null);
            }
        }
    }
}
