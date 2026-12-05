using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gatehouse.Intake;

/// <summary>What the sign in says of one call: whether the door refuses it, and who signed in,
/// as "principal" and twelve signs, or null when nobody is said.</summary>
public sealed record SignInDecision(bool Refused, string? SignedIn);

/// <summary>What the header of the platform gave: the object id of the identity that signed
/// in, in small letters, or none and the reason, in words that hold no value of a claim.</summary>
public sealed record SignedInRead(string? ObjectId, string Why);

/// <summary>
/// Who signed in at a door (essential outcome 3: access is restricted and monitored;
/// docs/data-control-design.md, decision 19, step 4).
///
/// A door opens with a Function key. An organization can also ask a caller to sign in with
/// Microsoft Entra ID: the built-in authentication of the Function app then holds a token
/// against the tenant, the application of the doors and a list of callers before any code of
/// the door runs, and hands the code who called in request headers. Microsoft Learn says of
/// those headers: "External requests aren't allowed to set these headers, so they're present
/// only if App Service sets them" (Work with user identities in Azure App Service
/// authentication, read 15 November 2026). That is said of an app whose authentication is on.
/// On an app whose authentication is off, a header of that name is whatever a caller wrote.
///
/// So the door reads the header only when the platform itself says that its authentication is
/// on, in a variable it injects into the app: WEBSITE_AUTH_ENABLED, "Read-only. Injected into
/// a Windows or Linux app to indicate whether App Service authentication is enabled"
/// (Environment variables and app settings in Azure App Service, read 15 November 2026). No
/// setting of Gatehouse says it, so no setting of Gatehouse can say it wrongly. Whether the
/// plan of the Intake gets the variable is to check on the live app, on the day an operator
/// turns the sign in on. Without it the door reads no header and is what it was.
///
/// When the platform says on:
///
/// * a door refuses a call with 401 when no identity of Microsoft Entra ID signed in. With the
///   usual settings the platform has refused such a call before. This is the refusal for the
///   other setting, in which the platform lets a call without a token through to the code;
/// * who signed in goes into the event of the door, and from there on the record and on the
///   timeline, as "principal" and twelve signs: the first twelve hexadecimal signs of the
///   SHA-256 of the object id in small letters. The data check says a caller with the same
///   signs (ops/run_data_check.py), so the rules, the check and the timeline name one caller
///   the same way, and the object id is in none of them;
/// * the door of the service hook stays outside. Azure DevOps sends no token, and that door
///   holds every call to the secret value of one header.
///
/// The object id is the claim oid of the token. The platform may give a claim under the name
/// the token has for it or under a longer one ("These claims undergo a default claims-mapping
/// process, so some names might be different than they appear in the tokens"), so both names
/// are read. No other header is read: the id header is "An identifier that the identity
/// provider sets for the caller", and the page does not say which claim that is.
/// </summary>
public static class DoorSignIn
{
    /// <summary>The variable in which the platform says whether its authentication is on.</summary>
    public const string PlatformSaysOn = "WEBSITE_AUTH_ENABLED";

    /// <summary>The header in which the platform hands the claims of the caller to the code.</summary>
    public const string PrincipalHeader = "X-MS-CLIENT-PRINCIPAL";

    /// <summary>The name the platform gives Microsoft Entra ID as a provider.</summary>
    public const string Entra = "aad";

    /// <summary>The one door that stays outside the sign in, by the name of its Function.</summary>
    public const string Outside = "ServiceHook";

    /// <summary>Where the wiring keeps who signed in for the Function that runs after it.</summary>
    public const string Item = "Gatehouse.SignedIn";

    /// <summary>A header longer than this is not read. A token of an application holds a few
    /// claims; the limit is far above that and far below what would cost memory.</summary>
    public const int MaxHeaderChars = 64 * 1024;

    /// <summary>What a door answers, with 401, to a call that no identity signed in for.</summary>
    public const string Refusal =
        "This door asks for a sign in with Microsoft Entra ID beside its key, and no identity signed in for this call.";

