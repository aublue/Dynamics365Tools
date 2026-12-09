// SPDX-License-Identifier: AGPL-3.0-only
// Hand-written stand-in for generated early-bound code.
using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Client;

namespace S4.EarlyBound;

[EntityLogicalName(Account.EntityLogicalName)]
public partial class Account : Entity
{
    public const string EntityLogicalName = "account";

    public static class Fields
    {
        public const string AccountId = "accountid";
        public const string Name = "name";
        public const string Revenue = "revenue";
        public const string CreditOnHold = "creditonhold";
    }

    public Account() : base(EntityLogicalName) { }

    public Guid? AccountId
    {
        get => GetAttributeValue<Guid?>(Fields.AccountId);
        set => SetAttributeValue(Fields.AccountId, value);
    }

    public string? Name
    {
        get => GetAttributeValue<string>(Fields.Name);
        set => SetAttributeValue(Fields.Name, value);
    }

    public Money? Revenue
    {
        get => GetAttributeValue<Money>(Fields.Revenue);
        set => SetAttributeValue(Fields.Revenue, value);
    }

    public bool? CreditOnHold
    {
        get => GetAttributeValue<bool?>(Fields.CreditOnHold);
        set => SetAttributeValue(Fields.CreditOnHold, value);
    }
}
