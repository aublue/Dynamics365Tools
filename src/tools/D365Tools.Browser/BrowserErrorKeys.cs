// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Browser;

/// <summary>
/// Error keys of the browser component. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.
/// </summary>
public static class BrowserErrorKeys
{
    /// <summary>No Node.js was found for the Playwright driver. Placeholder: <c>{variable}</c>.</summary>
    public static readonly TranslationKey NodeMissing = new("browser.driver.nodeMissing");

    /// <summary>The pinned Firefox build is not installed. Placeholder: <c>{command}</c>.</summary>
    public static readonly TranslationKey NotInstalled = new("browser.firefox.notInstalled");

    /// <summary>Installing Firefox failed. Placeholder: <c>{code}</c>.</summary>
    public static readonly TranslationKey InstallFailed = new("browser.firefox.installFailed");

    /// <summary>The browser could not be started.</summary>
    public static readonly TranslationKey StartFailed = new("browser.firefox.startFailed");

    /// <summary>The authentication kind has no browser sign-in yet. Placeholder: <c>{kind}</c>.</summary>
    public static readonly TranslationKey AuthenticationUnsupported = new("browser.authentication.unsupported");

    /// <summary>The page could not be opened. Placeholder: <c>{page}</c>.</summary>
    public static readonly TranslationKey NavigationFailed = new("browser.page.navigationFailed");

    /// <summary>The page did not become ready in time. Placeholder: <c>{seconds}</c>.</summary>
    public static readonly TranslationKey Timeout = new("browser.page.timeout");

    /// <summary>The element to capture is not on the page. Placeholder: <c>{element}</c>.</summary>
    public static readonly TranslationKey ElementNotFound = new("browser.page.elementNotFound");

    /// <summary>A part of the target is not a valid name or id. Placeholders: <c>{part}</c>, <c>{value}</c>.</summary>
    public static readonly TranslationKey TargetInvalid = new("browser.target.invalid");

    /// <summary>A target option does not fit the target kind. Placeholders: <c>{part}</c>, <c>{kind}</c>.</summary>
    public static readonly TranslationKey TargetPartUnsupported = new("browser.target.partUnsupported");

    /// <summary>The language is not provisioned. Placeholder: <c>{language}</c>.</summary>
    public static readonly TranslationKey LanguageNotProvisioned = new("browser.language.notProvisioned");

    /// <summary>Reading or switching the user's language failed. Placeholder: <c>{status}</c>.</summary>
    public static readonly TranslationKey LanguageFailed = new("browser.language.failed");

    /// <summary>The image cannot be made small enough. Placeholder: <c>{bytes}</c>.</summary>
    public static readonly TranslationKey ImageTooLarge = new("browser.image.tooLarge");

    /// <summary>The data is not a PNG image.</summary>
    public static readonly TranslationKey ImageInvalid = new("browser.image.invalid");
}
