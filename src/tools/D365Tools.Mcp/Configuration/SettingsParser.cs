// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.Connection.Platform;
using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Configuration;

/// <summary>
/// Reads <see cref="McpSettings"/> from environment variables (<c>DVT_MCP_*</c>) and command-line arguments
/// (<c>--name value</c> or <c>--name=value</c>); arguments win over the environment. Lists are comma-separated.
/// </summary>
public static class SettingsParser
{
    private const string Profile = "profile";
    private const string Toolsets = "toolsets";
    private const string AllowWrite = "allow-write";
    private const string AllowProductionWrite = "allow-production-write";
    private const string RowLimit = "row-limit";
    private const string ResponseBudget = "response-budget";
    private const string AllowTables = "allow-tables";
    private const string DenyTables = "deny-tables";
    private const string DenyColumns = "deny-columns";
    private const string NoDefaultDeny = "no-default-deny";
    private const string MetadataSnapshot = "metadata-snapshot";
    private const string MetadataTtl = "metadata-ttl";
    private const string MetadataDiskCache = "metadata-disk-cache";
    private const string NoQueryValidation = "no-query-validation";
    private const string WriteRateLimit = "write-rate-limit";
    private const string ProjectRoot = "project-root";
    private const string ScreenshotBudget = "screenshot-budget";
    private const string ScreenshotRateLimit = "screenshot-rate-limit";
    private const string AllowProductionScreenshots = "allow-production-screenshots";
    private const string BrowserHostAddress = "browser-host-address";
    private const string BrowserIdleTimeout = "browser-idle-timeout";
    private const string BrowserMemoryLimit = "browser-memory-limit";

    private static readonly string[] Flags = [AllowWrite, AllowProductionWrite, NoDefaultDeny, MetadataDiskCache, NoQueryValidation, AllowProductionScreenshots];

    private static readonly string[] Names =
    [
        Profile, Toolsets, AllowWrite, AllowProductionWrite, RowLimit, ResponseBudget, AllowTables, DenyTables, DenyColumns, NoDefaultDeny,
        MetadataSnapshot, MetadataTtl, MetadataDiskCache, NoQueryValidation, WriteRateLimit, ProjectRoot, ScreenshotBudget, ScreenshotRateLimit,
        AllowProductionScreenshots, BrowserHostAddress, BrowserIdleTimeout, BrowserMemoryLimit,
    ];

    /// <summary>Gets the environment variable that backs an option, for example <c>DVT_MCP_ROW_LIMIT</c>.</summary>
    /// <param name="option">The option name without dashes.</param>
    /// <returns>The variable name.</returns>
    public static string VariableOf(string option) =>
        "DVT_MCP_" + (option ?? throw new ArgumentNullException(nameof(option))).Replace('-', '_').ToUpperInvariant();

