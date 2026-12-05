using System.Text.RegularExpressions;

namespace Gatehouse.Core.Registration;

/// <summary>
/// The prompt of the intake, read from prompts/registration-draft-vN.md. The file is the version,
/// as for an assessment prompt: its heading names it, and a change is a new file, never an edit in
/// place. A file that does not parse stops with the reason, because a half read prompt would draft
/// with half the rules.
///
/// The file starts with the heading "# registration-draft-vN", and has three sections.
/// "## Settings" names the schema the answer must follow, and may set the reasoning effort.
/// "## Developer message" is what the model is told. "## User message template" shows the source,
/// with {source} where its text goes, on a line of its own inside a fence: a line that starts with
/// three opening angle brackets, the placeholder, and a line of three closing ones. A source cannot
/// write such a fence, so it cannot step out of one.
///
/// A file may hold two more sections, both or neither: "## Second ask developer message" and
/// "## Second ask user message template". They are the second ask: when code refuses a quote of
/// the first answer, the hub asks the model once more with them. The second template shows the
/// source as the first does, and {draft} and {refused}, each once and each alone inside a fence:
/// the first answer and the refused quotes. Both are model output, so neither can write a fence
/// either.
///
/// A line that starts with "## " is a heading of the file, and the reader knows these five. Any
/// other one stops it: a message that showed the model a heading of its own would be cut there
/// without a word.
/// </summary>
public sealed record RegistrationPrompt(
    string Version, string Schema, string? ReasoningEffort, string DeveloperMessage, string UserTemplate,
    string? SecondAskDeveloperMessage = null, string? SecondAskUserTemplate = null)
{
    public const string VersionPrefix = "registration-draft-v";
    public const string SourcePlaceholder = "source";
    public const string DraftPlaceholder = "draft";
    public const string RefusedPlaceholder = "refused";

    private const string SettingsHeading = "## Settings";
    private const string DeveloperHeading = "## Developer message";
    private const string TemplateHeading = "## User message template";
    private const string SecondDeveloperHeading = "## Second ask developer message";
    private const string SecondTemplateHeading = "## Second ask user message template";
    private const string SchemaSetting = "schema";
    private const string EffortSetting = "reasoning effort";

    private static readonly IReadOnlySet<string> Headings =
        new HashSet<string>(StringComparer.Ordinal) { SettingsHeading, DeveloperHeading, TemplateHeading, SecondDeveloperHeading, SecondTemplateHeading };

    private static readonly Regex VersionForm =
        new("^" + VersionPrefix + "[1-9][0-9]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Placeholder =
        new(@"\{(?<name>[^{}]+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static RegistrationPrompt Parse(string fileText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileText);
        var text = fileText.Replace("\r\n", "\n");
        var first = text.Split('\n').First(line => line.Trim().Length > 0);
        var version = first.StartsWith("# ", StringComparison.Ordinal) ? first[2..].Trim() : null;
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException("The prompt file does not start with a \"# version\" heading.");
        }

        var unknown = text.Split('\n').Select(line => line.TrimEnd())
            .FirstOrDefault(line => line.StartsWith("## ", StringComparison.Ordinal) && !Headings.Contains(line));
        if (unknown is not null)
        {
            throw new InvalidOperationException(
                $"The prompt file has a heading this reader does not know: \"{unknown}\". A line of a message cannot start with \"## \".");
        }

        if (!VersionForm.IsMatch(version))
        {
            throw new InvalidOperationException($"The heading names \"{version}\". A prompt of the intake is named {VersionPrefix} and a number.");
        }

        string? schema = null;
        string? effort = null;
        foreach (var line in Section(text, SettingsHeading).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var name = colon < 0 ? line : line[..colon].Trim();
            var value = colon < 0 ? string.Empty : line[(colon + 1)..].Trim();
            switch (name)
            {
                case SchemaSetting when schema is null:
                    schema = value;
                    break;
                case EffortSetting when effort is null:
                    effort = value;
                    break;
                case SchemaSetting or EffortSetting:
                    throw new InvalidOperationException($"The setting \"{name}\" is given twice.");
                default:
                    throw new InvalidOperationException($"The settings hold a line this reader does not know: \"{line}\".");
            }
        }

        if (schema != RegistrationDraftChecks.SchemaName)
        {
            throw new InvalidOperationException(
                $"The settings must name the schema of the answer: \"{SchemaSetting}: {RegistrationDraftChecks.SchemaName}\". They name \"{schema}\".");
        }

        if (effort is not null && !AssessmentPrompt.ReasoningEfforts.Contains(effort))
        {
            throw new InvalidOperationException(
                $"The reasoning effort \"{effort}\" is not one of {string.Join(", ", AssessmentPrompt.ReasoningEfforts)}.");
        }

        var template = Section(text, TemplateHeading);
        HoldPlaceholders(template, "user template", [SourcePlaceholder], "which a source does not have");

        var secondDeveloper = OptionalSection(text, SecondDeveloperHeading);
        var secondTemplate = OptionalSection(text, SecondTemplateHeading);
        if ((secondDeveloper is null) != (secondTemplate is null))
        {
            throw new InvalidOperationException(
                $"The prompt file has one of the two sections of the second ask. It has \"{SecondDeveloperHeading}\" and \"{SecondTemplateHeading}\", or neither.");
        }

        if (secondTemplate is not null)
        {
            HoldPlaceholders(
                secondTemplate, "second ask user template",
                [SourcePlaceholder, DraftPlaceholder, RefusedPlaceholder], "which a second ask does not have");
        }

        return new RegistrationPrompt(version, schema, effort, Section(text, DeveloperHeading), template, secondDeveloper, secondTemplate);
    }

    /// <summary>True when the file holds the two messages of a second ask.</summary>
    public bool HasSecondAsk => SecondAskDeveloperMessage is not null && SecondAskUserTemplate is not null;

    /// <summary>The user message for a source. The source is text from outside: it cannot write a
    /// fence of the message, and it is not read for a placeholder.</summary>
    public string UserMessage(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Placeholder.Replace(UserTemplate, _ => AssessmentPrompt.Fenced(source));
    }

    /// <summary>The developer message of the second ask: the developer message of the first ask,
    /// two line feeds, and the words of the second ask.</summary>
    public string SecondDeveloperMessage() =>
        HasSecondAsk
            ? DeveloperMessage + "\n\n" + SecondAskDeveloperMessage
            : throw new InvalidOperationException($"The prompt {Version} has no second ask.");

    /// <summary>The user message of the second ask. The source, the first answer and the refused
    /// quotes are all text from outside: none can write a fence of the message, and none is read
    /// for a placeholder. Each refused quote is one line.</summary>
    public string SecondUserMessage(string source, string firstAnswer, IEnumerable<RegistrationRefusedQuote> refused)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(firstAnswer);
        ArgumentNullException.ThrowIfNull(refused);
        if (!HasSecondAsk)
        {
            throw new InvalidOperationException($"The prompt {Version} has no second ask.");
        }

        var lines = string.Join('\n', refused.Select(quote => quote.Line));
        return Placeholder.Replace(SecondAskUserTemplate!, match => match.Groups["name"].Value switch
        {
            SourcePlaceholder => AssessmentPrompt.Fenced(source),
            DraftPlaceholder => AssessmentPrompt.Fenced(firstAnswer),
            _ => AssessmentPrompt.Fenced(lines),
        });
    }

    // Every placeholder of a template is one the reader knows, each needed one stands once,
    // alone on its line inside a fence.
    private static void HoldPlaceholders(string template, string which, string[] needed, string unknown)
    {
        foreach (Match match in Placeholder.Matches(template))
        {
            if (!needed.Contains(match.Groups["name"].Value))
            {
                throw new InvalidOperationException($"The {which} names {match.Value}, {unknown}.");
            }
        }

        foreach (var one in needed)
        {
            if (Placeholder.Matches(template).Count(match => match.Groups["name"].Value == one) != 1)
            {
                throw new InvalidOperationException($"The {which} must show {{{one}}}, once.");
            }

            if (!Regex.IsMatch(template, @"(?m)^<<<[^<>\n]*\n\{" + one + @"\}\n>>>$", RegexOptions.CultureInvariant))
            {
                throw new InvalidOperationException(
                    $"The {which} must show {{{one}}} on a line of its own inside a fence: a line that starts with <<<, then {{{one}}}, then a line >>>.");
            }
        }
    }

    // A section the file may leave out: null when its heading is not there.
    private static string? OptionalSection(string text, string heading) =>
        text.Split('\n').Any(line => line.TrimEnd() == heading) ? Section(text, heading) : null;

    // The text of a section: from the line of its heading to the next heading of the same rank.
    private static string Section(string text, string heading)
    {
        var lines = text.Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(index => lines[index].TrimEnd() == heading).ToList();
        if (starts.Count == 0)
        {
            throw new InvalidOperationException($"The prompt file has no \"{heading}\" section.");
        }

        if (starts.Count > 1)
        {
            throw new InvalidOperationException($"The prompt file has the \"{heading}\" section twice.");
        }

        var body = string.Join('\n', lines.Skip(starts[0] + 1).TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal))).Trim();
        if (body.Length == 0)
        {
            throw new InvalidOperationException($"The \"{heading}\" section is empty.");
        }

        return body;
    }
}

/// <summary>One quote of a draft registration that code refused because the source does not
/// hold it word for word: the field it is in (such as facts.stage or notFollowed[2]) and the
/// quote. The quote is model output.</summary>
public sealed record RegistrationRefusedQuote(string Where, string Quote)
{
    private static readonly Regex LineBreaks =
        new(@"[\r\n]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The quote as one line of the second ask: the field, and the quote, with a line
    /// break made a space, so that one quote is one line.</summary>
    public string Line => $"{Where}: {LineBreaks.Replace(Quote, " ")}";
}
