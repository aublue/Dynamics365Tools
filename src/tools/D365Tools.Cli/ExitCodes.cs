// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>The process exit codes of <c>dvt</c> and the mapping from error keys.</summary>
internal static class ExitCodes
{
    /// <summary>The command succeeded.</summary>
    public const int Success = 0;

    /// <summary>An operational error, for example a missing profile or a failed connection.</summary>
    public const int Failure = 1;

    /// <summary>The command line is invalid.</summary>
    public const int Usage = 2;

    /// <summary>Authentication failed: sign-in, secret, certificate, token file or token cache.</summary>
    public const int Authentication = 3;

    /// <summary>A guard refused the operation, for example a write to a production environment.</summary>
    public const int Forbidden = 4;

    private static readonly (string Prefix, int Code)[] _prefixes =
    [
        ("cli.usage.", Usage),
        ("scaffold.name.", Usage),
        ("connection.guard.", Forbidden),
        ("alm.guard.", Forbidden),
        ("configdata.guard.", Forbidden),
        ("connection.authentication.", Authentication),
        ("connection.secret.", Authentication),
        ("connection.certificate.", Authentication),
        ("connection.federatedToken.", Authentication),
        ("connection.tokenCache.", Authentication),
    ];

    /// <summary>Maps an error key to an exit code.</summary>
    /// <param name="key">The error key.</param>
    /// <returns>The exit code; <see cref="Failure"/> for keys without a specific mapping.</returns>
    public static int For(TranslationKey key)
    {
        foreach (var (prefix, code) in _prefixes)
        {
            if (key.Value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return code;
            }
        }

        return Failure;
    }
}
