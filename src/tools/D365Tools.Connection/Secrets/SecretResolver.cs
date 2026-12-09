// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Secrets;

/// <summary>Dispatches a reference to the <see cref="ISecretSource"/> registered for its scheme.</summary>
public sealed class SecretResolver : ISecretResolver
{
    private readonly Dictionary<string, ISecretSource> _sources;

    /// <summary>Creates the resolver.</summary>
    /// <param name="sources">The sources; schemes must be unique (case-insensitive).</param>
    public SecretResolver(IEnumerable<ISecretSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = sources.ToDictionary(source => source.Scheme, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public async Task<string> ResolveAsync(string reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var parts = reference.Split(':', 2);
        if (parts.Length < 2 || parts[1].Length == 0 || !_sources.TryGetValue(parts[0], out var source))
        {
            throw Error(ConnectionErrorKeys.SecretSourceUnsupported, reference);
        }

        var value = await source.FindAsync(parts[1], cancellationToken);
        return string.IsNullOrEmpty(value) ? throw Error(ConnectionErrorKeys.SecretNotFound, reference) : value;
    }

    private static D365Exception Error(TranslationKey key, string reference) =>
        new(key, new TranslationArgument("reference", reference));
}
