// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;

namespace D365Tools.Connection.Secrets;

/// <summary>
/// Secrets from the system keyring (libsecret) through the <c>secret-tool</c> command: <c>keyring:NAME</c> looks up
/// the item with the attributes <c>service=d365tools</c> and <c>account=NAME</c>. Store one with
/// <c>secret-tool store --label="d365tools NAME" service d365tools account NAME</c>.
/// </summary>
public sealed class KeyringSecretSource : ISecretSource
{
    /// <summary>The value of the <c>service</c> attribute.</summary>
    public const string ServiceAttribute = "d365tools";

    private readonly IProcessRunner _processes;

    /// <summary>Creates the source.</summary>
    /// <param name="processes">Starts <c>secret-tool</c>.</param>
    public KeyringSecretSource(IProcessRunner processes)
    {
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
    }

    /// <inheritdoc/>
    public string Scheme => "keyring";

    /// <inheritdoc/>
    public async Task<string?> FindAsync(string name, CancellationToken cancellationToken)
    {
        var result = await _processes
            .RunAsync("secret-tool", ["lookup", "service", ServiceAttribute, "account", name], cancellationToken)
            .ConfigureAwait(false);
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }
}
