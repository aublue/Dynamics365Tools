// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// A message that is one Web API function or action. The typed response is filled from the answer by the names of
/// its properties (<c>WhoAmIResponse.UserId</c> ← <c>"UserId"</c>), read as the property types.
/// </summary>
/// <typeparam name="TResponse">The typed response.</typeparam>
internal sealed class MessageHandler<TResponse> : IRequestHandler
    where TResponse : OrganizationResponse, new()
{
    private readonly Func<OrganizationRequest, WebApiOperation> _plan;
    private readonly Func<JsonObject, JsonObject> _shape;

    /// <summary>Creates the handler.</summary>
    /// <param name="requestName">The request name.</param>
    /// <param name="plan">Builds the operation.</param>
    /// <param name="shape">Reshapes the answer into an object with the response property names; default: unchanged.</param>
    public MessageHandler(string requestName, Func<OrganizationRequest, WebApiOperation> plan, Func<JsonObject, JsonObject>? shape = null)
    {
        RequestName = requestName;
        _plan = plan;
        _shape = shape ?? (body => body);
    }

    /// <inheritdoc/>
    public string RequestName { get; }

    /// <summary>A function without parameters: <c>GET name</c>.</summary>
    /// <param name="name">The function name.</param>
    /// <returns>The handler.</returns>
    public static MessageHandler<TResponse> Function(string name) =>
        new(name, _ => new WebApiOperation(HttpMethod.Get, name));

    /// <summary>An action whose parameters are scalar values: <c>POST name</c> with the parameters as body.</summary>
    /// <param name="name">The action name.</param>
    /// <returns>The handler.</returns>
    public static MessageHandler<TResponse> Action(string name) =>
        new(name, request => new WebApiOperation(HttpMethod.Post, name, Parameters(request)));

    /// <summary>Writes the parameters of a request as JSON.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The body.</returns>
    internal static JsonObject Parameters(OrganizationRequest request)
    {
        var body = new JsonObject();
        foreach (var (name, value) in request.Parameters)
        {
            body[name] = EntityJsonWriter.Scalar(name, value);
        }

        return body;
    }

    /// <inheritdoc/>
    public async Task<OrganizationResponse> ExecuteAsync(OrganizationRequest request, WebApiSession session, CancellationToken cancellationToken)
    {
        var result = await session.Transport.SendAsync(_plan(request), cancellationToken);
        return Fill(_shape(result.Body ?? []));
    }

    private static TResponse Fill(JsonObject body)
    {
        var response = new TResponse();
        foreach (var property in typeof(TResponse).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(property => body.ContainsKey(property.Name)))
        {
            response.Results[property.Name] = SdkJsonReader.Read(body[property.Name], property.PropertyType);
        }

        return response;
    }
}
