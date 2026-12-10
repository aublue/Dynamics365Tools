// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using D365Tools.Connection.Logging;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// One audit record per tool call: who (profile), what (tool, table, and for writes operation, record id and changed
/// column names), when, and the outcome. Never contains record values, filter values, confirmation tokens or secrets.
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
/// <param name="Operation">The write operation (<c>create</c>, <c>update</c>, <c>delete</c>, <c>associate</c>, <c>disassociate</c>).</param>
/// <param name="RecordId">The id of the written record.</param>
/// <param name="Columns">The names (never the values) of the changed columns.</param>
/// <param name="Stage">How far a write got: <c>preview</c>, <c>execute</c> or <c>declined</c>.</param>
/// <param name="Confirmation">How a write was confirmed: <c>token</c> or <c>elicitation</c>.</param>
/// <param name="Caller">The authenticated caller of a hosted server (Entra object id); never a token or name.</param>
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
    long DurationMs,
    string? Operation = null,
    Guid? RecordId = null,
    IReadOnlyList<string>? Columns = null,
    string? Stage = null,
    string? Confirmation = null,
    string? Caller = null);

/// <summary>Receives audit entries.</summary>
public interface IAuditSink
{
    /// <summary>Records an entry.</summary>
    /// <param name="entry">The entry.</param>
    void Write(AuditEntry entry);
}

/// <summary>Stamps every entry with the caller of a hosted server before it is passed on.</summary>
public sealed class CallerAuditSink : IAuditSink
{
    private readonly IAuditSink _inner;
    private readonly string _caller;

    /// <summary>Creates the sink.</summary>
    /// <param name="inner">Receives the stamped entries.</param>
    /// <param name="caller">The caller (Entra object id).</param>
    public CallerAuditSink(IAuditSink inner, string caller)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
    }

    /// <inheritdoc/>
    public void Write(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _inner.Write(entry with { Caller = _caller });
    }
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
