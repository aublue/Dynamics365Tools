// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm.Push;

/// <summary>A plug-in assembly row.</summary>
/// <param name="Id">The id.</param>
/// <param name="Name">The name.</param>
/// <param name="Version">The version.</param>
/// <param name="Culture">The culture.</param>
/// <param name="PublicKeyToken">The public key token.</param>
/// <param name="ContentHash">The SHA-256 of the content; <see langword="null"/> when unknown (not compared).</param>
internal sealed record AssemblyRow(Guid Id, string Name, string Version, string Culture, string? PublicKeyToken, string? ContentHash);

/// <summary>A plug-in type row.</summary>
/// <param name="Id">The id.</param>
/// <param name="TypeName">The full type name.</param>
internal sealed record TypeRow(Guid Id, string TypeName);

/// <summary>A step row, with message and table by name.</summary>
internal sealed record StepRow(
    Guid Id,
    Guid TypeId,
    string Name,
    string? Description,
    string Message,
    string? Table,
    int Stage,
    int Mode,
    int Rank,
    string? FilteringAttributes,
    bool AsyncAutoDelete);

/// <summary>A step image row.</summary>
internal sealed record ImageRow(Guid Id, Guid StepId, string Name, string Alias, int Type, string MessageProperty, string? Attributes);

/// <summary>The registration of one assembly, desired (from the manifest) or actual (from the environment).</summary>
/// <param name="Assembly">The assembly; <see langword="null"/> when it is not registered.</param>
/// <param name="Types">The plug-in types.</param>
/// <param name="Steps">The steps.</param>
/// <param name="Images">The images.</param>
internal sealed record RegistrationState(AssemblyRow? Assembly, IReadOnlyList<TypeRow> Types, IReadOnlyList<StepRow> Steps, IReadOnlyList<ImageRow> Images)
{
    private static readonly Dictionary<string, int> _stages = new(StringComparer.Ordinal)
    {
        ["preValidation"] = 10,
        ["preOperation"] = 20,
        ["mainOperation"] = 30,
        ["postOperation"] = 40,
    };

    private static readonly Dictionary<string, int> _imageTypes = new(StringComparer.Ordinal) { ["pre"] = 0, ["post"] = 1, ["both"] = 2 };

    /// <summary>The desired registration of a manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="content">The built assembly; <see langword="null"/> to leave the content out of the comparison.</param>
    /// <returns>The state.</returns>
    /// <exception cref="D365Exception">A step uses a setting that cannot be resolved yet (<see cref="AlmErrorKeys.SettingUnsupported"/>).</exception>
    public static RegistrationState FromManifest(PluginManifest manifest, byte[]? content)
    {
        var assembly = manifest.Assembly;
        var steps = manifest.PluginTypes.SelectMany(type => type.Steps.Select(step => (Type: type, Step: step))).ToList();
        steps.ForEach(pair => RequireSupported(pair.Step));
        return new RegistrationState(
            new AssemblyRow(assembly.Id, assembly.Name, assembly.Version, assembly.Culture, assembly.PublicKeyToken, content is null ? null : Hash(content)),
            manifest.PluginTypes.Select(type => new TypeRow(type.Id, type.TypeName)).ToList(),
            steps.Select(pair => ToRow(pair.Type.Id, pair.Step)).ToList(),
            steps.SelectMany(pair => pair.Step.Images.Select(image => ToRow(pair.Step.Id, image))).ToList());
    }

    /// <summary>The SHA-256 of assembly content, lower-case hex.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The hash.</returns>
    public static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Joins column names the way the platform stores them; none gives <see langword="null"/>.</summary>
    /// <param name="columns">The columns.</param>
    /// <returns>The joined value.</returns>
    public static string? JoinColumns(IReadOnlyList<string>? columns) => columns is { Count: > 0 } ? string.Join(",", columns) : null;

    private static void RequireSupported(StepEntry step)
    {
        var setting = step.RunAs != "callingUser" ? "runAs" : step.ConfigurationKey is not null ? "configurationKey" : null;
        if (setting is not null)
        {
            throw new D365Exception(AlmErrorKeys.SettingUnsupported, new TranslationArgument("step", step.Name), new TranslationArgument("setting", setting));
        }
    }

    private static StepRow ToRow(Guid typeId, StepEntry step) =>
        new(
            step.Id,
            typeId,
            step.Name,
            step.Description,
            step.Message,
            step.Table,
            _stages[step.Stage],
            step.Mode == "asynchronous" ? 1 : 0,
            step.ExecutionOrder,
            JoinColumns(step.FilteringAttributes),
            step.AsyncAutoDelete);

    private static ImageRow ToRow(Guid stepId, ImageEntry image) =>
        new(image.Id, stepId, image.Name, image.EntityAlias, _imageTypes[image.Type], image.MessagePropertyName, JoinColumns(image.Attributes));
}
