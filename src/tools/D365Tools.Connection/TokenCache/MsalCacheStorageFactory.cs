// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading.Tasks;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace D365Tools.Connection.TokenCache;

/// <summary>Creates <see cref="MsalCacheHelper"/> storage.</summary>
public sealed class MsalCacheStorageFactory : ICacheStorageFactory
{
    /// <inheritdoc/>
    public async Task<ICacheStorage> CreateAsync(StorageCreationProperties properties) =>
        new HelperStorage(await MsalCacheHelper.CreateAsync(properties));

    private sealed class HelperStorage(MsalCacheHelper helper) : ICacheStorage
    {
        public void Verify() => helper.VerifyPersistence();

        public void Register(ITokenCache cache) => helper.RegisterCache(cache);
    }
}
