using System.Text;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The file of an attestation (essential outcome 4D; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.9): the word of a person about one
/// requirement, with the last day it holds. The file says what is attested and until when. It
/// never says who attests: that is the person who attached the file, by the sign in.
/// </summary>
public class AttestationFileTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private const string Legal =
        """{"system":14,"requirement":"directive-on-automated-decision-making/6-3-12/v1","statement":"Legal services were consulted from the concept stage. Their opinion of 3 November 2026 is on file.","validUntil":"2027-05-12"}""";

    [Fact]
    public void An_attestation_says_the_requirement_the_statement_and_the_last_day_it_holds()
    {
        var (file, problem) = AttestationFile.Parse(Bytes(Legal));

        Assert.Null(problem);
        Assert.Equal(
            new AttestationFile(
                14,
                "directive-on-automated-decision-making/6-3-12/v1",
                "Legal services were consulted from the concept stage. Their opinion of 3 November 2026 is on file.",
                new DateOnly(2027, 5, 12)),
            file);
    }

    [Theory]
    [InlineData("legal.attestation.json", true)]
    [InlineData("Card 3 legal.ATTESTATION.JSON", true)]
    [InlineData(".attestation.json", true)]
    [InlineData("legal.json", false)]
    [InlineData("legal.attestation.json.txt", false)]
    [InlineData("attestation.json", false)]
    [InlineData("legal.measures.json", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void An_attestation_is_told_by_the_end_of_its_name(string? name, bool isOne)
    {
        Assert.Equal(isOne, AttestationFile.IsAttestationFile(name));
    }

    [Fact]
    public void An_attestation_saved_with_a_byte_order_mark_is_read()
    {
        var (file, problem) = AttestationFile.Parse([0xEF, 0xBB, 0xBF, .. Bytes(Legal)]);

        Assert.Null(problem);
        Assert.Equal(new DateOnly(2027, 5, 12), file!.ValidUntil);
    }

    [Fact]
    public void The_statement_is_kept_without_the_spaces_around_it()
    {
        var (file, _) = AttestationFile.Parse(Bytes(
            """{"system":14,"requirement":"ai-strategy/people/v3","statement":"  A person decides every refusal.  ","validUntil":"2027-01-01"}"""));

        Assert.Equal("A person decides every refusal.", file!.Statement);
    }

    private const string NoRequirement =
        "it has no requirement: the id of one requirement as its finding gives it, with the version at its end, " +
        "as directive-on-automated-decision-making/6-3-12/v1.";

    private const string NoSystem = "it has no system: the number of the card of the system, a whole number above 0, as 14.";

    private const string NoStatement = "it has no statement: what the person attests to, in one line of at most 1000 characters.";

    private const string NoValidUntil = "it has no validUntil: the last day the statement holds, as 2027-05-12.";

    private const string NotJson = "it is not valid JSON, or it is nested deeper than an attestation is.";

    [Theory]
    [InlineData("nothing", NotJson)]
    [InlineData("", NotJson)]
    [InlineData("[1]", "it is not a JSON object.")]
    [InlineData("\"a statement\"", "it is not a JSON object.")]
    // The system.
    [InlineData("""{"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":"14","requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":0,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":-3,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":14.5,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":14.0,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":99999999999999999999,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":null,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    [InlineData("""{"system":[14],"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoSystem)]
    // The requirement.
    [InlineData("""{"system":14,"statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":7,"statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"v3","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"AI Strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3 ","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3/","statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    [InlineData("""{"system":14,"requirement":["ai-strategy/people/v3"],"statement":"s","validUntil":"2027-05-12"}""", NoRequirement)]
    // The statement.
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","validUntil":"2027-05-12"}""", NoStatement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"","validUntil":"2027-05-12"}""", NoStatement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"   ","validUntil":"2027-05-12"}""", NoStatement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"a\nb","validUntil":"2027-05-12"}""", NoStatement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":true,"validUntil":"2027-05-12"}""", NoStatement)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":{"text":"s"},"validUntil":"2027-05-12"}""", NoStatement)]
    // The last day.
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s"}""", NoValidUntil)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"12 May 2027"}""", NoValidUntil)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-02-30"}""", NoValidUntil)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12T00:00:00Z"}""", NoValidUntil)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":20270512}""", NoValidUntil)]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-5-12"}""", NoValidUntil)]
    // A closed shape.
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12","attestedBy":"The Deputy Minister"}""", "it has a part the hub does not know: attestedBy.")]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12","result":"met"}""", "it has a part the hub does not know: result.")]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","statement":"one","statement":"two","validUntil":"2027-05-12"}""", "it names statement twice.")]
    [InlineData("""{"system":14,"requirement":"ai-strategy/people/v3","requirement":"ai-strategy/people/v4","statement":"s","validUntil":"2027-05-12"}""", "it names requirement twice.")]
    [InlineData("""{"system":14,"system":15,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-12"}""", "it names system twice.")]
    public void An_attestation_that_does_not_fit_the_shape_is_not_read_and_says_why(string json, string problem)
    {
        var (file, said) = AttestationFile.Parse(Bytes(json));

        Assert.Null(file);
        Assert.Equal(problem, said);
    }

    [Fact]
    public void An_attestation_has_a_largest_size_and_a_longest_statement()
    {
        var large = new byte[AttestationFile.BytesAtMost + 1];
        Array.Fill(large, (byte)' ');
        Assert.Equal($"it is larger than an attestation may be ({AttestationFile.BytesAtMost} bytes).", AttestationFile.Parse(large).Problem);

        static string With(int length) =>
            $$"""{"system":14,"requirement":"ai-strategy/people/v3","statement":"{{new string('a', length)}}","validUntil":"2027-05-12"}""";
        Assert.Equal(AttestationFile.StatementLength, AttestationFile.Parse(Bytes(With(AttestationFile.StatementLength))).File!.Statement.Length);
        Assert.Equal(NoStatement, AttestationFile.Parse(Bytes(With(AttestationFile.StatementLength + 1))).Problem);
    }

    [Fact]
    public void The_id_of_a_requirement_has_a_longest_length()
    {
        static string With(int length) =>
            $$"""{"system":14,"requirement":"{{new string('a', length - "/b/v1".Length)}}/b/v1","statement":"s","validUntil":"2027-05-12"}""";

        Assert.Equal(AttestationFile.RequirementLength, AttestationFile.Parse(Bytes(With(AttestationFile.RequirementLength))).File!.Requirement.Length);
        Assert.Equal(NoRequirement, AttestationFile.Parse(Bytes(With(AttestationFile.RequirementLength + 1))).Problem);
    }

    [Fact]
    public void An_attestation_nested_deeper_than_its_shape_is_not_read()
    {
        var deep = """{"system":14,"requirement":"ai-strategy/people/v3","statement":""" + new string('[', 40) + new string(']', 40) + ""","validUntil":"2027-05-12"}""";

        Assert.Equal(NotJson, AttestationFile.Parse(Bytes(deep)).Problem);
    }

    [Fact]
    public void Bytes_that_are_not_text_are_not_read()
    {
        Assert.Equal(NotJson, AttestationFile.Parse([0xFF, 0xFE, 0x00, 0x7B]).Problem);
    }
}
