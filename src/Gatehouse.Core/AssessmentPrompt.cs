using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>One requirement chunk as the prompt sees it. The heading path is the chunk's
/// title column; the body is the requirement text the finding will cite. Detail is the text
/// the role files attach to the requirement (a row of a table, guidance) and Definitions the
/// instrument's own definitions of terms the text uses; both are empty for a prompt or a
/// snapshot from before the roles.</summary>
public sealed record RequirementInput(
    string Document, string HeadingPath, string Body, string Detail = "", string Definitions = "");

/// <summary>One scope decision as the prompt sees it: the instruments it is for, their scope
/// clauses, numbered so the answer can name the one that decided, and the definitions of the
/// terms those clauses use. ScopeClauses holds every clause in one block, for a prompt that
/// asks for the decision (assessment-v7 and v8). CoveringClauses and Exclusions hold the same
/// clauses in two blocks, as people marked them, for a prompt that asks two questions
/// (assessment-v9 on); the numbers are the same in both forms.</summary>
public sealed record ScopeInput(
    string Instruments, string ScopeClauses, string Definitions = "", string CoveringClauses = "", string Exclusions = "");

/// <summary>One scope clause as the prompt sees it when the clauses are asked one at a time
/// (assessment-v11 on): the instruments the answer is for, the clause with its heading, the
/// detail people attached to the clause, and the definitions of terms the clause or its detail
/// use.</summary>
public sealed record ScopeClauseInput(string Instruments, string Clause, string Detail = "", string Definitions = "");

/// <summary>One registration as the prompt sees it, read from the AISystem work item.</summary>
public sealed record RegistrationInput(
    string Title, string Owner, string IntendedUse, string RiskTier, string Frameworks, string Description);

/// <summary>One text file of the card as the prompt sees it (assessment-v15 on): its name, the
/// SHA-256 of its bytes as the evidence store keeps them, and its text. The owner of a system
/// attaches such a file as evidence, so it is text from outside like the registration: it is
/// scanned before a model sees it, and it can never write a fence of the user message.</summary>
public sealed record EvidenceFileInput(string Name, string Sha256, string Text);

/// <summary>
/// The assessment prompt, loaded from prompts/{version}.md in the repository and baked into
/// the hub image (spoke-design decision 11). The file is the version: the heading names it,
/// the run id hashes it, and a prompt change is a new file, never an edit in place. A file
/// that does not parse stops the run with the reason, because a half read prompt would
/// judge with half the rules.
/// </summary>
public sealed record AssessmentPrompt(string Version, string DeveloperMessage, string UserTemplate)
{
    private const string DeveloperHeading = "## Developer message";
    private const string TemplateHeading = "## User message template";
    private const string ScopeDeveloperHeading = "## Scope developer message";
    private const string ScopeTemplateHeading = "## Scope user message template";
    private const string SettingsHeading = "## Settings";
    private const string ScopeConditionHeading = "## Scope condition developer message";
    private const string ScopeExclusionHeading = "## Scope exclusion developer message";
    private const string ScopeClauseTemplateHeading = "## Scope clause user message template";
    private const string FilesDeveloperHeading = "## Files developer message";
    private const string FilesTemplateHeading = "## Files user message template";

    private const string EffortSetting = "reasoning effort";
    private const string ScopeEffortSetting = "scope reasoning effort";
    private const string OrderSetting = "answer order";
    private const string ResultFirst = "result first";
    private const string ReasonFirstValue = "reason first";
    private const string FormSetting = "answer form";
    private const string FormResult = "result";
    private const string FormByPart = "by part";

    /// <summary>The reasoning efforts a prompt file may ask for. "none" says so in the request;
    /// a file without the setting sends nothing and the model's own default holds.</summary>
    public static readonly IReadOnlyList<string> ReasoningEfforts = ["none", "low", "medium", "high"];

    /// <summary>What a block of the user message says when there is nothing to put in it.</summary>
    public const string Nothing = "(none)";

    private static readonly IReadOnlySet<string> RegistrationPlaceholders = new HashSet<string>(StringComparer.Ordinal)
    {
        "title", "owner", "intended use", "risk tier", "frameworks", "description",
    };

