// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>One call to the service endpoint notification service.</summary>
/// <param name="Endpoint">The registered service endpoint the plug-in posted to.</param>
/// <param name="Context">The execution context that was sent.</param>
public sealed record NotificationCall(EntityReference Endpoint, IExecutionContext Context);

/// <summary>A notification service that records posts to service endpoints and returns a fixed response.</summary>
public sealed class RecordingNotificationService : IServiceEndpointNotificationService
{
    private readonly List<NotificationCall> _calls = new List<NotificationCall>();

    /// <summary>Gets or sets the text returned for every call.</summary>
    public string Response { get; set; } = string.Empty;

    /// <summary>Gets the recorded calls in order.</summary>
    public IReadOnlyList<NotificationCall> Calls => _calls;

    /// <inheritdoc />
    public string Execute(EntityReference serviceEndpoint, IExecutionContext context)
    {
        _calls.Add(new NotificationCall(serviceEndpoint, context));
        return Response;
    }
}
