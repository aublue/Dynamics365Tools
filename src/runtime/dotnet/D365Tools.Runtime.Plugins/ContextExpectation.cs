// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// The fluent description of the execution context a plug-in expects. There are two kinds of rule:
/// <list type="bullet">
/// <item><description>
/// <b>Requirements</b> describe the registration: <see cref="Message"/>, <see cref="Stage"/>, <see cref="Mode"/>,
/// <see cref="Entity{TEntity}"/>, <see cref="HasTarget"/>, <see cref="HasPreImage(string)"/> and
/// <see cref="HasPostImage(string)"/> and <see cref="Registered"/>. A failed requirement means a wrong registration and always throws.
/// </description></item>
/// <item><description>
/// <b>Conditions</b> describe when the logic is relevant: <see cref="MaxDepth"/>, <see cref="NotReentrant()"/>,
/// <see cref="ChangedAny"/> and <see cref="ChangedAll"/>. <see cref="Validate"/> throws when one fails;
/// <see cref="ShouldRun"/> returns false instead, so the plug-in can end silently.
/// </description></item>
/// </list>
/// Requirements are checked before conditions, each kind in the order it was stated; the first failure is reported
/// as a <see cref="D365Exception"/> with a <c>plugin.expect.*</c> key.
/// </summary>
public sealed class ContextExpectation
{
    private const string RunningPrefix = "D365Tools.Running.";

    private readonly IPluginExecutionContext _context;
    private readonly List<Func<D365Error?>> _requirements = new List<Func<D365Error?>>();
    private readonly List<Func<D365Error?>> _conditions = new List<Func<D365Error?>>();
    private string? _runningKey;

    internal ContextExpectation(IPluginExecutionContext context)
    {
        _context = context;
    }

    /// <summary>Requires one of the given messages, for example <see cref="PluginMessage.Update"/> or a custom API name.</summary>
    /// <param name="messageNames">The accepted message names.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation Message(params string[] messageNames)
    {
        var names = NotEmpty(messageNames);
        return Require(() => Array.IndexOf(names, _context.MessageName) >= 0
            ? null
            : Mismatch(PluginTextKeys.Plugin.Expect.Message, string.Join(", ", names), _context.MessageName));
    }

    /// <summary>Requires one of the given pipeline stages.</summary>
    /// <param name="stages">The accepted stages.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation Stage(params PluginStage[] stages)
    {
        var accepted = NotEmpty(stages);
        return Require(() => Array.IndexOf(accepted, (PluginStage)_context.Stage) >= 0
            ? null
            : Mismatch(PluginTextKeys.Plugin.Expect.Stage, string.Join(", ", accepted), ((PluginStage)_context.Stage).ToString()));
    }

    /// <summary>Requires the execution mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation Mode(PluginMode mode)
    {
        return Require(() => _context.Mode == (int)mode
            ? null
            : Mismatch(PluginTextKeys.Plugin.Expect.Mode, mode.ToString(), ((PluginMode)_context.Mode).ToString()));
    }

    /// <summary>Requires the primary table of the early-bound type.</summary>
    /// <typeparam name="TEntity">The early-bound type.</typeparam>
    /// <returns>This expectation.</returns>
    public ContextExpectation Entity<TEntity>()
        where TEntity : Entity, new()
    {
        var expected = RowConverter.LogicalNameOf<TEntity>();
        return Require(() => string.Equals(_context.PrimaryEntityName, expected, StringComparison.Ordinal)
            ? null
            : Mismatch(PluginTextKeys.Plugin.Expect.Entity, expected, _context.PrimaryEntityName));
    }

    /// <summary>Requires a target (a row or a reference).</summary>
    /// <returns>This expectation.</returns>
    public ContextExpectation HasTarget()
    {
        return Require(() => Target() is null ? new D365Error(PluginTextKeys.Plugin.Expect.Target) : null);
    }

    /// <summary>Requires the pre-image with the default name <see cref="PluginImages.PreImage"/>.</summary>
    /// <returns>This expectation.</returns>
    public ContextExpectation HasPreImage()
    {
        return HasPreImage(PluginImages.PreImage);
    }

    /// <summary>Requires a pre-image.</summary>
    /// <param name="name">The image name.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation HasPreImage(string name)
    {
        Guard.NotNull(name);
        return Require(() => HasImage(_context.PreEntityImages, name) ? null : Named(PluginTextKeys.Plugin.Expect.PreImage, name));
    }

    /// <summary>Requires the post-image with the default name <see cref="PluginImages.PostImage"/>.</summary>
    /// <returns>This expectation.</returns>
    public ContextExpectation HasPostImage()
    {
        return HasPostImage(PluginImages.PostImage);
    }

    /// <summary>Requires a post-image.</summary>
    /// <param name="name">The image name.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation HasPostImage(string name)
    {
        Guard.NotNull(name);
        return Require(() => HasImage(_context.PostEntityImages, name) ? null : Named(PluginTextKeys.Plugin.Expect.PostImage, name));
    }

    /// <summary>
    /// Requires that the context belongs to one of the declared steps: message, table (when the step names one),
    /// stage and mode (when the step names one) match, and the context carries every image of that step. The
    /// registration check generator passes the steps of the registration attributes; <see cref="PluginBase"/> calls
    /// it before the plug-in logic runs.
    /// </summary>
    /// <param name="steps">The declared steps; any one of them may match.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation Registered(IEnumerable<RegisteredStep> steps)
    {
        var declared = NotEmpty(Guard.NotNull(steps).ToArray());
        return Require(() => RegistrationFailure(declared));
    }

