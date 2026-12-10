// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// The language of a user from the user interface language of their user settings. The row is read on the first
/// call only (one retrieve of one column) and the result is kept, so create one provider per execution. When the
/// settings cannot be read, the warning is logged and no language is returned, so the fallback language applies.
/// </summary>
public sealed class UserSettingsLanguageProvider : ILanguageProvider
{
    // The runtime cannot depend on a project's generated model, so the two schema names of this one generic
    // lookup are spelled out here.
    private const string UserSettingsTable = "usersettings";
    private const string UiLanguageColumn = "uilanguageid";

    private readonly Func<IOrganizationService> _service;
    private readonly Guid _userId;
    private readonly IPluginLog _log;
    private bool _resolved;
    private string? _language;

    /// <summary>Creates the provider.</summary>
    /// <param name="service">Returns the service used for the lookup; called only when a language is needed.</param>
    /// <param name="userId">The user whose settings are read.</param>
    /// <param name="log">Receives a warning when the settings cannot be read.</param>
    public UserSettingsLanguageProvider(Func<IOrganizationService> service, Guid userId, IPluginLog log)
    {
        _service = Guard.NotNull(service);
        _userId = userId;
        _log = Guard.NotNull(log);
    }

    /// <inheritdoc />
    public string? GetLanguage()
    {
        if (!_resolved)
        {
            _language = Resolve();
            _resolved = true;
        }

        return _language;
    }

    private string? Resolve()
    {
        try
        {
            var settings = _service().Retrieve(UserSettingsTable, _userId, new ColumnSet(UiLanguageColumn));
            return settings.Attributes.TryGetValue(UiLanguageColumn, out var value) && value is int lcid
                ? LanguageTags.FromLcid(lcid)
                : null;
        }
#pragma warning disable CA1031 // Any failure only means the fallback language; the cause is logged.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _log.LogWarning("plugin.languageUnavailable", exception, new LogProperty("userId", _userId));
            return null;
        }
    }
}
