// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Xml.Linq;

namespace D365Tools.ConfigData.Tests.TestSupport;

/// <summary>Changes a data file for a test.</summary>
internal static class Edit
{
    /// <summary>Applies a change to the golden data file.</summary>
    public static string Golden(Action<XDocument> change)
    {
        var document = XDocument.Parse(Acme.Golden("data.xml"));
        change(document);
        return document.ToString();
    }

    /// <summary>Finds a record.</summary>
    public static XElement Record(XDocument document, Guid id) =>
        document.Descendants("record").Single(record => record.Attribute("id")!.Value == id.ToString());

    /// <summary>Finds a field of a record.</summary>
    public static XElement? Field(XDocument document, Guid id, string name) =>
        Record(document, id).Elements("field").SingleOrDefault(field => field.Attribute("name")!.Value == name);

    /// <summary>Sets the value of a field of a record, adding it when missing.</summary>
    public static void Set(XDocument document, Guid id, string name, string value)
    {
        var field = Field(document, id, name);
        if (field is null)
        {
            Record(document, id).Add(new XElement("field", new XAttribute("name", name), new XAttribute("value", value)));
            return;
        }

        field.SetAttributeValue("value", value);
    }

    /// <summary>Removes a record and the associations it is the source or target of.</summary>
    public static void Remove(XDocument document, Guid id)
    {
        Record(document, id).Remove();
        document.Descendants("m2mrelationship").Where(element => element.Attribute("sourceid")!.Value == id.ToString()).ToList().ForEach(element => element.Remove());
        document.Descendants("targetid").Where(element => element.Value == id.ToString()).ToList().ForEach(element => element.Remove());
    }
}
