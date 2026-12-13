// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions;
using D365Tools.Solutions.Customizing;

namespace D365Tools.Cli;

/// <summary>The <c>solution</c> commands: normalize, version, mapping and normalize-zip. All work offline on files.</summary>
internal sealed class SolutionCommands
{
    private readonly CommandRunner _runner;

    private readonly Argument<string> _folder = new("folder") { Description = "The unpacked solution folder." };
    private readonly Argument<string> _zip = new("zip") { Description = "The solution zip file." };
    private readonly Argument<string> _outFile = new("out-file") { Description = "The mapping file to write." };
    private readonly Option<bool> _check = new("--check") { Description = "Report only; exit code 1 when a file would change." };
    private readonly Option<string?> _set = new("--set") { Description = "Set the version, x.y.z.w." };
    private readonly Option<string?> _bump = new("--bump") { Description = "Increase major, minor, build or revision." };
    private readonly Option<string> _solutionFolder = new("--solution-folder") { Description = "The unpacked solution folder.", Required = true };
    private readonly Option<string[]> _plugins = new("--plugin-assembly") { Description = "A built plug-in assembly as name=path; repeatable." };
    private readonly Option<string?> _webResources = new("--webresources") { Description = "The web resource build output folder with registration-summary.json." };
    private readonly Option<string> _table = new("--table") { Description = "The table logical name.", Required = true };
    private readonly Option<string?> _ribbonFile = new("--set") { Description = "A RibbonDiffXml file to check and write into the folder." };
    private readonly Option<string?> _view = new("--view") { Description = "The id or name of one view to show." };
    private readonly Option<string?> _form = new("--form") { Description = "The id or name of one form to show." };

    /// <summary>Creates the commands.</summary>
    /// <param name="runner">Binds the handlers.</param>
    public SolutionCommands(CommandRunner runner)
    {
        _runner = runner;
        _bump.AcceptOnlyFromAmong("major", "minor", "build", "revision");
    }

    /// <summary>Creates the <c>solution</c> command.</summary>
    /// <returns>The command with its subcommands.</returns>
    public Command Create() =>
        new("solution", "Work on unpacked solution source and solution zips.")
        {
            Build("normalize", "Normalize the XML files of an unpacked solution (preliminary).", Normalize, [_folder], [_check]),
            Build("version", "Set or bump the solution version in Other/Solution.xml.", Version, [_folder], [_set, _bump]),
            Build("mapping", "Write the pack mapping file for built plug-in assemblies and web resources.", Mapping, [_outFile], [_solutionFolder, _plugins, _webResources]),
            Build("normalize-zip", "Make a solution zip byte-reproducible.", NormalizeZip, [_zip], [_check]),
            Build("ribbon", "Show the ribbon of a table in an unpacked solution, or check a RibbonDiffXml file and write it there.", Ribbon, [_folder], [_table, _ribbonFile, _check]),
            Build("view", "List and check the system views of a table in an unpacked solution, or show one view.", View, [_folder], [_table, _view]),
            Build("form", "List and check the forms of a table in an unpacked solution, or show the layout of one form as a map.", Form, [_folder], [_table, _form]),
        };

    private Command Build(string name, string description, Func<CommandContext, Task<int>> handler, Argument[] arguments, Option[] options)
    {
        var command = new Command(name, description);
        foreach (var argument in arguments)
        {
            command.Arguments.Add(argument);
        }

        foreach (var option in options)
        {
            command.Options.Add(option);
        }

        _runner.Bind(command, handler);
        return command;
    }

    private Task<int> Normalize(CommandContext context)
    {
        var check = context.Result.GetValue(_check);
        var result = SolutionNormalizer.Normalize(context.Result.GetValue(_folder)!, check);
        context.Output.Result(
            new NormalizeDocument(result.FilesChecked, result.Changed, check),
            check ? writer => result.Changed.ToList().ForEach(file => writer.WriteLine("would change " + file)) : null);
        return Task.FromResult(check && result.Changed.Count > 0 ? ExitCodes.Failure : ExitCodes.Success);
    }

    private Task<int> Version(CommandContext context)
    {
        var set = context.Result.GetValue(_set);
        var bump = context.Result.GetValue(_bump);
        if ((set is null) == (bump is null))
        {
            throw Usage("exactly one of --set and --bump is required");
        }

        var folder = context.Result.GetValue(_folder)!;
        var change = set is not null
            ? SolutionManifest.SetVersion(folder, SolutionVersion.Parse(set))
            : SolutionManifest.BumpVersion(folder, Enum.Parse<VersionPart>(bump!, ignoreCase: true));
        context.Output.Result(new VersionDocument(change.Previous.ToString(), change.Current.ToString()));
        return Task.FromResult(ExitCodes.Success);
    }

