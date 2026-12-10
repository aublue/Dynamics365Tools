// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data;

/// <summary>
/// Records what the code under test sent to the service. Every call of a service method or of <c>Execute</c> is one
/// roundtrip; the requests inside an <c>ExecuteMultiple</c> or <c>ExecuteTransaction</c> travel in that one roundtrip.
/// </summary>
public sealed class ServiceDiagnostics
{
    private readonly List<OrganizationRequest> _requests = [];
    private readonly Dictionary<string, int> _roundtrips = new(StringComparer.Ordinal);
    private readonly List<string> _warnings = [];

    /// <summary>The number of roundtrips since creation or the last <see cref="Reset"/>.</summary>
    public int TotalRoundtrips => _requests.Count;

    /// <summary>Roundtrips per request name (for example <c>Create</c>, <c>RetrieveMultiple</c>).</summary>
    public IReadOnlyDictionary<string, int> RoundtripsByRequest => _roundtrips;

    /// <summary>The requests in the order they were sent.</summary>
    public IReadOnlyList<OrganizationRequest> Requests => _requests;

    /// <summary>Findings about inefficient use, for example reads of all columns.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>The number of roundtrips for one request name.</summary>
    public int RoundtripsOf(string requestName)
    {
        return _roundtrips.TryGetValue(requestName, out var count) ? count : 0;
    }

    /// <summary>The number of roundtrips for one request type.</summary>
    public int RoundtripsOf<TRequest>()
        where TRequest : OrganizationRequest, new()
    {
        return RoundtripsOf(new TRequest().RequestName);
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> when more than <paramref name="maximum"/> roundtrips were made.</summary>
    public void AssertRoundtrips(int maximum)
    {
        if (TotalRoundtrips > maximum)
        {
            var details = string.Join(", ", _roundtrips.Select(pair => Faults.Format("{0}={1}", pair.Key, pair.Value)));
            throw new InvalidOperationException(Faults.Format(
                "Expected at most {0} roundtrip(s), but {1} were made ({2}).", maximum, TotalRoundtrips, details));
        }
    }

    /// <summary>Forgets all recorded roundtrips and warnings, for example after arranging test data.</summary>
    public void Reset()
    {
        _requests.Clear();
        _roundtrips.Clear();
        _warnings.Clear();
    }

    internal void Record(OrganizationRequest request)
    {
        _requests.Add(request);
        _roundtrips[request.RequestName] = RoundtripsOf(request.RequestName) + 1;
    }

    internal void Warn(string message)
    {
        _warnings.Add(message);
    }
}
