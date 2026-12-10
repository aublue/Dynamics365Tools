// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Requests;

/// <summary>Routes requests by name: registered handlers first, then the built-in messages.</summary>
internal sealed class RequestDispatcher
{
    private readonly Dictionary<string, Func<OrganizationRequest, OrganizationResponse>> _builtIn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<OrganizationRequest, OrganizationResponse>> _custom = new(StringComparer.Ordinal);

    public void AddBuiltIn(string requestName, Func<OrganizationRequest, OrganizationResponse> handler)
    {
        _builtIn[requestName] = handler;
    }

    public void AddCustom(string requestName, Func<OrganizationRequest, OrganizationResponse> handler)
    {
        _custom[requestName] = handler;
    }

    public OrganizationResponse Dispatch(OrganizationRequest request)
    {
        if (_custom.TryGetValue(request.RequestName, out var custom))
        {
            return custom(request);
        }

        return _builtIn.TryGetValue(request.RequestName, out var builtIn)
            ? builtIn(request)
            : throw new NotSupportedException(Faults.Format(
                "The request '{0}' is not supported by the in-memory organization service. Supported: {1}. Register a handler for other messages (for example Custom APIs) with RegisterRequestHandler.",
                request.RequestName,
                string.Join(", ", _builtIn.Keys.Concat(_custom.Keys).OrderBy(name => name, StringComparer.Ordinal))));
    }

    /// <summary>The request as its typed class; late-bound requests are copied into a new typed instance.</summary>
    public static TRequest As<TRequest>(OrganizationRequest request)
        where TRequest : OrganizationRequest, new()
    {
        return request as TRequest ?? new TRequest { Parameters = request.Parameters };
    }
}
