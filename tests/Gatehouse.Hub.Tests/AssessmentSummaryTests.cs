using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The card comment's "Needs your eyes first" list (findings list F1, 9 Nov 2026). The shape of
/// the fixture is card 4's run of 5 November: twenty findings need a reviewer, thirteen of them
/// AI Strategy, and the three Directive on ADM findings that name the card's contradiction sat
/// after them in instrument order, under "...and 5 more".
/// </summary>
public class AssessmentSummaryTests
{
    private const string Strategy = "AI Strategy";
    private const string Aia = "Algorithmic Impact Assessment";
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Policy = "Policy on Service and Digital";

    private static int _next;

    private static FindingDoc Finding(
        string instrument, string section, string result, string confidence,
        string evidence = "", string explanation = "", string? citation = null, string? adjustedBecause = null, string? title = null) =>
        new(
            $"finding-{++_next:D4}",
            $"{instrument.ToLowerInvariant().Replace(' ', '-')}/{section.ToLowerInvariant().Replace(' ', '-')}/v1",
            instrument,
            title ?? $"{instrument} > {section}",
            citation ?? "https://standards.invalid/" + instrument.Replace(' ', '-'),
            result,
            evidence,
            confidence,
            explanation,
            adjustedBecause);

    private static string Summary(IReadOnlyList<FindingDoc> findings) =>
        AssessmentSummary.Build("run-test", "assessment-v3", "snap-test", "https://evidence.invalid/run-test.json", findings, 9);

