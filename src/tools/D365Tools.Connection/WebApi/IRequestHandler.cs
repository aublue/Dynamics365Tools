// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Connection.WebApi;

/// <summary>What request handlers share: the transport, the metadata and the client itself for nested requests.</summary>
/// <param name="Transport">The transport.</param>
/// <param name="Catalog">The metadata of the connection.</param>
/// <param name="Writer">Writes row bodies.</param>
/// <param name="Service">Executes nested requests (<c>ExecuteMultiple</c>).</param>
internal sealed record WebApiSession(WebApiTransport Transport, MetadataCatalog Catalog, EntityJsonWriter Writer, OrganizationWebApiClient Service);

/// <summary>Executes one kind of organization request through the Web API.</summary>
internal interface IRequestHandler
{
    /// <summary>Gets the request name, for example <c>WhoAmI</c>.</summary>
    string RequestName { get; }

    /// <summary>Executes the request.</summary>
    /// <param name="request">The request; its name is <see cref="RequestName"/>.</param>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The typed response.</returns>
    Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken);
}

/// <summary>
/// A request that is one or more plain Web API operations (create, update, delete, associate …). It can run on its
/// own or inside the change set of an <c>ExecuteTransaction</c>.
/// </summary>
internal interface IWriteRequest
{
    /// <summary>Gets the request name.</summary>
    string RequestName { get; }

    /// <summary>Plans the operations.</summary>
    /// <param name="request">The request.</param>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Cancels metadata calls.</param>
    /// <returns>The operations.</returns>
    Task<IReadOnlyList<WebApiOperation>> PlanAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken);

    /// <summary>Builds the response from the answers of the operations.</summary>
    /// <param name="results">The answers, in order.</param>
    /// <returns>The typed response.</returns>
    OrganizationResponse Complete(IReadOnlyList<WebApiResult> results);
}
