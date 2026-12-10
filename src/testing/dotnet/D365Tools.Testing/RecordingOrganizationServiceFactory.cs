// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>
/// An organization service factory that hands out supplied services and records which user ids were requested.
/// A request without a user id is a request for the system user.
/// </summary>
public sealed class RecordingOrganizationServiceFactory : IOrganizationServiceFactory
{
    private readonly Func<Guid?, IOrganizationService> _resolve;
    private readonly List<Guid?> _requests = new List<Guid?>();

    /// <summary>Creates a factory that returns the same service for every user.</summary>
    /// <param name="service">The service to return.</param>
    public RecordingOrganizationServiceFactory(IOrganizationService service)
    {
        Guard.NotNull(service);
        _resolve = _ => service;
    }

    /// <summary>Creates a factory that picks the service per requested user id (null means the system user).</summary>
    /// <param name="resolve">Returns the service for a user id.</param>
    public RecordingOrganizationServiceFactory(Func<Guid?, IOrganizationService> resolve)
    {
        _resolve = Guard.NotNull(resolve);
    }

    /// <summary>Gets every requested user id in order; null entries are system requests.</summary>
    public IReadOnlyList<Guid?> Requests => _requests;

    /// <summary>Gets the distinct user ids that were requested, without the system requests.</summary>
    public IReadOnlyList<Guid> RequestedUserIds =>
        _requests.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();

    /// <summary>Gets whether the system user was requested at least once.</summary>
    public bool SystemWasRequested => _requests.Any(id => !id.HasValue);

    /// <inheritdoc />
    public IOrganizationService CreateOrganizationService(Guid? userId)
    {
        _requests.Add(userId);
        return _resolve(userId);
    }

    /// <summary>Fails unless the service was requested for the user.</summary>
    /// <param name="userId">The user id.</param>
    /// <exception cref="FakeAssertionException">The user was not requested.</exception>
    public void AssertRequestedForUser(Guid userId)
    {
        if (!_requests.Contains(userId))
        {
            throw new FakeAssertionException($"Expected a service for user {userId}. Requested: {Describe()}");
        }
    }

    /// <summary>Fails unless the service was requested for the system user.</summary>
    /// <exception cref="FakeAssertionException">The system user was not requested.</exception>
    public void AssertRequestedForSystem()
    {
        if (!SystemWasRequested)
        {
            throw new FakeAssertionException($"Expected a service for the system user. Requested: {Describe()}");
        }
    }

    private string Describe()
    {
        return _requests.Count == 0
            ? "(none)"
            : string.Join(", ", _requests.Select(id => id.HasValue ? id.Value.ToString() : "system"));
    }
}
