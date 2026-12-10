// SPDX-License-Identifier: MIT

using System;
using System.ServiceModel;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Tests;

internal static class TestEnvironment
{
    public static readonly DateTime Now = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    public static readonly Guid UserId = new("11111111-1111-1111-1111-111111111111");

    public static InMemoryOrganizationService NewService()
    {
        return new InMemoryOrganizationService(new InMemoryServiceOptions
        {
            UserId = UserId,
            BusinessUnitId = new Guid("22222222-2222-2222-2222-222222222222"),
            OrganizationId = new Guid("33333333-3333-3333-3333-333333333333"),
            UtcNow = () => Now,
        });
    }

    public static OrganizationServiceFault Fault(Action action)
    {
        return Assert.ThrowsExactly<FaultException<OrganizationServiceFault>>(action).Detail;
    }

    public static Account NewAccount(string name, int? employees = null)
    {
        return new Account { Id = Guid.NewGuid(), Name = name, NumberOfEmployees = employees };
    }
}
