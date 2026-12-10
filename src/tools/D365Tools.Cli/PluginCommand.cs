// SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Registration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>The <c>plugin</c> commands: <c>plugin manifest</c> writes or checks the registration manifest of an assembly.</summary>
internal sealed class PluginCommand
{
    private readonly CommandRunner _runner;

    private readonly Argument<string> _assembly = new("assembly") { Description = "The compiled plug-in assembly (.dll); it is read, never run." };
    private readonly Option<string?> _out = new("--out") { Description = "The manifest file, for example registration.json (default: standard output)." };
    private readonly Option<bool> _check = new("--check") { Description = "Compare with the --out file instead of writing; exit code 1 when it differs." };

    /// <summary>Creates the command.</summary>
    /// <param name="runner">Binds the handler.</param>
    public PluginCommand(CommandRunner runner)
    {
        _runner = runner;
    }

    /// <summary>Creates the <c>plugin</c> command.</summary>
    /// <returns>The command.</returns>
    public Command Create()
    {
        var manifest = new Command("manifest", "Write the registration manifest of a plug-in assembly from its registration attributes.") { _assembly, _out, _check };
        _runner.Bind(manifest, Run);
        return new Command("plugin", "Plug-in registration.") { manifest };
    }

    private Task<int> Run(CommandContext context)
    {
        var assembly = context.Result.GetRequiredValue(_assembly);
        var target = context.Result.GetValue(_out);
        var check = context.Result.GetValue(_check);
        if (check && target is null)
        {
            throw new D365Exception(CliKeys.UsageCheckNeedsOut);
        }

        var manifest = PluginManifestReader.Read(assembly);
        var text = ManifestJson.Serialize(manifest);
        if (target is null)
        {
            context.Output.Out.Write(text);
            return Task.FromResult(ExitCodes.Success);
        }

        return Task.FromResult(check ? Check(context.Output, manifest, text, target) : Write(context.Output, manifest, text, target));
    }

    private static int Write(CliOutput output, PluginManifest manifest, string text, string target)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(target))!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(target, text);
        output.Result(ManifestDocument.From(manifest, target, upToDate: null));
        return ExitCodes.Success;
    }

    private static int Check(CliOutput output, PluginManifest manifest, string text, string target)
    {
        var upToDate = File.Exists(target) && ManifestJson.AreEqual(File.ReadAllText(target), text);
        var document = ManifestDocument.From(manifest, target, upToDate);
        var key = upToDate ? CliKeys.ManifestUpToDate : CliKeys.ManifestOutdated;
        output.Result(document, writer => writer.WriteLine(output.Text(key, document.Arguments())));
        return upToDate ? ExitCodes.Success : ExitCodes.Failure;
    }
}

/// <summary>Result of <c>plugin manifest --out</c>.</summary>
/// <param name="Path">The manifest file.</param>
/// <param name="PluginTypes">The number of plug-in types.</param>
/// <param name="Steps">The number of steps.</param>
/// <param name="CustomApis">The number of custom APIs.</param>
/// <param name="UpToDate">With <c>--check</c>: whether the file matches; otherwise <see langword="null"/>.</param>
internal sealed record ManifestDocument(string Path, int PluginTypes, int Steps, int CustomApis, bool? UpToDate)
{
    /// <summary>Summarizes a manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="path">The manifest file.</param>
    /// <param name="upToDate">The check result, if checked.</param>
    /// <returns>The document.</returns>
    public static ManifestDocument From(PluginManifest manifest, string path, bool? upToDate) =>
        new(path, manifest.PluginTypes.Count, manifest.PluginTypes.Sum(type => type.Steps.Count), manifest.CustomApis.Count, upToDate);

    /// <summary>The placeholder values of the text messages.</summary>
    /// <returns>The arguments.</returns>
    public TranslationArgument[] Arguments() =>
    [
        new("path", Path),
        new("pluginTypes", PluginTypes),
        new("steps", Steps),
        new("customApis", CustomApis),
    ];
}
