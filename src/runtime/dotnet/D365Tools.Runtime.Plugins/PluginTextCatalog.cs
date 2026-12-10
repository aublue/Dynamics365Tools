// SPDX-License-Identifier: MIT

using D365Tools.Runtime.I18n;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Every text of the plug-in runtime in every language, as the catalog of a translator. Same shape as a generated
/// catalog.
/// </summary>
/// <remarks>
/// TODO: hand-written because the runtime cannot read the i18n resource files at run time and no runtime i18n
/// source exists yet. Switch to the generated catalog once the texts live in resource files.
/// </remarks>
public static class PluginTextCatalog
{
    /// <summary>The default and fallback language.</summary>
    public const string DefaultLanguage = "en";

    /// <summary>Gets the catalog with every text in every language.</summary>
    public static ITranslationCatalog Instance { get; } = new InMemoryTranslationCatalog(CreateEntries());

    private static TranslationEntry[] CreateEntries()
    {
        return new[]
        {
            new TranslationEntry("en", PluginTextKeys.Plugin.Unexpected, "An unexpected error occurred. Contact your administrator and quote the correlation id {correlationId}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Unexpected, "Ein unerwarteter Fehler ist aufgetreten. Wenden Sie sich an Ihren Administrator und nennen Sie die Korrelations-ID {correlationId}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Message, "The plug-in expects the message {expected} but runs for {actual}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Message, "Das Plug-in erwartet die Nachricht {expected}, läuft aber für {actual}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Step, "The plug-in is registered for {expected} but runs for {actual}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Step, "Das Plug-in ist für {expected} registriert, läuft aber für {actual}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Stage, "The plug-in expects the stage {expected} but runs in {actual}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Stage, "Das Plug-in erwartet die Phase {expected}, läuft aber in {actual}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Mode, "The plug-in expects the execution mode {expected} but runs in {actual}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Mode, "Das Plug-in erwartet den Ausführungsmodus {expected}, läuft aber im Modus {actual}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Entity, "The plug-in expects the table {expected} but runs for {actual}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Entity, "Das Plug-in erwartet die Tabelle {expected}, läuft aber für {actual}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Target, "The plug-in expects a target, but none was passed."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Target, "Das Plug-in erwartet ein Ziel, es wurde aber keines übergeben."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.PreImage, "The plug-in expects the pre-image {name}, but the step does not provide it."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.PreImage, "Das Plug-in erwartet das Pre-Image {name}, der Schritt stellt es aber nicht bereit."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.PostImage, "The plug-in expects the post-image {name}, but the step does not provide it."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.PostImage, "Das Plug-in erwartet das Post-Image {name}, der Schritt stellt es aber nicht bereit."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Depth, "The call depth {actual} exceeds the maximum of {maximum}."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Depth, "Die Aufruftiefe {actual} überschreitet das Maximum von {maximum}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.Reentrant, "The plug-in was triggered by its own operation."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.Reentrant, "Das Plug-in wurde durch seine eigene Operation ausgelöst."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.ChangedAny, "None of the columns {columns} was changed."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.ChangedAny, "Keine der Spalten {columns} wurde geändert."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Expect.ChangedAll, "Not all of the columns {columns} were changed."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Expect.ChangedAll, "Nicht alle Spalten {columns} wurden geändert."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Target.Missing, "No target was passed to the plug-in."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Target.Missing, "Dem Plug-in wurde kein Ziel übergeben."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Target.NotRow, "The target of the plug-in is a reference, not a row."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Target.NotRow, "Das Ziel des Plug-ins ist ein Verweis, keine Zeile."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Target.WrongTable, "The target belongs to the table {actual}, but {expected} was expected."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Target.WrongTable, "Das Ziel gehört zur Tabelle {actual}, erwartet wurde aber {expected}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.PreImage.Missing, "The pre-image {name} is not available."),
            new TranslationEntry("de", PluginTextKeys.Plugin.PreImage.Missing, "Das Pre-Image {name} ist nicht vorhanden."),
            new TranslationEntry("en", PluginTextKeys.Plugin.PostImage.Missing, "The post-image {name} is not available."),
            new TranslationEntry("de", PluginTextKeys.Plugin.PostImage.Missing, "Das Post-Image {name} ist nicht vorhanden."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Image.WrongTable, "The image {name} belongs to the table {actual}, but {expected} was expected."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Image.WrongTable, "Das Image {name} gehört zur Tabelle {actual}, erwartet wurde aber {expected}."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Input.Missing, "The input parameter {name} is missing."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Input.Missing, "Der Eingabeparameter {name} fehlt."),
            new TranslationEntry("en", PluginTextKeys.Plugin.Input.WrongType, "The input parameter {name} has the type {actual}, but {expected} was expected."),
            new TranslationEntry("de", PluginTextKeys.Plugin.Input.WrongType, "Der Eingabeparameter {name} hat den Typ {actual}, erwartet wurde aber {expected}."),
        };
    }
}