    /// <summary>Condition: the call depth is at most <paramref name="maximum"/>.</summary>
    /// <param name="maximum">The highest accepted depth, at least 1.</param>
    /// <returns>This expectation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maximum"/> is below 1.</exception>
    public ContextExpectation MaxDepth(int maximum)
    {
        if (maximum < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "The maximum depth is at least 1.");
        }

        return Condition(() => _context.Depth <= maximum
            ? null
            : new D365Error(
                PluginTextKeys.Plugin.Expect.Depth,
                new TranslationArgument("maximum", maximum),
                new TranslationArgument("actual", _context.Depth)));
    }

    /// <summary>
    /// Condition: the plug-in step was not triggered, directly or indirectly, by an operation of the same step.
    /// The step is identified by the registered step (<c>OwningExtension</c>).
    /// </summary>
    /// <returns>This expectation.</returns>
    public ContextExpectation NotReentrant()
    {
        return NotReentrant((_context.OwningExtension?.Id ?? Guid.Empty).ToString());
    }

    /// <summary>
    /// Condition: no parent context carries the running marker of <paramref name="scope"/>. When the expectation
    /// passes, the marker is set in the shared variables of this context, so operations this execution triggers can
    /// see it through their parent context.
    /// </summary>
    /// <param name="scope">The identity of the guarded logic, for example a step id or a plug-in name.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation NotReentrant(string scope)
    {
        var key = RunningPrefix + Guard.NotNullOrEmpty(scope);
        _runningKey = key;
        return Condition(() => IsRunningInParent(key) ? new D365Error(PluginTextKeys.Plugin.Expect.Reentrant) : null);
    }

    /// <summary>Condition: the target row contains at least one of the columns. Also requires a target.</summary>
    /// <param name="columns">Logical names from the generated <c>Fields</c> constants.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation ChangedAny(params string[] columns)
    {
        var names = NotEmpty(columns);
        HasTarget();
        return Condition(() => names.Any(TargetContains) ? null : Columns(PluginTextKeys.Plugin.Expect.ChangedAny, names));
    }

    /// <summary>Condition: the target row contains all of the columns. Also requires a target.</summary>
    /// <param name="columns">Logical names from the generated <c>Fields</c> constants.</param>
    /// <returns>This expectation.</returns>
    public ContextExpectation ChangedAll(params string[] columns)
    {
        var names = NotEmpty(columns);
        HasTarget();
        return Condition(() => names.All(TargetContains) ? null : Columns(PluginTextKeys.Plugin.Expect.ChangedAll, names));
    }

    /// <summary>Checks every rule and throws on the first failure, requirement or condition.</summary>
    /// <exception cref="D365Exception">A rule failed; the key names the rule.</exception>
    public void Validate()
    {
        var failure = FirstFailure(_requirements) ?? FirstFailure(_conditions);
        if (failure is not null)
        {
            throw new D365Exception(failure);
        }

        MarkRunning();
    }

    /// <summary>
    /// Checks every rule. Throws on a failed requirement (wrong registration); returns false on a failed condition,
    /// so the plug-in can end silently.
    /// </summary>
    /// <returns>True when the plug-in logic should run.</returns>
    /// <exception cref="D365Exception">A requirement failed; the key names the rule.</exception>
    public bool ShouldRun()
    {
        var failure = FirstFailure(_requirements);
        if (failure is not null)
        {
            throw new D365Exception(failure);
        }

        if (FirstFailure(_conditions) is not null)
        {
            return false;
        }

        MarkRunning();
        return true;
    }

    private static T[] NotEmpty<T>(T[] values)
    {
        if (Guard.NotNull(values).Length == 0)
        {
            throw new ArgumentException("State at least one value.", nameof(values));
        }

        return values;
    }

    private static D365Error? FirstFailure(List<Func<D365Error?>> rules)
    {
        return rules.Select(rule => rule()).FirstOrDefault(error => error is not null);
    }

    private static bool HasImage(EntityImageCollection images, string name)
    {
        return images.TryGetValue(name, out var image) && image is not null;
    }

    private static D365Error Mismatch(TranslationKey key, string expected, string actual)
    {
        return new D365Error(key, new TranslationArgument("expected", expected), new TranslationArgument("actual", actual));
    }

    private static D365Error Named(TranslationKey key, string name)
    {
        return new D365Error(key, new TranslationArgument("name", name));
    }

    private static D365Error Columns(TranslationKey key, string[] names)
    {
        return new D365Error(key, new TranslationArgument("columns", string.Join(", ", names)));
    }

    private D365Error? RegistrationFailure(RegisteredStep[] steps)
    {
        var missing = steps.Where(step => step.Matches(_context)).Select(step => step.MissingImage(_context)).ToArray();
        if (missing.Length == 0)
        {
            return Mismatch(PluginTextKeys.Plugin.Expect.Step, string.Join("; ", steps.Select(step => step.ToString())), RegisteredStep.Describe(_context));
        }

        return missing.Any(error => error is null) ? null : missing[0];
    }

    private object? Target()
    {
        return _context.InputParameters.TryGetValue(PluginContextExtensions.TargetParameter, out var target) ? target : null;
    }

    private bool TargetContains(string column)
    {
        return Target() is Entity row && row.Attributes.ContainsKey(column);
    }

    private bool IsRunningInParent(string key)
    {
        for (var parent = _context.ParentContext; parent is not null; parent = parent.ParentContext)
        {
            if (parent.SharedVariables.ContainsKey(key))
            {
                return true;
            }
        }

        return false;
    }

    private void MarkRunning()
    {
        if (_runningKey is not null)
        {
            _context.SharedVariables[_runningKey] = true;
        }
    }

    private ContextExpectation Require(Func<D365Error?> rule)
    {
        _requirements.Add(rule);
        return this;
    }

    private ContextExpectation Condition(Func<D365Error?> rule)
    {
        _conditions.Add(rule);
        return this;
    }
}
