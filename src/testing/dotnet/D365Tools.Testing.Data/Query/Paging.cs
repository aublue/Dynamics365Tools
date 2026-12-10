// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>
/// Pages a result. The paging cookie has the Dataverse shape (<c>&lt;cookie page="n"&gt;&lt;accountid last="..." first="..." /&gt;&lt;/cookie&gt;</c>);
/// when a request sends it back, the next page starts after the row named in <c>last</c>, otherwise at the page number.
/// </summary>
internal static class Paging
{
    public static EntityCollection Page(
        IReadOnlyList<QueryRow> rows, PagingInfo? paging, string table, string primaryId, Func<QueryRow, Entity> project)
    {
        var result = new EntityCollection
        {
            EntityName = table,
            TotalRecordCount = paging?.ReturnTotalRecordCount == true ? rows.Count : -1,
        };
        if (paging is null || paging.Count <= 0)
        {
            result.Entities.AddRange(rows.Select(project));
            return result;
        }

        var start = Start(rows, paging);
        var page = rows.Skip(start).Take(paging.Count).ToList();
        result.Entities.AddRange(page.Select(project));
        result.MoreRecords = start + paging.Count < rows.Count;
        if (page.Count > 0)
        {
            result.PagingCookie = Cookie(Math.Max(paging.PageNumber, 1), primaryId, page[0].Root.Id, page[page.Count - 1].Root.Id);
        }

        return result;
    }

    private static int Start(IReadOnlyList<QueryRow> rows, PagingInfo paging)
    {
        var fromPage = (Math.Max(paging.PageNumber, 1) - 1) * paging.Count;
        if (string.IsNullOrEmpty(paging.PagingCookie))
        {
            return fromPage;
        }

        var last = XElement.Parse(paging.PagingCookie).Elements().Select(key => (string?)key.Attribute("last")).FirstOrDefault();
        var index = Guid.TryParse(last, out var id) ? IndexOf(rows, id) : -1;
        return index < 0 ? fromPage : index + 1;
    }

    private static int IndexOf(IReadOnlyList<QueryRow> rows, Guid id)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].Root.Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    private static string Cookie(int page, string primaryId, Guid first, Guid last)
    {
        var key = new XElement(primaryId, new XAttribute("last", last.ToString("B").ToUpperInvariant()), new XAttribute("first", first.ToString("B").ToUpperInvariant()));
        return new XElement("cookie", new XAttribute("page", page), key).ToString(SaveOptions.DisableFormatting);
    }
}
