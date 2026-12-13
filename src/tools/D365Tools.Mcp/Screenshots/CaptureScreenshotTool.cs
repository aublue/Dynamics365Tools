// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.Browser.Capture;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Screenshots;

/// <summary>
/// <c>capture_screenshot</c>: a PNG of a page of the environment, scaled down to the screenshot budget, optionally saved
/// with metadata to the project. Read-only; refused for production profiles unless allowed, rate limited per session.
/// Columns the access policy denies are always masked, and the record title is masked with the primary name column.
/// </summary>
internal sealed class CaptureScreenshotTool : IMcpTool
{
    private const string AllowProductionOption = "--allow-production-screenshots";
    private const string ProjectRootOption = "--project-root";

    public ToolDescriptor Descriptor { get; } = ToolDescriptor.Load("capture_screenshot", Toolset.Screenshots, isWrite: false);

    public async Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var access = context.Screenshots!;
        var request = ScreenshotArguments.Read(arguments, context.Settings);
        Guard(context, request, access);
        var save = arguments.Flag("save");
        var store = save ? access.Store ?? throw new D365Exception(McpErrorKeys.ScreenshotProjectRootMissing, new TranslationArgument("option", ProjectRootOption)) : null;
        var name = arguments.OptionalString("name") is { } given ? ScreenshotNames.Check(given) : ScreenshotNames.Derive(request);
        request = await MaskAsync(context, request, cancellationToken);
        var solutions = save && arguments.Has("solutions") ? await SolutionsAsync(context, arguments.RequiredStrings("solutions"), cancellationToken) : null;
        access.Limiter.Acquire();
        var result = await access.Browser.CaptureAsync(request, cancellationToken);
        var payload = Payload(request, result);
        if (store is not null)
        {
            var (image, metadata) = store.Save(name, result.Png, ScreenshotMetadata.Create(name, request, result, access, solutions, store.Commit()));
            payload["saved"] = new JsonObject { ["image"] = image, ["metadata"] = metadata };
        }

        return new ToolResult(payload, request.Target.Table) { Image = result.Preview };
    }

    private static void Guard(ToolContext context, CaptureRequest request, ScreenshotAccess access)
    {
        if (context.Capabilities.IsProduction && !context.Settings.AllowProductionScreenshots)
        {
            throw new D365Exception(
                McpErrorKeys.ScreenshotProductionBlocked,
                new TranslationArgument("profile", context.ProfileName),
                new TranslationArgument("option", AllowProductionOption));
        }

        if (request.Language is not null && access.Profile.EnvironmentType != EnvironmentType.Dev)
        {
            throw new D365Exception(McpErrorKeys.ScreenshotLanguageDevOnly, new TranslationArgument("profile", context.ProfileName));
        }
    }

    // A table target must be allowed and exist; its denied columns are masked, the title with the primary name.
    private static async Task<CaptureRequest> MaskAsync(ToolContext context, CaptureRequest request, CancellationToken cancellationToken)
    {
        if (request.Target.Table is not { } name)
        {
            return request;
        }

        var (table, _) = await MetadataLookup.TableAsync(context, name, cancellationToken);
        var denied = table.Columns.Select(column => column.Name).Where(column => context.Settings.Access.IsColumnDenied(table.Name, column));
        var mask = request.Mask.Concat(denied).Distinct(StringComparer.Ordinal).ToList();
        return request with
        {
            Target = request.Target with { Table = table.Name },
            Mask = mask,
            MaskTitle = table.PrimaryName is { } primary && mask.Contains(primary, StringComparer.Ordinal),
        };
    }

    private static async Task<JsonArray> SolutionsAsync(ToolContext context, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        DevQuery.Ensure(context.Settings.Access, "solution", "uniquename", "version");
        var condition = new XElement(
            "condition",
            new XAttribute("attribute", "uniquename"),
            new XAttribute("operator", "in"),
            names.Select(solution => new XElement("value", solution)));
        var entity = new XElement(
            "entity",
            new XAttribute("name", "solution"),
            DevQuery.Attributes("uniquename", "version"),
            new XElement("filter", condition),
            new XElement("order", new XAttribute("attribute", "uniquename")));
        var page = await context.Reader.RetrieveMultipleAsync(DevQuery.Fetch(entity, names.Count), cancellationToken);
        return new JsonArray([.. page.Entities.Select(Solution)]);
    }

    private static JsonNode Solution(Entity solution) => new JsonObject
    {
        ["uniqueName"] = solution.GetAttributeValue<string>("uniquename"),
        ["version"] = solution.GetAttributeValue<string>("version"),
    };

    private static JsonObject Payload(CaptureRequest request, CaptureResult result)
    {
        var payload = new JsonObject
        {
            ["url"] = result.RelativeUrl,
            ["image"] = new JsonObject { ["width"] = result.PreviewWidth, ["height"] = result.PreviewHeight, ["bytes"] = result.Preview.Length },
            ["stable"] = result.Stable,
        };
        if (result.Preview.Length != result.Png.Length)
        {
            payload["fullSize"] = new JsonObject { ["width"] = result.Width, ["height"] = result.Height, ["bytes"] = result.Png.Length };
        }

        if (request.Mask.Count > 0)
        {
            payload["masked"] = new JsonObject
            {
                ["columns"] = new JsonArray([.. request.Mask.Select(column => (JsonNode)column)]),
                ["elements"] = result.MaskedElements,
            };
        }

        if (request.Language is { } language)
        {
            payload["language"] = language;
        }

        return payload;
    }
}
