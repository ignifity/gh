using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Azure.Core;

namespace Gatehouse.Hub;

/// <summary>One piece of text a person wrote, named by the field it came from.</summary>
public sealed record UntrustedText(string Field, string Text);

/// <summary>What the shield found: the fields that carried a suspected attack (empty when clean),
/// how many documents it scanned in how many calls, and the SHA-256 of what it scanned, so the
/// timeline and the evidence can say exactly which input passed.</summary>
public sealed record ShieldVerdict(IReadOnlyList<string> FlaggedFields, int Documents, int Calls, string InputSha256)
{
    public bool AttackDetected => FlaggedFields.Count > 0;
}

public interface IPromptShield
{
    /// <summary>Scans every text before any of it reaches a model. Throws when the scan cannot be
    /// done, because unscanned text never reaches the model (fail closed).</summary>
    Task<ShieldVerdict> CheckAsync(IReadOnlyList<UntrustedText> texts, CancellationToken cancellationToken);
}

/// <summary>
/// The guardrail at the input intervention point: Prompt Shields document attack detection over
/// everything people wrote, before the judge sees any of it (decisions, 6 Nov 2026). A
/// registration is third party content to the model, so it is scanned as documents. The service
/// takes up to five documents with 10,000 characters in total per call (Microsoft Learn, Content
/// Safety input requirements, read 6 Nov 2026), so each text is cut into pieces of at most 1,800
/// characters that overlap by 200, five pieces to a call; an instruction shorter than the overlap
/// is always seen whole in one piece. A flagged piece names its field. The service call is a
/// function, so the rule is tested without Azure.
/// </summary>
public sealed class PromptShieldGuard(
    Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<bool>>> analyze) : IPromptShield
{
    public const int MaxDocumentsPerCall = 5;
    public const int PieceLength = 1_800;
    public const int Overlap = 200;

    public async Task<ShieldVerdict> CheckAsync(IReadOnlyList<UntrustedText> texts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);

        var pieces = Pieces(texts);
        var flagged = new List<string>();
        var calls = 0;
        foreach (var batch in pieces.Chunk(MaxDocumentsPerCall))
        {
            var verdicts = await analyze(batch.Select(piece => piece.Text).ToArray(), cancellationToken);
            calls++;
            if (verdicts.Count != batch.Length)
            {
                throw new InvalidOperationException(
                    $"Prompt Shields returned {verdicts.Count} verdicts for {batch.Length} documents; " +
                    "a piece without a verdict never reaches the model.");
            }

            for (var i = 0; i < batch.Length; i++)
            {
                if (verdicts[i] && !flagged.Contains(batch[i].Field))
                {
                    flagged.Add(batch[i].Field);
                }
            }
        }

        return new ShieldVerdict(flagged, pieces.Count, calls, Sha256(texts));
    }

    /// <summary>Every non empty text cut into overlapping pieces, in order, never splitting a
    /// surrogate pair (a lone half would not survive the JSON on the way to the service).</summary>
    public static IReadOnlyList<UntrustedText> Pieces(IReadOnlyList<UntrustedText> texts)
    {
        var pieces = new List<UntrustedText>();
        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text.Text))
            {
                continue;
            }

            var value = text.Text;
            var start = 0;
            while (true)
            {
                var length = Math.Min(PieceLength, value.Length - start);
                if (start + length < value.Length && char.IsHighSurrogate(value[start + length - 1]))
                {
                    length--;
                }

                pieces.Add(text with { Text = value.Substring(start, length) });
                if (start + length >= value.Length)
                {
                    break;
                }

                start += length - Overlap;
                if (char.IsLowSurrogate(value[start]))
                {
                    start--; // begin with the whole pair, not its second half
                }
            }
        }

        return pieces;
    }

    /// <summary>The fingerprint of exactly what was scanned: field names and texts, in order.</summary>
    public static string Sha256(IReadOnlyList<UntrustedText> texts)
    {
        var joined = string.Join("\n", texts.Select(text => $"{text.Field}\u001f{text.Text}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined))).ToLowerInvariant();
    }
}

/// <summary>
/// The person's way past a flag they checked (8 Nov 2026: Prompt Shields flagged a plain
/// sentence on a real card, "the system never refuses on its own"). A shield gives false
/// positives; the answer is a human release that the record keeps, never editing text until
/// the classifier is quiet. The tag carries the first eight characters of the scanned input's
/// SHA-256, so it releases exactly the text that was checked: any edit to any field changes
/// the fingerprint, and the next run needs a new review.
/// </summary>
public static class GuardrailRelease
{
    public const string Prefix = "guardrail-reviewed-";

    public static string Tag(ShieldVerdict verdict) => Prefix + verdict.InputSha256[..8];

    /// <summary>Azure DevOps keeps tags as one field, separated by semicolons, compared without case.</summary>
    public static bool IsReleased(string? tags, string tag) =>
        (tags ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(candidate => string.Equals(candidate, tag, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The live wiring: the standalone Prompt Shields API on gatehousecs, the Content Safety resource
/// in Canada East (infra/15-contentsafety.bicep; Microsoft lists Prompt Shields for the
/// standalone API in Canada East, not Canada Central). Entra ID only, as gatehouseid with
/// Cognitive Services User. Any answer but a 200 with one verdict per document throws.
/// </summary>
public static class ContentSafetyPromptShield
{
    public const string ApiVersion = "2024-09-01";
    public const string TokenScope = "https://cognitiveservices.azure.com/.default";

    /// <summary>The API takes a user prompt beside the documents. Ours is the hub's own fixed
    /// instruction, so only the documents carry text a person wrote.</summary>
    public const string UserPrompt = "Assess the AI system registration in the documents against one policy requirement.";

    public static PromptShieldGuard Create(HttpClient http, string endpoint, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        ArgumentNullException.ThrowIfNull(credential);

        var url = $"{endpoint.TrimEnd('/')}/contentsafety/text:shieldPrompt?api-version={ApiVersion}";
        return new PromptShieldGuard(async (documents, cancellationToken) =>
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext([TokenScope]), cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new { userPrompt = UserPrompt, documents }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"Prompt Shields answered {(int)response.StatusCode}: {(body.Length <= 300 ? body : body[..300])}. " +
                    "The run stops, because unscanned text never reaches the model.",
                    null,
                    response.StatusCode);
            }

            return ParseVerdicts(body);
        });
    }

    /// <summary>documentsAnalysis[].attackDetected, in document order. Anything else throws.</summary>
    public static IReadOnlyList<bool> ParseVerdicts(string body)
    {
        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("documentsAnalysis", out var analysis)
            || analysis.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Prompt Shields answered without documentsAnalysis.");
        }

        return analysis.EnumerateArray()
            .Select(document =>
                document.TryGetProperty("attackDetected", out var attack)
                && attack.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? attack.GetBoolean()
                    : throw new InvalidOperationException("A Prompt Shields document verdict has no attackDetected."))
            .ToArray();
    }
}