    private static readonly IReadOnlySet<string> UserPlaceholders = new HashSet<string>(RegistrationPlaceholders, StringComparer.Ordinal)
    {
        "document", "heading path", "chunk body", "detail", "definitions",
    };

    private const string FilesBlock = "files";

    private static readonly IReadOnlySet<string> FilesPlaceholders = new HashSet<string>(UserPlaceholders, StringComparer.Ordinal)
    {
        FilesBlock,
    };

    private const string OneBlock = "scope clauses";
    private const string CoveringBlock = "covering clauses";
    private const string ExclusionsBlock = "exclusions";

    private static readonly IReadOnlySet<string> ScopePlaceholders = new HashSet<string>(RegistrationPlaceholders, StringComparer.Ordinal)
    {
        "instruments", OneBlock, CoveringBlock, ExclusionsBlock, "definitions",
    };

    private const string ClauseBlock = "clause";

    private static readonly IReadOnlySet<string> ScopeClausePlaceholders = new HashSet<string>(RegistrationPlaceholders, StringComparer.Ordinal)
    {
        "instruments", ClauseBlock, "detail", "definitions",
    };

    /// <summary>The second part of a prompt file, from assessment-v7 on: the instructions for
    /// the scope decision (does an instrument cover this system), made once for each group of
    /// instruments before any of their requirements is judged. Null in a file without that
    /// part: such a prompt makes no scope decision.</summary>
    public string? ScopeDeveloperMessage { get; init; }

    /// <summary>The user message of the scope decision; set together with the message above.</summary>
    public string? ScopeUserTemplate { get; init; }

    /// <summary>The third form of the scope part, from assessment-v11 on: each scope clause is
    /// asked alone. This is the developer message for a clause people marked as a gate, a
    /// condition of scope: do the registration's facts meet it. Null in a file without this form.</summary>
    public string? ScopeConditionMessage { get; init; }

    /// <summary>The developer message for a clause people marked as an exclusion: does a fact
    /// place the system inside it. Set together with the message above.</summary>
    public string? ScopeExclusionMessage { get; init; }

    /// <summary>The user message for one scope clause; set together with the two messages above.</summary>
    public string? ScopeClauseTemplate { get; init; }

    /// <summary>The part that reads the text files of a card, from assessment-v15 on: the
    /// developer message for a requirement that is judged with files. Null in a file without
    /// that part: such a prompt reads no file, like every prompt before.</summary>
    public string? FilesDeveloperMessage { get; init; }

    /// <summary>The user message for a requirement that is judged with files: the blocks of the
    /// user message and one more, the files. Set together with the message above.</summary>
    public string? FilesUserTemplate { get; init; }

    /// <summary>True when the prompt reads the text files of a card as evidence for a finding
    /// (essential outcome 4D). A card with no file that can be read is judged with the other
    /// two messages, word for word as a prompt without this part would judge it.</summary>
    public bool ReadsFiles => FilesUserTemplate is not null;

    /// <summary>True when the scope clauses are asked one at a time (assessment-v11 on) and the
    /// application puts the answers together: every condition must hold and no exclusion may
    /// (<see cref="ScopeByClause"/>). The first grading with reasoning (11 Nov 2026) showed
    /// votes that read two conditions of one instrument as a choice.</summary>
    public bool ScopeAskedByClause => ScopeClauseTemplate is not null;

    /// <summary>True when the file holds a scope part, in any of its forms.</summary>
    public bool HasScope => (ScopeDeveloperMessage is not null && ScopeUserTemplate is not null) || ScopeAskedByClause;

    /// <summary>How hard the judge is asked to think about one requirement before it answers
    /// (assessment-v10 on, the "## Settings" section): none, low, medium or high. Null in a file
    /// without the setting: nothing is sent, as for every prompt before v10. The first grading
    /// on cards no prompt had seen (11 Nov 2026) found answers the size of the answer alone:
    /// the model was never asked to reason.</summary>
    public string? ReasoningEffort { get; init; }

    /// <summary>The same for the scope questions. A file that sets only the judge's effort
    /// uses it here too.</summary>
    public string? ScopeReasoningEffort { get; init; }

