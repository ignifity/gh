using Gatehouse.Core;
using Microsoft.Extensions.Configuration;

namespace Gatehouse.Hub;

/// <summary>One judge the operator named in the configuration of the hub: the account it is
/// on, the deployment, and whether the deployment takes a reasoning effort. A model that does
/// not reason refuses the setting, so the hub must not send it one.</summary>
public sealed record NamedJudgeSetting(string Name, Uri Endpoint, string Deployment, bool SendsReasoningEffort);

/// <summary>
/// The judges an operator names in App Configuration, beside the one the hub serves with
/// (13 Nov 2026; essential outcome 3A, residency). Where a prompt is processed depends on the
/// deployment: a Global Standard deployment may process in any Azure region, and a Standard
/// deployment processes in the region of its account (Microsoft Learn, read 13 Nov 2026). So
/// the organization names a judge for each deployment it may use, an evaluation batch grades
/// a judge by its name before it serves a card, and one setting says which judge serves.
///
/// The keys, all under Gatehouse:Agents:Assessment:Judges:{name}:
///   Endpoint    the https address of the account
///   Deployment  the name of the deployment on that account
///   Reasoning   true or false: whether the deployment takes a reasoning effort. True when it is left out
/// A name is lower case letters, digits and hyphens, at most 32. A judge that is half named
/// is left out and says why: an evaluation run that names it ends with that reason, and the
/// hub still starts, because a judge beside the serving one is not needed to serve.
/// </summary>
public static class NamedJudges
{
    public const string Section = "Gatehouse:Agents:Assessment:Judges";

    /// <summary>The key that names the judge the hub serves with, among the named ones. When it
    /// is not set the hub serves as it always did: the deployment of
    /// Gatehouse:Agents:Assessment:Model on the account of OPENAI_ENDPOINT.</summary>
    public const string ServingKey = "Gatehouse:Agents:Assessment:Judge";

    /// <summary>The judges the configuration names, and one line for each that cannot be used.</summary>
    public static (IReadOnlyList<NamedJudgeSetting> Judges, IReadOnlyDictionary<string, string> Unreadable) Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var judges = new List<NamedJudgeSetting>();
        var unreadable = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var section in configuration.GetSection(Section).GetChildren().OrderBy(child => child.Key, StringComparer.Ordinal))
        {
            var name = section.Key;
            if (!EvaluationRequest.IsJudgeName(name))
            {
                // A name that is not one cannot be asked for, so it is kept under what was written.
                unreadable[name] = "its name is not lower case letters, digits and hyphens, at most 32.";
                continue;
            }

            var endpoint = section["Endpoint"];
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps)
            {
                unreadable[name] = "its Endpoint is not an https address.";
                continue;
            }

            var deployment = section["Deployment"];
            if (string.IsNullOrWhiteSpace(deployment))
            {
                unreadable[name] = "it has no Deployment.";
                continue;
            }

            var reasoning = section["Reasoning"];
            var sendsReasoningEffort = true;
            if (!string.IsNullOrWhiteSpace(reasoning) && !bool.TryParse(reasoning, out sendsReasoningEffort))
            {
                unreadable[name] = "its Reasoning is not true or false.";
                continue;
            }

            judges.Add(new NamedJudgeSetting(name, address, deployment.Trim(), sendsReasoningEffort));
        }

        return (judges, unreadable);
    }

    /// <summary>The judge the hub serves with when the configuration names one: the named judge
    /// of that name. Null when the key is not set. A name that no usable judge has stops the
    /// start with the reason: a hub that served with another judge than the operator named
    /// would process prompts where the operator said it must not.</summary>
    public static NamedJudgeSetting? Serving(
        IConfiguration configuration, IReadOnlyList<NamedJudgeSetting> judges, IReadOnlyDictionary<string, string> unreadable)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(judges);
        ArgumentNullException.ThrowIfNull(unreadable);

        var name = configuration[ServingKey];
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        name = name.Trim();
        if (judges.FirstOrDefault(judge => judge.Name == name) is { } serving)
        {
            return serving;
        }

        throw new InvalidOperationException(
            unreadable.TryGetValue(name, out var why)
                ? $"{ServingKey} names the judge {name}, and it cannot be used: {why} Mend it under {Section}:{name} in App Configuration."
                : $"{ServingKey} names the judge {name}, and {Section} holds no judge of that name. " +
                  $"Name it there with its Endpoint and its Deployment, or take the key out to serve with {HubOptions.AssessmentModelKey}.");
    }
}

/// <summary>A named judge as the hub uses it: the client, and the deployment its records name.</summary>
public sealed record NamedJudge(string Name, string Deployment, IJudge Judge);

/// <summary>
/// The judges a run can be asked of beside the one the hub serves with: by name, for an
/// evaluation run that names one. It also says why a name cannot be used, in the words the
/// run then ends with.
/// </summary>
public sealed class JudgeSet(IReadOnlyList<NamedJudge> judges, IReadOnlyDictionary<string, string>? unreadable = null)
{
    public static readonly JudgeSet None = new([]);

    private readonly IReadOnlyDictionary<string, string> _unreadable = unreadable ?? new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The names of the judges that can be used, in order.</summary>
    public IReadOnlyList<string> Names { get; } = [.. judges.Select(judge => judge.Name).Order(StringComparer.Ordinal)];

    public bool TryGet(string name, out NamedJudge judge)
    {
        judge = judges.FirstOrDefault(one => one.Name == name)!;
        return judge is not null;
    }

    /// <summary>The deployment of a named judge, or null for a name that cannot be used.</summary>
    public string? DeploymentOf(string name) => TryGet(name, out var judge) ? judge.Deployment : null;

    /// <summary>Why an evaluation run that names this judge cannot be judged.</summary>
    public string WhyNot(string name) =>
        _unreadable.TryGetValue(name, out var why)
            ? $"the judge {name} is named in the configuration of this hub and cannot be used: {why}"
            : Names.Count == 0
                ? $"the judge {name} is not a judge of this hub: its configuration names no judge beside the one it serves with."
                : $"the judge {name} is not among the judges this hub is configured with: {string.Join(", ", Names)}.";
}
