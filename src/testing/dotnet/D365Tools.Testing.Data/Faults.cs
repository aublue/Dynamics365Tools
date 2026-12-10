// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using System.Linq;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data;

/// <summary>Builds the faults that Dataverse returns for invalid operations.</summary>
internal static class Faults
{
    public static FaultException<OrganizationServiceFault> Create(int errorCode, string message)
    {
        var fault = new OrganizationServiceFault { ErrorCode = errorCode, Message = message };
        return new FaultException<OrganizationServiceFault>(fault, new FaultReason(message));
    }

    public static FaultException<OrganizationServiceFault> NotFound(string table, Guid id)
    {
        return Create(DataverseErrorCodes.ObjectDoesNotExist, Format("Entity '{0}' With Id = {1} Does Not Exist", table, id));
    }

    public static FaultException<OrganizationServiceFault> NotFoundByKey(string table, KeyAttributeCollection keys)
    {
        var values = string.Join(", ", keys.Select(pair => Format("{0}={1}", pair.Key, pair.Value)));
        return Create(DataverseErrorCodes.ObjectDoesNotExist, Format("A record with the specified key values does not exist in {0} entity ({1})", table, values));
    }

    public static FaultException<OrganizationServiceFault> DuplicateRecord(string table, Guid id)
    {
        return Create(DataverseErrorCodes.DuplicateRecord, Format("Cannot insert duplicate key. Table '{0}' already contains a row with id {1}.", table, id));
    }

    public static FaultException<OrganizationServiceFault> DuplicateKey(string table, string keyName)
    {
        return Create(DataverseErrorCodes.DuplicateRecordEntityKey, Format("A record that has the attribute values of the entity key '{0}' already exists in table '{1}'.", keyName, table));
    }

    public static FaultException<OrganizationServiceFault> UnknownTable(string table)
    {
        return Create(DataverseErrorCodes.QueryBuilderNoEntity, Format("Could not find a table with the logical name '{0}'.", table));
    }

    public static FaultException<OrganizationServiceFault> UnknownAttribute(string table, string attribute)
    {
        return Create(DataverseErrorCodes.QueryBuilderNoAttribute, Format("'{0}' entity doesn't contain attribute with Name = '{1}'.", table, attribute));
    }

    public static FaultException<OrganizationServiceFault> WrongType(string table, string attribute, Type expected, Type actual)
    {
        return Create(DataverseErrorCodes.InvalidArgument, Format("Incorrect type of attribute value for '{0}.{1}': expected {2}, got {3}.", table, attribute, expected.Name, actual.Name));
    }

    public static FaultException<OrganizationServiceFault> InvalidArgument(string message)
    {
        return Create(DataverseErrorCodes.InvalidArgument, message);
    }

    public static string Format(string format, params object[] arguments)
    {
        return string.Format(CultureInfo.InvariantCulture, format, arguments);
    }
}
