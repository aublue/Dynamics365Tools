// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Alm.Tests.TestSupport;

/// <summary>A new temporary folder, deleted on dispose.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "d3-alm-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string Write(string relative, string content) => Write(relative, System.Text.Encoding.UTF8.GetBytes(content));

    public string Write(string relative, byte[] content)
    {
        var file = Combine(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
        return file;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

/// <summary>A clock whose delays move the time forward instantly.</summary>
internal sealed class FakeClock : IAlmClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    public List<TimeSpan> Delays { get; } = [];

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        Delays.Add(delay);
        Now += delay;
        return Task.CompletedTask;
    }
}

/// <summary>Builds organization service faults and query answers for substitutes.</summary>
internal static class Crm
{
    public static object? Argument(this D365Tools.Runtime.Errors.D365Exception error, string name) =>
        error.Error.Arguments.TryGetValue(name, out var value) ? value : null;

    public static FaultException<OrganizationServiceFault> Fault(int code) =>
        new(new OrganizationServiceFault { ErrorCode = code, Message = "fault" }, new FaultReason("fault"));

    public static IOrganizationServiceAsync2 Service() => Substitute.For<IOrganizationServiceAsync2>();

    /// <summary>Answers every query on a table with the rows.</summary>
    public static void Answer(this IOrganizationServiceAsync2 service, string table, params Entity[] rows) =>
        service.RetrieveMultipleAsync(Arg.Is<QueryBase>(query => ((QueryExpression)query).EntityName == table), Arg.Any<CancellationToken>())
            .Returns(_ => new EntityCollection(rows.ToList()));

    /// <summary>The queries the service received on a table.</summary>
    public static List<QueryExpression> Queries(this IOrganizationServiceAsync2 service, string table) =>
        service.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IOrganizationServiceAsync2.RetrieveMultipleAsync))
            .Select(call => (QueryExpression)call.GetArguments()[0]!)
            .Where(query => query.EntityName == table)
            .ToList();

    /// <summary>The requests the service executed, of a type.</summary>
    public static List<T> Executed<T>(this IOrganizationServiceAsync2 service)
        where T : OrganizationRequest =>
        service.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IOrganizationServiceAsync2.ExecuteAsync))
            .Select(call => call.GetArguments()[0])
            .OfType<T>()
            .ToList();

    /// <summary>The single condition on an attribute of a query.</summary>
    public static ConditionExpression Condition(this QueryExpression query, string attribute) =>
        query.Criteria.Conditions.Single(condition => condition.AttributeName == attribute);
}
