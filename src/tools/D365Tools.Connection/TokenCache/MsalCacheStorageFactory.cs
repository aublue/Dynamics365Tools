// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading.Tasks;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace D365Tools.Connection.TokenCache;

/// <summary>Creates <see cref="MsalCacheHelper"/> storage and verifies it with a write and read round trip.</summary>
public sealed class MsalCacheStorageFactory : ICacheStorageFactory
{
    /// <inheritdoc/>
    public async Task<ICacheStorage> CreateVerifiedAsync(StorageCreationProperties properties)
    {
        var helper = await MsalCacheHelper.CreateAsync(properties).ConfigureAwait(false);
        helper.VerifyPersistence();
        return new HelperStorage(helper);
    }

    private sealed class HelperStorage(MsalCacheHelper helper) : ICacheStorage
    {
        public void Register(ITokenCache cache) => helper.RegisterCache(cache);
    }
}
