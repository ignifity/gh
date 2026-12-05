using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// Where the quotes of a finding come from (assessment-v15 on; essential outcome 4D). The
/// application works it out from the texts, so a model can never claim a file it did not read.
/// </summary>
public class QuoteSourcesTests
{
    private const string Registration = "Tamarack Shelf Sorter\nSorts returned books.\nError rates are sampled quarterly. No peer review was done.";

    private static readonly EvidenceFileInput Review = new(
        "peer-review.md", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
        "Two experts of the university reviewed the system in March 2026. They found no error in the sorting.");

    private static readonly EvidenceFileInput Notice = new(
        "notice.txt", "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210",
        "The notice on the web page says that a model sorts the books.");

    [Fact]
    public void A_file_is_named_with_its_name_and_the_start_of_its_hash()
    {
        Assert.Equal("file peer-review.md (SHA-256 0123456789ab)", QuoteSources.File(Review));
    }

    [Fact]
    public void A_quote_of_the_registration_names_the_registration()
    {
        Assert.Equal([QuoteSources.Registration], QuoteSources.Of("\"Error rates are sampled quarterly.\"", Registration, [Review, Notice]));
    }

    [Fact]
    public void A_quote_of_a_file_names_that_file_and_no_other()
    {
        Assert.Equal(
            ["file peer-review.md (SHA-256 0123456789ab)"],
            QuoteSources.Of("\"Two experts of the university reviewed the system in March 2026.\"", Registration, [Review, Notice]));
    }

    [Fact]
    public void Quotes_of_both_name_the_registration_first_and_then_the_files_in_their_order()
    {
        var evidence = "\"a model sorts the books\" \"No peer review was done.\" \"They found no error in the sorting\"";

        Assert.Equal(
            [QuoteSources.Registration, "file peer-review.md (SHA-256 0123456789ab)", "file notice.txt (SHA-256 fedcba987654)"],
            QuoteSources.Of(evidence, Registration, [Review, Notice]));
    }

    [Fact]
    public void A_passage_that_leaves_words_out_belongs_to_the_source_that_holds_each_piece()
    {
        Assert.Equal(
            ["file peer-review.md (SHA-256 0123456789ab)"],
            QuoteSources.Of("\"Two experts of the university ... found no error in the sorting\"", Registration, [Review, Notice]));
    }

    [Fact]
    public void A_passage_whose_pieces_are_in_two_sources_belongs_to_neither()
    {
        Assert.Empty(QuoteSources.Of("\"Two experts of the university ... sampled quarterly\"", Registration, [Review, Notice]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("The registration says nothing about a review.")]
    [InlineData("\"Three experts reviewed it in April.\"")]
    public void Nothing_quoted_or_a_quote_no_source_holds_names_no_source(string evidence)
    {
        Assert.Empty(QuoteSources.Of(evidence, Registration, [Review, Notice]));
    }

    [Fact]
    public void The_words_of_a_file_without_quotation_marks_still_name_the_file()
    {
        // The prompt asks for double quotes. A judge that leaves them out still gave the words of the file.
        Assert.Equal(
            ["file peer-review.md (SHA-256 0123456789ab)"],
            QuoteSources.Of("They found no error in the sorting.", Registration, [Review, Notice]));
    }

    [Fact]
    public void Each_passage_is_the_words_of_one_source_or_it_is_a_quote_of_none()
    {
        // Each passage in one source: the registration, a file, the requirement.
        Assert.True(QuoteSources.EveryPassageHasOneSource(
            "\"No peer review was done.\" \"They found no error in the sorting\" \"Clients are given notice\"",
            Registration, [Review, Notice], "6.2.1 Clients are given notice."));
        // A passage that leaves words out, inside one file.
        Assert.True(QuoteSources.EveryPassageHasOneSource(
            "\"Two experts of the university ... found no error in the sorting\"", Registration, [Review]));

        // A passage put together from the registration and a file is the words of neither.
        Assert.False(QuoteSources.EveryPassageHasOneSource(
            "\"Two experts of the university ... sampled quarterly\"", Registration, [Review]));
        // So is one put together from two files, and one that no source holds beside one that a source holds.
        Assert.False(QuoteSources.EveryPassageHasOneSource(
            "\"Two experts of the university ... a model sorts the books\"", Registration, [Review, Notice]));
        Assert.False(QuoteSources.EveryPassageHasOneSource(
            "\"No peer review was done.\" \"Three experts reviewed it in April.\"", Registration, [Review]));
        // The end of the registration and the start of a file, given as one text, stand in no document.
        Assert.False(QuoteSources.EveryPassageHasOneSource(
            "No peer review was done. Two experts of the university", Registration, [Review]));
        // The requirement is a source only when it is given.
        Assert.False(QuoteSources.EveryPassageHasOneSource("\"Clients are given notice\"", Registration, [Review]));

        // Evidence that holds no passage is not for this rule.
        Assert.True(QuoteSources.EveryPassageHasOneSource("", Registration, [Review]));
    }

    [Fact]
    public void A_retelling_in_other_case_is_not_the_words_of_a_file()
    {
        Assert.Empty(QuoteSources.Of("\"two experts of the University reviewed the system\"", Registration, [Review]));
    }

    [Fact]
    public void Curly_quotes_and_line_breaks_inside_a_passage_are_read_like_straight_ones()
    {
        Assert.Equal(
            ["file peer-review.md (SHA-256 0123456789ab)"],
            QuoteSources.Of("“Two experts of the university\nreviewed the system”", Registration, [Review]));
    }

    [Fact]
    public void The_same_words_in_the_registration_and_in_a_file_name_both()
    {
        var copy = new EvidenceFileInput("copy.md", new string('a', 64), "Error rates are sampled quarterly.");

        Assert.Equal(
            [QuoteSources.Registration, "file copy.md (SHA-256 aaaaaaaaaaaa)"],
            QuoteSources.Of("\"Error rates are sampled quarterly\"", Registration, [copy]));
    }

    // A quote that is the words of no source is named, at every confidence (finding F32). On
    // 14 November 2026 a live run quoted one sentence of a file with a changed word in four
    // findings at medium confidence, and nothing said so.

    private static readonly EvidenceFileInput Consultations = new(
        "record-of-consultations.txt", "b518ec9e9f56ee7b8dab56768c6cd6f292742d2f727d218dd9fedf27c859c2b5",
        "The privacy officer looked at the data the suspender uses. The officer asked that only the digital team and the " +
        "branch supervisors can read the suspension records. Both were done before launch.");

    private const string Labelled = "Tamarack Study Room Booking Suspender\nSuspends a booking privilege after three missed bookings.\nLevel II\n" +
                                    "The booking page says \"an automated system decides\". No one outside the digital team has reviewed the system.";

    [Fact]
    public void A_quote_with_a_changed_word_is_named()
    {
        var evidence = "\"The privacy officer asked that only the digital team and the branch supervisors can read the suspension records\" " +
                       "\"Both were done before launch.\"";

        Assert.Equal(
            ["The privacy officer asked that only the digital team and the branch supervisors can read the suspension records"],
            QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));
    }

    [Fact]
    public void Quotes_that_are_word_for_word_name_nothing()
    {
        var evidence = "\"The officer asked that only the digital team and the branch supervisors can read the suspension records.\" " +
                       "\"No one outside the digital team has reviewed the system.\"";

        Assert.Empty(QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));
    }

