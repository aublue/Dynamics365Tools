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
using Microsoft.Xrm.Sdk.Query;
using Image = D365Tools.Alm.Dataverse.SystemTables.StepImage;
using Step = D365Tools.Alm.Dataverse.SystemTables.Step;

namespace D365Tools.Alm.Push;

/// <summary>Reads the registration of one assembly from the environment in at most four queries.</summary>
internal static class RegistrationReader
{
    private const string MessageAlias = "message";
    private const string FilterAlias = "filter";

    /// <summary>Reads the registration of the assembly with the desired name.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="desired">The desired assembly.</param>
    /// <param name="withContent">Whether to read and hash the assembly content.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The actual state; empty when the assembly is not registered.</returns>
    /// <exception cref="D365Exception">The assembly is registered with another id (<see cref="AlmErrorKeys.IdConflict"/>).</exception>
    public static async Task<RegistrationState> ReadAsync(IOrganizationServiceAsync2 service, AssemblyRow desired, bool withContent, CancellationToken cancellationToken)
    {
        var assembly = await ReadAssemblyAsync(service, desired, withContent, cancellationToken);
        if (assembly is null)
        {
            return new RegistrationState(null, [], [], []);
        }

        var types = await ReadAsync(service, TypeQuery(assembly.Id), ToType, cancellationToken);
        var typeIds = types.Select(type => type.Id).ToHashSet();
        var allSteps = types.Count == 0 ? [] : await ReadAsync(service, StepQuery(typeIds), ToStep, cancellationToken);

        // Deletions are planned from this list: never trust the query alone, steps of other assemblies must not appear.
        var steps = allSteps.Where(step => typeIds.Contains(step.TypeId)).ToList();
        var stepIds = steps.Select(step => step.Id).ToHashSet();
        var allImages = steps.Count == 0 ? [] : await ReadAsync(service, ImageQuery(stepIds), ToImage, cancellationToken);
        var images = allImages.Where(image => stepIds.Contains(image.StepId)).ToList();
        return new RegistrationState(assembly, types, steps, images);
    }

    private static async Task<AssemblyRow?> ReadAssemblyAsync(IOrganizationServiceAsync2 service, AssemblyRow desired, bool withContent, CancellationToken cancellationToken)
    {
        var columns = new ColumnSet(SystemTables.PluginAssembly.Name, SystemTables.PluginAssembly.Version, SystemTables.PluginAssembly.Culture, SystemTables.PluginAssembly.PublicKeyToken);
        if (withContent)
        {
            columns.AddColumn(SystemTables.PluginAssembly.Content);
        }

        var query = new QueryExpression(SystemTables.PluginAssembly.Table) { ColumnSet = columns, TopCount = 1 };
        query.Criteria.AddCondition(SystemTables.PluginAssembly.Name, ConditionOperator.Equal, desired.Name);
        var row = (await service.RetrieveMultipleAsync(query, cancellationToken)).Entities.FirstOrDefault();
        if (row is not null && row.Id != desired.Id)
        {
            throw new D365Exception(AlmErrorKeys.IdConflict, new TranslationArgument("name", desired.Name), new TranslationArgument("id", row.Id));
        }

        return row is null ? null : ToAssembly(row);
    }

    private static async Task<List<T>> ReadAsync<T>(IOrganizationServiceAsync2 service, QueryExpression query, Func<Entity, T> map, CancellationToken cancellationToken) =>
        (await service.RetrieveMultipleAsync(query, cancellationToken)).Entities.Select(map).ToList();

    private static QueryExpression TypeQuery(Guid assemblyId)
    {
        var query = new QueryExpression(SystemTables.PluginType.Table) { ColumnSet = new ColumnSet(SystemTables.PluginType.TypeName) };
        query.Criteria.AddCondition(SystemTables.PluginType.Assembly, ConditionOperator.Equal, assemblyId);
        return query;
    }

    private static QueryExpression StepQuery(IEnumerable<Guid> typeIds)
    {
        var query = new QueryExpression(Step.Table)
        {
            ColumnSet = new ColumnSet(Step.Name, Step.Description, Step.Stage, Step.Mode, Step.Rank, Step.FilteringAttributes, Step.AsyncAutoDelete, Step.PluginType),
        };
        query.Criteria.AddCondition(Step.PluginType, ConditionOperator.In, typeIds.Cast<object>().ToArray());
        var message = query.AddLink(SystemTables.Message.Table, Step.Message, SystemTables.Message.Id);
        message.EntityAlias = MessageAlias;
        message.Columns = new ColumnSet(SystemTables.Message.Name);
        var filter = query.AddLink(SystemTables.MessageFilter.Table, Step.Filter, SystemTables.MessageFilter.Id, JoinOperator.LeftOuter);
        filter.EntityAlias = FilterAlias;
        filter.Columns = new ColumnSet(SystemTables.MessageFilter.PrimaryTable);
        return query;
    }

    private static QueryExpression ImageQuery(IEnumerable<Guid> stepIds)
    {
        var query = new QueryExpression(Image.Table)
        {
            ColumnSet = new ColumnSet(Image.Name, Image.EntityAlias, Image.ImageType, Image.MessagePropertyName, Image.Attributes, Image.Step),
        };
        query.Criteria.AddCondition(Image.Step, ConditionOperator.In, stepIds.Cast<object>().ToArray());
        return query;
    }

    private static AssemblyRow ToAssembly(Entity row) =>
        new(
            row.Id,
            row.GetAttributeValue<string>(SystemTables.PluginAssembly.Name),
            row.GetAttributeValue<string>(SystemTables.PluginAssembly.Version),
            row.GetAttributeValue<string>(SystemTables.PluginAssembly.Culture),
            Blank(row.GetAttributeValue<string>(SystemTables.PluginAssembly.PublicKeyToken)),
            row.GetAttributeValue<string>(SystemTables.PluginAssembly.Content) is { } content ? RegistrationState.Hash(Convert.FromBase64String(content)) : null);

    private static TypeRow ToType(Entity row) => new(row.Id, row.GetAttributeValue<string>(SystemTables.PluginType.TypeName));

    private static StepRow ToStep(Entity row) =>
        new(
            row.Id,
            row.GetAttributeValue<EntityReference>(Step.PluginType).Id,
            row.GetAttributeValue<string>(Step.Name),
            Blank(row.GetAttributeValue<string>(Step.Description)),
            (string)row.GetAttributeValue<AliasedValue>(MessageAlias + "." + SystemTables.Message.Name).Value,
            TableName(row.GetAttributeValue<AliasedValue>(FilterAlias + "." + SystemTables.MessageFilter.PrimaryTable)?.Value as string),
            row.GetAttributeValue<OptionSetValue>(Step.Stage).Value,
            row.GetAttributeValue<OptionSetValue>(Step.Mode).Value,
            row.GetAttributeValue<int>(Step.Rank),
            Blank(row.GetAttributeValue<string>(Step.FilteringAttributes)),
            row.GetAttributeValue<bool>(Step.AsyncAutoDelete));

    private static ImageRow ToImage(Entity row) =>
        new(
            row.Id,
            row.GetAttributeValue<EntityReference>(Image.Step).Id,
            row.GetAttributeValue<string>(Image.Name),
            row.GetAttributeValue<string>(Image.EntityAlias),
            row.GetAttributeValue<OptionSetValue>(Image.ImageType).Value,
            row.GetAttributeValue<string>(Image.MessagePropertyName),
            Blank(row.GetAttributeValue<string>(Image.Attributes)));

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? TableName(string? value) => value == "none" ? null : Blank(value);
}
