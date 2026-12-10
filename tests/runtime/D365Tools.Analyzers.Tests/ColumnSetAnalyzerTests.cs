// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class ColumnSetAnalyzerTests
{
    private static Task Run(string body) =>
        Harness.VerifyAsync<ColumnSetAnalyzer>(
            $$"""
            using Microsoft.Xrm.Sdk.Query;

            public class Other { public bool AllColumns { get; set; } }

            public class Sample
            {
                public void Run(bool flag, Other other)
                {
                    {{body}}
                }
            }
            """);

    [TestMethod]
    public Task NewColumnSetTrue_Reported() => Run("var columns = {|D365T003:new ColumnSet(true)|};");

    [TestMethod]
    public Task AllColumnsAssignment_Reported() =>
        Run("""
            var columns = new ColumnSet("name");
            {|D365T003:columns.AllColumns = true|};
            """);

    [TestMethod]
    public Task AllColumnsInitializer_Reported() =>
        Run("var columns = new ColumnSet { {|D365T003:AllColumns = true|} };");

    [TestMethod]
    public Task NewColumnSetFalse_Allowed() => Run("var columns = new ColumnSet(false);");

    [TestMethod]
    public Task NewColumnSetVariable_Allowed() => Run("var columns = new ColumnSet(flag);");

    [TestMethod]
    public Task NewColumnSetColumns_Allowed() => Run("""var columns = new ColumnSet("name", "city");""");

    [TestMethod]
    public Task NewColumnSetEmpty_Allowed() => Run("var columns = new ColumnSet();");

    [TestMethod]
    public Task AllColumnsFalseOrVariable_Allowed() =>
        Run("""
            var columns = new ColumnSet("name");
            columns.AllColumns = false;
            columns.AllColumns = flag;
            """);

    [TestMethod]
    public Task OtherPropertyNamedAllColumns_Allowed() =>
        Run("""
            other.AllColumns = true;
            var columns = new ColumnSet("name");
            var same = columns.AllColumns;
            """);

    [TestMethod]
    public Task OtherTypeWithBooleanConstructor_Allowed() => Run("var text = new System.Text.StringBuilder(true ? 1 : 2);");

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<ColumnSetAnalyzer>(
            "Model.g.cs",
            """
            using Microsoft.Xrm.Sdk.Query;

            public class Generated
            {
                public ColumnSet Run() => new ColumnSet(true);
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<ColumnSetAnalyzer>("public class Plain { }");
}
