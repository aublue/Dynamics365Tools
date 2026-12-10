// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Dataverse;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using Assembly = D365Tools.Alm.Dataverse.SystemTables.PluginAssembly;
using Image = D365Tools.Alm.Dataverse.SystemTables.StepImage;
using Step = D365Tools.Alm.Dataverse.SystemTables.Step;
using Type = D365Tools.Alm.Dataverse.SystemTables.PluginType;

namespace D365Tools.Alm.Push;

/// <summary>Executes a registration plan in one transaction, with the deterministic ids of the manifest.</summary>
internal static class RegistrationWriter
{
    private const int DatabaseSource = 0;
    private const int Sandbox = 2;
    private const int ServerDeployment = 0;

    /// <summary>Executes the plan.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="desired">The desired registration.</param>
    /// <param name="content">The built assembly.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the transaction is done.</returns>
    /// <exception cref="D365Exception">A message or message filter does not exist (<see cref="AlmErrorKeys.MessageUnknown"/>).</exception>
    public static async Task ApplyAsync(IOrganizationServiceAsync2 service, IReadOnlyList<PlanItem> plan, RegistrationState desired, byte[] content, CancellationToken cancellationToken)
    {
        var stepIds = plan.Where(item => item is { Kind: "step", Action: not PlanAction.Delete }).Select(item => item.Id).ToHashSet();
        var steps = desired.Steps.Where(step => stepIds.Contains(step.Id)).ToList();
        var messages = await MessageResolver.ResolveAsync(service, steps, cancellationToken);
        var rows = new Rows(desired);
        var requests = new OrganizationRequestCollection();
        requests.AddRange(plan.Select(item => ToRequest(item, rows, content, messages)));
        await service.ExecuteAsync(new ExecuteTransactionRequest { Requests = requests, ReturnResponses = false }, cancellationToken);
    }

    private static OrganizationRequest ToRequest(PlanItem item, Rows rows, byte[] content, MessageResolver messages) =>
        item.Action switch
        {
            PlanAction.Delete => new DeleteRequest { Target = new EntityReference(item.Kind == "step" ? Step.Table : Image.Table, item.Id) },
            PlanAction.Create => new CreateRequest { Target = ToEntity(item, rows, content, messages) },
            _ => new UpdateRequest { Target = ToEntity(item, rows, content, messages) },
        };

    private static Entity ToEntity(PlanItem item, Rows rows, byte[] content, MessageResolver messages) =>
        item.Kind switch
        {
            "assembly" => AssemblyEntity(rows.Assembly, content),
            "type" => TypeEntity(rows.Assembly.Id, rows.Types[item.Id]),
            "step" => StepEntity(rows.Steps[item.Id], messages),
            _ => ImageEntity(rows.Images[item.Id]),
        };

    private static Entity AssemblyEntity(AssemblyRow assembly, byte[] content) =>
        new(Assembly.Table, assembly.Id)
        {
            [Assembly.Name] = assembly.Name,
            [Assembly.Content] = Convert.ToBase64String(content),
            [Assembly.SourceType] = new OptionSetValue(DatabaseSource),
            [Assembly.IsolationMode] = new OptionSetValue(Sandbox),
        };

    private static Entity TypeEntity(Guid assemblyId, TypeRow type) =>
        new(Type.Table, type.Id)
        {
            [Type.Assembly] = new EntityReference(Assembly.Table, assemblyId),
            [Type.TypeName] = type.TypeName,
            [Type.Name] = type.TypeName,
            [Type.FriendlyName] = type.TypeName,
        };

    private static Entity StepEntity(StepRow step, MessageResolver messages) =>
        new(Step.Table, step.Id)
        {
            [Step.Name] = step.Name,
            [Step.Description] = step.Description,
            [Step.EventHandler] = new EntityReference(Type.Table, step.TypeId),
            [Step.Message] = new EntityReference(SystemTables.Message.Table, messages.MessageId(step)),
            [Step.Filter] = messages.FilterId(step) is { } filter ? new EntityReference(SystemTables.MessageFilter.Table, filter) : null,
            [Step.Stage] = new OptionSetValue(step.Stage),
            [Step.Mode] = new OptionSetValue(step.Mode),
            [Step.Rank] = step.Rank,
            [Step.FilteringAttributes] = step.FilteringAttributes,
            [Step.AsyncAutoDelete] = step.AsyncAutoDelete,
            [Step.SupportedDeployment] = new OptionSetValue(ServerDeployment),
        };

