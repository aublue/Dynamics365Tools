// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>How many elements of each kind a ribbon diff defines.</summary>
/// <param name="CustomActions">The custom actions.</param>
/// <param name="HideCustomActions">The hidden actions.</param>
/// <param name="Commands">The ids of the command definitions.</param>
/// <param name="Rules">The number of display and enable rules.</param>
/// <param name="Labels">The number of localized labels.</param>
public sealed record RibbonSummary(int CustomActions, int HideCustomActions, IReadOnlyList<string> Commands, int Rules, int Labels);

/// <summary>
/// The <c>RibbonDiffXml</c> of one table, checked on parsing: well-formed (no DTD), the required sections present,
/// every definition id unique and every <c>$LocLabels:</c> reference defined. References to commands, rules and web
/// resources that may live outside the diff are exposed for the caller to check against the environment.
/// </summary>
public sealed class RibbonDiff
{
    /// <summary>The root element name.</summary>
    public const string RootName = "RibbonDiffXml";

    private const string LabelPrefix = "$LocLabels:";
    private const string WebResourcePrefix = "$webresource:";
    private const string CommandDefinition = "CommandDefinition";
    private const string RuleDefinitions = "RuleDefinitions";

    private static readonly string[] Sections = ["CustomActions", "Templates", "CommandDefinitions", RuleDefinitions, "LocLabels"];

    private RibbonDiff(XElement root)
    {
        Root = root;
    }

    /// <summary>Gets the root element (a detached copy owned by this instance).</summary>
    public XElement Root { get; }

    /// <summary>Gets the ids of the commands this diff defines.</summary>
    public IReadOnlyList<string> DefinedCommands => Ids(Root.Descendants(CommandDefinition));

    /// <summary>Gets the ids of the display and enable rules this diff defines.</summary>
    public IReadOnlyList<string> DefinedRules => Ids(DefinedRuleElements());

    /// <summary>Gets the commands the controls of this diff use, ordered and distinct.</summary>
    public IReadOnlyList<string> ReferencedCommands =>
        Distinct(Root.Descendants().Where(element => element.Name.LocalName != CommandDefinition).Select(element => (string?)element.Attribute("Command")));

    /// <summary>Gets the rules the commands of this diff use, ordered and distinct.</summary>
    public IReadOnlyList<string> ReferencedRules =>
        Distinct(Root.Descendants(CommandDefinition).SelectMany(command => command.Descendants()).Where(IsRule).Select(element => (string?)element.Attribute("Id")));

    /// <summary>Gets the web resources the diff refers to (<c>$webresource:name</c>), ordered and distinct.</summary>
    public IReadOnlyList<string> WebResources =>
        Distinct(Values().Where(value => value.StartsWith(WebResourcePrefix, StringComparison.OrdinalIgnoreCase)).Select(value => value[WebResourcePrefix.Length..]));

    /// <summary>Gets the summary shown in previews.</summary>
    public RibbonSummary Summary => new(
        Root.Descendants("CustomAction").Count(),
        Root.Descendants("HideCustomAction").Count(),
        DefinedCommands,
        DefinedRuleElements().Count(),
        Root.Descendants("LocLabel").Count());

    /// <summary>Parses and checks a ribbon diff.</summary>
    /// <param name="xml">The XML text.</param>
    /// <returns>The ribbon diff.</returns>
    /// <exception cref="D365Exception">The first problem found (<see cref="CustomizingErrorKeys"/>).</exception>
    public static RibbonDiff Parse(string xml)
    {
        var root = Load(xml);
        if (root.Name.LocalName != RootName)
        {
            throw new D365Exception(CustomizingErrorKeys.RibbonRootInvalid, new TranslationArgument("element", root.Name.LocalName));
        }

        var missing = Sections.FirstOrDefault(section => root.Element(section) is null);
        if (missing is not null)
        {
            throw new D365Exception(CustomizingErrorKeys.RibbonElementMissing, new TranslationArgument("element", missing));
        }

        var diff = new RibbonDiff(root);
        diff.CheckUniqueIds();
        diff.CheckLabels();
        return diff;
    }

