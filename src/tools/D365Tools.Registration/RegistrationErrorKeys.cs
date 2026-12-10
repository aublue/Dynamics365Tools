// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Registration;

/// <summary>
/// Error keys of the registration manifest. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.
/// </summary>
public static class RegistrationErrorKeys
{
    /// <summary>The assembly file does not exist. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey AssemblyNotFound = new("registration.assembly.notFound");

    /// <summary>The file is not a .NET assembly. Placeholders: <c>{path}</c>, <c>{reason}</c>.</summary>
    public static readonly TranslationKey AssemblyInvalid = new("registration.assembly.invalid");

    /// <summary>An attribute holds a value the manifest does not know. Placeholders: <c>{type}</c>, <c>{name}</c>, <c>{value}</c>.</summary>
    public static readonly TranslationKey ValueUnknown = new("registration.attribute.valueUnknown");

    /// <summary>Two steps of a type have the same id. Placeholders: <c>{type}</c>, <c>{step}</c>.</summary>
    public static readonly TranslationKey StepDuplicate = new("registration.step.duplicate");

    /// <summary>An image names a step the type does not declare. Placeholders: <c>{type}</c>, <c>{image}</c>, <c>{step}</c>.</summary>
    public static readonly TranslationKey ImageStepUnknown = new("registration.image.stepUnknown");
}
