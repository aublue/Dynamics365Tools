// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Errors;
using D365Tools.Mcp.Formatting;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Writes;

/// <summary>A checked write, ready to be previewed or executed.</summary>
/// <param name="Operation">The operation name.</param>
/// <param name="Table">The table; null for a change of a global choice (its name is in <paramref name="Details"/>).</param>
/// <param name="Id">The record id, when the record exists already.</param>
/// <param name="Details">Operation-specific preview fields (values, relationship ...).</param>
/// <param name="Execute">Sends the write; returns the id of the written record, or <see cref="Guid.Empty"/> for customizations.</param>
internal sealed record WritePlan(
    string Operation,
    string? Table,
    Guid? Id,
    JsonObject Details,
    Func<IDataverseWriter, CancellationToken, Task<Guid>> Execute)
{
    /// <summary>Gets the names of the changed columns (create and update only).</summary>
    public IReadOnlyList<string>? Columns { get; init; }

    /// <summary>Gets the table whose primary name the preview shows for <see cref="Id"/>, if any.</summary>
    public TableInfo? NameSource { get; init; }

    /// <summary>Gets the primary name of the affected record, when it was read for the preview.</summary>
    public string? Name { get; init; }

    /// <summary>Gets fields added to the result of an executed write (for example the published components).</summary>
    public JsonObject? Outcome { get; init; }
}

/// <summary>
/// The two-step flow of every write tool. Each call first checks the arguments against the access policy and the
/// metadata. Without a token the user is asked through MCP elicitation when the client supports it (an approval
/// executes at once); otherwise the call returns a preview and a single-use confirmation token bound to tool,
/// arguments and session. A call with a valid token executes the write. Executed writes count against the session's
/// write rate limit.
/// </summary>
internal abstract class WriteTool : IMcpTool
{
    /// <summary>The argument that carries the confirmation token.</summary>
    public const string TokenArgument = "confirmationToken";

    /// <summary>The confirmation method recorded for token confirmations.</summary>
    public const string ByToken = "token";

    /// <summary>The confirmation method recorded for elicitation confirmations.</summary>
    public const string ByElicitation = "elicitation";

    /// <summary>The detail that names the global choice of a plan without table.</summary>
    public const string ChoiceTargetField = "optionSet";

    protected WriteTool(string name)
        : this(name, Toolset.Data, devOnly: false)
    {
    }

    /// <summary>Creates a write tool of another toolset.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="toolset">The toolset.</param>
    /// <param name="devOnly">The tool changes customizations and may only run against Dev profiles.</param>
    protected WriteTool(string name, Toolset toolset, bool devOnly)
    {
        Descriptor = ToolDescriptor.Load(name, toolset, isWrite: true) with { DevOnly = devOnly };
    }

    public ToolDescriptor Descriptor { get; }

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(context);
        var write = EnsureWritable(context);
        if (Descriptor.DevOnly && !ToolEnablement.IsDev(context.Capabilities))
        {
            throw new D365Exception(McpErrorKeys.CustomizingDevOnly, new TranslationArgument("type", context.Capabilities.EnvironmentType.ToString()));
        }

        var scope = new ConfirmationScope(Descriptor.Name, arguments.Fingerprint(TokenArgument), write.Session.Id);
        if (arguments.OptionalString(TokenArgument) is { } token)
        {
            write.Session.Tokens.Redeem(token, scope);
            write.Audit.Confirmation = ByToken;
            return await RunAsync(Planned(await PlanAsync(arguments, context, cancellationToken), write), write, cancellationToken);
        }

        var plan = Planned(await PlanAsync(arguments, context, cancellationToken), write);
        if (plan is { NameSource: { } table, Id: { } id })
        {
            plan = plan with { Name = await NameAsync(context, table, id, cancellationToken) };
        }

