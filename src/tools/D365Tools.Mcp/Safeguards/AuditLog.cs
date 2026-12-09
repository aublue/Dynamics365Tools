// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using D365Tools.Connection.Logging;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// One audit record per tool call: who (profile), what (tool, table), when, and the outcome. Never contains record
/// values, filter values or secrets.
/// </summary>
/// <param name="Time">When the call ended.</param>
/// <param name="Tool">The tool name.</param>
/// <param name="Profile">The connection profile.</param>
/// <param name="Outcome"><c>ok</c> or <c>error</c>.</param>
/// <param name="Error">The error key, for failed calls.</param>
/// <param name="Table">The table, when known.</param>
/// <param name="Rows">The number of returned records, when applicable.</param>
/// <param name="Truncated">The response was shortened.</param>
/// <param name="Roundtrips">The number of Dataverse calls.</param>
/// <param name="DurationMs">The duration in milliseconds.</param>
public sealed record AuditEntry(
    DateTimeOffset Time,
    string Tool,
    string Profile,
    string Outcome,
    string? Error,
    string? Table,
    int? Rows,
    bool Truncated,
    int Roundtrips,
    long DurationMs);

/// <summary>Receives audit entries.</summary>
public interface IAuditSink
{
    /// <summary>Records an entry.</summary>
    /// <param name="entry">The entry.</param>
    void Write(AuditEntry entry);
}

/// <summary>Writes each entry as one redacted JSON line, for example to standard error.</summary>
public sealed class JsonLineAuditSink : IAuditSink
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly TextWriter _writer;
    private readonly object _gate = new();

    /// <summary>Creates the sink.</summary>
    /// <param name="writer">The target; never standard output, which carries the protocol.</param>
    public JsonLineAuditSink(TextWriter writer)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    /// <inheritdoc/>
    public void Write(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var line = SecretRedactor.Redact(JsonSerializer.Serialize(new { audit = entry }, Options));
        lock (_gate)
        {
            _writer.WriteLine(line);
            _writer.Flush();
        }
    }
}
