// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Scaffolding;

/// <summary>What <c>dvt new pcf</c> asks for.</summary>
/// <param name="Namespace">The PascalCase namespace of the control in the manifest, for example <c>Acme</c>.</param>
/// <param name="Name">The PascalCase name of the control; it is also the folder name and the constructor name.</param>
public sealed record PcfRequest(string Namespace, string Name);

/// <summary>
/// Plans a PCF control skeleton shaped like the reference control of the template: a thin entry point, a service with
/// the logic, dependency tokens, TypeScript translations, the manifest with its labels and a test.
/// </summary>
public static class PcfScaffolder
{
    private static readonly (string Template, string Path)[] _files =
    [
        ("pcf-manifest.xml.tpl", "ControlManifest.Input.xml"),
        ("pcf-index.ts.tpl", "index.ts"),
        ("pcf-service.ts.tpl", "service.ts"),
        ("pcf-tokens.ts.tpl", "tokens.ts"),
        ("pcf-messages.ts.tpl", "messages.ts"),
        ("pcf-language.ts.tpl", "language.ts"),
        ("pcf-manifest-types.d.ts.tpl", "generated/ManifestTypes.d.ts"),
        ("pcf-strings.1033.resx.tpl", "strings/%%Name%%.1033.resx"),
        ("pcf-strings.1031.resx.tpl", "strings/%%Name%%.1031.resx"),
    ];

    /// <summary>Plans the files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="project">The project.</param>
    /// <returns>The plan.</returns>
    public static ScaffoldPlan Plan(PcfRequest request, ProjectContext project)
    {
        var name = NameRules.PascalCase(request.Name);
        var tokens = new Dictionary<string, string>
        {
            ["Namespace"] = NameRules.PascalCase(request.Namespace),
            ["Name"] = name,
            ["Camel"] = NameRules.Camel(name),
        };
        var folder = ProjectContext.PcfFolder + "/" + name + "/";
        var plan = new ScaffoldPlan(project.Files);
        foreach (var (template, path) in _files)
        {
            plan.Create(folder + path.Replace("%%Name%%", name, System.StringComparison.Ordinal), Templates.Render(template, tokens));
        }

        plan.Create(ProjectContext.PcfFolder + "/test/" + NameRules.Kebab(name) + ".test.ts", Templates.Render("pcf-test.ts.tpl", tokens));
        return plan;
    }
}
