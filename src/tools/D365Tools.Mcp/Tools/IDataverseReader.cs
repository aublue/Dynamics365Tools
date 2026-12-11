// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Tools;

/// <summary>The read operations tools may use; read tools never see write methods.</summary>
internal interface IDataverseReader
{
    /// <summary>Gets the number of service calls (roundtrips) made so far.</summary>
    int Roundtrips { get; }

    /// <summary>Retrieves one record with the given columns.</summary>
    Task<Entity> RetrieveAsync(string table, Guid id, ColumnSet columns, CancellationToken cancellationToken);

    /// <summary>Runs a query.</summary>
    Task<EntityCollection> RetrieveMultipleAsync(QueryBase query, CancellationToken cancellationToken);

    /// <summary>Identifies the signed-in user.</summary>
    Task<WhoAmIResponse> WhoAmIAsync(CancellationToken cancellationToken);

    /// <summary>Retrieves table metadata, or what changed since a version stamp.</summary>
    Task<OrganizationResponse> RetrieveMetadataChangesAsync(RetrieveMetadataChangesRequest request, CancellationToken cancellationToken);

    /// <summary>Retrieves the metadata of one table.</summary>
    Task<OrganizationResponse> RetrieveEntityAsync(RetrieveEntityRequest request, CancellationToken cancellationToken);

    /// <summary>Retrieves a global choice.</summary>
    Task<OrganizationResponse> RetrieveOptionSetAsync(RetrieveOptionSetRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Runs one of the read-only customization requests (<see cref="OrganizationServiceReader.ReadRequests"/>):
    /// column metadata, provisioned languages, the merged ribbon of a table, an unmanaged solution export or the labels of a record column (view names).
    /// </summary>
    /// <exception cref="InvalidOperationException">The request is not on the read list.</exception>
    Task<OrganizationResponse> ExecuteReadAsync(OrganizationRequest request, CancellationToken cancellationToken);
}

/// <summary>The single-record write operations; only write tools get them, and only after confirmation.</summary>
internal interface IDataverseWriter
{
    /// <summary>Creates a record.</summary>
    Task<Guid> CreateAsync(Entity entity, CancellationToken cancellationToken);

    /// <summary>Updates the given columns of a record.</summary>
    Task UpdateAsync(Entity entity, CancellationToken cancellationToken);

    /// <summary>Deletes a record.</summary>
    Task DeleteAsync(string table, Guid id, CancellationToken cancellationToken);

    /// <summary>Links records through a relationship.</summary>
    Task AssociateAsync(string table, Guid id, Relationship relationship, EntityReferenceCollection related, CancellationToken cancellationToken);

    /// <summary>Removes links between records.</summary>
    Task DisassociateAsync(string table, Guid id, Relationship relationship, EntityReferenceCollection related, CancellationToken cancellationToken);

    /// <summary>Sends a customization request (label update, solution import, publish).</summary>
    Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, CancellationToken cancellationToken);
}

/// <summary>Counts roundtrips of reads and writes; one instance per tool call.</summary>
internal sealed class OrganizationServiceReader : IDataverseReader, IDataverseWriter
{
    private readonly IOrganizationServiceAsync2 _service;
    private int _roundtrips;

    public OrganizationServiceReader(IOrganizationServiceAsync2 service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
    }

    /// <summary>The requests <see cref="ExecuteReadAsync"/> accepts; none of them changes the environment.</summary>
    public static readonly IReadOnlySet<string> ReadRequests = new HashSet<string>(StringComparer.Ordinal)
    {
        "RetrieveAttribute", "RetrieveProvisionedLanguages", "RetrieveEntityRibbon", "ExportSolution", "RetrieveLocLabels",
    };

    public int Roundtrips => _roundtrips;

    public Task<OrganizationResponse> ExecuteReadAsync(OrganizationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadRequests.Contains(request.RequestName) ? ExecuteAsync(request, cancellationToken) : throw new InvalidOperationException(request.RequestName);
    }

    public Task<Entity> RetrieveAsync(string table, Guid id, ColumnSet columns, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.RetrieveAsync(table, id, columns, cancellationToken);
    }

    public Task<EntityCollection> RetrieveMultipleAsync(QueryBase query, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.RetrieveMultipleAsync(query, cancellationToken);
    }

    public async Task<WhoAmIResponse> WhoAmIAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        // The client may return the typed response or a plain one; the results carry the same values.
        var response = await _service.ExecuteAsync(new WhoAmIRequest(), cancellationToken);
        return new WhoAmIResponse { Results = response.Results };
    }

    public Task<OrganizationResponse> RetrieveMetadataChangesAsync(RetrieveMetadataChangesRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(request, cancellationToken);

    public Task<OrganizationResponse> RetrieveEntityAsync(RetrieveEntityRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(request, cancellationToken);

    public Task<OrganizationResponse> RetrieveOptionSetAsync(RetrieveOptionSetRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(request, cancellationToken);

    public Task<Guid> CreateAsync(Entity entity, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.CreateAsync(entity, cancellationToken);
    }

    public Task UpdateAsync(Entity entity, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.UpdateAsync(entity, cancellationToken);
    }

    public Task DeleteAsync(string table, Guid id, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.DeleteAsync(table, id, cancellationToken);
    }

    public Task AssociateAsync(string table, Guid id, Relationship relationship, EntityReferenceCollection related, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.AssociateAsync(table, id, relationship, related, cancellationToken);
    }

    public Task DisassociateAsync(string table, Guid id, Relationship relationship, EntityReferenceCollection related, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.DisassociateAsync(table, id, relationship, related, cancellationToken);
    }

    public Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _roundtrips);
        return _service.ExecuteAsync(request, cancellationToken);
    }
}