        return await ConfirmAsync(plan, scope, context, write, cancellationToken);
    }

    /// <summary>Checks the arguments and plans the write. Nothing is written here.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="context">The call context.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The plan.</returns>
    protected abstract Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the primary name of a record with one minimal retrieve (only that column, or no column when it is
    /// denied); this also proves that the record exists.
    /// </summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table.</param>
    /// <param name="id">The record id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The name, or null.</returns>
    private static async Task<string?> NameAsync(ToolContext context, TableInfo table, Guid id, CancellationToken cancellationToken)
    {
        var column = table.PrimaryName is { } name && !context.Settings.Access.IsColumnDenied(table.Name, name) ? name : null;
        var entity = await context.Reader.RetrieveAsync(table.Name, id, column is null ? new ColumnSet(false) : new ColumnSet(column), cancellationToken);
        return column is null ? null : entity.GetAttributeValue<string>(column);
    }

    private static WriteAccess EnsureWritable(ToolContext context) =>
        context.Write is { } write && ToolEnablement.MayWrite(context.Settings, context.Capabilities)
            ? write
            : throw new D365Exception(McpErrorKeys.WriteNotAllowed);

    private static WritePlan Planned(WritePlan plan, WriteAccess write)
    {
        write.Audit.Operation = plan.Operation;
        write.Audit.Table = plan.Table;
        write.Audit.Id = plan.Id;
        write.Audit.Columns = plan.Columns;
        return plan;
    }

    private static async Task<ToolResult> ConfirmAsync(
        WritePlan plan,
        ConfirmationScope scope,
        ToolContext context,
        WriteAccess write,
        CancellationToken cancellationToken)
    {
        var preview = Preview(plan, context, write.Session);
        var answer = await write.Confirmation.AskAsync(Message(plan, context, write.Session, preview), cancellationToken);
        if (answer == ConfirmationAnswer.Accepted)
        {
            write.Audit.Confirmation = ByElicitation;
            return await RunAsync(plan, write, cancellationToken);
        }

        if (answer == ConfirmationAnswer.Declined)
        {
            write.Audit.Stage = WriteAudit.Declined;
            throw new D365Exception(McpErrorKeys.WriteDeclined);
        }

        write.Audit.Stage = WriteAudit.Preview;
        var issued = write.Session.Tokens.Issue(scope);
        var payload = new JsonObject
        {
            ["status"] = "confirmationRequired",
            ["preview"] = preview,
            [TokenArgument] = issued.Token,
            ["expiresAt"] = issued.ExpiresAt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        };
        return new ToolResult(payload, plan.Table);
    }

    private static async Task<ToolResult> RunAsync(WritePlan plan, WriteAccess write, CancellationToken cancellationToken)
    {
        write.Session.RateLimiter.Acquire();
        write.Audit.Stage = WriteAudit.Execute;
        var id = await plan.Execute(write.Writer, cancellationToken);
        var payload = new JsonObject { ["status"] = "executed", ["operation"] = plan.Operation };
        Add(payload, plan.Table, plan.Details);
        if (id != Guid.Empty)
        {
            write.Audit.Id = id;
            payload["id"] = id.ToString();
        }

        foreach (var (key, value) in plan.Outcome ?? [])
        {
            payload[key] = value?.DeepClone();
        }

        return new ToolResult(payload, plan.Table);
    }

    private static JsonObject Preview(WritePlan plan, ToolContext context, WriteSession session)
    {
        var preview = new JsonObject { ["operation"] = plan.Operation };
        Add(preview, plan.Table, plan.Details);
        if (plan.Id is { } id)
        {
            preview["id"] = id.ToString();
        }

        if (plan.Name is { } name)
        {
            preview["name"] = name;
        }

        foreach (var (key, value) in plan.Details)
        {
            preview[key] = value?.DeepClone();
        }

        preview["environment"] = session.Environment;
        preview["environmentType"] = context.Capabilities.EnvironmentType.ToString().ToLowerInvariant();
        preview["profile"] = context.ProfileName;
        return preview;
    }

    // The target is the table, or the global choice of a choice-only customization.
    private static void Add(JsonObject payload, string? table, JsonObject details)
    {
        if (table is not null)
        {
            payload["table"] = table;
        }
        else
        {
            payload[ChoiceTargetField] = details[ChoiceTargetField]?.DeepClone();
        }
    }

    private static string Message(WritePlan plan, ToolContext context, WriteSession session, JsonObject preview) =>
        EnglishMessages.Default.Text(
            McpTextKeys.ConfirmWrite,
            new TranslationArgument("operation", plan.Operation),
            new TranslationArgument("table", plan.Table ?? (string?)plan.Details[ChoiceTargetField]),
            new TranslationArgument("environment", session.Environment),
            new TranslationArgument("profile", context.ProfileName),
            new TranslationArgument("preview", McpJson.Text(preview)));
}