    /// <summary>True when the answer gives its evidence and its reason before its result
    /// (assessment-v10 on). The fields of a strict answer are written in the order of the
    /// schema, so with the result first the label is chosen before the reason is written.</summary>
    public bool ReasonFirst { get; init; }

    /// <summary>True when the judge answers by part (assessment-v12 on, the setting "answer form:
    /// by part"): it lists the parts of the requirement with the registration's own words for
    /// each, and the application works out the result (<see cref="FindingByPart"/>). False for
    /// every prompt before, where the judge names the result. Twelve runs of four systems
    /// (12 Nov 2026) showed the same facts given another result from one run to the next.</summary>
    public bool AnswerByPart { get; init; }

    /// <summary>True when the scope part asks two questions (assessment-v9 on): its user message
    /// shows the covering clauses and the exclusions in two blocks, the model says whether the
    /// system is of the kind covered and whether it is inside an exclusion, and the application
    /// works out the decision. False for a prompt that shows one block and asks for the decision.</summary>
    public bool ScopeInTwoQuestions => ScopeUserTemplate is not null && Names(ScopeUserTemplate, ExclusionsBlock);

    private static bool Names(string template, string placeholder) =>
        template.Contains("{" + placeholder + "}", StringComparison.Ordinal);

    private static readonly Regex Placeholder =
        new(@"\{(?<name>[^{}]+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static AssessmentPrompt Parse(string fileText)
    {
        var prompt = ParseWithoutFiles(fileText);

        // The part that reads the files of a card is one piece of two sections. A file without
        // it reads no file, like every prompt before assessment-v15.
        var hasFilesDeveloper = fileText.Contains(FilesDeveloperHeading, StringComparison.Ordinal);
        var hasFilesTemplate = fileText.Contains(FilesTemplateHeading, StringComparison.Ordinal);
        if (hasFilesDeveloper != hasFilesTemplate)
        {
            throw new InvalidOperationException(
                $"The prompt file has only one of \"{FilesDeveloperHeading}\" and \"{FilesTemplateHeading}\"; the part that reads files needs both.");
        }

        if (!hasFilesDeveloper)
        {
            return prompt;
        }

        if (prompt.AnswerByPart)
        {
            throw new InvalidOperationException(
                "The part that reads files is for a prompt whose judge names the result. This file asks for an answer by part.");
        }

        var filesTemplate = Section(fileText, FilesTemplateHeading);
        CheckPlaceholders(filesTemplate, FilesPlaceholders, "files user");
        if (!Names(filesTemplate, FilesBlock))
        {
            throw new InvalidOperationException($"The files user template must show the files: {{{FilesBlock}}}.");
        }

        // What the judge sees of the requirement and of the registration must not depend on
        // whether a file is attached: the template with files shows all that the other shows.
        foreach (Match match in Placeholder.Matches(prompt.UserTemplate))
        {
            var name = match.Groups["name"].Value;
            if (!Names(filesTemplate, name))
            {
                throw new InvalidOperationException(
                    $"The files user template does not show {{{name}}}, which the user template shows.");
            }
        }

        return prompt with
        {
            FilesDeveloperMessage = Section(fileText, FilesDeveloperHeading),
            FilesUserTemplate = filesTemplate,
        };
    }

    private static AssessmentPrompt ParseWithoutFiles(string fileText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileText);

        var lines = fileText.Replace("\r\n", "\n").Split('\n');
        var version = lines.FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim();
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException("The prompt file has no \"# version\" heading.");
        }

        var developer = Section(fileText, DeveloperHeading);
        var template = Section(fileText, TemplateHeading);
        CheckPlaceholders(template, UserPlaceholders, "user");

        // The scope part is one piece: a file with only one of its two sections is half a
        // prompt, and half a prompt stops here like any other.
        var hasScopeDeveloper = fileText.Contains(ScopeDeveloperHeading, StringComparison.Ordinal);
        var hasScopeTemplate = fileText.Contains(ScopeTemplateHeading, StringComparison.Ordinal);
        if (hasScopeDeveloper != hasScopeTemplate)
        {
            throw new InvalidOperationException(
                $"The prompt file has only one of \"{ScopeDeveloperHeading}\" and \"{ScopeTemplateHeading}\"; the scope part needs both.");
        }

