// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace D365Tools.Registration;

/// <summary>
/// Name-based UUIDs (version 5, RFC 9562): the same name always gives the same id, so registering the same manifest
/// again updates the existing records instead of creating new ones.
/// </summary>
public static class DeterministicId
{
    /// <summary>The namespace of all registration ids of this project.</summary>
    public static readonly Guid Namespace = new("8d3f6a52-1c0e-4b7a-9e25-6f4d2c8b1a90");

    /// <summary>Creates the id of a name in <see cref="Namespace"/>.</summary>
    /// <param name="name">The name, for example <c>step:Assembly/Type/Update/account/20</c>.</param>
    /// <returns>The version 5 UUID.</returns>
    public static Guid Create(string name) => Create(Namespace, name);

    /// <summary>Creates the version 5 UUID of a name in a namespace.</summary>
    /// <param name="namespaceId">The namespace.</param>
    /// <param name="name">The name; encoded as UTF-8.</param>
    /// <returns>The version 5 UUID.</returns>
    [SuppressMessage("Security", "CA5350:Do not use weak cryptographic algorithms", Justification = "RFC 9562 defines version 5 UUIDs with SHA-1; the hash derives stable ids and protects nothing.")]
    public static Guid Create(Guid namespaceId, string name)
    {
        var input = new byte[16 + Encoding.UTF8.GetByteCount(name)];
        namespaceId.TryWriteBytes(input, bigEndian: true, out _);
        Encoding.UTF8.GetBytes(name, 0, name.Length, input, 16);
        var hash = SHA1.HashData(input);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
