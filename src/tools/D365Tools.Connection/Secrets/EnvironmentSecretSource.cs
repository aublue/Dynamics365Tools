// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;

namespace D365Tools.Connection.Secrets;

/// <summary>Secrets from environment variables: <c>env:NAME</c>. The usual choice in pipelines.</summary>
public sealed class EnvironmentSecretSource : ISecretSource
{
    private readonly IEnvironmentVariables _environment;

    /// <summary>Creates the source.</summary>
    /// <param name="environment">The environment variables.</param>
    public EnvironmentSecretSource(IEnvironmentVariables environment)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    /// <inheritdoc/>
    public string Scheme => "env";

    /// <inheritdoc/>
    public Task<string?> FindAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_environment.Read(name));
}
