// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Testing.Data;

/// <summary>Identity and clock of the simulated environment.</summary>
public sealed class InMemoryServiceOptions
{
    /// <summary>The calling user; used for <c>WhoAmI</c> and the owner and created-by/modified-by columns.</summary>
    public Guid UserId { get; set; } = Guid.NewGuid();

    /// <summary>The business unit returned by <c>WhoAmI</c>.</summary>
    public Guid BusinessUnitId { get; set; } = Guid.NewGuid();

    /// <summary>The organization returned by <c>WhoAmI</c>.</summary>
    public Guid OrganizationId { get; set; } = Guid.NewGuid();

    /// <summary>The clock for <c>createdon</c>/<c>modifiedon</c> (UTC). Set a fixed value for deterministic tests.</summary>
    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;
}
