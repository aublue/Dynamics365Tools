// SPDX-License-Identifier: MIT

using Acme.Texts;
using D365Tools.Runtime.I18n;
using D365Tools.Runtime.Plugins;

namespace Acme.Plugins;

/// <summary>
/// Base class of every plug-in of this project. It adds the translations of the project (generated from the
/// i18n folder) to the runtime texts, so keyed errors are translated into the language of the user.
/// </summary>
public abstract class ProjectPluginBase : PluginBase
{
    /// <inheritdoc />
    protected override void ConfigureServices(PluginServices services)
    {
        services.Add<ITranslationCatalog>(_ => TextCatalog.Instance);
    }
}
