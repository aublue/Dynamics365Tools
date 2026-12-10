// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Http.Configuration;

/// <summary>
/// Reads <see cref="HttpSettings"/> from <c>DVT_MCP_HTTP_*</c> environment variables. The hosted server refuses to
/// start without a tenant, an audience, the Dataverse URL and environment type, and a required app role or scope;
/// write access additionally needs a write role.
/// </summary>
internal static class HttpSettingsParser
{
    public const string TenantId = "DVT_MCP_HTTP_TENANT_ID";
    public const string Audience = "DVT_MCP_HTTP_AUDIENCE";
    public const string AuthorityHost = "DVT_MCP_HTTP_AUTHORITY_HOST";
    public const string RequiredRole = "DVT_MCP_HTTP_REQUIRED_ROLE";
    public const string RequiredScope = "DVT_MCP_HTTP_REQUIRED_SCOPE";
    public const string WriteRole = "DVT_MCP_HTTP_WRITE_ROLE";
    public const string RateLimit = "DVT_MCP_HTTP_RATE_LIMIT";
    public const string MaxRequestBytes = "DVT_MCP_HTTP_MAX_REQUEST_BYTES";
    public const string Port = "DVT_MCP_HTTP_PORT";
    public const string Resource = "DVT_MCP_HTTP_RESOURCE";
    public const string DataverseUrl = "DVT_MCP_HTTP_DATAVERSE_URL";
    public const string EnvironmentType = "DVT_MCP_HTTP_ENVIRONMENT_TYPE";
    public const string Authentication = "DVT_MCP_HTTP_AUTH";
    public const string ClientId = "DVT_MCP_HTTP_CLIENT_ID";
    public const string SecretReference = "DVT_MCP_HTTP_SECRET_REFERENCE";

    /// <summary>The standard variable of a user-assigned managed identity (set by the infrastructure).</summary>
    public const string AzureClientId = "AZURE_CLIENT_ID";

    /// <summary>The public Entra authority host.</summary>
    public static readonly Uri DefaultAuthorityHost = new("https://login.microsoftonline.com/");

    private static readonly AuthenticationKind[] AppOnlyKinds =
        [AuthenticationKind.ManagedIdentity, AuthenticationKind.ClientSecret, AuthenticationKind.FederatedCredential];

    /// <summary>Parses the settings.</summary>
    /// <param name="environment">The environment variables.</param>
    /// <param name="mcp">The MCP settings (for the write checks).</param>
    /// <returns>The settings.</returns>
    /// <exception cref="D365Exception">A setting is missing or invalid.</exception>
    public static HttpSettings Parse(IEnvironmentVariables environment, McpSettings mcp)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(mcp);
        var tenant = Required(environment, TenantId);
        var settings = new HttpSettings
        {
            TenantId = tenant,
            Audiences = Audiences(environment),
            AuthorityHost = OptionalHttpsUrl(environment, AuthorityHost) ?? DefaultAuthorityHost,
            RequiredRole = Optional(environment, RequiredRole),
            RequiredScope = Optional(environment, RequiredScope),
            WriteRole = Optional(environment, WriteRole),
            RateLimit = Number(environment, RateLimit, HttpSettings.DefaultRateLimit, 1, HttpSettings.MaxRateLimit),
            MaxRequestBodyBytes = Number(
                environment, MaxRequestBytes, HttpSettings.DefaultMaxRequestBytes, HttpSettings.MinRequestBytes, HttpSettings.MaxRequestBytes),
            Port = Number(environment, Port, HttpSettings.DefaultPort, 1, ushort.MaxValue),
            Resource = OptionalHttpsUrl(environment, Resource),
            DataverseUrl = OptionalHttpsUrl(environment, DataverseUrl) ?? throw Missing(DataverseUrl),
            EnvironmentType = Parse<EnvironmentType>(environment, EnvironmentType, Enum.GetValues<EnvironmentType>()) ?? throw Missing(EnvironmentType),
            Authentication = ParseAuthentication(environment, tenant),
        };
        CheckPermissions(settings, mcp);
        return settings;
    }

    private static AuthenticationSettings ParseAuthentication(IEnvironmentVariables environment, string tenant) => new()
    {
        Kind = Parse(environment, Authentication, AppOnlyKinds) ?? AuthenticationKind.ManagedIdentity,
        TenantId = tenant,
        ClientId = environment.Read(ClientId) ?? environment.Read(AzureClientId),
        SecretReference = environment.Read(SecretReference),
    };

    private static void CheckPermissions(HttpSettings settings, McpSettings mcp)
    {
        if (settings.RequiredRole is null && settings.RequiredScope is null)
        {
            throw new D365Exception(
                McpErrorKeys.HttpPermissionMissing, new TranslationArgument("role", RequiredRole), new TranslationArgument("scope", RequiredScope));
        }

        if (mcp.AllowWrite && settings.WriteRole is null)
        {
            throw new D365Exception(McpErrorKeys.HttpWriteRoleMissing, new TranslationArgument("variable", WriteRole));
        }
    }

    private static string Required(IEnvironmentVariables environment, string name) => Optional(environment, name) ?? throw Missing(name);

    private static string? Optional(IEnvironmentVariables environment, string name) =>
        environment.Read(name)?.Trim() is { Length: > 0 } value ? value : null;

    private static string[] Audiences(IEnvironmentVariables environment)
    {
        var audiences = Required(environment, Audience).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return audiences.Length > 0 ? audiences : throw Missing(Audience);
    }

    private static Uri? OptionalHttpsUrl(IEnvironmentVariables environment, string name)
    {
        var text = environment.Read(name);
        if (text is null)
        {
            return null;
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url : throw Invalid(name, text);
    }

    private static int Number(IEnvironmentVariables environment, string name, int fallback, int minimum, int maximum)
    {
        var text = environment.Read(name);
        if (text is null)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= minimum && number <= maximum
            ? number
            : throw Invalid(name, text);
    }

    private static T? Parse<T>(IEnvironmentVariables environment, string name, T[] allowed)
        where T : struct, Enum
    {
        var text = environment.Read(name);
        if (text is null)
        {
            return null;
        }

        var matches = allowed.Where(value => string.Equals(value.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0] : throw Invalid(name, text);
    }

    private static D365Exception Missing(string name) => new(McpErrorKeys.HttpSettingMissing, new TranslationArgument("variable", name));

    private static D365Exception Invalid(string name, string value) =>
        new(McpErrorKeys.HttpSettingInvalid, new TranslationArgument("variable", name), new TranslationArgument("value", value));
}
