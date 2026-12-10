// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.ConfigData.Environment;
using D365Tools.ConfigData.Files;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.ConfigData.Import;

/// <summary>The planned changes and requests of an import.</summary>
internal sealed class ImportPlan
{
    /// <summary>Gets the changes in request order.</summary>
    public List<DataChange> Changes { get; } = [];

    /// <summary>Gets the records in the filter scope that only the environment has.</summary>
    public List<DataChange> Extras { get; } = [];

    /// <summary>Gets the creates and updates without deferred lookups.</summary>
    public List<OrganizationRequest> FirstPass { get; } = [];

    /// <summary>Gets the updates of deferred lookups and of the state of new inactive records.</summary>
    public List<OrganizationRequest> SecondPass { get; } = [];

    /// <summary>Gets the associations and disassociations.</summary>
    public List<OrganizationRequest> Associations { get; } = [];

    /// <summary>Gets the deactivations and deletions of the deletion list.</summary>
    public List<OrganizationRequest> Deletions { get; } = [];

    /// <summary>Gets all requests in order.</summary>
    public List<OrganizationRequest> Requests => [.. FirstPass, .. SecondPass, .. Associations, .. Deletions];
}

/// <summary>
/// Compares the data file with the environment. A record matches the environment record with its id, else the one
/// with its <c>updateCompare</c> values, else it is created with its id. Lookups and associations follow the matches;
/// targets outside the data keep their id.
/// </summary>
internal sealed class ImportPlanner
{
    private readonly ResolvedSchema _schema;
    private readonly IReadOnlyDictionary<string, TableRecords> _data;
    private readonly EnvironmentData _environment;
    private readonly Dictionary<(string Table, Guid Id), Guid> _ids = [];
    private readonly HashSet<(string Table, Guid Id)> _claimed = [];
    private readonly HashSet<(string Table, Guid Id)> _created = [];
    private readonly ImportPlan _plan = new();

    private ImportPlanner(ResolvedSchema schema, IReadOnlyDictionary<string, TableRecords> data, EnvironmentData environment)
    {
        _schema = schema;
        _data = data;
        _environment = environment;
    }

    /// <summary>Plans the import.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="data">The records of the data file.</param>
    /// <param name="deletions">The deletion list.</param>
    /// <param name="environment">The environment.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="D365Exception">Keys are ambiguous, a lookup cannot be resolved or the deletion list conflicts with the data.</exception>
    public static ImportPlan Plan(ResolvedSchema schema, IReadOnlyDictionary<string, TableRecords> data, IReadOnlyList<Deletion> deletions, EnvironmentData environment)
    {
        var planner = new ImportPlanner(schema, data, environment);
        var tables = schema.Tables;
        tables.ToList().ForEach(planner.Match);
        planner.Check(deletions);
        tables.ToList().ForEach(planner.PlanRecords);
        tables.ToList().ForEach(planner.PlanAssociations);
        var deleted = deletions.Select(deletion => (deletion.Table.Name, deletion.Id)).ToHashSet();
        tables.ToList().ForEach(table => planner.PlanExtras(table, deleted));
        planner.PlanDeletions(deletions);
        return planner._plan;
    }

    private static string Pair((Guid From, Guid To) pair) => $"{pair.From} -> {pair.To}";

    private static HashSet<string> Split(SchemaTable table, List<SchemaColumn> columns, bool inactive) =>
        columns.Where(column => table.Deferred.Contains(column.Name) || (inactive && column.IsState)).Select(column => column.Name).ToHashSet(StringComparer.Ordinal);

    private static OrganizationRequest Relate(OrganizationRequest request, SchemaTable table, SchemaRelationship relationship, (Guid From, Guid To) pair)
    {
        request["Target"] = new EntityReference(table.Name, pair.From);
        request["Relationship"] = new Relationship(relationship.Name);
        request["RelatedEntities"] = new EntityReferenceCollection { new EntityReference(relationship.OtherTable, pair.To) };
        return request;
    }

    private void Claim(SchemaTable table, Guid record, Guid id)
    {
        _ids[(table.Name, record)] = id;
        _claimed.Add((table.Name, id));
    }

