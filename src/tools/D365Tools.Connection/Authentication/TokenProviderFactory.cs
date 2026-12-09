// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Tokens;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Authentication;

/// <summary>Selects the registered <see cref="IAuthenticationProvider"/> by authentication kind.</summary>
public sealed class TokenProviderFactory : ITokenProviderFactory
{
    private readonly Dictionary<AuthenticationKind, IAuthenticationProvider> _providers;

    /// <summary>Creates the factory.</summary>
    /// <param name="providers">The providers; at most one per kind.</param>
    /// <exception cref="ArgumentException">Two providers handle the same kind.</exception>
    public TokenProviderFactory(IEnumerable<IAuthenticationProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToDictionary(provider => provider.Kind);
    }

    /// <inheritdoc/>
    public Task<ITokenProvider> CreateAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var kind = profile.Authentication.Kind;
        return _providers.TryGetValue(kind, out var provider)
            ? provider.CreateAsync(profile.Authentication, cancellationToken)
            : throw new D365Exception(ConnectionErrorKeys.AuthenticationKindUnsupported, new TranslationArgument("kind", kind));
    }
}
