// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Runtime.I18n;
using D365Tools.Scaffolding;

namespace D365Tools.Cli;

/// <summary>The folder commands start in; a seam so tests can place a project around it.</summary>
internal interface IWorkingDirectory
{
    /// <summary>Gets the current directory.</summary>
    string Path { get; }
}

/// <summary>The process working directory.</summary>
internal sealed class ProcessWorkingDirectory : IWorkingDirectory
{
    /// <inheritdoc/>
    public string Path => Directory.GetCurrentDirectory();
}

/// <summary>The <c>new</c> commands: scaffold plug-ins, custom APIs, form scripts, translation keys and PCF controls.</summary>
internal sealed class NewCommand
{
    private readonly CommandRunner _runner;
    private readonly IWorkingDirectory _workingDirectory;

    private readonly Option<bool> _dryRun = new("--dry-run") { Description = "Print the planned file operations and write nothing." };
    private readonly Option<string?> _root = new("--root") { Description = "Directory with d365tools.config.json (default: found upwards from the current directory)." };

    private readonly Argument<string> _pluginName = new("name") { Description = "PascalCase name of the plug-in; Plugin is appended." };
    private readonly Option<string> _table = new("--table") { Description = "Logical name of the table.", Required = true };
    private readonly Option<string> _message = new("--message") { Description = "Message of the step: " + string.Join(", ", PluginScaffolder.Messages) + ".", Required = true };
    private readonly Option<string> _stage = new("--stage") { Description = "Stage: PreValidation, PreOperation or PostOperation.", DefaultValueFactory = _ => "PreOperation" };
    private readonly Option<string> _mode = new("--mode") { Description = "Mode: Synchronous or Asynchronous (PostOperation only).", DefaultValueFactory = _ => PluginScaffolder.Synchronous };

    private readonly Argument<string> _uniqueName = new("unique-name") { Description = "Unique name with publisher prefix, for example acme_CalculateScore; it must be in the metadata snapshot and the configuration." };
    private readonly Option<string?> _displayName = new("--display-name") { Description = "Display name of the API." };
    private readonly Option<string?> _description = new("--description") { Description = "Description of the API." };

    private readonly Argument<string> _formTable = new("table") { Description = "Logical name of the table; it names the folder." };
    private readonly Argument<string> _form = new("form") { Description = "PascalCase name of the generated form type, for example AccountMainForm." };
    private readonly Argument<string> _scriptName = new("name") { Description = "PascalCase name of the script; Script is appended." };

    private readonly Argument<string> _key = new("key") { Description = "The dotted key, for example account.number.tooLong." };
    private readonly Option<string?> _en = new("--en") { Description = "English text." };
    private readonly Option<string?> _de = new("--de") { Description = "German text." };

    private readonly Argument<string> _namespace = new("namespace") { Description = "PascalCase namespace of the control, for example Acme." };
    private readonly Argument<string> _controlName = new("name") { Description = "PascalCase name of the control." };

    /// <summary>Creates the command.</summary>
    /// <param name="runner">Binds the handlers.</param>
    /// <param name="workingDirectory">The folder to search from.</param>
    public NewCommand(CommandRunner runner, IWorkingDirectory workingDirectory)
    {
        _runner = runner;
        _workingDirectory = workingDirectory;
    }

    /// <summary>Creates the <c>new</c> command.</summary>
    /// <returns>The command.</returns>
    public Command Create() => new("new", "Scaffold new artifacts of a project made from the template.")
    {
        Leaf("plugin", "Add a plug-in class with its step attribute, expectation and test.", [_pluginName], [_table, _message, _stage, _mode], Plugin),
        Leaf("custom-api", "Add the plug-in class and test of a custom API from the metadata snapshot.", [_uniqueName], [_displayName, _description], CustomApi),
        Leaf("form-script", "Add a form script with a test and register it in the form entry.", [_formTable, _form, _scriptName], [], FormScript),
        Leaf("i18n-key", "Add a translation key to every language file.", [_key], [_en, _de], I18nKey),
        Leaf("pcf", "Add a PCF control skeleton.", [_namespace, _controlName], [], Pcf),
    };

