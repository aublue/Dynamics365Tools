// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace D365Tools.Scaffolding;

/// <summary>What <c>dvt new custom-api</c> asks for.</summary>
/// <param name="UniqueName">The unique name with publisher prefix, for example <c>acme_CalculateScore</c>.</param>
/// <param name="DisplayName">The display name, if any.</param>
/// <param name="Description">The description, if any.</param>
public sealed record CustomApiRequest(string UniqueName, string? DisplayName = null, string? Description = null);

/// <summary>
/// Plans the plug-in class of a custom API and its test class. The parameters come from the metadata snapshot, so
/// the declarations and the early-bound request and response classes cannot disagree.
/// </summary>
public static class CustomApiScaffolder
{
    /// <summary>Plans the files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="project">The project.</param>
    /// <returns>The plan.</returns>
    public static ScaffoldPlan Plan(CustomApiRequest request, ProjectContext project)
    {
        var uniqueName = NameRules.CustomApi(request.UniqueName);
        var api = Snapshots.CustomApi(project, uniqueName);
        var className = NameRules.CustomApiBaseName(uniqueName) + "Plugin";
        var model = NameRules.UpperFirst(uniqueName);
        var tokens = new Dictionary<string, string>
        {
            ["Namespace"] = project.PluginsNamespace(),
            ["TestsNamespace"] = project.PluginTestsNamespace(),
            ["ModelNamespace"] = project.RequireEarlyBound().Namespace,
            ["Class"] = className,
            ["UniqueName"] = uniqueName,
            ["Request"] = model + "Request",
            ["Response"] = model + "Response",
            ["ApiOptions"] = ApiOptions(request, api, project),
            ["Parameters"] = Attributes(project, api.Request, "CustomApiRequestParameter", model + "Request.ParameterNames", withOptional: true),
            ["Properties"] = Attributes(project, api.Response, "CustomApiResponseProperty", model + "Response.ResultNames", withOptional: false),
        };
        var plan = new ScaffoldPlan(project.Files);
        plan.Create(ProjectContext.PluginsFolder + "/" + className + ".cs", Templates.Render("custom-api-class.tpl", tokens));
        plan.Create(ProjectContext.PluginTestsFolder + "/" + className + "Tests.cs", Templates.Render("custom-api-tests-class.tpl", tokens));
        return plan;
    }

    private static string ApiOptions(CustomApiRequest request, ApiSnapshot api, ProjectContext project)
    {
        var options = new List<string>();
        AddText(options, "DisplayName", request.DisplayName);
        AddText(options, "Description", request.Description);
        if (api.IsFunction)
        {
            options.Add("IsFunction = true");
        }

        if (api.BindingType != "global")
        {
            var table = Snapshots.TableClassName(project, api.BoundTable!);
            options.Add("BindingType = CustomApiBindingType." + NameRules.UpperFirst(api.BindingType));
            options.Add("BoundTable = " + table + ".EntityLogicalName");
        }

        return string.Concat(options.Select(option => ",\n    " + option));
    }

    private static void AddText(List<string> options, string name, string? value)
    {
        if (value is not null)
        {
            options.Add(name + " = " + Literal(value));
        }
    }

    private static string Attributes(ProjectContext project, IReadOnlyList<ApiMember> members, string attribute, string names, bool withOptional)
    {
        return string.Concat(members.Select(member =>
        {
            var options = new List<string>();
            if (withOptional && member.IsOptional)
            {
                options.Add("IsOptional = true");
            }

            if (member.Table is not null)
            {
                options.Add("Table = " + Snapshots.TableClassName(project, member.Table) + ".EntityLogicalName");
            }

            return $"[{attribute}({names}.{member.Name}, CustomApiParameterType.{NameRules.UpperFirst(member.Type)}"
                + string.Concat(options.Select(option => ", " + option)) + ")]\n";
        }));
    }

    private static string Literal(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "\"";
}
