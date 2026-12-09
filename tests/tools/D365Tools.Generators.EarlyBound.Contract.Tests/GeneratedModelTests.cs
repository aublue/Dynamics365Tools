// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using Acme.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Client;

namespace D365Tools.Generators.EarlyBound.Contract.Tests;

[TestClass]
public sealed class GeneratedModelTests
{
    [TestMethod]
    public void Table_Constants_DescribeTheTable()
    {
        string[] constants =
        [
            Acme_Project.EntityLogicalName,
            Acme_Project.EntitySchemaName,
            Acme_Project.EntitySetName,
            Acme_Project.PrimaryIdAttribute,
            Acme_Project.PrimaryNameAttribute,
            Acme_Project.Fields.Acme_Budget,
            Contact.LookupTargets.ParentCustomerId.Account,
            Account.Relationships.Contact_customer_accounts,
            Acme_Project.Relationships.Acme_project_contact,
            Acme_Project.Keys.Acme_ProjectNumber,
            Acme_CalculateScoreRequest.MessageName,
            Acme_CalculateScoreRequest.ParameterNames.IncludeBudget,
        ];

        CollectionAssert.AreEqual(
            new[]
            {
                "acme_project", "acme_Project", "acme_projects", "acme_projectid", "acme_name", "acme_budget", "account",
                "contact_customer_accounts", "acme_project_contact", "acme_projectnumber", "acme_CalculateScore", "IncludeBudget",
            },
            constants);
        CollectionAssert.AreEqual(new[] { 1, 2 }, new[] { Account.EntityTypeCode, Contact.EntityTypeCode });
    }

    [TestMethod]
    public void Table_NewRow_HasLogicalNameAndProxyAttributes()
    {
        var project = new Acme_Project();

        Assert.AreEqual("acme_project", project.LogicalName);
        Assert.IsEmpty(project.Attributes);
        var logicalName = (EntityLogicalNameAttribute)Attribute.GetCustomAttribute(typeof(Acme_Project), typeof(EntityLogicalNameAttribute))!;
        Assert.AreEqual("acme_project", logicalName.LogicalName);
        Assert.IsNotNull(Attribute.GetCustomAttribute(typeof(Acme_Project).Assembly, typeof(ProxyTypesAssemblyAttribute)));
    }

    [TestMethod]
    public void Properties_RoundTripThroughTheAttributeCollection()
    {
        var account = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());
        var kickoff = new DateTime(2026, 12, 10, 9, 30, 0, DateTimeKind.Utc);
        var project = new Acme_Project
        {
            Acme_Name = "Migration",
            Acme_AccountId = account,
            Acme_Budget = new Money(1500.50m),
            Acme_IsBillable = true,
            Acme_Kickoff = kickoff,
        };

