// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>What <c>dvt new plugin</c> asks for.</summary>
/// <param name="Name">The PascalCase name; <c>Plugin</c> is appended unless it ends with it.</param>
/// <param name="Table">The table logical name.</param>
/// <param name="Message">The message, for example <c>Create</c>.</param>
/// <param name="Stage">The stage: <c>PreValidation</c>, <c>PreOperation</c> or <c>PostOperation</c>.</param>
/// <param name="Mode">The mode: <c>Synchronous</c> or <c>Asynchronous</c>.</param>
public sealed record PluginRequest(string Name, string Table, string Message, string Stage, string Mode = PluginScaffolder.Synchronous);

/// <summary>Plans a plug-in class and its test class, modelled on the reference plug-in of the template.</summary>
public static class PluginScaffolder
{
    /// <summary>The synchronous mode name.</summary>
    public const string Synchronous = "Synchronous";

    private const string Asynchronous = "Asynchronous";
    private const string PostOperation = "PostOperation";
    private const string PreOperation = "PreOperation";

    private static readonly string[] _entityMessages = ["Create", "Update", "Upsert"];
    private static readonly string[] _referenceMessages = ["Assign", "Delete", "SetState"];
    private static readonly string[] _stages = ["PreValidation", PreOperation, PostOperation];
    private static readonly string[] _modes = [Synchronous, Asynchronous];

    /// <summary>The messages the scaffold supports.</summary>
    public static IReadOnlyList<string> Messages { get; } = [.. _entityMessages, .. _referenceMessages];

    /// <summary>Plans the files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="project">The project.</param>
    /// <returns>The plan.</returns>
    public static ScaffoldPlan Plan(PluginRequest request, ProjectContext project)
    {
        var name = NameRules.PascalCase(request.Name);
        var table = NameRules.LogicalName(request.Table);
        Require(request.Message, Messages, ScaffoldErrorKeys.PluginMessageUnsupported, "message");
        Require(request.Stage, _stages, ScaffoldErrorKeys.PluginStageUnsupported, "stage");
        Require(request.Mode, _modes, ScaffoldErrorKeys.PluginModeUnsupported, "mode");
        if (request.Mode == Asynchronous && request.Stage != PostOperation)
        {
            throw new D365Exception(ScaffoldErrorKeys.PluginAsyncStage);
        }

        var type = Snapshots.TableClassName(project, table);
        var className = name.EndsWith("Plugin", StringComparison.Ordinal) ? name : name + "Plugin";
        var tokens = Tokens(request, project, type, className);
        var plan = new ScaffoldPlan(project.Files);
        plan.Create(ProjectContext.PluginsFolder + "/" + className + ".cs", Templates.Render("plugin-class.tpl", tokens));
        plan.Create(ProjectContext.PluginTestsFolder + "/" + className + "Tests.cs", Templates.Render("plugin-tests-class.tpl", tokens));
        return plan;
    }

    private static void Require(string value, IReadOnlyList<string> supported, TranslationKey key, string argument)
    {
        if (!supported.Contains(value))
        {
            throw new D365Exception(key, new TranslationArgument(argument, value), new TranslationArgument("supported", string.Join(", ", supported)));
        }
    }

    private static Dictionary<string, string> Tokens(PluginRequest request, ProjectContext project, string type, string className)
    {
        var isEntity = _entityMessages.Contains(request.Message);
        var isAsync = request.Mode == Asynchronous;
        return new Dictionary<string, string>
        {
            ["Namespace"] = project.PluginsNamespace(),
            ["TestsNamespace"] = project.PluginTestsNamespace(),
            ["ModelNamespace"] = project.RequireEarlyBound().Namespace,
            ["Class"] = className,
            ["Table"] = type,
            ["Message"] = request.Message,
            ["Stage"] = request.Stage,
            ["StepName"] = className[..^"Plugin".Length] + ": " + request.Message.ToLowerInvariant(),
            ["Summary"] = $"Handles {request.Message} of {request.Table} in the {request.Stage} stage.",
            ["ModeArgument"] = isAsync ? ",\n    PluginMode.Asynchronous" : string.Empty,
            ["ModeExpect"] = isAsync ? "\n            .Mode(PluginMode.Asynchronous)" : string.Empty,
            ["ModeTest"] = isAsync ? "\n            .Mode(ExecutionMode.Asynchronous)" : string.Empty,
            ["OtherStage"] = request.Stage == PreOperation ? PostOperation : PreOperation,
            ["TargetAccess"] = isEntity ? "GetTarget<" + type + ">()" : "GetTargetReference()",
            ["TestTarget"] = isEntity ? "new " + type + "()" : "new EntityReference(" + type + ".EntityLogicalName, Guid.NewGuid())",
            ["TestUsings"] = isEntity ? string.Empty : "using System;\nusing Microsoft.Xrm.Sdk;\n",
        };
    }
}
