// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.ConfigData.Import;

/// <summary>
/// Sends requests in <c>ExecuteMultiple</c> batches, in order. A batch stops at its first failing request
/// (<c>ContinueOnError</c> off) and the import stops with that request's message; earlier batches stay applied, and
/// running the import again continues where it stopped, because the import is idempotent.
/// </summary>
internal static class BatchExecutor
{
    /// <summary>The largest batch Dataverse accepts.</summary>
    public const int MaxBatchSize = 1000;

    /// <summary>Checks a batch size.</summary>
    /// <param name="size">The size.</param>
    /// <exception cref="D365Exception">The size is not between 1 and <see cref="MaxBatchSize"/>.</exception>
    public static void Validate(int size)
    {
        if (size is < 1 or > MaxBatchSize)
        {
            throw new D365Exception(ConfigDataErrorKeys.BatchSizeInvalid, new TranslationArgument("size", size));
        }
    }

    /// <summary>Executes the requests.</summary>
    /// <param name="service">The organization service.</param>
    /// <param name="requests">The requests.</param>
    /// <param name="size">The batch size.</param>
    /// <param name="cancellationToken">Cancels before the next batch.</param>
    /// <returns>The number of batches sent.</returns>
    /// <exception cref="D365Exception">A request failed (<see cref="ConfigDataErrorKeys.RequestFailed"/>).</exception>
    public static async Task<int> RunAsync(IOrganizationServiceAsync2 service, IReadOnlyList<OrganizationRequest> requests, int size, CancellationToken cancellationToken)
    {
        var batches = requests.Chunk(size).ToList();
        for (var index = 0; index < batches.Count; index++)
        {
            var batch = new ExecuteMultipleRequest
            {
                Requests = [.. batches[index]],
                // The defaults stop at the first fault and return only faults.
                Settings = new ExecuteMultipleSettings(),
            };
            var response = await service.ExecuteAsync(batch, cancellationToken);
            var fault = ((ExecuteMultipleResponseItemCollection)response.Results["Responses"]).FirstOrDefault(item => item.Fault is not null);
            if (fault is not null)
            {
                throw new D365Exception(
                    ConfigDataErrorKeys.RequestFailed,
                    new TranslationArgument("index", (index * size) + fault.RequestIndex + 1),
                    new TranslationArgument("message", fault.Fault.Message));
            }
        }

        return batches.Count;
    }
}