        var settings = Settings(fileText);
        settings.TryGetValue(EffortSetting, out var effort);
        settings.TryGetValue(ScopeEffortSetting, out var scopeEffort);
        var reasonFirst = settings.TryGetValue(OrderSetting, out var order) && order == ReasonFirstValue;
        var byPart = settings.TryGetValue(FormSetting, out var form) && form == FormByPart;

        // The scope asked one clause at a time is one piece of three sections, and a file asks
        // the scope in one form only.
        string[] byClause = [ScopeConditionHeading, ScopeExclusionHeading, ScopeClauseTemplateHeading];
        var byClauseFound = byClause.Count(heading => fileText.Contains(heading, StringComparison.Ordinal));
        if (byClauseFound != 0 && byClauseFound != byClause.Length)
        {
            throw new InvalidOperationException(
                $"The prompt file has {byClauseFound} of \"{ScopeConditionHeading}\", \"{ScopeExclusionHeading}\" and " +
                $"\"{ScopeClauseTemplateHeading}\"; the scope asked one clause at a time needs all three.");
        }

        if (byClauseFound != 0)
        {
            if (hasScopeDeveloper)
            {
                throw new InvalidOperationException(
                    "The prompt file asks the scope in two forms: as one decision and one clause at a time. A file asks it in one form.");
            }

            var clauseTemplate = Section(fileText, ScopeClauseTemplateHeading);
            CheckPlaceholders(clauseTemplate, ScopeClausePlaceholders, "scope clause");
            if (!Names(clauseTemplate, ClauseBlock))
            {
                throw new InvalidOperationException($"The scope clause template must show the clause: {{{ClauseBlock}}}.");
            }

            return new AssessmentPrompt(version, developer, template)
            {
                ScopeConditionMessage = Section(fileText, ScopeConditionHeading),
                ScopeExclusionMessage = Section(fileText, ScopeExclusionHeading),
                ScopeClauseTemplate = clauseTemplate,
                ReasoningEffort = effort,
                ScopeReasoningEffort = scopeEffort ?? effort,
                ReasonFirst = reasonFirst,
                AnswerByPart = byPart,
            };
        }

        if (!hasScopeDeveloper)
        {
            if (scopeEffort is not null)
            {
                throw new InvalidOperationException(
                    $"The prompt file sets \"{ScopeEffortSetting}\" and has no scope part.");
            }

            return new AssessmentPrompt(version, developer, template)
            {
                ReasoningEffort = effort,
                ReasonFirst = reasonFirst,
                AnswerByPart = byPart,
            };
        }

        var scopeTemplate = Section(fileText, ScopeTemplateHeading);
        CheckPlaceholders(scopeTemplate, ScopePlaceholders, "scope user");

        // The scope clauses are shown in one block or in two, never in a mix: the answer
        // contract follows the form, and a clause shown twice or not at all would be judged wrong.
        var oneBlock = Names(scopeTemplate, OneBlock);
        var covering = Names(scopeTemplate, CoveringBlock);
        var exclusions = Names(scopeTemplate, ExclusionsBlock);
        if (covering != exclusions || oneBlock == covering)
        {
            throw new InvalidOperationException(
                $"The scope user template must show the scope clauses once: either {{{OneBlock}}} alone, " +
                $"or {{{CoveringBlock}}} and {{{ExclusionsBlock}}} together.");
        }
        // The answer that gives its reason first exists for the two questions and for a finding.
        // A prompt that asks for the scope decision in one block is from before it.
        if (reasonFirst && oneBlock)
        {
            throw new InvalidOperationException(
                $"\"{OrderSetting}: {ReasonFirstValue}\" needs the scope part in two questions: {{{CoveringBlock}}} and {{{ExclusionsBlock}}}.");
        }