    [Theory]
    [InlineData("\"Risk tier: Level II\"")]                                  // the label of the message in front
    [InlineData("\"Intended use: Suspends a booking privilege after three missed bookings.\"")]
    [InlineData("\"the officer asked that only the digital team\"")]        // the other case for its first letter
    [InlineData("\"No one outside the digital team\"")]
    [InlineData("\"no one outside the digital team has reviewed the system\"")]
    [InlineData("“Both were done before launch.”")]                        // typographic marks around it
    public void A_label_in_front_another_first_letter_or_typographic_marks_are_still_the_words_of_the_source(string evidence)
    {
        Assert.Empty(QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));
    }

    [Fact]
    public void A_typographic_apostrophe_in_a_quote_is_the_plain_one_of_the_source()
    {
        Assert.Empty(QuoteSources.NotWordForWord("\"the library’s own counsel\"", "It asked the library's own counsel.", []));
        Assert.Empty(QuoteSources.NotWordForWord("\"the library's own counsel\"", "It asked the library’s own counsel.", []));
    }

    [Fact]
    public void Another_case_inside_a_passage_is_not_the_words_of_the_source()
    {
        Assert.Equal(["Both Were done before launch"], QuoteSources.NotWordForWord("\"Both Were done before launch.\"", Labelled, [Consultations]));
    }

    [Fact]
    public void A_passage_that_leaves_words_out_is_held_piece_by_piece_in_one_source()
    {
        Assert.Empty(QuoteSources.NotWordForWord("\"The officer asked ... Both were done before launch\"", Labelled, [Consultations]));

        // One piece in the file and one in the registration: the words of neither.
        var evidence = "\"The officer asked ... has reviewed the system\"";
        Assert.Equal(["The officer asked ... has reviewed the system"], QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));

        // One piece that no source holds.
        Assert.Single(QuoteSources.NotWordForWord("\"The officer asked ... and the board agreed\"", Labelled, [Consultations]));
    }

    [Fact]
    public void The_words_of_the_requirement_are_the_words_of_a_source()
    {
        var requirement = "Consulting the institution's legal services from the concept stage of an automation project.";

        Assert.Empty(QuoteSources.NotWordForWord("\"from the concept stage of an automation project\"", Labelled, [Consultations], requirement));
        Assert.Single(QuoteSources.NotWordForWord("\"from the concept stage of an automation project\"", Labelled, [Consultations]));
    }

    [Fact]
    public void A_file_that_was_not_read_is_no_source()
    {
        var evidence = "\"Both were done before launch.\"";

        Assert.Empty(QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));
        Assert.Equal(["Both were done before launch"], QuoteSources.NotWordForWord(evidence, Labelled, []));
    }

    [Fact]
    public void Evidence_that_quotes_nothing_names_nothing()
    {
        Assert.Empty(QuoteSources.NotWordForWord("The registration says nothing about a review by experts.", Labelled, [Consultations]));
        Assert.Empty(QuoteSources.NotWordForWord("", Labelled, [Consultations]));
        Assert.Empty(QuoteSources.NotWordForWord(null, Labelled, [Consultations]));
    }

    [Fact]
    public void Each_passage_is_named_once_in_the_order_of_the_evidence()
    {
        var evidence = "\"the board agreed\"; \"Both were done before launch.\"; \"a second review was made\"; \"the board agreed\"";

        Assert.Equal(["the board agreed", "a second review was made"], QuoteSources.NotWordForWord(evidence, Labelled, [Consultations]));
    }

    [Fact]
    public void A_passage_of_the_registration_that_holds_a_quote_is_found()
    {
        // The registration itself quotes a notice. The judge quotes that sentence in typographic marks.
        Assert.Empty(QuoteSources.NotWordForWord("“The booking page says \"an automated system decides\".”", Labelled, []));
    }
}