    /// <summary>Parses the settings.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="environment">The environment variables.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="D365Exception">An option is unknown, lacks a value or has an invalid value, or no profile is set.</exception>
    public static McpSettings Parse(IReadOnlyList<string> args, IEnvironmentVariables environment)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(environment);
        var values = ReadEnvironment(environment);
        ReadArguments(args, values);
        return Build(values);
    }

    private static Dictionary<string, string> ReadEnvironment(IEnvironmentVariables environment)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in Names)
        {
            var value = environment.Read(VariableOf(name));
            if (value is not null)
            {
                values[name] = value;
            }
        }

        return values;
    }

    private static void ReadArguments(IReadOnlyList<string> args, Dictionary<string, string> values)
    {
        for (var index = 0; index < args.Count; index++)
        {
            var (name, inlineValue) = SplitOption(args[index]);
            if (Flags.Contains(name))
            {
                values[name] = inlineValue ?? "true";
                continue;
            }

            var value = inlineValue ?? NextValue(args, ++index, name);
            values[name] = value;
        }
    }

    private static (string Name, string? Value) SplitOption(string argument)
    {
        var parts = argument.StartsWith("--", StringComparison.Ordinal) ? argument[2..].Split('=', 2) : [];
        if (parts.Length == 0 || !Names.Contains(parts[0]))
        {
            throw new D365Exception(McpErrorKeys.SettingUnknown, new TranslationArgument("option", argument));
        }

        return (parts[0], parts.Length > 1 ? parts[1] : null);
    }

    private static string NextValue(IReadOnlyList<string> args, int index, string name)
    {
        if (index >= args.Count || args[index].StartsWith("--", StringComparison.Ordinal))
        {
            throw new D365Exception(McpErrorKeys.SettingValueMissing, new TranslationArgument("option", "--" + name));
        }

        return args[index];
    }

    private static McpSettings Build(Dictionary<string, string> values)
    {
        var profile = values.GetValueOrDefault(Profile)?.Trim();
        if (string.IsNullOrEmpty(profile))
        {
            throw new D365Exception(McpErrorKeys.ProfileMissing);
        }

        return new McpSettings
        {
            ProfileName = profile,
            Toolsets = ParseToolsets(values),
            AllowWrite = ParseFlag(values, AllowWrite),
            AllowProductionWrite = ParseFlag(values, AllowProductionWrite),
            WriteRateLimit = ParseNumber(values, WriteRateLimit, McpSettings.DefaultWriteRateLimit, 1, McpSettings.MaxWriteRateLimit),
            RowLimit = ParseNumber(values, RowLimit, McpSettings.DefaultRowLimit, 1, McpSettings.MaxRowLimit),
            ResponseBudget = ParseNumber(
                values, ResponseBudget, McpSettings.DefaultResponseBudget, McpSettings.MinResponseBudget, McpSettings.MaxResponseBudget),
            Access = ParseAccess(values),
            MetadataSnapshot = ParsePath(values, MetadataSnapshot),
            MetadataTtl = ParseNumber(values, MetadataTtl, McpSettings.DefaultMetadataTtl, 0, McpSettings.MaxMetadataTtl),
            MetadataDiskCache = ParseFlag(values, MetadataDiskCache),
            ValidateQueries = !ParseFlag(values, NoQueryValidation),
            ProjectRoot = ParsePath(values, ProjectRoot),
            ScreenshotBudget = ParseNumber(
                values, ScreenshotBudget, McpSettings.DefaultScreenshotBudget, McpSettings.MinScreenshotBudget, McpSettings.MaxScreenshotBudget),
            ScreenshotRateLimit = ParseNumber(values, ScreenshotRateLimit, McpSettings.DefaultScreenshotRateLimit, 1, McpSettings.MaxScreenshotRateLimit),
            AllowProductionScreenshots = ParseFlag(values, AllowProductionScreenshots),
            BrowserHostAddress = ParseAddress(values),
            BrowserIdleTimeout = ParseNumber(values, BrowserIdleTimeout, McpSettings.DefaultBrowserIdleTimeout, 30, 3600),
            BrowserMemoryLimit = ParseNumber(values, BrowserMemoryLimit, McpSettings.DefaultBrowserMemoryLimit, 256, 16_384),
        };
    }

    private static System.Net.IPAddress? ParseAddress(Dictionary<string, string> values)
    {
        if (!values.TryGetValue(BrowserHostAddress, out var text))
        {
            return null;
        }

        return System.Net.IPAddress.TryParse(text.Trim(), out var address) ? address : throw Invalid(BrowserHostAddress, text);
    }

    private static HashSet<Toolset> ParseToolsets(Dictionary<string, string> values)
    {
        if (!values.TryGetValue(Toolsets, out var text))
        {
            return [Toolset.Data];
        }

        var toolsets = new HashSet<Toolset>();
        foreach (var item in SplitList(text))
        {
            var toolset = Enum.GetValues<Toolset>()
                .Where(candidate => string.Equals(candidate.ToString(), item, StringComparison.OrdinalIgnoreCase))
                .Cast<Toolset?>()
                .FirstOrDefault() ?? throw Invalid(Toolsets, item);
            toolsets.Add(toolset);
        }

        return toolsets;
    }

    private static bool ParseFlag(Dictionary<string, string> values, string name)
    {
        if (!values.TryGetValue(name, out var text))
        {
            return false;
        }

        return text.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" => true,
            "false" or "0" or "no" => false,
            _ => throw Invalid(name, text),
        };
    }

    private static int ParseNumber(Dictionary<string, string> values, string name, int fallback, int minimum, int maximum)
    {
        if (!values.TryGetValue(name, out var text))
        {
            return fallback;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < minimum || number > maximum)
        {
            throw Invalid(name, text);
        }

        return number;
    }

    private static string? ParsePath(Dictionary<string, string> values, string name)
    {
        if (!values.TryGetValue(name, out var text))
        {
            return null;
        }

        var path = text.Trim();
        return path.Length > 0 ? path : throw Invalid(name, text);
    }

    private static AccessPolicy ParseAccess(Dictionary<string, string> values)
    {
        var defaults = !ParseFlag(values, NoDefaultDeny);
        IEnumerable<string> List(string name) => SplitList(values.GetValueOrDefault(name) ?? string.Empty);
        return new AccessPolicy(
            List(AllowTables),
            (defaults ? AccessPolicy.DefaultDeniedTables : []).Concat(List(DenyTables)),
            (defaults ? AccessPolicy.DefaultDeniedColumns : []).Concat(List(DenyColumns)));
    }

    private static string[] SplitList(string text) =>
        text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static D365Exception Invalid(string option, string value) =>
        new(McpErrorKeys.SettingInvalid, new TranslationArgument("option", "--" + option), new TranslationArgument("value", value));
}