    private void Match(SchemaTable table)
    {
        var records = _data[table.Name].Records.Values.ToList();
        var rows = _environment.Rows[table.Name];
        records.Where(record => rows.ContainsKey(record.Id)).ToList().ForEach(record => Claim(table, record.Id, record.Id));
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            var key = table.Key.Count == 0 ? null : EnvironmentData.KeyText(table, column => Desired(table, column, record));
            if (key is not null && !keys.Add(key))
            {
                throw new D365Exception(ConfigDataErrorKeys.DuplicateKey, new TranslationArgument("table", table.Name), new TranslationArgument("key", key));
            }

            if (!_ids.ContainsKey((table.Name, record.Id)))
            {
                MatchByKey(table, record.Id, key);
            }
        }
    }

    private void MatchByKey(SchemaTable table, Guid record, string? key)
    {
        if (key is not null && _environment.Keys[table.Name].TryGetValue(key, out var found) && !_claimed.Contains((table.Name, found)))
        {
            Claim(table, record, found);
            return;
        }

        _ids[(table.Name, record)] = record;
        _created.Add((table.Name, record));
    }

    private Guid Resolve(SchemaTable table, string column, Guid record, string target, Guid id)
    {
        if (_ids.TryGetValue((target, id), out var mapped))
        {
            return mapped;
        }

        return !_data.ContainsKey(target) || _environment.Rows[target].ContainsKey(id)
            ? id
            : throw new D365Exception(
                ConfigDataErrorKeys.UnresolvedLookup,
                new TranslationArgument("table", table.Name),
                new TranslationArgument("column", column),
                new TranslationArgument("row", record.ToString()));
    }

    private string? Desired(SchemaTable table, SchemaColumn column, DataRecord record) =>
        record.Fields.TryGetValue(column.Name, out var value)
            ? column.IsLookup ? value.LookupEntity + ":" + Resolve(table, column.Name, record.Id, value.LookupEntity!, Guid.Parse(value.Value)) : ValueCodec.Normal(column, value)
            : null;

    private object? Value(SchemaTable table, SchemaColumn column, DataRecord record)
    {
        if (!record.Fields.TryGetValue(column.Name, out var value))
        {
            return null;
        }

        ValueCodec.TryDecode(column, value.Value, out var decoded);
        return column.IsLookup
            ? new EntityReference(value.LookupEntity, Resolve(table, column.Name, record.Id, value.LookupEntity!, (Guid)decoded!)) { Name = value.LookupName }
            : decoded;
    }

    private void Check(IReadOnlyList<Deletion> deletions)
    {
        var conflict = deletions.FirstOrDefault(deletion => _data[deletion.Table.Name].Records.ContainsKey(deletion.Id) || _claimed.Contains((deletion.Table.Name, deletion.Id)));
        if (conflict is not null)
        {
            throw new D365Exception(ConfigDataErrorKeys.DeletionConflict, new TranslationArgument("table", conflict.Table.Name), new TranslationArgument("row", conflict.Id.ToString()));
        }
    }

    private void PlanRecords(SchemaTable table)
    {
        foreach (var record in _data[table.Name].Records.Values)
        {
            var id = _ids[(table.Name, record.Id)];
            if (_created.Contains((table.Name, record.Id)))
            {
                PlanCreate(table, id, record);
            }
            else
            {
                PlanUpdate(table, id, record, _environment.Rows[table.Name][id]);
            }
        }
    }

    private void PlanCreate(SchemaTable table, Guid id, DataRecord record)
    {
        var columns = table.Columns.Where(column => record.Fields.ContainsKey(column.Name)).ToList();
        var inactive = table.State is { } state && record.Fields.TryGetValue(state.Name, out var value) && ValueCodec.Normal(state, value) != "0";
        var (first, second) = Entities(table, id, record, columns, Split(table, columns, inactive));
        _plan.FirstPass.Add(new CreateRequest { Target = first });
        AddSecondPass(second);
        _plan.Changes.Add(new DataChange(DataChangeKind.Create, table.Name, record.Id.ToString(), []));
    }

    private void PlanUpdate(SchemaTable table, Guid id, DataRecord record, Entity row)
    {
        var columns = table.Columns.Where(column => Desired(table, column, record) != EnvironmentData.Current(row, column)).ToList();
        if (columns.Count == 0)
        {
            return;
        }

        var (first, second) = Entities(table, id, record, columns, Split(table, columns, inactive: false));
        if (first.Attributes.Count > 0)
        {
            _plan.FirstPass.Add(new UpdateRequest { Target = first });
        }

        AddSecondPass(second);
        _plan.Changes.Add(new DataChange(DataChangeKind.Update, table.Name, record.Id.ToString(), columns.Select(column => column.Name).ToList()));
    }

    private (Entity First, Entity Second) Entities(SchemaTable table, Guid id, DataRecord record, List<SchemaColumn> columns, HashSet<string> later)
    {
        var first = new Entity(table.Name, id);
        var second = new Entity(table.Name, id);
        foreach (var column in columns)
        {
            var target = later.Contains(column.Name) ? second : first;
            target[column.Name] = Value(table, column, record);
        }

        return (first, second);
    }

    private void AddSecondPass(Entity second)
    {
        if (second.Attributes.Count > 0)
        {
            _plan.SecondPass.Add(new UpdateRequest { Target = second });
        }
    }

    private void PlanAssociations(SchemaTable table)
    {
        var records = _data[table.Name];
        var sources = records.Records.Keys.Select(id => _ids[(table.Name, id)]).ToHashSet();
        foreach (var relationship in table.ManyToMany)
        {
            var desired = records.Associations[relationship.Name]
                .SelectMany(pair => pair.Value.Select(target => (
                    From: Resolve(table, relationship.Name, pair.Key, table.Name, pair.Key),
                    To: Resolve(table, relationship.Name, pair.Key, relationship.OtherTable, target))))
                .ToHashSet();
            var current = _environment.Pairs[relationship.Name].Where(pair => sources.Contains(pair.From)).ToHashSet();
            foreach (var pair in desired.Except(current).OrderBy(Pair, StringComparer.Ordinal))
            {
                _plan.Associations.Add(Relate(new AssociateRequest(), table, relationship, pair));
                _plan.Changes.Add(new DataChange(DataChangeKind.Associate, relationship.Name, Pair(pair), []));
            }

            foreach (var pair in current.Except(desired).OrderBy(Pair, StringComparer.Ordinal))
            {
                _plan.Associations.Add(Relate(new DisassociateRequest(), table, relationship, pair));
                _plan.Changes.Add(new DataChange(DataChangeKind.Disassociate, relationship.Name, Pair(pair), []));
            }
        }
    }

    private void PlanExtras(SchemaTable table, HashSet<(string Name, Guid Id)> deleted)
    {
        var extras = _environment.Scope[table.Name].Where(id => !_claimed.Contains((table.Name, id)) && !deleted.Contains((table.Name, id)));
        foreach (var id in extras.Order(GuidOrder.Instance))
        {
            _plan.Extras.Add(new DataChange(DataChangeKind.Extra, table.Name, id.ToString(), []));
        }
    }

    private void PlanDeletions(IReadOnlyList<Deletion> deletions)
    {
        var position = _schema.Tables.Select((table, index) => (table.Name, index)).ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
        var ordered = deletions
            .OrderBy(deletion => deletion.Action)
            .ThenBy(deletion => deletion.Action == DeletionAction.Delete ? -position[deletion.Table.Name] : position[deletion.Table.Name])
            .ThenBy(deletion => deletion.Id, GuidOrder.Instance);
        foreach (var deletion in ordered)
        {
            if (_environment.Rows[deletion.Table.Name].TryGetValue(deletion.Id, out var row))
            {
                PlanDeletion(deletion, row);
            }
        }
    }

    private void PlanDeletion(Deletion deletion, Entity row)
    {
        var table = deletion.Table;
        if (deletion.Action == DeletionAction.Delete)
        {
            _plan.Deletions.Add(new DeleteRequest { Target = row.ToEntityReference() });
            _plan.Changes.Add(new DataChange(DataChangeKind.Delete, table.Name, deletion.Id.ToString(), []));
        }
        else if (row.GetAttributeValue<OptionSetValue>(table.State!.Name) is not { Value: not 0 })
        {
            _plan.Deletions.Add(new UpdateRequest { Target = new Entity(table.Name, deletion.Id) { [table.State.Name] = new OptionSetValue(1) } });
            _plan.Changes.Add(new DataChange(DataChangeKind.Deactivate, table.Name, deletion.Id.ToString(), []));
        }
    }
}