    /// <summary>
    /// Checks that every command and rule the diff uses is defined in the diff or in the environment's merged ribbon.
    /// </summary>
    /// <param name="knownCommands">The command ids of the merged ribbon.</param>
    /// <param name="knownRules">The rule ids of the merged ribbon.</param>
    /// <exception cref="D365Exception">An unknown command or rule.</exception>
    public void CheckReferences(IReadOnlySet<string> knownCommands, IReadOnlySet<string> knownRules)
    {
        ArgumentNullException.ThrowIfNull(knownCommands);
        ArgumentNullException.ThrowIfNull(knownRules);
        Check(ReferencedCommands, DefinedCommands, knownCommands, CustomizingErrorKeys.RibbonCommandUnknown, "command");
        Check(ReferencedRules, DefinedRules, knownRules, CustomizingErrorKeys.RibbonRuleUnknown, "rule");
    }

    /// <summary>Writes the diff as indented XML without declaration.</summary>
    /// <returns>The XML text.</returns>
    public string ToXml() => Root.ToString(SaveOptions.None);

    /// <summary>Reads well-formed XML without DTD processing.</summary>
    /// <param name="xml">The text.</param>
    /// <param name="error">The error key for malformed XML; by default <see cref="CustomizingErrorKeys.RibbonXmlInvalid"/>.</param>
    /// <returns>The root element.</returns>
    /// <exception cref="D365Exception">The XML is malformed.</exception>
    internal static XElement Load(string xml, TranslationKey? error = null)
    {
        try
        {
            // Stryker disable once Initializer : these are the defaults; they are spelled out because the input comes from the agent.
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XElement.Load(reader, LoadOptions.None);
        }
        catch (XmlException exception)
        {
            throw new D365Exception(error ?? CustomizingErrorKeys.RibbonXmlInvalid, new TranslationArgument("reason", exception.Message));
        }
    }

    private static bool IsRule(XElement element) => element.Name.LocalName is "EnableRule" or "DisplayRule";

    private IEnumerable<XElement> DefinedRuleElements() =>
        Root.Element(RuleDefinitions)!.Elements().SelectMany(group => group.Elements()).Where(element => element.Attribute("Id") is not null);

    private IEnumerable<string> Values() => Root.DescendantsAndSelf().SelectMany(element => element.Attributes()).Select(attribute => attribute.Value);

    private void CheckUniqueIds()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var definitions = Root.Descendants()
            .Where(element => element.Name.LocalName == CommandDefinition || !element.Ancestors(CommandDefinition).Any())
            .SelectMany(element => element.Attributes().Where(attribute => attribute.Name.LocalName is "Id" or "HideActionId"))
            .Select(attribute => attribute.Value);
        var duplicate = definitions.FirstOrDefault(id => !seen.Add(id));
        if (duplicate is not null)
        {
            throw new D365Exception(CustomizingErrorKeys.RibbonDuplicateId, new TranslationArgument("id", duplicate));
        }
    }

    private void CheckLabels()
    {
        var defined = Ids(Root.Element("LocLabels")!.Elements("LocLabel")).ToHashSet(StringComparer.Ordinal);
        var unknown = Values()
            .Where(value => value.StartsWith(LabelPrefix, StringComparison.Ordinal))
            .Select(value => value[LabelPrefix.Length..])
            .FirstOrDefault(label => !defined.Contains(label));
        if (unknown is not null)
        {
            throw new D365Exception(CustomizingErrorKeys.RibbonLabelUnknown, new TranslationArgument("label", unknown));
        }
    }

    private static void Check(IReadOnlyList<string> used, IReadOnlyList<string> defined, IReadOnlySet<string> known, TranslationKey key, string placeholder)
    {
        var unknown = used.FirstOrDefault(id => !defined.Contains(id, StringComparer.Ordinal) && !known.Contains(id));
        if (unknown is not null)
        {
            throw new D365Exception(key, new TranslationArgument(placeholder, unknown));
        }
    }

    private static List<string> Ids(IEnumerable<XElement> elements) => Distinct(elements.Select(element => (string?)element.Attribute("Id")));

    private static List<string> Distinct(IEnumerable<string?> values) =>
        [.. values.OfType<string>().Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
}
