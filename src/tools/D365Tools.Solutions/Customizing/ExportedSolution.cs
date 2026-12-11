// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions.Customizing;

/// <summary>The choice whose options are changed: a choice column of a table, or a global choice.</summary>
/// <param name="Table">The table logical name of a local choice, else null.</param>
/// <param name="Column">The column logical name of a local choice, else null.</param>
/// <param name="OptionSet">The name of a global choice, else null.</param>
public sealed record ChoiceTarget(string? Table, string? Column, string? OptionSet)
{
    /// <summary>Gets the name shown in errors.</summary>
    public string Name => OptionSet ?? (Column is null ? Table! : Table + "." + Column);
}

/// <summary>
/// An unmanaged solution zip exported from Dev, and the minimal zips built from it. A minimal zip keeps the solution's
/// unique name, version and publisher, but only one component: the table (without columns, forms, views and
/// relationships) with its ribbon, the table with one choice column, or one global choice. Importing it into Dev
/// changes only that component, because an unmanaged import never deletes what the zip leaves out; the table's other
/// parts stay as they are.
/// </summary>
public sealed class ExportedSolution
{
    private const string SolutionPart = "solution.xml";
    private const string CustomizationsPart = "customizations.xml";
    private const string ContentTypesPart = "[Content_Types].xml";
    private const int EntityComponent = 1;
    private const int OptionSetComponent = 9;

    private static readonly HashSet<string> KeptEntityParts = ["Name", "EntityInfo", RibbonDiff.RootName];

    private readonly XElement _solution;
    private readonly XElement _customizations;
    private readonly byte[] _contentTypes;

    private ExportedSolution(XElement solution, XElement customizations, byte[] contentTypes)
    {
        _solution = solution;
        _customizations = customizations;
        _contentTypes = contentTypes;
    }

    /// <summary>Gets the unique name of the solution.</summary>
    public string UniqueName => (string?)_solution.Element("SolutionManifest")?.Element("UniqueName") ?? string.Empty;

