// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.WebApi;

namespace D365Tools.Connection.Tests.TestSupport;

/// <summary>One request the fake received.</summary>
/// <param name="Method">The method.</param>
/// <param name="Url">The absolute URL, unescaped.</param>
/// <param name="Body">The body text, or an empty string.</param>
/// <param name="Headers">The request and content headers.</param>
internal sealed record WebApiRequest(string Method, string Url, string Body, IReadOnlyDictionary<string, string> Headers)
{
    /// <summary>Gets the path and query relative to the API root.</summary>
    public string Path => Url[FakeWebApi.Root.Length..];
}

/// <summary>
/// A fake Web API behind an <see cref="HttpMessageHandler"/>: answers come from routes matched by method and path
/// prefix (the longest prefix wins); unmatched requests answer 404 with a Dataverse error. Every request is recorded.
/// Metadata of an <c>account</c> and a <c>contact</c> table is routed by default.
/// </summary>
internal sealed class FakeWebApi : HttpMessageHandler
{
    /// <summary>The API root of the fake.</summary>
    public const string Root = "http://server/org/api/data/v9.1/";

    /// <summary>The entity set list.</summary>
    public const string EntitySets =
        """{"value":[{"LogicalName":"account","EntitySetName":"accounts"},{"LogicalName":"contact","EntitySetName":"contacts"},{"LogicalName":"systemuser","EntitySetName":"systemusers"},{"LogicalName":"lead","EntitySetName":"leads"},{"LogicalName":"nosetentity","EntitySetName":null}]}""";

    /// <summary>The account table shape.</summary>
    public const string Account =
        """
        {"LogicalName":"account","EntitySetName":"accounts","PrimaryIdAttribute":"accountid",
         "Attributes":[
          {"LogicalName":"accountid","AttributeType":"Uniqueidentifier","AttributeTypeName":{"Value":"UniqueidentifierType"}},
          {"LogicalName":"name","AttributeType":"String","AttributeTypeName":{"Value":"StringType"}},
          {"LogicalName":"revenue","AttributeType":"Money","AttributeTypeName":{"Value":"MoneyType"}},
          {"LogicalName":"industrycode","AttributeType":"Picklist","AttributeTypeName":{"Value":"PicklistType"}},
          {"LogicalName":"statecode","AttributeType":"State","AttributeTypeName":{"Value":"StateType"}},
          {"LogicalName":"statuscode","AttributeType":"Status","AttributeTypeName":{"Value":"StatusType"}},
          {"LogicalName":"tags","AttributeType":"Virtual","AttributeTypeName":{"Value":"MultiSelectPicklistType"}},
          {"LogicalName":"numberofemployees","AttributeType":"Integer","AttributeTypeName":{"Value":"IntegerType"}},
          {"LogicalName":"bignumber","AttributeType":"BigInt","AttributeTypeName":{"Value":"BigIntType"}},
          {"LogicalName":"share","AttributeType":"Decimal","AttributeTypeName":{"Value":"DecimalType"}},
          {"LogicalName":"ratio","AttributeType":"Double","AttributeTypeName":{"Value":"DoubleType"}},
          {"LogicalName":"donotemail","AttributeType":"Boolean","AttributeTypeName":{"Value":"BooleanType"}},
          {"LogicalName":"lastusedincampaign","AttributeType":"DateTime","AttributeTypeName":{"Value":"DateTimeType"}},
          {"LogicalName":"parentaccountid","AttributeType":"Lookup","AttributeTypeName":{"Value":"LookupType"}},
          {"LogicalName":"ownerid","AttributeType":"Owner","AttributeTypeName":{"Value":"OwnerType"}},
          {"LogicalName":"newtype","AttributeType":"SomethingNew"}],
         "ManyToOneRelationships":[
          {"ReferencingAttribute":"parentaccountid","ReferencedEntity":"account","ReferencingEntityNavigationPropertyName":"parentaccountid"},
          {"ReferencingAttribute":"ownerid","ReferencedEntity":"owner","ReferencingEntityNavigationPropertyName":"ownerid"}]}
        """;

    /// <summary>The contact table shape: a customer lookup with two navigation properties.</summary>
    public const string Contact =
        """
        {"LogicalName":"contact","EntitySetName":"contacts","PrimaryIdAttribute":"contactid",
         "Attributes":[
          {"LogicalName":"contactid","AttributeType":"Uniqueidentifier"},
          {"LogicalName":"lastname","AttributeType":"String"},
          {"LogicalName":"parentcustomerid","AttributeType":"Customer"}],
         "ManyToOneRelationships":[
          {"ReferencingAttribute":"parentcustomerid","ReferencedEntity":"account","ReferencingEntityNavigationPropertyName":"parentcustomerid_account"},
          {"ReferencingAttribute":"parentcustomerid","ReferencedEntity":"contact","ReferencingEntityNavigationPropertyName":"parentcustomerid_contact"}]}
        """;