        Assert.AreEqual("Migration", project["acme_name"]);
        Assert.AreSame(account, project["acme_accountid"]);
        Assert.AreEqual(1500.50m, ((Money)project["acme_budget"]).Value);
        Assert.IsTrue((bool)project["acme_isbillable"]);
        Assert.AreEqual(kickoff, project["acme_kickoff"]);
        Assert.AreEqual("Migration", project.Acme_Name);
        Assert.AreSame(account, project.Acme_AccountId);
        Assert.AreEqual(1500.50m, project.Acme_Budget.Value);
        Assert.IsTrue(project.Acme_IsBillable);
        Assert.AreEqual(kickoff, project.Acme_Kickoff);
    }

    [TestMethod]
    public void Properties_WithoutValue_AreNull()
    {
        var account = new Account();

        Assert.IsNull(account.Name);
        Assert.IsNull(account.NumberOfEmployees);
        Assert.IsNull(account.Revenue);
        Assert.IsNull(account.Address1_Latitude);
        Assert.IsNull(account.VersionNumber);
        Assert.IsNull(account.EntityImage);
        Assert.IsNull(account.AccountId);
        Assert.IsNull(account.StateCode);
        Assert.IsNull(new Acme_Project().Acme_Tags);
    }

    [TestMethod]
    public void Properties_NotValidForCreateOrUpdate_HaveNoSetter()
    {
        Assert.IsFalse(typeof(Contact).GetProperty(nameof(Contact.FullName))!.CanWrite);
        Assert.IsFalse(typeof(Account).GetProperty(nameof(Account.CreatedOn))!.CanWrite);
        Assert.IsFalse(typeof(Acme_Project).GetProperty(nameof(Acme_Project.Acme_Specification))!.CanWrite);
        Assert.IsTrue(typeof(Account).GetProperty(nameof(Account.StateCode))!.CanWrite);
        Assert.IsTrue(typeof(Contact).GetProperty(nameof(Contact.LastName))!.CanWrite);
    }

    [TestMethod]
    public void ReadOnlyProperties_ReadValuesTheServerSet()
    {
        var created = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var late = new Entity("contact") { ["fullname"] = "Ada Lovelace", ["createdon"] = created, ["versionnumber"] = 42L };

        var contact = late.ToEntity<Contact>();

        Assert.AreEqual("Ada Lovelace", contact.FullName);
        Assert.AreEqual(created, contact.CreatedOn);
        Assert.AreEqual(42L, contact.VersionNumber);
    }

    [TestMethod]
    public void Id_AndPrimaryKeyColumn_StayInSync()
    {
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        var account = new Account { Id = id };

        Assert.AreEqual(id, account.AccountId);
        Assert.AreEqual(id, account["accountid"]);

        account.AccountId = other;

        Assert.AreEqual(other, account.Id);
        Assert.AreEqual(other, account.ToEntityReference().Id);

        account.AccountId = null;

        Assert.AreEqual(Guid.Empty, account.Id);
        Assert.IsFalse(account.Contains("accountid"));
    }

    [TestMethod]
    public void Choice_SetEnum_StoresOptionSetValue()
    {
        var project = new Acme_Project { Acme_Phase = Acme_Project_Acme_Phase.InProgress, Acme_Priority = Acme_priority.High };

        Assert.AreEqual(100000001, ((OptionSetValue)project["acme_phase"]).Value);
        Assert.AreEqual(100000002, project.Acme_PriorityRaw.Value);
        Assert.AreEqual(Acme_Project_Acme_Phase.InProgress, project.Acme_Phase);
        Assert.AreEqual(Acme_priority.High, project.Acme_Priority);
    }

    [TestMethod]
    public void Choice_SetNull_StoresNull()
    {
        var project = new Acme_Project { Acme_Phase = Acme_Project_Acme_Phase.Done };

        project.Acme_Phase = null;

        Assert.IsTrue(project.Contains("acme_phase"));
        Assert.IsNull(project["acme_phase"]);
        Assert.IsNull(project.Acme_Phase);
    }

    [TestMethod]
    public void Choice_UnknownOptionValue_IsNullAsEnumAndKeptRaw()
    {
        var project = new Acme_Project { Acme_PhaseRaw = new OptionSetValue(999) };

        Assert.IsNull(project.Acme_Phase);
        Assert.AreEqual(999, project.Acme_PhaseRaw.Value);
        Assert.IsNull(Acme_priorityConverter.FromValue(7));
        Assert.AreEqual(Acme_priority.Low, Acme_priorityConverter.FromValue(100000000));
    }

    [TestMethod]
    public void Choice_EnumMembers_HaveTheOptionValues()
    {
        Assert.AreEqual(0, (int)Account_StateCode.Active);
        Assert.AreEqual(1, (int)Account_StateCode.Inactive);
        Assert.AreEqual(100000002, (int)Acme_Project_Acme_Phase._1stReview);
        Assert.AreEqual(100000002, (int)Acme_projecttag.RD);
        Assert.AreEqual(100000003, (int)Acme_projecttag.Internal_2);
    }

    [TestMethod]
    public void State_AndStatus_MapToTheirEnums()
    {
        var late = new Entity("account") { ["statecode"] = new OptionSetValue(1), ["statuscode"] = new OptionSetValue(2) };

        var account = late.ToEntity<Account>();

        Assert.AreEqual(Account_StateCode.Inactive, account.StateCode);
        Assert.AreEqual(Account_StatusCode.Inactive, account.StatusCode);
    }

    [TestMethod]
    public void MultiSelect_RoundTripsThroughOptionSetValueCollection()
    {
        var project = new Acme_Project { Acme_Tags = new[] { Acme_projecttag.CustomerFacing, Acme_projecttag.RD } };

        var stored = (OptionSetValueCollection)project["acme_tags"];

        CollectionAssert.AreEqual(new[] { 100000001, 100000002 }, stored.Select(option => option.Value).ToArray());
        CollectionAssert.AreEqual(new[] { Acme_projecttag.CustomerFacing, Acme_projecttag.RD }, project.Acme_Tags.ToArray());
    }

    [TestMethod]
    public void MultiSelect_UnknownOptionValues_AreLeftOutOfTheEnumListAndKeptRaw()
    {
        var project = new Acme_Project
        {
            Acme_TagsRaw = new OptionSetValueCollection { new OptionSetValue(5), new OptionSetValue(100000000) },
        };

        CollectionAssert.AreEqual(new[] { Acme_projecttag.Internal }, project.Acme_Tags.ToArray());
        Assert.HasCount(2, project.Acme_TagsRaw);
    }

    [TestMethod]
    public void MultiSelect_SetNullOrEmpty_StoresNullOrEmptyCollection()
    {
        var project = new Acme_Project { Acme_Tags = Array.Empty<Acme_projecttag>() };

        Assert.IsEmpty(project.Acme_TagsRaw);
        Assert.IsEmpty(project.Acme_Tags);

        project.Acme_Tags = null;

        Assert.IsTrue(project.Contains("acme_tags"));
        Assert.IsNull(project.Acme_TagsRaw);
    }

    [TestMethod]
    public void AlternateKey_Helpers_BuildKeyedReferences()
    {
        var account = new EntityReference(Account.EntityLogicalName, Guid.NewGuid());

        var byNumber = Acme_Project.ReferenceByAcme_ProjectNumber("P-001");
        var byAccount = Acme_Project.ReferenceByAcme_AccountNumber(account, "P-002");

        Assert.AreEqual("acme_project", byNumber.LogicalName);
        Assert.AreEqual(Guid.Empty, byNumber.Id);
        Assert.AreEqual("P-001", byNumber.KeyAttributes["acme_number"]);
        Assert.HasCount(2, byAccount.KeyAttributes);
        Assert.AreSame(account, byAccount.KeyAttributes["acme_accountid"]);
        Assert.AreEqual("P-002", byAccount.KeyAttributes["acme_number"]);
    }

    [TestMethod]
    public void CustomApiRequest_TypedParameters_FillTheParameterCollection()
    {
        var target = new EntityReference(Acme_Project.EntityLogicalName, Guid.NewGuid());
        var request = new Acme_CalculateScoreRequest { Target = target, Weight = 0.5m, IncludeBudget = true };

        Assert.AreEqual("acme_CalculateScore", request.RequestName);
        Assert.AreSame(target, request.Parameters["Target"]);
        Assert.AreEqual(0.5m, request.Parameters["Weight"]);
        Assert.IsTrue((bool)request.Parameters["IncludeBudget"]);
        Assert.IsFalse(request.Parameters.Contains("AsOf"));
        Assert.AreSame(target, request.Target);
        Assert.AreEqual(0.5m, request.Weight);
        Assert.IsTrue(request.IncludeBudget);
        Assert.IsNull(request.AsOf);
        Assert.IsNull(request.Account);
    }

    [TestMethod]
    public void CustomApiRequest_MissingRequiredValueParameter_ReadsAsDefault()
    {
        var request = new Acme_TypeProbeRequest();

        Assert.AreEqual(0, request.IntegerValue);
        Assert.IsFalse(request.BooleanValue);
        Assert.AreEqual(Guid.Empty, request.GuidValue);
        Assert.IsNull(request.StringArrayValue);
        Assert.IsNull(request.EntityCollectionValue);
    }

    [TestMethod]
    public void CustomApiResponse_TypedProperties_ReadTheResults()
    {
        var response = new Acme_CalculateScoreResponse();

        Assert.IsNull(response.Score);
        Assert.IsNull(response.Summary);

        response.Results[Acme_CalculateScoreResponse.ResultNames.Score] = 87.5m;
        response.Results["Rating"] = new OptionSetValue(3);
        response.Results["Summary"] = "good";

        Assert.AreEqual(87.5m, response.Score);
        Assert.AreEqual(3, response.Rating.Value);
        Assert.AreEqual("good", response.Summary);
        Assert.IsFalse(typeof(Acme_CalculateScoreResponse).GetProperty(nameof(Acme_CalculateScoreResponse.Score))!.CanWrite);
    }

    [TestMethod]
    public void CustomApi_ProxyAttributes_NameTheMessage()
    {
        var request = (RequestProxyAttribute)Attribute.GetCustomAttribute(typeof(Acme_TypeProbeRequest), typeof(RequestProxyAttribute))!;
        var response = (ResponseProxyAttribute)Attribute.GetCustomAttribute(typeof(Acme_TypeProbeResponse), typeof(ResponseProxyAttribute))!;

        Assert.AreEqual("acme_TypeProbe", request.Name);
        Assert.AreEqual("acme_TypeProbe", response.Name);
    }

    [TestMethod]
    public void CustomApi_EveryParameterType_RoundTrips()
    {
        var id = Guid.NewGuid();
        var rows = new EntityCollection();
        var request = new Acme_TypeProbeRequest
        {
            BooleanValue = true,
            DateTimeValue = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc),
            DecimalValue = 1.5m,
            EntityValue = new Account(),
            EntityCollectionValue = rows,
            EntityReferenceValue = new EntityReference("contact", id),
            FloatValue = 2.5,
            IntegerValue = 3,
            MoneyValue = new Money(4m),
            PicklistValue = new OptionSetValue(5),
            StringValue = "six",
            StringArrayValue = new[] { "seven" },
            GuidValue = id,
        };

        Assert.HasCount(13, request.Parameters);
        Assert.IsTrue(request.BooleanValue);
        Assert.AreEqual(2026, request.DateTimeValue.Year);
        Assert.AreEqual(1.5m, request.DecimalValue);
        Assert.IsInstanceOfType<Account>(request.EntityValue);
        Assert.AreSame(rows, request.EntityCollectionValue);
        Assert.AreEqual(id, request.EntityReferenceValue.Id);
        Assert.AreEqual(2.5, request.FloatValue);
        Assert.AreEqual(3, request.IntegerValue);
        Assert.AreEqual(4m, request.MoneyValue.Value);
        Assert.AreEqual(5, request.PicklistValue.Value);
        Assert.AreEqual("six", request.StringValue);
        Assert.AreEqual("seven", request.StringArrayValue[0]);
        Assert.AreEqual(id, request.GuidValue);
    }
}