    /// <summary>Reads an exported zip.</summary>
    /// <param name="zip">The zip content.</param>
    /// <returns>The solution.</returns>
    /// <exception cref="D365Exception">A part is missing or not well-formed (<see cref="CustomizingErrorKeys.SolutionZipInvalid"/>).</exception>
    public static ExportedSolution Read(byte[] zip)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            return new ExportedSolution(Xml(archive, SolutionPart), Xml(archive, CustomizationsPart), Bytes(archive, ContentTypesPart));
        }
        catch (InvalidDataException)
        {
            throw Invalid("zip");
        }
    }

    /// <summary>Returns the ribbon diff of a table of the solution.</summary>
    /// <param name="table">The table logical name.</param>
    /// <returns>The ribbon diff XML.</returns>
    /// <exception cref="D365Exception">The table is not part of the solution.</exception>
    public string RibbonOf(string table)
    {
        var ribbon = Entity(table).Element(RibbonDiff.RootName) ?? throw NotInSolution(table);
        return ribbon.ToString(SaveOptions.None);
    }

    /// <summary>Builds the minimal zip that replaces the ribbon of a table.</summary>
    /// <param name="table">The table logical name.</param>
    /// <param name="ribbon">The new ribbon diff.</param>
    /// <returns>The zip content.</returns>
    /// <exception cref="D365Exception">The table is not part of the solution.</exception>
    public byte[] ForRibbon(string table, RibbonDiff ribbon)
    {
        ArgumentNullException.ThrowIfNull(ribbon);
        var (solution, customizations) = Copies();
        var entity = KeepEntity(customizations, table, column: null)!;
        KeepOptionSet(customizations, name: null);
        entity.Element(RibbonDiff.RootName)?.Remove();
        entity.Add(new XElement(ribbon.Root));
        KeepRootComponents(solution, EntityComponent, table);
        return Zip(solution, customizations);
    }

    /// <summary>Builds the minimal zip that sets the external values of options.</summary>
    /// <param name="target">The choice.</param>
    /// <param name="values">The external value by option value; an empty text clears it.</param>
    /// <returns>The zip content.</returns>
    /// <exception cref="D365Exception">The choice is not part of the solution, or an option does not exist.</exception>
    public byte[] ForExternalValues(ChoiceTarget target, IReadOnlyDictionary<int, string> values)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(values);
        var (solution, customizations) = Copies();
        XElement options;
        if (target.OptionSet is { } name)
        {
            KeepEntity(customizations, table: null, column: null);
            options = KeepOptionSet(customizations, name)!;
            KeepRootComponents(solution, OptionSetComponent, name);
        }
        else
        {
            options = KeepEntity(customizations, target.Table!, target.Column)!;
            KeepOptionSet(customizations, name: null);
            KeepRootComponents(solution, EntityComponent, target.Table!);
        }

        SetExternalValues(options, target, values);
        return Zip(solution, customizations);
    }

    private static void SetExternalValues(XElement scope, ChoiceTarget target, IReadOnlyDictionary<int, string> values)
    {
        foreach (var (value, external) in values)
        {
            var key = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var option = scope.Descendants("option").FirstOrDefault(option => (string?)option.Attribute("value") == key)
                ?? throw new D365Exception(CustomizingErrorKeys.OptionUnknown, new TranslationArgument("choice", target.Name), new TranslationArgument("value", key));
            option.SetAttributeValue("ExternalValue", external);
        }
    }

    private (XElement Solution, XElement Customizations) Copies() => (new XElement(_solution), new XElement(_customizations));

    private XElement Entity(string table) =>
        Entities(_customizations).FirstOrDefault(entity => IsNamed(entity, table)) ?? throw NotInSolution(table);

    private XElement? KeepEntity(XElement customizations, string? table, string? column)
    {
        var entities = customizations.Element("Entities");
        var kept = table is null ? null : Entities(customizations).FirstOrDefault(entity => IsNamed(entity, table)) ?? throw NotInSolution(table);
        EmptyOtherParts(customizations);
        if (kept is null)
        {
            return null;
        }

        Trim(kept, table!, column);
        entities!.Add(kept);
        return kept;
    }

    private void Trim(XElement entity, string table, string? column)
    {
        entity.Elements().Where(part => !KeptEntityParts.Contains(part.Name.LocalName)).Remove();
        var attributes = entity.Element("EntityInfo")?.Element("entity")?.Element("attributes");
        attributes?.Elements().Where(attribute => !string.Equals((string?)attribute.Element("LogicalName"), column, StringComparison.OrdinalIgnoreCase)).Remove();
        if (column is not null && attributes?.Element("attribute") is null)
        {
            throw NotInSolution(table + "." + column);
        }
    }

    private XElement? KeepOptionSet(XElement customizations, string? name)
    {
        var optionSets = customizations.Element("optionsets");
        var kept = optionSets?.Elements("optionset").FirstOrDefault(optionSet => string.Equals((string?)optionSet.Attribute("Name"), name, StringComparison.OrdinalIgnoreCase));
        optionSets?.RemoveNodes();
        if (name is null)
        {
            return null;
        }

        optionSets!.Add(kept ?? throw NotInSolution(name));
        return kept;
    }

    private static void EmptyOtherParts(XElement customizations) =>
        customizations.Elements().Where(part => part.Name.LocalName is not ("optionsets" or "Languages")).ToList().ForEach(part => part.RemoveNodes());

    private static void KeepRootComponents(XElement solution, int type, string name)
    {
        var manifest = solution.Element("SolutionManifest");
        manifest?.Element("RootComponents")?.Elements()
            .Where(component => (int?)component.Attribute("type") != type || !string.Equals((string?)component.Attribute("schemaName"), name, StringComparison.OrdinalIgnoreCase))
            .Remove();
        manifest?.Element("MissingDependencies")?.RemoveNodes();
    }

    private static IEnumerable<XElement> Entities(XElement customizations) => customizations.Element("Entities")?.Elements("Entity") ?? [];

    private static bool IsNamed(XElement entity, string table) => string.Equals((string?)entity.Element("Name"), table, StringComparison.OrdinalIgnoreCase);

    private D365Exception NotInSolution(string component) =>
        new(CustomizingErrorKeys.ComponentNotInSolution, new TranslationArgument("component", component), new TranslationArgument("solution", UniqueName));

    private byte[] Zip(XElement solution, XElement customizations)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            Write(archive, SolutionPart, Serialize(solution));
            Write(archive, CustomizationsPart, Serialize(customizations));
            Write(archive, ContentTypesPart, _contentTypes);
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive archive, string name, byte[] content)
    {
        using var entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
        entry.Write(content);
    }

    private static byte[] Serialize(XElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true }))
        {
            element.Save(writer);
        }

        return stream.ToArray();
    }

    private static XElement Xml(ZipArchive archive, string part)
    {
        try
        {
            // Stryker disable once Initializer : these are the defaults; they are spelled out because the input comes from the server.
            using var reader = XmlReader.Create(new MemoryStream(Bytes(archive, part)), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XElement.Load(reader);
        }
        catch (XmlException)
        {
            throw Invalid(part);
        }
    }

    private static byte[] Bytes(ZipArchive archive, string part)
    {
        var entry = archive.Entries.FirstOrDefault(item => string.Equals(item.FullName, part, StringComparison.OrdinalIgnoreCase)) ?? throw Invalid(part);
        using var stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static D365Exception Invalid(string part) => new(CustomizingErrorKeys.SolutionZipInvalid, new TranslationArgument("part", part));
}