    private Task<int> Mapping(CommandContext context)
    {
        var plugins = context.Result.GetValue(_plugins)!;
        var webResources = context.Result.GetValue(_webResources);
        if (plugins.Length == 0 && webResources is null)
        {
            throw Usage("give at least one --plugin-assembly or --webresources");
        }

        var request = new MappingRequest(context.Result.GetValue(_solutionFolder)!, plugins.Select(PluginAssemblyInput.Parse).ToList(), webResources);
        var entries = PackMapping.Write(context.Result.GetValue(_outFile)!, request);
        context.Output.Result(new MappingDocument(entries.Select(entry => new MappingView(entry.Map, entry.To)).ToList()));
        return Task.FromResult(ExitCodes.Success);
    }

    private Task<int> NormalizeZip(CommandContext context)
    {
        var check = context.Result.GetValue(_check);
        var path = context.Result.GetValue(_zip)!;
        var changed = ZipNormalizer.NormalizeFile(path, check);
        context.Output.Result(new ZipDocument(changed, check), check && changed ? writer => writer.WriteLine("would change " + path) : null);
        return Task.FromResult(check && changed ? ExitCodes.Failure : ExitCodes.Success);
    }

    private Task<int> Ribbon(CommandContext context)
    {
        var folder = context.Result.GetValue(_folder)!;
        var table = context.Result.GetValue(_table)!;
        var file = context.Result.GetValue(_ribbonFile);
        if (file is null)
        {
            var current = RepositoryRibbon.Read(folder, table);
            context.Output.Result(new RibbonDocument(RepositoryRibbon.PathOf(folder, table), current.Summary, Changed: false, CheckOnly: true), writer => writer.WriteLine(current.ToXml()));
            return Task.FromResult(ExitCodes.Success);
        }

        if (!File.Exists(file))
        {
            throw new D365Exception(SolutionErrorKeys.FileNotFound, new TranslationArgument("path", file));
        }

        var ribbon = RibbonDiff.Parse(File.ReadAllText(file, Encoding.UTF8));
        var check = context.Result.GetValue(_check);
        var written = RepositoryRibbon.Write(folder, table, ribbon, check);
        context.Output.Result(
            new RibbonDocument(written.Path, ribbon.Summary, written.Changed, check),
            written.Changed ? writer => writer.WriteLine((check ? "would change " : "wrote ") + written.Path) : null);
        return Task.FromResult(check && written.Changed ? ExitCodes.Failure : ExitCodes.Success);
    }

    private Task<int> View(CommandContext context)
    {
        var table = context.Result.GetValue(_table)!;
        var views = RepositoryViews.Read(context.Result.GetValue(_folder)!, table);
        if (context.Result.GetValue(_view) is { } name)
        {
            var view = RepositoryViews.Find(views, name);
            ViewChecks.Check(view.Query, table, view.QueryType, schema: null);
            var document = new ViewDocument(view.Path, Entry(view, null), view.Query.Layout, view.Query.Shape(), view.Query.FetchXml, view.Query.LayoutXml);
            context.Output.Result(document, writer => writer.WriteLine(view.Query.FetchXml + Environment.NewLine + view.Query.LayoutXml));
            return Task.FromResult(ExitCodes.Success);
        }

        var entries = views.Select(view => Entry(view, Problem(context, view, table))).ToList();
        context.Output.Result(new ViewListDocument(entries), writer => entries.ForEach(entry => writer.WriteLine(entry.Id + " " + entry.QueryType + " " + entry.Name + (entry.Problem is null ? string.Empty : " - " + entry.Problem))));
        return Task.FromResult(entries.Any(entry => entry.Problem is not null) ? ExitCodes.Failure : ExitCodes.Success);
    }

    // Offline there is no metadata: the checks cover duplicate ids and names and cells the client never renders.
    private Task<int> Form(CommandContext context)
    {
        var table = context.Result.GetValue(_table)!;
        var forms = RepositoryForms.Read(context.Result.GetValue(_folder)!, table);
        var selected = context.Result.GetValue(_form) is { } name ? [RepositoryForms.Find(forms, name)] : forms;
        var entries = selected.Select(form => FormEntryOf(context, form, table)).ToList();
        if (context.Result.GetValue(_form) is not null)
        {
            var entry = entries[0];
            var map = FormMap.Render(selected[0].Form, new HashSet<string>(), selected[0].Form.FirstLanguage);
            context.Output.Result(new FormDocumentResult(selected[0].Path, entry, map), writer => writer.WriteLine(map + string.Concat(entry.Problems.Select(problem => Environment.NewLine + "Problem: " + problem))));
        }
        else
        {
            context.Output.Result(new FormListDocument(entries), writer => entries.ForEach(entry => writer.WriteLine(entry.Id + " " + entry.Type + " " + entry.Name + string.Concat(entry.Problems.Select(problem => " - " + problem)))));
        }

        return Task.FromResult(entries.Any(entry => entry.Problems.Count > 0) ? ExitCodes.Failure : ExitCodes.Success);
    }

