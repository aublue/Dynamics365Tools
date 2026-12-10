// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace D365Tools.Mcp.Server;

/// <summary>
/// The schema as MCP resources: <c>dataverse://schema</c> lists the logical names of the allowed tables,
/// <c>dataverse://schema/&lt;table&gt;</c> is the compact table description of <c>describe_table</c> (without
/// choice values and relationships). Both are cut to the response budget. Blocked and unknown tables do not
/// exist as resources.
/// </summary>
internal sealed class SchemaResources
{
    /// <summary>The URI of the table index.</summary>
    public const string IndexUri = "dataverse://schema";

    /// <summary>The URI template of a table description.</summary>
    public const string TableTemplate = IndexUri + "/{table}";

    private const string JsonMime = "application/json";
    private const string TablePrefix = IndexUri + "/";

    private readonly DataverseConnection _connection;
    private readonly McpSettings _settings;
    private readonly MetadataCache _metadata;

    public SchemaResources(DataverseConnection connection, McpSettings settings, MetadataCache metadata)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
    }

    public static ListResourceTemplatesResult Templates() => new()
    {
        ResourceTemplates =
        [
            new ResourceTemplate
            {
                Name = "table-schema",
                Title = "Dataverse table schema",
                UriTemplate = TableTemplate,
                Description = "Compact schema of one table: primary columns, entity set, columns with types, keys.",
                MimeType = JsonMime,
            },
        ],
    };

    public async ValueTask<ListResourcesResult> ListAsync(CancellationToken cancellationToken)
    {
        var tables = await AllowedTablesAsync(cancellationToken);
        var index = new Resource
        {
            Name = "schema-index",
            Title = "Dataverse tables",
            Uri = IndexUri,
            Description = "Logical names of the tables this server may access.",
            MimeType = JsonMime,
        };
        return new ListResourcesResult
        {
            Resources = [index, .. tables.Select(table => new Resource { Name = table.Name, Title = table.DisplayName, Uri = TablePrefix + table.Name, MimeType = JsonMime })],
        };
    }

    public async ValueTask<ReadResourceResult> ReadAsync(string uri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var payload = uri == IndexUri ? await IndexAsync(cancellationToken) : await TableAsync(uri, cancellationToken);
        return new ReadResourceResult { Contents = [new TextResourceContents { Uri = uri, MimeType = JsonMime, Text = McpJson.Text(payload) }] };
    }

    private async Task<JsonObject> IndexAsync(CancellationToken cancellationToken)
    {
        var names = (await AllowedTablesAsync(cancellationToken)).Select(table => (JsonNode)JsonValue.Create(table.Name)).ToList();
        var (payload, _) = new ResponseBudget(_settings.ResponseBudget).Shape(names, count => IndexEnvelope(names, count), 0);
        return payload;
    }

    private static JsonObject IndexEnvelope(List<JsonNode> names, int count)
    {
        var payload = new JsonObject { ["tables"] = new JsonArray([.. names.Take(count).Select(name => name.DeepClone())]) };
        if (count < names.Count)
        {
            payload["truncated"] = true;
        }

        return payload;
    }

    private async Task<JsonObject> TableAsync(string uri, CancellationToken cancellationToken)
    {
        if (!uri.StartsWith(TablePrefix, StringComparison.Ordinal))
        {
            throw NotFound(uri);
        }

        var name = Uri.UnescapeDataString(uri[TablePrefix.Length..]);
        var reader = new OrganizationServiceReader(_connection.Service);
        var index = await Guard(() => _metadata.GetIndexAsync(reader, cancellationToken));
        if (!_settings.Access.IsTableAllowed(name) || index.Table(name) is null)
        {
            throw NotFound(uri);
        }

        var table = (await Guard(() => _metadata.GetTableAsync(reader, name, cancellationToken)))!;
        return SchemaFormatter.Describe(table, _settings.Access, new DescribeOptions(), new ResponseBudget(_settings.ResponseBudget)).Payload;
    }

    private async Task<List<TableInfo>> AllowedTablesAsync(CancellationToken cancellationToken)
    {
        var reader = new OrganizationServiceReader(_connection.Service);
        var index = await Guard(() => _metadata.GetIndexAsync(reader, cancellationToken));
        return [.. index.Tables.Where(table => _settings.Access.IsTableAllowed(table.Name))];
    }

    private static McpProtocolException NotFound(string uri) =>
        new(EnglishMessages.Default.Format(new D365Error(McpErrorKeys.ResourceUnknown, new TranslationArgument("uri", uri))), McpErrorCode.ResourceNotFound);

    // Metadata failures become protocol errors with the English message and key; original messages stay out.
    private static async Task<T> Guard<T>(Func<Task<T>> load)
    {
        try
        {
            return await load();
        }
        catch (Exception exception)
        {
            throw new McpProtocolException(EnglishMessages.Default.Format(ErrorMapper.Map(exception)), exception, McpErrorCode.InternalError);
        }
    }
}
