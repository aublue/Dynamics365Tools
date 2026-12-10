// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.ConfigData.Environment;
using D365Tools.ConfigData.Files;
using D365Tools.ConfigData.Import;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Values;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace D365Tools.ConfigData;

/// <summary>
/// Configuration data operations on Configuration Migration files. The caller has checked the environment with
/// <see cref="DataGuard"/> (or connected in pipeline mode).
/// </summary>
public interface IConfigDataService
{
    /// <summary>Writes the records the schema selects into <c>data.xml</c> of the folder or zip.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="source">Where the data lives.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<ExportResult> ExportAsync(IOrganizationServiceAsync2 service, DataSource source, CancellationToken cancellationToken);

    /// <summary>Plans, and with <see cref="ImportRequest.Apply"/> executes, the import of the data and the deletion list.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<ImportResult> ImportAsync(IOrganizationServiceAsync2 service, ImportRequest request, CancellationToken cancellationToken);

    /// <summary>Compares the data with the environment; writes nothing.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="source">Where the data lives.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<DiffResult> DiffAsync(IOrganizationServiceAsync2 service, DataSource source, CancellationToken cancellationToken);

    /// <summary>Writes the data of a folder or zip, normalized, into another folder or zip (with the schema).</summary>
    /// <param name="source">Where the data lives.</param>
    /// <param name="target">The folder or zip to write.</param>
    /// <returns>The result.</returns>
    ExportResult Convert(DataSource source, string target);
}

/// <summary>Default <see cref="IConfigDataService"/>.</summary>
public sealed class ConfigDataService : IConfigDataService
{
    /// <inheritdoc/>
    public async Task<ExportResult> ExportAsync(IOrganizationServiceAsync2 service, DataSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var files = DataPackage.Read(source, requireData: false);
        var schema = SchemaLoader.Parse(files.SchemaText, files.SchemaPath);
        var deletions = DeletionList.Parse(files.DeletionsText, files.DeletionsPath, schema);
        var environment = await EnvironmentData.LoadAsync(schema, new EnvironmentReader(service, cancellationToken));
        var skipped = deletions.Select(deletion => (deletion.Table.Name, deletion.Id)).ToHashSet();
        var data = schema.Tables.ToDictionary(table => table.Name, table => Collect(table, environment, skipped), StringComparer.Ordinal);
        return Write(source.Data, schema, data, files.SchemaText, withSchema: false, files.DataText);
    }

    /// <inheritdoc/>
    public async Task<ImportResult> ImportAsync(IOrganizationServiceAsync2 service, ImportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        BatchExecutor.Validate(request.BatchSize);
        var plan = await PlanAsync(service, request.Source, cancellationToken);
        var requests = plan.Requests;
        if (!request.Apply || requests.Count == 0)
        {
            return new ImportResult(plan.Changes, plan.Extras, request.Apply, 0);
        }

        await using var lease = request.AcquireLock is null ? null : await request.AcquireLock(cancellationToken);
        var batches = await BatchExecutor.RunAsync(service, requests, request.BatchSize, cancellationToken);
        return new ImportResult(plan.Changes, plan.Extras, Applied: true, batches);
    }

    /// <inheritdoc/>
    public async Task<DiffResult> DiffAsync(IOrganizationServiceAsync2 service, DataSource source, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(service, source, cancellationToken);
        return new DiffResult([.. plan.Changes, .. plan.Extras]);
    }

    /// <inheritdoc/>
    public ExportResult Convert(DataSource source, string target)
    {
        ArgumentNullException.ThrowIfNull(source);
        var files = DataPackage.Read(source, requireData: true);
        var schema = SchemaLoader.Parse(files.SchemaText, files.SchemaPath);
        var data = DataXml.Read(files.DataText!, files.DataPath, schema);
        return Write(target, schema, data, files.SchemaText, withSchema: true, DataPackage.ExistingData(target));
    }

    private static ExportResult Write(string target, ResolvedSchema schema, Dictionary<string, TableRecords> data, string schemaText, bool withSchema, string? previous)
    {
        var text = DataXml.Write(schema, data);
        DataPackage.Write(target, text, schemaText, withSchema);
        return new ExportResult(text != previous, data.ToDictionary(pair => pair.Key, pair => pair.Value.Records.Count, StringComparer.Ordinal));
    }

    private static TableRecords Collect(SchemaTable table, EnvironmentData environment, HashSet<(string Name, Guid Id)> skipped)
    {
        var records = new TableRecords(table);
        var rows = environment.Rows[table.Name];
        foreach (var id in environment.Scope[table.Name].Where(id => !skipped.Contains((table.Name, id))))
        {
            var fields = table.Columns
                .Select(column => (column.Name, Value: ValueCodec.Encode(rows[id].Attributes.TryGetValue(column.Name, out var value) ? value : null)))
                .Where(field => field.Value is not null)
                .ToDictionary(field => field.Name, field => field.Value!, StringComparer.Ordinal);
            records.Add(new DataRecord(id, fields));
        }

        foreach (var relationship in table.ManyToMany)
        {
            foreach (var (from, to) in environment.Pairs[relationship.Name].Where(pair => records.Records.ContainsKey(pair.From)))
            {
                records.Associate(relationship.Name, from, to);
            }
        }

        return records;
    }

    private static async Task<ImportPlan> PlanAsync(IOrganizationServiceAsync2 service, DataSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var files = DataPackage.Read(source, requireData: true);
        var schema = SchemaLoader.Parse(files.SchemaText, files.SchemaPath);
        var deletions = DeletionList.Parse(files.DeletionsText, files.DeletionsPath, schema);
        var data = DataXml.Read(files.DataText!, files.DataPath, schema);
        var environment = await EnvironmentData.LoadAsync(schema, new EnvironmentReader(service, cancellationToken));
        return ImportPlanner.Plan(schema, data, deletions, environment);
    }
}
