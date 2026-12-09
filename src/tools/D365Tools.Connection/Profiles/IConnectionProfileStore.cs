// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Connection.Profiles;

/// <summary>Reads and writes connection profiles.</summary>
public interface IConnectionProfileStore
{
    /// <summary>Lists all profiles, ordered by name.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The profiles; empty when none are stored.</returns>
    Task<IReadOnlyList<ConnectionProfile>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Gets a profile by name (case-insensitive).</summary>
    /// <param name="name">The profile name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The profile does not exist (<see cref="ConnectionErrorKeys.ProfileNotFound"/>).</exception>
    Task<ConnectionProfile> GetAsync(string name, CancellationToken cancellationToken);

    /// <summary>Adds a profile or replaces the profile with the same name.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the profile is stored.</returns>
    Task SaveAsync(ConnectionProfile profile, CancellationToken cancellationToken);

    /// <summary>Removes a profile.</summary>
    /// <param name="name">The profile name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns><see langword="true"/> when a profile was removed.</returns>
    Task<bool> DeleteAsync(string name, CancellationToken cancellationToken);
}
