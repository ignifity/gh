using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// What a run of the indexer that failed may say to its caller and on the record of the daily
/// check. The text of a failure of a library is not ours, so these tests hold that none of it
/// is repeated, but for a sentence of the database about a table, a column or a right.
/// </summary>
public class IndexerFailuresTests
{
    [Fact]
    public void A_role_that_may_not_write_a_table_is_said_with_the_code_the_sentence_and_the_way_out()
    {
        Assert.Equal(
            "The standards database refused a statement with the code 42501: permission denied for table snapshots. " +
            "The role the indexer signs in with lacks a right on a table of the standards (infra/deploy.md, step 18, part B).",
            IndexerFailures.Database("42501", "permission denied for table snapshots"));
    }

    [Theory]
    [InlineData("42P01", "relation \"snapshot_chunks\" does not exist")]
    [InlineData("42703", "column \"clause\" of relation \"chunks\" does not exist")]
    public void A_refusal_about_a_table_or_a_column_keeps_its_sentence_and_names_no_way_out(string code, string said)
    {
        Assert.Equal(
            $"The standards database refused a statement with the code {code}: {said}.",
            IndexerFailures.Database(code, said));
    }

    [Theory]
    [InlineData("28000", "no pg_hba.conf entry for host \"203.0.113.7\", user \"someone\", database \"standards\", no encryption")]
    [InlineData("28P01", "password authentication failed for user \"someone\"")]
    [InlineData("57P03", "the database system is starting up")]
    [InlineData("08006", "connection to 203.0.113.7 failed")]
    [InlineData("23505", "duplicate key value violates unique constraint \"chunks_pkey\"")]
    public void A_refusal_of_another_class_is_said_by_its_code_and_none_of_its_words(string code, string said)
    {
        var words = IndexerFailures.Database(code, said);

        Assert.Equal($"The standards database refused the run with the code {code}. The log of the Intake holds the reason.", words);
        Assert.DoesNotContain("203.0.113.7", words);
        Assert.DoesNotContain("someone", words);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("4250")]
    [InlineData("425011")]
    [InlineData("42 01")]
    [InlineData("42p01")]
    [InlineData("42501; a text that is not a code")]
    public void What_is_no_code_is_not_repeated_as_one(string? code)
    {
        Assert.Equal(
            "The standards database refused the run and gave no code. The log of the Intake holds the reason.",
            IndexerFailures.Database(code, "permission denied for table chunks"));
    }

    [Fact]
    public void A_code_with_a_space_around_it_is_the_code()
    {
        Assert.StartsWith("The standards database refused a statement with the code 42501: ", IndexerFailures.Database(" 42501\n", "permission denied for table chunks"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_refusal_of_class_42_without_a_sentence_is_said_by_its_code(string? said)
    {
        Assert.Equal(
            "The standards database refused the run with the code 42501. The log of the Intake holds the reason.",
            IndexerFailures.Database("42501", said));
    }

    [Fact]
    public void A_sentence_of_the_database_is_kept_on_one_line_and_cut_short()
    {
        var words = IndexerFailures.Database("42601", "syntax error\r\nat or near \"x\"\t" + new string('y', 400));

        Assert.DoesNotContain("\n", words);
        Assert.DoesNotContain("\r", words);
        Assert.DoesNotContain("\t", words);
        Assert.StartsWith("The standards database refused a statement with the code 42601: syntax error  at or near \"x\" yyy", words);
        Assert.Equal("The standards database refused a statement with the code 42601: ".Length + IndexerFailures.DatabaseTextCharsAtMost + 1, words.Length);
    }

    [Fact]
    public void The_longest_words_of_the_database_fit_whole_on_the_record_of_the_daily_check()
    {
        var words = IndexerFailures.Database("42501", new string('y', 5000));

        Assert.True(words.Length <= Gatehouse.Core.PagesWatch.NotDoneCharsAtMost, words.Length.ToString());
        Assert.Equal(words, Gatehouse.Core.PagesWatch.Failed(words).NotDone);
    }

    [Fact]
    public void A_refusal_of_the_indexer_is_said_in_its_own_words()
    {
        var refusal = new InvalidOperationException("Directive on Automated Decision-Making: the pages produced nothing, so nothing was written.");

        Assert.Equal(refusal.Message, IndexerFailures.Of(refusal));
    }

    [Fact]
    public void Any_other_failure_is_said_by_its_kind_and_none_of_its_words()
    {
        var failure = new HttpRequestException("Connection refused (203.0.113.7:443), trace 0f8fad5b-d9cb-469f-a165-70867728950e");

        var words = IndexerFailures.Of(failure);

        Assert.Equal("The run of the indexer ended with HttpRequestException. The log of the Intake holds the reason.", words);
        Assert.Equal(words, IndexerFailures.Other(failure));
        Assert.DoesNotContain("203.0.113.7", words);
        Assert.DoesNotContain("0f8fad5b", words);
    }

    [Fact]
    public void A_failure_inside_a_refusal_is_not_repeated()
    {
        // The schema refusal of the store wraps the failure of the database. Its own sentence is said, and not the inner one.
        var refusal = new InvalidOperationException(
            "The standards schema is behind this code and the indexer's identity may not change the tables.",
            new HttpRequestException("203.0.113.7"));

        Assert.DoesNotContain("203.0.113.7", IndexerFailures.Of(refusal));
    }

    [Fact]
    public void The_door_and_the_timer_say_a_failure_in_these_words_and_never_in_the_words_of_a_library()
    {
        var folder = Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "Indexing");
        var door = File.ReadAllText(Path.Combine(folder, "IndexStandardsFunction.cs"));
        var timer = File.ReadAllText(Path.Combine(folder, "DailyWatchFunction.cs"));

        Assert.Contains("catch (PostgresException database)", door);
        Assert.Contains("IndexerFailures.Database(database.SqlState, database.MessageText)", door);
        // A refusal of the database is still a 500 for a script that reads the status alone.
        Assert.Contains("request.CreateResponse(HttpStatusCode.InternalServerError);\n            await stopped.WriteStringAsync(said, cancellationToken);", door.Replace("\r\n", "\n"));

        Assert.Contains("IndexerFailures.Database(database.SqlState, database.MessageText)", timer);
        Assert.Contains(": IndexerFailures.Of(failure));", timer);
        Assert.DoesNotContain("failure.Message", timer);
        Assert.DoesNotContain("failure.ToString()", timer);
    }
}
