// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Alm.Diff;
using D365Tools.Alm.Export;
using D365Tools.Alm.Locking;
using D365Tools.Alm.Push;

namespace D365Tools.Cli;

/// <summary>Text forms shared by the ALM results.</summary>
internal static class AlmText
{
    /// <summary>Writes one line per file change.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="diff">The difference.</param>
    public static void WriteDiff(TextWriter writer, FolderDiff diff)
    {
        diff.Added.ToList().ForEach(file => writer.WriteLine("added   " + file));
        diff.Changed.ToList().ForEach(file => writer.WriteLine("changed " + file));
        diff.Removed.ToList().ForEach(file => writer.WriteLine("removed " + file));
    }

    /// <summary>Writes one line per plan item, or that nothing changes.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="plan">The plan.</param>
    public static void WritePlan(TextWriter writer, IReadOnlyList<PlanItem> plan)
    {
        plan.ToList().ForEach(item => writer.WriteLine(item.ToString()));
        var deletions = plan.Count(item => item.Action == PlanAction.Delete);
        if (deletions > 0)
        {
            writer.WriteLine($"{deletions} deletion(s) planned; nothing is deleted without --apply");
        }

        writer.WriteLine(plan.Count == 0 ? "registration is up to date" : $"{plan.Count} change(s); run with --apply to execute");
    }
}

/// <summary>Result of <c>solution export</c>.</summary>
/// <param name="Solution">The solution.</param>
/// <param name="Added">Files added to the repository folder.</param>
/// <param name="Changed">Files changed.</param>
/// <param name="Removed">Files removed.</param>
/// <param name="NormalizedFiles">Files the normalization changed after unpacking.</param>
/// <param name="DetachedBinaries">Exported binaries replaced by build outputs at pack time.</param>
internal sealed record ExportDocument(
    string Solution,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Changed,
    IReadOnlyList<string> Removed,
    int NormalizedFiles,
    IReadOnlyList<string> DetachedBinaries)
{
    /// <summary>Creates the document.</summary>
    /// <param name="result">The export result.</param>
    /// <returns>The document.</returns>
    public static ExportDocument From(ExportResult result) =>
        new(result.SolutionName, result.Diff.Added, result.Diff.Changed, result.Diff.Removed, result.NormalizedFiles, result.DetachedBinaries);

    /// <summary>Writes the diff summary.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer)
    {
        AlmText.WriteDiff(writer, new FolderDiff(Added, Changed, Removed));
        writer.WriteLine($"{Solution}: {Added.Count} added, {Changed.Count} changed, {Removed.Count} removed");
    }
}

/// <summary>Result of <c>push web</c>.</summary>
/// <param name="Changed">The web resources that differ from the environment.</param>
/// <param name="Total">The number of web resources in the build.</param>
/// <param name="Applied">Whether they were uploaded and published.</param>
internal sealed record WebPushDocument(IReadOnlyList<string> Changed, int Total, bool Applied);

/// <summary>One plan item in JSON.</summary>
/// <param name="Action">The action.</param>
/// <param name="Kind">The record kind.</param>
/// <param name="Id">The id.</param>
/// <param name="Name">The name.</param>
/// <param name="Fields">The changed fields of an update.</param>
internal sealed record PlanView(string Action, string Kind, Guid Id, string Name, IReadOnlyList<string> Fields)
{
    /// <summary>Creates the view.</summary>
    /// <param name="item">The plan item.</param>
    /// <returns>The view.</returns>
    public static PlanView From(PlanItem item) => new(CliJson.Name(item.Action), item.Kind, item.Id, item.Name, item.Fields);
}

/// <summary>Result of <c>push plugin</c>.</summary>
/// <param name="Assembly">The assembly.</param>
/// <param name="Plan">The changes.</param>
/// <param name="Applied">Whether they were executed.</param>
internal sealed record PluginPushDocument(string Assembly, IReadOnlyList<PlanView> Plan, bool Applied);

/// <summary>Result of <c>env diff</c>.</summary>
/// <param name="Solution">The solution.</param>
/// <param name="Different">Whether anything differs.</param>
/// <param name="Added">Files a fresh export has and the repository not.</param>
/// <param name="Changed">Files that differ.</param>
/// <param name="Removed">Files the repository has and a fresh export not.</param>
/// <param name="Plugins">The registration changes a push would make.</param>
/// <param name="WebResources">The web resources that differ from the build.</param>
internal sealed record EnvDiffDocument(
    string Solution,
    bool Different,
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Changed,
    IReadOnlyList<string> Removed,
    IReadOnlyList<PlanView> Plugins,
    IReadOnlyList<string> WebResources)
{
    /// <summary>Creates the document.</summary>
    /// <param name="result">The diff result.</param>
    /// <returns>The document.</returns>
    public static EnvDiffDocument From(EnvDiffResult result) =>
        new(
            result.SolutionName,
            result.HasDifferences,
            result.Solution.Added,
            result.Solution.Changed,
            result.Solution.Removed,
            result.Plugins.Select(PlanView.From).ToList(),
            result.WebResources);

    /// <summary>Writes the differences.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer)
    {
        AlmText.WriteDiff(writer, new FolderDiff(Added, Changed, Removed));
        Plugins.ToList().ForEach(item => writer.WriteLine($"plugin  {item.Action} {item.Kind} {item.Name} ({item.Id:D})"));
        WebResources.ToList().ForEach(name => writer.WriteLine("web     " + name));
        writer.WriteLine(Different ? $"{Solution}: Dev differs from the repository" : $"{Solution}: no differences");
    }
}

/// <summary>Result of <c>lock status</c> and <c>lock release</c>.</summary>
/// <param name="Owner">The holder; <see langword="null"/> when free.</param>
/// <param name="AcquiredOn">When it was taken.</param>
/// <param name="ExpiresOn">When it expires.</param>
/// <param name="Expired">Whether it is expired.</param>
internal sealed record LockDocument(string? Owner, DateTimeOffset? AcquiredOn, DateTimeOffset? ExpiresOn, bool Expired)
{
    /// <summary>Creates the document.</summary>
    /// <param name="state">The lock; <see langword="null"/> when free.</param>
    /// <param name="expired">Whether it is expired.</param>
    /// <returns>The document.</returns>
    public static LockDocument From(LockState? state, bool expired) => new(state?.Owner, state?.AcquiredOn, state?.ExpiresOn, expired);

    /// <summary>Writes the status line.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(TextWriter writer) =>
        writer.WriteLine(Owner is null ? "free" : $"held by {Owner} until {ExpiresOn:O}{(Expired ? " (expired)" : string.Empty)}");
}