        return new AssessmentPrompt(version, developer, template)
        {
            ScopeDeveloperMessage = Section(fileText, ScopeDeveloperHeading),
            ScopeUserTemplate = scopeTemplate,
            ReasoningEffort = effort,
            ScopeReasoningEffort = scopeEffort ?? effort,
            ReasonFirst = reasonFirst,
            AnswerByPart = byPart,
        };
    }

    /// <summary>The "## Settings" section, one "name: value" a line: how the model is asked, as
    /// opposed to what it is asked. A file without the section has no settings, like every
    /// prompt before assessment-v10. A name or a value nobody knows stops the load with its
    /// text: a setting that is read wrong would grade one behaviour and run another.</summary>
    private static Dictionary<string, string> Settings(string fileText)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        var normalized = fileText.Replace("\r\n", "\n");
        if (!normalized.Contains("\n" + SettingsHeading + "\n", StringComparison.Ordinal))
        {
            return settings;
        }

        foreach (var line in Section(normalized, "\n" + SettingsHeading).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':');
            var name = colon < 0 ? line : line[..colon].Trim();
            var value = colon < 0 ? string.Empty : line[(colon + 1)..].Trim();
            var allowed = name switch
            {
                EffortSetting or ScopeEffortSetting => ReasoningEfforts,
                OrderSetting => [ResultFirst, ReasonFirstValue],
                FormSetting => [FormResult, FormByPart],
                _ => throw new InvalidOperationException($"The prompt file has an unknown setting \"{line}\"."),
            };
            if (!allowed.Contains(value))
            {
                throw new InvalidOperationException(
                    $"The setting \"{name}\" must be one of: {string.Join(", ", allowed)}. The file says \"{value}\".");
            }

            if (!settings.TryAdd(name, value))
            {
                throw new InvalidOperationException($"The prompt file sets \"{name}\" twice.");
            }
        }

        return settings;
    }

    /// <summary>A template that names a placeholder nobody fills stops at load, with its name:
    /// better at the start of the hub than in the middle of a run.</summary>
    private static void CheckPlaceholders(string template, IReadOnlySet<string> known, string which)
    {
        foreach (Match match in Placeholder.Matches(template))
        {
            var name = match.Groups["name"].Value;
            if (!known.Contains(name))
            {
                throw new InvalidOperationException($"The {which} template names an unknown placeholder {{{name}}}.");
            }
        }
    }

    /// <summary>Fills the user template. An unknown placeholder in the template stops the
    /// run naming it: a placeholder that silently survives would be judged as literal text.</summary>
    public string RenderUser(RequirementInput requirement, RegistrationInput registration)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(registration);

        var values = RegistrationValues(registration);
        values["document"] = requirement.Document;
        values["heading path"] = requirement.HeadingPath;
        values["chunk body"] = requirement.Body;
        values["detail"] = Block(requirement.Detail);
        values["definitions"] = Block(requirement.Definitions);

        return Fill(UserTemplate, values, "user");
    }

    /// <summary>Fills the user message for a requirement that is judged with the text files of
    /// the card. With no file, or for a prompt that reads none, it is the user message of
    /// <see cref="RenderUser(RequirementInput, RegistrationInput)"/>, word for word.</summary>
    public string RenderUser(RequirementInput requirement, RegistrationInput registration, IReadOnlyList<EvidenceFileInput> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0 || FilesUserTemplate is null)
        {
            return RenderUser(requirement, registration);
        }

        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(registration);

        var values = RegistrationValues(registration);
        values["document"] = requirement.Document;
        values["heading path"] = requirement.HeadingPath;
        values["chunk body"] = requirement.Body;
        values["detail"] = Block(requirement.Detail);
        values["definitions"] = Block(requirement.Definitions);
        values[FilesBlock] = FilesText(files);

        return Fill(FilesUserTemplate, values, "files user");
    }

    /// <summary>The developer message a requirement is judged with: the one for files when the
    /// prompt reads files and the card has one that was read, and the other in every other case.</summary>
    public string DeveloperMessageFor(IReadOnlyList<EvidenceFileInput> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Count == 0 || FilesDeveloperMessage is null ? DeveloperMessage : FilesDeveloperMessage;
    }

    /// <summary>The files as the user message shows them: each between a fence of its own with
    /// its number, under its name. A name is one line, and neither a name nor a text can write
    /// a fence.</summary>
    public static string FilesText(IReadOnlyList<EvidenceFileInput> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return string.Join("\n\n", files.Select((file, index) =>
            $"<<<file {index + 1}>>>\nName: {OneLine(file.Name)}\n{Fenced(file.Text.Trim())}\n<<<end file {index + 1}>>>"));
    }

    private static readonly Regex LineBreaks = new(@"[\r\n]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string OneLine(string text) => Fenced(LineBreaks.Replace(text ?? string.Empty, " ").Trim());

    /// <summary>Fills the user message of the scope decision. Only a prompt with the scope part
    /// can be asked: a caller checks <see cref="HasScope"/> first.</summary>
    public string RenderScope(ScopeInput scope, RegistrationInput registration)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(registration);
        if (ScopeUserTemplate is null)
        {
            throw new InvalidOperationException($"The prompt {Version} has no scope part.");
        }

        var values = RegistrationValues(registration);
        values["instruments"] = Block(scope.Instruments);
        values[OneBlock] = Block(scope.ScopeClauses);
        values[CoveringBlock] = Block(scope.CoveringClauses);
        values[ExclusionsBlock] = Block(scope.Exclusions);
        values["definitions"] = Block(scope.Definitions);

        return Fill(ScopeUserTemplate, values, "scope user");
    }

    /// <summary>Fills the user message for one scope clause. Only a prompt that asks the scope
    /// one clause at a time can be asked: a caller checks <see cref="ScopeAskedByClause"/> first.</summary>
    public string RenderScopeClause(ScopeClauseInput clause, RegistrationInput registration)
    {
        ArgumentNullException.ThrowIfNull(clause);
        ArgumentNullException.ThrowIfNull(registration);
        if (ScopeClauseTemplate is null)
        {
            throw new InvalidOperationException($"The prompt {Version} does not ask the scope one clause at a time.");
        }

        var values = RegistrationValues(registration);
        values["instruments"] = Block(clause.Instruments);
        values[ClauseBlock] = Block(clause.Clause);
        values["detail"] = Block(clause.Detail);
        values["definitions"] = Block(clause.Definitions);

        return Fill(ScopeClauseTemplate, values, "scope clause");
    }

    private static Dictionary<string, string> RegistrationValues(RegistrationInput registration) => new(StringComparer.Ordinal)
    {
        ["title"] = Fenced(registration.Title),
        ["owner"] = Fenced(registration.Owner),
        ["intended use"] = Fenced(registration.IntendedUse),
        ["risk tier"] = Fenced(registration.RiskTier),
        ["frameworks"] = Fenced(registration.Frameworks),
        ["description"] = Fenced(registration.Description),
    };

    /// <summary>A block of instrument text for the user message: "(none)" when empty, and never
    /// able to write a fence, like a registration value.</summary>
    private static string Block(string? text) => string.IsNullOrWhiteSpace(text) ? Nothing : Fenced(text.Trim());

    private static string Fill(string template, Dictionary<string, string> values, string which) =>
        Placeholder.Replace(template, match =>
        {
            var name = match.Groups["name"].Value;
            return values.TryGetValue(name, out var value)
                ? value
                : throw new InvalidOperationException($"The {which} template names an unknown placeholder {{{name}}}.");
        });

    private static readonly Regex OpeningRun = new("<{3,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ClosingRun = new(">{3,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>A registration value can never write the fence of assessment-v3
    /// (<c>&lt;&lt;&lt;end registration&gt;&gt;&gt;</c>) and step outside it: any run of three or
    /// more angle brackets becomes two. Real registrations never contain such runs, so this
    /// changes nothing for them, and it is harmless for the earlier prompts.</summary>
    public static string Fenced(string? value) =>
        value is null ? string.Empty : ClosingRun.Replace(OpeningRun.Replace(value, "<<"), ">>");

    private static string Section(string fileText, string heading)
    {
        var start = fileText.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException($"The prompt file has no \"{heading}\" section.");
        }

        start += heading.Length;
        var end = fileText.IndexOf("\n## ", start, StringComparison.Ordinal);
        var body = (end < 0 ? fileText[start..] : fileText[start..end]).Trim();
        if (body.Length == 0)
        {
            throw new InvalidOperationException($"The \"{heading}\" section is empty.");
        }

        return body;
    }
}
