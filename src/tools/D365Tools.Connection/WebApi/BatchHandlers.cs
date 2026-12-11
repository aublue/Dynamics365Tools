// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// <c>ExecuteMultiple</c>: the requests run one after the other with the SDK semantics: a fault becomes a response
/// item with <see cref="ExecuteMultipleResponseItem.Fault"/>, the run stops at the first fault unless
/// <see cref="ExecuteMultipleSettings.ContinueOnError"/> is set, and successful responses are returned only with
/// <see cref="ExecuteMultipleSettings.ReturnResponses"/>.
/// </summary>
internal sealed class ExecuteMultipleHandler : IRequestHandler
{
    /// <inheritdoc/>
    public string RequestName => "ExecuteMultiple";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var settings = RequestParameters.Get<ExecuteMultipleSettings>(request, "Settings") ?? new ExecuteMultipleSettings();
        var requests = RequestParameters.Get<OrganizationRequestCollection>(request, "Requests") ?? [];
        var items = new ExecuteMultipleResponseItemCollection();
        for (var index = 0; index < requests.Count; index++)
        {
            var item = await RunAsync(requests[index], index, session, cancellationToken);
            if (item.Fault is not null || settings.ReturnResponses)
            {
                items.Add(item);
            }

            if (item.Fault is not null && !settings.ContinueOnError)
            {
                break;
            }
        }

        var response = new ExecuteMultipleResponse();
        response.Results["Responses"] = items;
        response.Results["IsFaulted"] = items.Any(item => item.Fault is not null);
        return response;
    }

    private static async Task<ExecuteMultipleResponseItem> RunAsync(OrganizationRequest request, int index, WebApiSession session, CancellationToken cancellationToken)
    {
        try
        {
            return new ExecuteMultipleResponseItem { RequestIndex = index, Response = await session.Service.ExecuteAsync(request, cancellationToken) };
        }
        catch (FaultException<OrganizationServiceFault> fault)
        {
            return new ExecuteMultipleResponseItem { RequestIndex = index, Fault = fault.Detail };
        }
    }
}

/// <summary>
/// <c>ExecuteTransaction</c>: all requests in one <c>$batch</c> change set, so the server runs them in one transaction.
/// Only requests that are plain operations (<see cref="IWriteRequest"/>) can take part; others are refused.
/// </summary>
internal sealed class ExecuteTransactionHandler : IRequestHandler
{
    private readonly IReadOnlyDictionary<string, IWriteRequest> _writes;

    /// <summary>Creates the handler.</summary>
    /// <param name="writes">The write requests by name.</param>
    public ExecuteTransactionHandler(IReadOnlyDictionary<string, IWriteRequest> writes)
    {
        _writes = writes;
    }

    /// <inheritdoc/>
    public string RequestName => "ExecuteTransaction";

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var requests = RequestParameters.Get<OrganizationRequestCollection>(request, "Requests") ?? [];
        var plans = new List<(IWriteRequest Write, int Count)>();
        var operations = new List<WebApiOperation>();
        foreach (var inner in requests)
        {
            var write = _writes.GetValueOrDefault(inner.RequestName)
                ?? throw new D365Exception(ConnectionErrorKeys.WebApiRequestUnsupported, new TranslationArgument("request", "ExecuteTransaction/" + inner.RequestName));
            var planned = await write.PlanAsync(inner, session, cancellationToken);
            plans.Add((write, planned.Count));
            operations.AddRange(planned);
        }

        var results = operations.Count == 0 ? [] : await session.Transport.SendBatchAsync(operations, atomic: true, cancellationToken);
        var responses = new OrganizationResponseCollection();
        var offset = 0;
        foreach (var (write, count) in plans)
        {
            responses.Add(write.Complete([.. Slice(results, offset, count)]));
            offset += count;
        }

        var response = new ExecuteTransactionResponse();
        response.Results["Responses"] = RequestParameters.Get<bool>(request, "ReturnResponses") ? responses : new OrganizationResponseCollection();
        return response;
    }

    private static IEnumerable<WebApiResult> Slice(IReadOnlyList<WebApiResult> results, int offset, int count)
    {
        for (var index = offset; index < offset + count; index++)
        {
            yield return results[index];
        }
    }
}
