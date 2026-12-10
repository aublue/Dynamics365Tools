// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Alm.Dataverse;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using Value = D365Tools.Alm.Dataverse.SystemTables.VariableValue;

namespace D365Tools.Alm.Locking;

/// <summary>
/// Stores the deployment lock as the value row of an environment variable in Dataverse. The definition is created
/// once per environment; the value row exists only while the lock is held. The row id is derived from the definition
/// id, so two callers that create it at the same time collide on the id and only one wins. Replace and delete use the
/// row version (optimistic concurrency).
/// </summary>
public sealed class EnvironmentVariableLockStore : ILockStore
{
    private const char VersionSeparator = '|';

    private readonly IOrganizationServiceAsync2 _service;
    private readonly string _schemaName;
    private Guid? _definitionId;

    /// <summary>Creates the store.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="schemaName">The schema name of the environment variable definition.</param>
    public EnvironmentVariableLockStore(IOrganizationServiceAsync2 service, string schemaName)
    {
        _service = service;
        _schemaName = schemaName;
    }

    /// <inheritdoc/>
    public async Task<StoredLock?> ReadAsync(CancellationToken cancellationToken)
    {
        var definition = await DefinitionIdAsync(cancellationToken);
        var query = new QueryExpression(Value.Table) { ColumnSet = new ColumnSet(Value.Value), TopCount = 1 };
        query.Criteria.AddCondition(Value.Definition, ConditionOperator.Equal, definition);
        var row = (await _service.RetrieveMultipleAsync(query, cancellationToken)).Entities.FirstOrDefault();
        return row is null
            ? null
            : new StoredLock(LockState.Parse(row.GetAttributeValue<string>(Value.Value)), row.Id.ToString() + VersionSeparator + row.RowVersion);
    }

    /// <inheritdoc/>
    public async Task<bool> TryCreateAsync(LockState state, CancellationToken cancellationToken)
    {
        var definition = await DefinitionIdAsync(cancellationToken);
        var row = new Entity(Value.Table, DeterministicId.Create("lock:" + definition))
        {
            [Value.Definition] = new EntityReference(SystemTables.VariableDefinition.Table, definition),
            [Value.SchemaName] = _schemaName,
            [Value.Value] = state.Serialize(),
        };
        return await TryAsync(new CreateRequest { Target = row }, cancellationToken, OrganizationFaults.DuplicateRecord);
    }

    /// <inheritdoc/>
    public Task<bool> TryReplaceAsync(LockState state, string version, CancellationToken cancellationToken)
    {
        var (id, rowVersion) = Split(version);
        var row = new Entity(Value.Table, id) { RowVersion = rowVersion, [Value.Value] = state.Serialize() };
        return TryAsync(
            new UpdateRequest { Target = row, ConcurrencyBehavior = ConcurrencyBehavior.IfRowVersionMatches },
            cancellationToken,
            OrganizationFaults.ConcurrencyVersionMismatch,
            OrganizationFaults.ObjectDoesNotExist);
    }

    /// <inheritdoc/>
    public Task<bool> TryDeleteAsync(string version, CancellationToken cancellationToken)
    {
        var (id, rowVersion) = Split(version);
        return TryAsync(
            new DeleteRequest
            {
                Target = new EntityReference(Value.Table, id) { RowVersion = rowVersion },
                ConcurrencyBehavior = ConcurrencyBehavior.IfRowVersionMatches,
            },
            cancellationToken,
            OrganizationFaults.ConcurrencyVersionMismatch,
            OrganizationFaults.ObjectDoesNotExist);
    }

    private async Task<bool> TryAsync(OrganizationRequest request, CancellationToken cancellationToken, params int[] lostRace)
    {
        try
        {
            await _service.ExecuteAsync(request, cancellationToken);
            return true;
        }
        catch (Exception exception) when (OrganizationFaults.Is(exception, lostRace))
        {
            return false;
        }
    }

    private async Task<Guid> DefinitionIdAsync(CancellationToken cancellationToken)
    {
        if (_definitionId is { } known)
        {
            return known;
        }

        var query = new QueryExpression(SystemTables.VariableDefinition.Table) { ColumnSet = new ColumnSet(SystemTables.VariableDefinition.Id), TopCount = 1 };
        query.Criteria.AddCondition(SystemTables.VariableDefinition.SchemaName, ConditionOperator.Equal, _schemaName);
        var row = (await _service.RetrieveMultipleAsync(query, cancellationToken)).Entities.FirstOrDefault()
            ?? throw new D365Exception(AlmErrorKeys.LockVariableMissing, new TranslationArgument("name", _schemaName));
        _definitionId = row.Id;
        return row.Id;
    }

    private static (Guid Id, string RowVersion) Split(string version)
    {
        var separator = version.IndexOf(VersionSeparator, StringComparison.Ordinal);
        return (Guid.Parse(version[..separator]), version[(separator + 1)..]);
    }
}

/// <summary>Creates the lock store of a session.</summary>
public interface ILockStoreFactory
{
    /// <summary>Creates the store.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="variableName">The schema name of the environment variable.</param>
    /// <returns>The store.</returns>
    ILockStore Create(IOrganizationServiceAsync2 service, string variableName);
}

/// <summary>Creates <see cref="EnvironmentVariableLockStore"/> instances.</summary>
public sealed class EnvironmentVariableLockStoreFactory : ILockStoreFactory
{
    /// <inheritdoc/>
    public ILockStore Create(IOrganizationServiceAsync2 service, string variableName) => new EnvironmentVariableLockStore(service, variableName);
}
