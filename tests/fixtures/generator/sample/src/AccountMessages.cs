// SPDX-License-Identifier: AGPL-3.0-only

using Acme.Texts;
using D365Tools.Runtime.I18n;
using static Acme.Texts.TextKeys;

namespace Acme.Sample;

/// <summary>
/// Uses generated keys the way back-end code does. The unused-key check scans this file, and the contract tests
/// compile it together with the expected C# output.
/// </summary>
public static class AccountMessages
{
    /// <summary>Gets the key with its full path.</summary>
    public static TranslationKey NameRequired => TextKeys.Account.Validation.NameRequired;

    /// <summary>Gets the key through <c>using static</c>.</summary>
    public static TranslationKey CreditLimit => Account.Validation.CreditLimit;

    /// <summary>Gets a key whose text needs escaping in generated code.</summary>
    public static TranslationKey Title => Form.Title;
}
