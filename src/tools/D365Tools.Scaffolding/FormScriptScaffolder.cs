// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>What <c>dvt new form-script</c> asks for.</summary>
/// <param name="Table">The table logical name; it names the folder of the form.</param>
/// <param name="Form">The PascalCase name of the generated form type, for example <c>AccountMainForm</c>.</param>
/// <param name="Name">The PascalCase name of the script; <c>Script</c> is appended to the class name.</param>
public sealed record FormScriptRequest(string Table, string Form, string Name);

/// <summary>
/// Plans a form script, its test and its registration in the form entry. The entry is edited at two marker
/// comments only, and never when one of them is missing.
/// </summary>
public static class FormScriptScaffolder
{
    /// <summary>The comment above which the import of a new script is inserted.</summary>
    public const string ImportsMarker = "// dvt:imports";

    /// <summary>The comment above which a new script is added to the <c>scripts</c> list.</summary>
    public const string ScriptsMarker = "// dvt:scripts";

    /// <summary>Plans the files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="project">The project.</param>
    /// <returns>The plan.</returns>
    public static ScaffoldPlan Plan(FormScriptRequest request, ProjectContext project)
    {
        var table = NameRules.LogicalName(request.Table);
        var form = NameRules.PascalCase(request.Form);
        var name = NameRules.PascalCase(request.Name);
        var generated = ProjectContext.GeneratedFormsFolder + "/" + form + ".ts";
        if (!project.Files.Exists(generated))
        {
            throw new D365Exception(ScaffoldErrorKeys.FormNotGenerated, new TranslationArgument("form", form), new TranslationArgument("path", generated));
        }

        var folder = ProjectContext.FormsFolder + "/" + table;
        var entry = folder + "/" + form + ".entry.ts";
        var tokens = new Dictionary<string, string> { ["Table"] = table, ["Form"] = form, ["Name"] = name };
        var plan = new ScaffoldPlan(project.Files);
        plan.Create(folder + "/" + name + ".script.ts", Templates.Render("form-script.ts.tpl", tokens));
        plan.Create(ProjectContext.FrontendTestsFolder + "/" + NameRules.Kebab(name) + ".test.ts", Templates.Render("form-script.test.ts.tpl", tokens));
        PlanEntry(plan, project, entry, tokens);
        return plan;
    }

    private static void PlanEntry(ScaffoldPlan plan, ProjectContext project, string entry, Dictionary<string, string> tokens)
    {
        var exists = project.Files.Exists(entry);
        var text = exists ? project.Files.ReadAllText(entry) : Templates.Render("form-entry.ts.tpl", tokens);
        var script = tokens["Name"] + "Script";
        if (text.Contains("import { " + script + " }", StringComparison.Ordinal))
        {
            throw new D365Exception(ScaffoldErrorKeys.FormScriptRegistered, new TranslationArgument("script", script), new TranslationArgument("path", entry));
        }

        text = InsertAbove(text, ImportsMarker, "import { " + script + " } from \"./" + tokens["Name"] + ".script.ts\";", entry);
        text = InsertAbove(text, ScriptsMarker, script + ",", entry);
        if (exists)
        {
            plan.Edit(entry, text);
        }
        else
        {
            plan.Create(entry, text);
        }
    }

    private static string InsertAbove(string text, string marker, string line, string path)
    {
        var lines = text.Split('\n').ToList();
        var index = lines.FindIndex(candidate => candidate.TrimStart().StartsWith(marker, StringComparison.Ordinal));
        if (index < 0)
        {
            throw new D365Exception(ScaffoldErrorKeys.FormEntryMarkerMissing, new TranslationArgument("path", path), new TranslationArgument("marker", marker));
        }

        var indentation = lines[index][..(lines[index].Length - lines[index].TrimStart().Length)];
        lines.Insert(index, indentation + line);
        return string.Join('\n', lines);
    }
}