    private Command Leaf(string name, string description, Argument[] arguments, Option[] options, Func<CommandContext, ProjectContext, ScaffoldPlan> plan)
    {
        var command = new Command(name, description);
        foreach (var argument in arguments)
        {
            command.Add(argument);
        }

        foreach (var option in options)
        {
            command.Add(option);
        }

        command.Add(_dryRun);
        command.Add(_root);
        _runner.Bind(command, context => Task.FromResult(Run(context, plan)));
        return command;
    }

    private int Run(CommandContext context, Func<CommandContext, ProjectContext, ScaffoldPlan> planner)
    {
        var root = ProjectRoot.Find(_workingDirectory.Path, context.Result.GetValue(_root));
        var project = ProjectContext.Open(new DiskProjectFiles(root));
        var plan = planner(context, project);
        var dryRun = context.Result.GetValue(_dryRun);
        if (!dryRun)
        {
            plan.Apply();
        }

        var output = context.Output;
        output.Result(
            new NewDocument(dryRun, plan.Operations.Select(operation => new NewOperation(operation.Action.ToString().ToLowerInvariant(), operation.Path)).ToArray()),
            writer =>
            {
                foreach (var operation in plan.Operations)
                {
                    writer.WriteLine(output.Text(KeyFor(operation.Action, dryRun), new TranslationArgument("path", operation.Path)));
                }
            });
        return ExitCodes.Success;
    }

    private static TranslationKey KeyFor(FileAction action, bool dryRun) => (action, dryRun) switch
    {
        (FileAction.Create, false) => CliKeys.NewCreated,
        (FileAction.Create, true) => CliKeys.NewWouldCreate,
        (_, false) => CliKeys.NewEdited,
        _ => CliKeys.NewWouldEdit,
    };

    private ScaffoldPlan Plugin(CommandContext context, ProjectContext project) => PluginScaffolder.Plan(
        new PluginRequest(
            context.Result.GetRequiredValue(_pluginName),
            context.Result.GetRequiredValue(_table),
            context.Result.GetRequiredValue(_message),
            context.Result.GetRequiredValue(_stage),
            context.Result.GetRequiredValue(_mode)),
        project);

    private ScaffoldPlan CustomApi(CommandContext context, ProjectContext project) => CustomApiScaffolder.Plan(
        new CustomApiRequest(context.Result.GetRequiredValue(_uniqueName), context.Result.GetValue(_displayName), context.Result.GetValue(_description)),
        project);

    private ScaffoldPlan FormScript(CommandContext context, ProjectContext project) => FormScriptScaffolder.Plan(
        new FormScriptRequest(
            context.Result.GetRequiredValue(_formTable),
            context.Result.GetRequiredValue(_form),
            context.Result.GetRequiredValue(_scriptName)),
        project);

    private ScaffoldPlan I18nKey(CommandContext context, ProjectContext project)
    {
        var texts = new Dictionary<string, string>();
        AddText(texts, "en", context.Result.GetValue(_en));
        AddText(texts, "de", context.Result.GetValue(_de));
        return I18nKeyScaffolder.Plan(new I18nKeyRequest(context.Result.GetRequiredValue(_key), texts), project);
    }

    private ScaffoldPlan Pcf(CommandContext context, ProjectContext project) => PcfScaffolder.Plan(
        new PcfRequest(context.Result.GetRequiredValue(_namespace), context.Result.GetRequiredValue(_controlName)),
        project);

    private static void AddText(Dictionary<string, string> texts, string language, string? text)
    {
        if (text is not null)
        {
            texts[language] = text;
        }
    }
}

/// <summary>Result of a <c>new</c> command.</summary>
/// <param name="DryRun">Whether nothing was written.</param>
/// <param name="Operations">The file operations, planned or done.</param>
internal sealed record NewDocument(bool DryRun, NewOperation[] Operations);

/// <summary>One file operation of a <c>new</c> command.</summary>
/// <param name="Action">The action: <c>create</c> or <c>edit</c>.</param>
/// <param name="Path">The path relative to the project root.</param>
internal sealed record NewOperation(string Action, string Path);