    private readonly List<(string Method, string Prefix, Func<WebApiRequest, HttpResponseMessage> Answer)> _routes = [];
    private readonly List<WebApiRequest> _requests = [];

    public FakeWebApi()
    {
        Json(HttpMethod.Get, "EntityDefinitions?$select=LogicalName,EntitySetName", EntitySets);
        Json(HttpMethod.Get, "EntityDefinitions(LogicalName='account')?$select=", Account);
        Json(HttpMethod.Get, "EntityDefinitions(LogicalName='contact')?$select=", Contact);
    }

    /// <summary>Gets the recorded requests.</summary>
    public IReadOnlyList<WebApiRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gets the recorded requests that are not metadata reads.</summary>
    public IReadOnlyList<WebApiRequest> DataRequests => [.. Requests.Where(request => !request.Path.StartsWith("EntityDefinitions", StringComparison.Ordinal))];

    /// <summary>Creates a client over the fake.</summary>
    /// <returns>The client.</returns>
    public OrganizationWebApiClient Client() => new(Transport());

    /// <summary>Creates a transport over the fake; batch boundaries use the id <c>b1</c>.</summary>
    /// <returns>The transport.</returns>
    public WebApiTransport Transport() => new(new HttpClient(this), new Uri(Root), () => "b1");

    /// <summary>Routes a JSON answer.</summary>
    /// <param name="method">The method.</param>
    /// <param name="prefix">The path prefix.</param>
    /// <param name="json">The JSON body.</param>
    /// <param name="status">The status.</param>
    /// <param name="entityId">The <c>OData-EntityId</c> header.</param>
    /// <returns>The fake.</returns>
    public FakeWebApi Json(HttpMethod method, string prefix, string json, HttpStatusCode status = HttpStatusCode.OK, string? entityId = null) =>
        Route(method, prefix, _ => Response(status, json, "application/json", entityId));

    /// <summary>Routes an empty 204 answer.</summary>
    /// <param name="method">The method.</param>
    /// <param name="prefix">The path prefix.</param>
    /// <param name="entityId">The <c>OData-EntityId</c> header.</param>
    /// <returns>The fake.</returns>
    public FakeWebApi NoContent(HttpMethod method, string prefix, string? entityId = null) =>
        Route(method, prefix, _ => Response(HttpStatusCode.NoContent, string.Empty, null, entityId));

    /// <summary>Routes a Dataverse error.</summary>
    /// <param name="method">The method.</param>
    /// <param name="prefix">The path prefix.</param>
    /// <param name="code">The error code.</param>
    /// <param name="status">The status.</param>
    /// <returns>The fake.</returns>
    public FakeWebApi Error(HttpMethod method, string prefix, string code, HttpStatusCode status = HttpStatusCode.BadRequest) =>
        Json(method, prefix, "{\"error\":{\"code\":\"" + code + "\",\"message\":\"failed " + code + "\"}}", status);

    /// <summary>Routes a custom answer.</summary>
    /// <param name="method">The method.</param>
    /// <param name="prefix">The path prefix.</param>
    /// <param name="answer">Creates the answer.</param>
    /// <returns>The fake.</returns>
    public FakeWebApi Route(HttpMethod method, string prefix, Func<WebApiRequest, HttpResponseMessage> answer)
    {
        _routes.Add((method.Method, prefix, answer));
        return this;
    }

    /// <summary>Creates an answer.</summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    /// <param name="mediaType">The media type, or null for none.</param>
    /// <param name="entityId">The <c>OData-EntityId</c> header.</param>
    /// <returns>The answer.</returns>
    public static HttpResponseMessage Response(HttpStatusCode status, string body, string? mediaType, string? entityId = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
        if (mediaType is null)
        {
            response.Content.Headers.ContentType = null;
        }
        else
        {
            response.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(mediaType);
        }

        if (entityId is not null)
        {
            response.Headers.Add("OData-EntityId", entityId);
        }

        return response;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
        var recorded = new WebApiRequest(request.Method.Method, Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri), body, headers);
        lock (_requests)
        {
            _requests.Add(recorded);
        }

        var route = _routes
            .Where(candidate => candidate.Method == recorded.Method && recorded.Path.StartsWith(candidate.Prefix, StringComparison.Ordinal))
            .OrderByDescending(candidate => candidate.Prefix.Length)
            .Select(candidate => candidate.Answer)
            .FirstOrDefault();
        return route?.Invoke(recorded)
            ?? Response(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"0x80040217\",\"message\":\"not routed\"}}", "application/json");
    }
}
