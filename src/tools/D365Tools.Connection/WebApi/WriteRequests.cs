// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.Connection.WebApi;

/// <summary>Reads request parameters by name, so typed and untyped requests behave the same.</summary>
internal static class RequestParameters
{
    /// <summary>Returns a parameter, or the default when it is missing.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns>The value.</returns>
    public static T? Get<T>(OrganizationRequest request, string name) =>
        request.Parameters.TryGetValue(name, out var value) && value is T typed ? typed : default;

    /// <summary>The <c>If-Match</c> header of a request with optional optimistic concurrency.</summary>
    /// <param name="request">The request.</param>
    /// <param name="rowVersion">The row version of the target.</param>
    /// <returns>The header value.</returns>
    public static string IfMatch(OrganizationRequest request, string? rowVersion) =>
        Get<ConcurrencyBehavior>(request, "ConcurrencyBehavior") == ConcurrencyBehavior.IfRowVersionMatches
            ? "W/\"" + rowVersion + "\""
            : WebApiOperation.AnyVersion;
}

/// <summary><c>Create</c>: <c>POST</c> to the entity set; the new id comes from the <c>OData-EntityId</c> header.</summary>
internal sealed class CreateWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "Create";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<Entity>(request, "Target")!;
        var table = await session.Catalog.TableAsync(target.LogicalName, cancellationToken);
        var (body, _) = await session.Writer.WriteAsync(target, table, cancellationToken);
        if (target.Id != Guid.Empty)
        {
            body[table.PrimaryId] = target.Id.ToString("D");
        }

        return [new WebApiOperation(HttpMethod.Post, table.EntitySet, body)];
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) =>
        new CreateResponse { Results = { ["id"] = results[0].EntityId ?? Guid.Empty } };
}

/// <summary>
/// <c>Update</c>: <c>PATCH</c> with <c>If-Match</c> so that a missing row fails instead of being created, then one
/// <c>DELETE …/navigation/$ref</c> per cleared lookup.
/// </summary>
internal sealed class UpdateWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "Update";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<Entity>(request, "Target")!;
        var table = await session.Catalog.TableAsync(target.LogicalName, cancellationToken);
        var (body, cleared) = await session.Writer.WriteAsync(target, table, cancellationToken);
        body.Remove(table.PrimaryId);
        var row = ODataText.Row(table.EntitySet, target.Id);
        return
        [
            new WebApiOperation(HttpMethod.Patch, row, body, RequestParameters.IfMatch(request, target.RowVersion)),
            .. cleared.Select(navigation => new WebApiOperation(HttpMethod.Delete, row + "/" + navigation + "/$ref")),
        ];
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) => new UpdateResponse();
}

/// <summary><c>Delete</c>: <c>DELETE</c> of the row, with the row version when optimistic concurrency is asked for.</summary>
internal sealed class DeleteWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "Delete";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<EntityReference>(request, "Target")!;
        var set = await session.Catalog.EntitySetAsync(target.LogicalName, cancellationToken);
        return [new WebApiOperation(HttpMethod.Delete, ODataText.Row(set, target.Id), IfMatch: RequestParameters.IfMatch(request, target.RowVersion))];
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) => new DeleteResponse();
}

/// <summary><c>Associate</c>: one <c>POST …/navigation/$ref</c> per related row; the relationship schema name is the navigation property.</summary>
internal sealed class AssociateWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "Associate";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var (path, related) = await RelateWrite.SourceAsync(request, session, cancellationToken);
        var operations = new List<WebApiOperation>();
        foreach (var reference in related)
        {
            var set = await session.Catalog.EntitySetAsync(reference.LogicalName, cancellationToken);
            var body = new JsonObject { ["@odata.id"] = new Uri(session.Transport.ApiRoot, ODataText.Row(set, reference.Id)).AbsoluteUri };
            operations.Add(new WebApiOperation(HttpMethod.Post, path + "/$ref", body));
        }

        return operations;
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) => new AssociateResponse();
}

/// <summary><c>Disassociate</c>: one <c>DELETE …/navigation(id)/$ref</c> per related row.</summary>
internal sealed class DisassociateWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "Disassociate";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var (path, related) = await RelateWrite.SourceAsync(request, session, cancellationToken);
        return [.. related.Select(reference => new WebApiOperation(HttpMethod.Delete, path + "(" + reference.Id.ToString("D") + ")/$ref"))];
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) => new DisassociateResponse();
}

/// <summary>The shared part of associate and disassociate.</summary>
internal static class RelateWrite
{
    /// <summary>The navigation path of the target row and the related rows.</summary>
    /// <param name="request">The request.</param>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancels metadata calls.</param>
    /// <returns>The path and the related rows.</returns>
    public static async Task<(string Path, EntityReferenceCollection Related)> SourceAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<EntityReference>(request, "Target")!;
        var relationship = RequestParameters.Get<Relationship>(request, "Relationship")!;
        var set = await session.Catalog.EntitySetAsync(target.LogicalName, cancellationToken);
        return (ODataText.Row(set, target.Id) + "/" + relationship.SchemaName, RequestParameters.Get<EntityReferenceCollection>(request, "RelatedEntities") ?? []);
    }
}

/// <summary><c>SetState</c>: a <c>PATCH</c> of the state and status columns.</summary>
internal sealed class SetStateWrite : IWriteRequest
{
    /// <inheritdoc/>
    public string RequestName => "SetState";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var target = RequestParameters.Get<EntityReference>(request, "EntityMoniker")!;
        var set = await session.Catalog.EntitySetAsync(target.LogicalName, cancellationToken);
        var body = new JsonObject { ["statecode"] = RequestParameters.Get<OptionSetValue>(request, "State")!.Value };
        if (RequestParameters.Get<OptionSetValue>(request, "Status") is { Value: >= 0 } status)
        {
            body["statuscode"] = status.Value;
        }

        return [new WebApiOperation(HttpMethod.Patch, ODataText.Row(set, target.Id), body, WebApiOperation.AnyVersion)];
    }

    /// <inheritdoc/>
    public OrganizationResponse Complete(IReadOnlyList<WebApiResult> results) => new SetStateResponse();
}

/// <summary>Runs a <see cref="IWriteRequest"/> on its own: its operations one after the other.</summary>
internal sealed class WriteHandler : IRequestHandler
{
    private readonly IWriteRequest _write;

    /// <summary>Creates the handler.</summary>
    /// <param name="write">The write request.</param>
    public WriteHandler(IWriteRequest write)
    {
        _write = write;
    }

    /// <inheritdoc/>
    public string RequestName => _write.RequestName;

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var results = new List<WebApiResult>();
        foreach (var operation in await _write.PlanAsync(request, session, cancellationToken))
        {
            results.Add(await session.Transport.SendAsync(operation, cancellationToken));
        }

        return _write.Complete(results);
    }
}