    /// <summary>The list items that follow a heading of the comment, one for each finding shown.</summary>
    private static string[] Items(string summary, string heading)
    {
        var start = summary.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the summary has no \"{heading}\"");
        var open = summary.IndexOf("<ul>", start, StringComparison.Ordinal);
        var close = summary.IndexOf("</ul>", open, StringComparison.Ordinal);
        return summary[(open + 4)..close].Split("</li>", StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Card 4 of 5 November, by result, confidence and instrument; titles invented
    /// except the Directive sections, which are the real headings the findings cited.</summary>
    private static List<FindingDoc> CardFour()
    {
        var findings = new List<FindingDoc>();
        for (var i = 1; i <= 11; i++)
        {
            findings.Add(Finding(Strategy, $"Section {i:D2}", FindingResults.PartiallyMet, ConfidenceLevels.Medium));
        }

        findings.Add(Finding(Strategy, "Section 12", FindingResults.NotMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Strategy, "Section 13", FindingResults.NotMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Aia, "Reviewing and updating the AIA", FindingResults.PartiallyMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Aia, "Collect information about your project", FindingResults.PartiallyMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Aia, "Engage with legal services", FindingResults.NotMet, ConfidenceLevels.Low));
        findings.Add(Finding(Directive, "Appendix B - Impact Assessment Levels (part 1 of 2)", FindingResults.PartiallyMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Directive, "Appendix C - Impact Level Requirements (part 1 of 3)", FindingResults.NotMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Directive, "Appendix C - Impact Level Requirements (part 3 of 3)", FindingResults.NotMet, ConfidenceLevels.Medium));
        findings.Add(Finding(Policy, "3. Objectives and expected results", FindingResults.PartiallyMet, ConfidenceLevels.Medium));
        for (var i = 1; i <= 40; i++)
        {
            findings.Add(Finding(Strategy, $"Background {i:D2}", FindingResults.NotApplicable, ConfidenceLevels.Low));
        }

        return findings;
    }

    private static string[] ShownLines(IReadOnlyList<FindingDoc> findings)
    {
        var items = Items(Summary(findings), "Needs your eyes first:");
        Assert.True(items.Length <= AssessmentSummary.AttentionLines);
        return items;
    }

    [Fact]
    public void The_findings_that_name_card_4s_contradiction_are_shown_not_cut()
    {
        var findings = CardFour();
        var shown = string.Join("\n", ShownLines(findings));

        Assert.Contains("Appendix B - Impact Assessment Levels (part 1 of 2)", shown);
        Assert.Contains("Appendix C - Impact Level Requirements (part 1 of 3)", shown);
        Assert.Contains("Appendix C - Impact Level Requirements (part 3 of 3)", shown);
        Assert.Contains("</ul>...and 5 more.", Summary(findings));
    }

    [Fact]
    public void Not_met_comes_first_and_high_confidence_before_low()
    {
        var findings = CardFour();
        findings.Add(Finding(Policy, "Accountability", FindingResults.NotMet, ConfidenceLevels.High));

        var order = AssessmentSummary.AttentionOrder(findings);

        Assert.Equal(21, order.Count);
        Assert.Equal("Accountability", order[0].title.Split(" > ")[1]);
        var firstPartial = order.ToList().FindIndex(f => f.result == FindingResults.PartiallyMet);
        Assert.All(order.Take(firstPartial), f => Assert.Equal(FindingResults.NotMet, f.result));
        Assert.All(order.Skip(firstPartial), f => Assert.Equal(FindingResults.PartiallyMet, f.result));
        Assert.Equal(ConfidenceLevels.Low, order[firstPartial - 1].confidence); // the low not met closes the not met lines
    }

    [Fact]
    public void Every_instrument_gets_a_line_before_any_instrument_gets_a_second()
    {
        var order = AssessmentSummary.AttentionOrder(CardFour());

        var partial = order.Where(f => f.result == FindingResults.PartiallyMet).Take(4).Select(f => f.instrument).ToArray();
        Assert.Equal([Strategy, Aia, Directive, Policy], partial);
    }

    [Fact]
    public void The_cut_hides_only_the_least_severe_lines_of_the_busiest_instrument()
    {
        var order = AssessmentSummary.AttentionOrder(CardFour());

        Assert.All(order.Skip(AssessmentSummary.AttentionLines), f =>
        {
            Assert.Equal(Strategy, f.instrument);
            Assert.Equal(FindingResults.PartiallyMet, f.result);
        });
    }

    // ---- The proof beside each finding (Kawtar's review, item 5; essential outcome 4C) ----

    private const string Quote = "\"No one outside the digital team has reviewed the system.\"";
    private const string Reason = "Level II asks for a review by a qualified expert, and the entry says there was none.";
    private const string Clause = "https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32592#cla6.3.7";

    [Fact]
    public void A_finding_that_needs_a_reviewer_shows_its_link_its_quote_and_its_reason()
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.High, Quote, Reason, Clause,
            title: $"{Directive} > 6. Requirements > 6.3 Quality assurance > Peer review > 6.3.7");

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.Contains("<b>not met</b> (high confidence)", item);
        // The clause is a link to the instrument, and the instrument is named once.
        Assert.Contains(
            $"<a href=\"https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32592#cla6.3.7\">{Directive}: 6. Requirements &gt; 6.3 Quality assurance &gt; Peer review &gt; 6.3.7</a>",
            item);
        Assert.Contains("Quote: &quot;No one outside the digital team has reviewed the system.&quot;", item);
        Assert.Contains("Why: Level II asks for a review by a qualified expert, and the entry says there was none.", item);
    }

    [Fact]
    public void A_title_that_does_not_start_with_the_instrument_is_shown_whole()
    {
        var finding = Finding("AI ethics", "item-07", FindingResults.PartiallyMet, ConfidenceLevels.Medium, Quote, Reason,
            title: "Guiding principles for the use of AI in government > Item 07");

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.Contains(">AI ethics: Guiding principles for the use of AI in government &gt; Item 07</a>", item);
    }

    [Theory]
    [InlineData("http://standards.invalid/clause")]                 // not https
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    [InlineData("not a link")]
    public void Only_an_https_citation_becomes_a_link(string citation)
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.High, Quote, Reason, citation);

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.DoesNotContain("<a ", item);
        Assert.DoesNotContain("javascript", item);
        Assert.Contains($"{Directive}: 6-3-7", item); // still named, as plain text
    }

    [Fact]
    public void Words_from_the_model_cannot_write_html_on_the_card()
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.Medium,
            "\"</li></ul><script>alert(1)</script>\"", "See <a href=\"https://evil.invalid\">here</a> & there.");

        var summary = Summary([finding]);

        Assert.DoesNotContain("<script>", summary);
        Assert.DoesNotContain("evil.invalid\">", summary);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", summary);
        Assert.Contains("&amp; there.", summary);
        Assert.Single(Items(summary, "Needs your eyes first:")); // the list is still one item long
    }

    [Fact]
    public void A_long_quote_and_a_long_reason_are_cut_at_a_word_and_say_so()
    {
        var longQuote = string.Join(" ", Enumerable.Repeat("quoted", 200));
        var longReason = string.Join(" ", Enumerable.Repeat("because", 200));
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.Medium, longQuote, longReason);

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        var quote = item.Split("<br>").Single(part => part.StartsWith("Quote: ", StringComparison.Ordinal));
        var reason = item.Split("<br>").Single(part => part.StartsWith("Why: ", StringComparison.Ordinal));
        Assert.True(quote.Length <= "Quote: ".Length + AssessmentSummary.QuoteLength + AssessmentSummary.CutMark.Length);
        Assert.True(reason.Length <= "Why: ".Length + AssessmentSummary.ReasonLength + AssessmentSummary.CutMark.Length);
        Assert.EndsWith("quoted" + AssessmentSummary.CutMark, quote);   // never in the middle of a word
        Assert.EndsWith("because" + AssessmentSummary.CutMark, reason);
        Assert.Contains("the evidence file has it in full", AssessmentSummary.CutMark);
    }

    [Fact]
    public void Line_breaks_inside_a_quote_do_not_break_the_list()
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.Medium, "\"First.\"\n\"Second.\"", "One.\r\nTwo.");

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.Contains("Quote: &quot;First.&quot; &quot;Second.&quot;", item);
        Assert.Contains("Why: One. Two.", item);
    }

    [Fact]
    public void A_finding_without_a_quote_says_so()
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.Low, "", Reason);

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.Contains("No quote from the registration.", item);
        Assert.DoesNotContain("Quote:", item);
    }

    [Fact]
    public void A_confidence_the_hub_lowered_says_why()
    {
        var finding = Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.Medium, Quote, Reason,
            adjustedBecause: "high confidence requires every quoted passage to be the registration's own words");

        var item = Assert.Single(Items(Summary([finding]), "Needs your eyes first:"));

        Assert.Contains("Confidence set by Gatehouse: high confidence requires every quoted passage to be the registration&#39;s own words", item);
    }

    [Fact]
    public void Met_findings_are_listed_with_their_quotes_so_a_wrong_met_can_be_caught()
    {
        // The gradings of 10 November: most wrong results at high confidence were a met.
        var findings = new List<FindingDoc>
        {
            Finding(Strategy, "Responsible", FindingResults.Met, ConfidenceLevels.Medium, "\"A sign at each entrance\"", "Visitors are told."),
            Finding(Directive, "6-4-1", FindingResults.Met, ConfidenceLevels.High, "\"The email says how to ask for a review\"", "Patrons are told how.", Clause),
            Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.High, Quote, Reason),
            Finding(Strategy, "Background", FindingResults.UnableToDetermine, ConfidenceLevels.Low),
        };

        var summary = Summary(findings);
        var met = Items(summary, "Met, 2 finding(s).");

        Assert.Equal(2, met.Length);
        Assert.Contains("6-4-1", met[0]);   // high confidence first: that is the claim to check first
        Assert.Contains("<b>met</b> (high confidence)", met[0]);
        Assert.Contains("Quote: &quot;The email says how to ask for a review&quot;", met[0]);
        Assert.Contains("Why: Patrons are told how.", met[0]);
        Assert.Contains("Responsible", met[1]);
        Assert.True(summary.IndexOf("Needs your eyes first:", StringComparison.Ordinal) < summary.IndexOf("Met, 2 finding(s).", StringComparison.Ordinal));
        Assert.DoesNotContain("Background", string.Join("", met)); // unable to determine is counted, not listed
    }

    [Fact]
    public void More_met_findings_than_the_list_holds_are_counted()
    {
        var findings = Enumerable.Range(1, AssessmentSummary.MetLines + 4)
            .Select(i => Finding(Strategy, $"Section {i:D2}", FindingResults.Met, ConfidenceLevels.Medium, Quote, Reason))
            .ToList();

        var summary = Summary(findings);

        Assert.Equal(AssessmentSummary.MetLines, Items(summary, $"Met, {findings.Count} finding(s).").Length);
        Assert.Contains("...and 4 more.", summary);
    }

    [Fact]
    public void Without_a_met_finding_there_is_no_met_list()
    {
        var summary = Summary([Finding(Directive, "6-3-7", FindingResults.NotMet, ConfidenceLevels.High, Quote, Reason)]);

        Assert.DoesNotContain("Met, ", summary);
    }

    [Fact]
    public void The_comment_with_proof_stays_far_under_the_limit_of_a_long_text_field()
    {
        // Azure DevOps: a long text field holds 1M characters (Work tracking, process, and project
        // limits, read 10 Nov 2026). The worst case here: both lists full, every text at its cut.
        var longText = string.Join(" ", Enumerable.Repeat("word", 400));
        var findings = Enumerable.Range(1, 62)
            .Select(i => Finding(Directive, $"Section {i:D2} " + new string('x', 150), i % 2 == 0 ? FindingResults.Met : FindingResults.NotMet,
                ConfidenceLevels.Medium, longText, longText, Clause, adjustedBecause: longText[..200]))
            .ToList();

        Assert.True(Summary(findings).Length < 100_000);
    }

    [Fact]
    public void Without_a_finding_to_review_there_is_no_list()
    {
        var findings = new List<FindingDoc> { Finding(Strategy, "Background", FindingResults.NotApplicable, ConfidenceLevels.Low) };

        var summary = AssessmentSummary.Build("run-test", "assessment-v3", "snap-test", "x", findings, 9);

        Assert.DoesNotContain("Needs your eyes first", summary);
        Assert.Empty(AssessmentSummary.AttentionOrder(findings));
    }
}