    private static Entity ImageEntity(ImageRow image) =>
        new(Image.Table, image.Id)
        {
            [Image.Step] = new EntityReference(Step.Table, image.StepId),
            [Image.Name] = image.Name,
            [Image.EntityAlias] = image.Alias,
            [Image.ImageType] = new OptionSetValue(image.Type),
            [Image.MessagePropertyName] = image.MessageProperty,
            [Image.Attributes] = image.Attributes,
        };
}

/// <summary>The desired rows by id.</summary>
internal sealed class Rows
{
    public Rows(RegistrationState desired)
    {
        Assembly = desired.Assembly!;
        Types = desired.Types.ToDictionary(type => type.Id);
        Steps = desired.Steps.ToDictionary(step => step.Id);
        Images = desired.Images.ToDictionary(image => image.Id);
    }

    public AssemblyRow Assembly { get; }

    public Dictionary<Guid, TypeRow> Types { get; }

    public Dictionary<Guid, StepRow> Steps { get; }

    public Dictionary<Guid, ImageRow> Images { get; }
}

/// <summary>Looks up the message and message filter ids of steps in two queries.</summary>
internal sealed class MessageResolver
{
    private readonly Dictionary<string, Guid> _messages;
    private readonly Dictionary<(Guid Message, string Table), Guid> _filters;

    private MessageResolver(Dictionary<string, Guid> messages, Dictionary<(Guid, string), Guid> filters)
    {
        _messages = messages;
        _filters = filters;
    }

    /// <summary>Resolves the messages and filters of the steps.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="steps">The steps to write.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The resolver.</returns>
    /// <exception cref="D365Exception">A message or filter does not exist.</exception>
    public static async Task<MessageResolver> ResolveAsync(IOrganizationServiceAsync2 service, IReadOnlyList<StepRow> steps, CancellationToken cancellationToken)
    {
        var names = steps.Select(step => step.Message).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var messages = names.Length == 0 ? [] : await QueryAsync(service, MessageQuery(names), cancellationToken);
        var messageIds = messages.ToDictionary(row => row.GetAttributeValue<string>(SystemTables.Message.Name), row => row.Id, StringComparer.OrdinalIgnoreCase);
        var tables = steps.Where(step => step.Table is not null).Select(step => step.Table!).Distinct(StringComparer.Ordinal).ToArray();
        var filters = tables.Length == 0 || messageIds.Count == 0 ? [] : await QueryAsync(service, FilterQuery(messageIds.Values, tables), cancellationToken);
        var resolver = new MessageResolver(
            messageIds,
            filters.ToDictionary(row => (row.GetAttributeValue<EntityReference>(SystemTables.MessageFilter.Message).Id, row.GetAttributeValue<string>(SystemTables.MessageFilter.PrimaryTable)), row => row.Id));
        return resolver;
    }

    /// <summary>The message id of a step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The id.</returns>
    public Guid MessageId(StepRow step) => _messages.TryGetValue(step.Message, out var id) ? id : throw Unknown(step);

    /// <summary>The filter id of a step; <see langword="null"/> for a step without table.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The id.</returns>
    public Guid? FilterId(StepRow step) =>
        step.Table is not { } table ? null
            : _filters.TryGetValue((MessageId(step), table), out var id) ? id
            : throw Unknown(step);

    private static D365Exception Unknown(StepRow step) =>
        new(AlmErrorKeys.MessageUnknown, new TranslationArgument("message", step.Message), new TranslationArgument("table", step.Table ?? "none"));

    private static async Task<IReadOnlyList<Entity>> QueryAsync(IOrganizationServiceAsync2 service, QueryExpression query, CancellationToken cancellationToken) =>
        (await service.RetrieveMultipleAsync(query, cancellationToken)).Entities;

    private static QueryExpression MessageQuery(string[] names)
    {
        var query = new QueryExpression(SystemTables.Message.Table) { ColumnSet = new ColumnSet(SystemTables.Message.Name) };
        query.Criteria.AddCondition(SystemTables.Message.Name, ConditionOperator.In, names.Cast<object>().ToArray());
        return query;
    }

    private static QueryExpression FilterQuery(IEnumerable<Guid> messageIds, string[] tables)
    {
        var query = new QueryExpression(SystemTables.MessageFilter.Table) { ColumnSet = new ColumnSet(SystemTables.MessageFilter.Message, SystemTables.MessageFilter.PrimaryTable) };
        query.Criteria.AddCondition(SystemTables.MessageFilter.Message, ConditionOperator.In, messageIds.Cast<object>().ToArray());
        query.Criteria.AddCondition(SystemTables.MessageFilter.PrimaryTable, ConditionOperator.In, tables.Cast<object>().ToArray());
        return query;
    }
}
