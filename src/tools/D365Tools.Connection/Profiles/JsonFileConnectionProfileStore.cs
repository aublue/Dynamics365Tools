// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Profiles;

/// <summary>
/// Stores profiles in one JSON file (by default <c>~/.config/d365tools/profiles.json</c>, see
/// <see cref="Platform.ConfigurationPaths"/>). Unknown properties are rejected, so a secret that someone adds by
/// hand (for example <c>"clientSecret"</c>) makes the file invalid instead of being silently kept. The file is
/// created with owner-only permissions and replaced atomically.
/// </summary>
public sealed class JsonFileConnectionProfileStore : IConnectionProfileStore
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static readonly JsonSerializerOptions _options = CreateOptions();

    private readonly string _filePath;

    /// <summary>Creates the store.</summary>
    /// <param name="filePath">The absolute path of the profile file; it need not exist yet.</param>
    public JsonFileConnectionProfileStore(string filePath)
    {
        _filePath = Guard.NotNullOrEmpty(filePath);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ConnectionProfile>> ListAsync(CancellationToken cancellationToken)
    {
        var profiles = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return [.. profiles.OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public async Task<ConnectionProfile> GetAsync(string name, CancellationToken cancellationToken)
    {
        var profiles = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return profiles.Find(profile => IsNamed(profile, name))
            ?? throw new D365Exception(ConnectionErrorKeys.ProfileNotFound, new TranslationArgument("name", name));
    }

    /// <inheritdoc/>
    public async Task SaveAsync(ConnectionProfile profile, CancellationToken cancellationToken)
    {
        ProfileValidator.Validate(profile);
        var profiles = await ReadAsync(cancellationToken).ConfigureAwait(false);
        profiles.RemoveAll(existing => IsNamed(existing, profile.Name));
        profiles.Add(profile);
        await WriteAsync(profiles, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
    {
        var profiles = await ReadAsync(cancellationToken).ConfigureAwait(false);
        if (profiles.RemoveAll(profile => IsNamed(profile, name)) == 0)
        {
            return false;
        }

        await WriteAsync(profiles, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static bool IsNamed(ConnectionProfile profile, string name) =>
        string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase);

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    private async Task<List<ConnectionProfile>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        try
        {
            var stream = File.OpenRead(_filePath);
            await using (stream.ConfigureAwait(false))
            {
                var document = await JsonSerializer.DeserializeAsync<ProfileDocument>(stream, _options, cancellationToken)
                    .ConfigureAwait(false);
                return document is null ? throw new JsonException() : [.. document.Profiles];
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new D365Exception(
                new D365Error(ConnectionErrorKeys.ProfileFileInvalid, new TranslationArgument("path", _filePath)),
                exception);
        }
    }

    private async Task WriteAsync(List<ConnectionProfile> profiles, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        var temporary = _filePath + ".tmp";
        var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write);
        await using (stream.ConfigureAwait(false))
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(stream.SafeFileHandle, OwnerFile);
            }

            var document = new ProfileDocument { Profiles = profiles };
            await JsonSerializer.SerializeAsync(stream, document, _options, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, _filePath, overwrite: true);
    }

    private sealed class ProfileDocument
    {
        public required List<ConnectionProfile> Profiles { get; init; }
    }
}
