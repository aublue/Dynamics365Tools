// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading.Tasks;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace D365Tools.Connection.TokenCache;

/// <summary>Attaches an MSAL token cache to persistent storage.</summary>
public interface ITokenCachePersistence
{
    /// <summary>Loads the cache now and saves it after every change.</summary>
    /// <param name="cache">The user token cache of a public client.</param>
    /// <returns>A task that completes when the cache is attached.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The storage is unavailable (<see cref="ConnectionErrorKeys.KeyringUnavailable"/>).</exception>
    Task AttachAsync(ITokenCache cache);
}

/// <summary>Storage for a token cache; wraps <see cref="MsalCacheHelper"/>.</summary>
public interface ICacheStorage
{
    /// <summary>Checks with a write and read round trip that the storage works.</summary>
    /// <exception cref="MsalCachePersistenceException">The storage does not work, for example because no keyring is available.</exception>
    void Verify();

    /// <summary>Registers a cache with the storage.</summary>
    /// <param name="cache">The cache.</param>
    void Register(ITokenCache cache);
}

/// <summary>Creates cache storage; substituted in tests.</summary>
public interface ICacheStorageFactory
{
    /// <summary>Creates the storage (not yet verified).</summary>
    /// <param name="properties">Where and how to store.</param>
    /// <returns>The storage.</returns>
    Task<ICacheStorage> CreateAsync(StorageCreationProperties properties);
}