    private static FormEntry FormEntryOf(CommandContext context, RepositoryForm form, string table) =>
        new(form.Id, form.Names.Values.FirstOrDefault() ?? string.Empty, form.Type, form.Names, [.. FormChecks.Check(form.Form, table, null).Select(context.Output.Text)]);

    private static ViewEntry Entry(RepositoryView view, string? problem) =>
        new(view.Id, view.Names.Values.FirstOrDefault() ?? string.Empty, ViewQueryTypes.Name(view.QueryType), view.IsDefault, view.Names, problem);

    private static string? Problem(CommandContext context, RepositoryView view, string table)
    {
        try
        {
            ViewChecks.Check(view.Query, table, view.QueryType, schema: null);
            return null;
        }
        catch (D365Exception exception)
        {
            return context.Output.Text(exception.Error);
        }
    }

    private static D365Exception Usage(string reason) => new(CliKeys.UsageInvalid, new TranslationArgument("reason", reason));
}

/// <summary>A form in the result of <c>solution form --json</c>.</summary>
/// <param name="Id">The form id.</param>
/// <param name="Name">The name in the first language.</param>
/// <param name="Type">The form type (folder name).</param>
/// <param name="Names">The names by language code.</param>
/// <param name="Problems">The problems found offline.</param>
internal sealed record FormEntry(Guid Id, string Name, string Type, IReadOnlyDictionary<int, string> Names, IReadOnlyList<string> Problems);

/// <summary>Result of <c>solution form --json</c> without <c>--form</c>.</summary>
/// <param name="Forms">The forms.</param>
internal sealed record FormListDocument(IReadOnlyList<FormEntry> Forms);

/// <summary>Result of <c>solution form --form … --json</c>.</summary>
/// <param name="Path">The form file.</param>
/// <param name="Form">The summary.</param>
/// <param name="Map">The layout as text, as the Unified Interface renders it on a wide screen.</param>
internal sealed record FormDocumentResult(string Path, FormEntry Form, string Map);

/// <summary>A view in the result of <c>solution view --json</c>.</summary>
/// <param name="Id">The view id.</param>
/// <param name="Name">The name in the first language.</param>
/// <param name="QueryType">The query type name.</param>
/// <param name="IsDefault">Whether it is the default view of its type.</param>
/// <param name="Names">The names by language code.</param>
/// <param name="Problem">The first problem the check found, or null.</param>
internal sealed record ViewEntry(Guid Id, string Name, string QueryType, bool IsDefault, IReadOnlyDictionary<int, string> Names, string? Problem);

/// <summary>Result of <c>solution view --json</c> without <c>--view</c>.</summary>
/// <param name="Views">The views.</param>
internal sealed record ViewListDocument(IReadOnlyList<ViewEntry> Views);

/// <summary>Result of <c>solution view --view … --json</c>.</summary>
/// <param name="Path">The view file.</param>
/// <param name="View">The summary.</param>
/// <param name="Layout">The grid settings.</param>
/// <param name="Content">The columns, sort, filter and links.</param>
/// <param name="FetchXml">The FetchXML.</param>
/// <param name="LayoutXml">The layout XML.</param>
internal sealed record ViewDocument(string Path, ViewEntry View, ViewLayout Layout, ViewShape Content, string FetchXml, string LayoutXml);

/// <summary>Result of <c>solution ribbon --json</c>.</summary>
/// <param name="Path">The ribbon file in the solution folder.</param>
/// <param name="Summary">What the ribbon contains.</param>
/// <param name="Changed">Whether the file was or would be changed.</param>
/// <param name="CheckOnly">Whether nothing was written.</param>
internal sealed record RibbonDocument(string Path, RibbonSummary Summary, bool Changed, bool CheckOnly);

/// <summary>Result of <c>solution normalize --json</c>.</summary>
/// <param name="FilesChecked">The number of XML files looked at.</param>
/// <param name="Changed">The files that were or would be changed.</param>
/// <param name="CheckOnly">Whether nothing was written.</param>
internal sealed record NormalizeDocument(int FilesChecked, System.Collections.Generic.IReadOnlyList<string> Changed, bool CheckOnly);

/// <summary>Result of <c>solution version --json</c>.</summary>
/// <param name="Previous">The old version.</param>
/// <param name="Version">The new version.</param>
internal sealed record VersionDocument(string Previous, string Version);

/// <summary>Result of <c>solution mapping --json</c>.</summary>
/// <param name="Entries">The directives.</param>
internal sealed record MappingDocument(System.Collections.Generic.IReadOnlyList<MappingView> Entries);

/// <summary>One mapping directive in JSON.</summary>
/// <param name="Map">The file inside the solution.</param>
/// <param name="To">The file packed instead.</param>
internal sealed record MappingView(string Map, string To);

/// <summary>Result of <c>solution normalize-zip --json</c>.</summary>
/// <param name="Changed">Whether the zip was or would be changed.</param>
/// <param name="CheckOnly">Whether nothing was written.</param>
internal sealed record ZipDocument(bool Changed, bool CheckOnly);
