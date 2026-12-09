// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Connection.Secrets;

/// <summary>Resolves a secret reference such as <c>env:DVT_CLIENT_SECRET</c> to the secret value.</summary>
public interface ISecretResolver
{
    /// <summary>Resolves a reference.</summary>
    /// <param name="reference">The reference: <c>scheme:name</c>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The secret value. Never log it.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The scheme is unknown or the secret does not exist.</exception>
    Task<string> ResolveAsync(string reference, CancellationToken cancellationToken);
}

/// <summary>One place secrets can come from, selected by the scheme of a reference.</summary>
public interface ISecretSource
{
    /// <summary>Gets the scheme, for example <c>env</c>.</summary>
    string Scheme { get; }

    /// <summary>Looks up a secret.</summary>
    /// <param name="name">The part of the reference after the scheme.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The secret value, or <see langword="null"/> when it does not exist.</returns>
    Task<string?> FindAsync(string name, CancellationToken cancellationToken);
}
