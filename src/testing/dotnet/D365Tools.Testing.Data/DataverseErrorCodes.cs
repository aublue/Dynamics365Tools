// SPDX-License-Identifier: MIT

namespace D365Tools.Testing.Data;

/// <summary>
/// Error codes that the in-memory service puts into <c>OrganizationServiceFault.ErrorCode</c>. The values are the
/// documented Dataverse error codes, so tests can assert on them as they would against a real environment.
/// </summary>
public static class DataverseErrorCodes
{
    /// <summary>A parameter or value is invalid (0x80040203).</summary>
    public const int InvalidArgument = unchecked((int)0x80040203);

    /// <summary>The row does not exist (0x80040217).</summary>
    public const int ObjectDoesNotExist = unchecked((int)0x80040217);

    /// <summary>A row with the same primary key, or the same association, already exists (0x80040237).</summary>
    public const int DuplicateRecord = unchecked((int)0x80040237);

    /// <summary>A row with the same alternate key values already exists (0x80060892).</summary>
    public const int DuplicateRecordEntityKey = unchecked((int)0x80060892);

    /// <summary>The table is unknown (0x80041102).</summary>
    public const int QueryBuilderNoEntity = unchecked((int)0x80041102);

    /// <summary>The table has no column with the given name (0x80041103).</summary>
    public const int QueryBuilderNoAttribute = unchecked((int)0x80041103);
}
