// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace D365Tools.Connection.TokenCache;

/// <summary>
/// Persists the user token cache encrypted in the Linux keyring (libsecret). Without a keyring it fails with
/// <see cref="ConnectionErrorKeys.KeyringUnavailable"/>, unless <see cref="TokenCacheOptions.AllowUnencryptedFallback"/>
/// is set: then it logs a warning and uses an unencrypted file.
/// </summary>
public sealed class KeyringTokenCachePersistence : ITokenCachePersistence
{
    /// <summary>The libsecret schema name of the cache item.</summary>
    public const string KeyringSchemaName = "dev.d365tools.tokencache";

    /// <summary>The label shown for the cache item in keyring managers.</summary>
    public const string KeyringLabel = "D365Tools token cache";

    private static readonly Action<ILogger, string, Exception?> _logUnencryptedFallback = LoggerMessage.Define<string>(
        Microsoft.Extensions.Logging.LogLevel.Warning,
        new EventId(1),
        "No keyring is available; the token cache is stored UNENCRYPTED in {CacheFile} because the unencrypted fallback was explicitly allowed.");

    private readonly TokenCacheOptions _options;
    private readonly ICacheStorageFactory _storageFactory;
    private readonly ILogger _logger;

    /// <summary>Creates the persistence.</summary>
    /// <param name="options">The cache location and fallback flag.</param>
    /// <param name="storageFactory">Creates the storage.</param>
    /// <param name="logger">Receives the fallback warning.</param>
    public KeyringTokenCachePersistence(TokenCacheOptions options, ICacheStorageFactory storageFactory, ILogger logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _storageFactory = storageFactory ?? throw new ArgumentNullException(nameof(storageFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public async Task AttachAsync(ITokenCache cache)
    {
        ArgumentNullException.ThrowIfNull(cache);
        var storage = await CreateStorageAsync();
        storage.Register(cache);
    }

    /// <summary>Storage properties for the keyring.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The properties.</returns>
    internal static StorageCreationProperties KeyringProperties(TokenCacheOptions options) =>
        new StorageCreationPropertiesBuilder(options.CacheFileName, options.CacheDirectory)
            .WithLinuxKeyring(
                KeyringSchemaName,
                MsalCacheHelper.LinuxKeyRingDefaultCollection,
                KeyringLabel,
                new KeyValuePair<string, string>("Version", "1"),
                new KeyValuePair<string, string>("ProductGroup", "D365Tools"))
            .Build();

    /// <summary>Storage properties for the explicitly allowed unencrypted file.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The properties.</returns>
    internal static StorageCreationProperties UnencryptedProperties(TokenCacheOptions options) =>
        new StorageCreationPropertiesBuilder(options.CacheFileName, options.CacheDirectory)
            .WithLinuxUnprotectedFile()
            .Build();

    private static bool IsKeyringFailure(Exception exception) =>
        exception is MsalCachePersistenceException or DllNotFoundException;

    private async Task<ICacheStorage> CreateVerifiedAsync(StorageCreationProperties properties)
    {
        var storage = await _storageFactory.CreateAsync(properties);
        storage.Verify();
        return storage;
    }

    private async Task<ICacheStorage> CreateStorageAsync()
    {
        try
        {
            return await CreateVerifiedAsync(KeyringProperties(_options));
        }
        catch (Exception exception) when (IsKeyringFailure(exception) && _options.AllowUnencryptedFallback)
        {
            _logUnencryptedFallback(_logger, Path.Combine(_options.CacheDirectory, _options.CacheFileName), null);
            return await CreateVerifiedAsync(UnencryptedProperties(_options));
        }
        catch (Exception exception) when (IsKeyringFailure(exception))
        {
            throw new D365Exception(new D365Error(ConnectionErrorKeys.KeyringUnavailable), exception);
        }
    }
}