    private static readonly string[] ObjectIdClaims =
        ["oid", "http://schemas.microsoft.com/identity/claims/objectidentifier"];

    /// <summary>Whether the platform says that its authentication is on. Anything but the word
    /// true is a no: a variable that is not there, an empty one, a number.</summary>
    public static bool IsOn(string? platformSays) =>
        string.Equals(platformSays?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The object id of the identity that signed in, read from the header of the platform:
    /// Base64 of a JSON object with the provider (auth_typ) and the claims, each a name (typ)
    /// and a value (val). The provider must be Microsoft Entra ID, and exactly one object id
    /// must be among the claims, written as an id. Anything else gives none, with the reason.
    /// </summary>
    public static SignedInRead Read(string? principalHeader)
    {
        var text = principalHeader?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return new SignedInRead(null, "the platform named no caller");
        }

        if (text.Length > MaxHeaderChars)
        {
            return new SignedInRead(null, "the header of the platform is longer than a door reads");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(Convert.FromBase64String(text));
        }
        catch (Exception failure) when (failure is FormatException or JsonException)
        {
            return new SignedInRead(null, "the header of the platform is not Base64 of JSON");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new SignedInRead(null, "the header of the platform is not a JSON object");
            }

            if (!root.TryGetProperty("auth_typ", out var provider) || provider.ValueKind != JsonValueKind.String ||
                !string.Equals(provider.GetString(), Entra, StringComparison.OrdinalIgnoreCase))
            {
                return new SignedInRead(null, "the caller signed in with another provider than Microsoft Entra ID");
            }

            if (!root.TryGetProperty("claims", out var claims) || claims.ValueKind != JsonValueKind.Array)
            {
                return new SignedInRead(null, "the header of the platform holds no list of claims");
            }

            var found = new HashSet<string>(StringComparer.Ordinal);
            var count = 0;
            foreach (var claim in claims.EnumerateArray())
            {
                count++;
                if (claim.ValueKind != JsonValueKind.Object ||
                    !claim.TryGetProperty("typ", out var name) || name.ValueKind != JsonValueKind.String ||
                    !ObjectIdClaims.Contains(name.GetString(), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!claim.TryGetProperty("val", out var value) || value.ValueKind != JsonValueKind.String ||
                    !Guid.TryParseExact(value.GetString()!.Trim(), "D", out var id))
                {
                    return new SignedInRead(null, "the object id among the claims is not written as an id");
                }

                found.Add(id.ToString("D"));
            }

            return found.Count switch
            {
                1 => new SignedInRead(found.Single(), "one object id among the claims"),
                0 => new SignedInRead(null, $"none of the {count} claim(s) is an object id"),
                _ => new SignedInRead(null, "the claims hold more than one object id"),
            };
        }
    }

    /// <summary>The twelve signs that stand for an object id, with the word the data check puts
    /// before them. The id cannot be read back from them.</summary>
    public static string Fingerprint(string objectId) =>
        "principal " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(objectId.Trim().ToLowerInvariant())))[..12].ToLowerInvariant();

    /// <summary>
    /// What the sign in says of one call to one Function. When the platform does not say that
    /// its authentication is on, the header is not looked at and nobody is said: a header of
    /// that name is then whatever a caller wrote. The door of the service hook is outside.
    /// Every other door is refused when no identity signed in.
    /// </summary>
    public static SignInDecision Decide(bool platformSaysOn, string function, string? principalHeader)
    {
        if (!platformSaysOn || string.Equals(function, Outside, StringComparison.Ordinal))
        {
            return new SignInDecision(false, null);
        }

        var read = Read(principalHeader);
        return read.ObjectId is null ? new SignInDecision(true, null) : new SignInDecision(false, Fingerprint(read.ObjectId));
    }

    /// <summary>Who signed in for the call a Function runs for, as the wiring kept it, or null.</summary>
    public static string? Of(IDictionary<object, object> items) =>
        items.TryGetValue(Item, out var kept) && kept is string signedIn && signedIn.Length > 0 ? signedIn : null;
}
