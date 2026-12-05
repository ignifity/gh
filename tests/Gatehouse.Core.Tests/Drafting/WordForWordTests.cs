using System.Text.Json;
using Gatehouse.Core.Drafting;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>A quote held word for word, held to the rows that also hold the script
/// (scripts/drafting/word_for_word.py): one file, registration/word-for-word.cases.json, and one
/// answer in two languages.</summary>
public class WordForWordTests
{
    [Fact]
    public void The_text_holds_a_quote_as_each_row_of_the_table_says()
    {
        var rows = JsonDocument.Parse(RepositoryFiles.Text("registration", "word-for-word.cases.json")).RootElement
            .GetProperty("rows").EnumerateArray().ToList();
        Assert.True(rows.Count >= 31, $"the table holds {rows.Count} rows");
        Assert.Contains(rows, row => row.GetProperty("held").GetBoolean());
        Assert.Contains(rows, row => !row.GetProperty("held").GetBoolean());
        var wrong = rows
            .Where(row => WordForWord.Holds(row.GetProperty("text").GetString()!, row.GetProperty("quote").GetString()!)
                != row.GetProperty("held").GetBoolean())
            .Select(row => $"\"{row.GetProperty("quote").GetString()}\" in \"{row.GetProperty("text").GetString()}\": {row.GetProperty("why").GetString()}")
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Theory]
    [InlineData("The card  runs\nout.", "The card runs out.")]
    [InlineData("  \u201cnew\u201d card\u2019s  ", "\"new\" card's")]
    [InlineData("wait\u001fhere", "wait here")]
    [InlineData("wait\u200bhere", "wait\u200bhere")]
    [InlineData("", "")]
    public void Whitespace_becomes_one_space_and_curly_marks_become_straight(string text, string normalized) =>
        Assert.Equal(normalized, WordForWord.Normalize(text));

    [Theory]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("...", true)]
    [InlineData("\u200b", true)]
    [InlineData("a", false)]
    [InlineData("7", false)]
    [InlineData("\u00b2", false)]
    [InlineData("\U0001D400", false)]
    public void A_text_with_no_letter_and_no_digit_says_nothing(string text, bool nothing) =>
        Assert.Equal(nothing, WordForWord.SaysNothing(text));

    [Fact]
    public void Half_of_a_pair_of_signs_is_no_letter_and_stops_nothing()
    {
        var half = new string((char)0xD835, 1);
        Assert.True(WordForWord.SaysNothing(half));
        Assert.True(WordForWord.Holds("a" + half + " card", "a"));
        Assert.True(WordForWord.Holds(half + "card", "card"));
        Assert.False(WordForWord.Holds("a card", half));
    }

    [Fact]
    public void Two_quotes_are_two_places_only_when_neither_holds_the_other()
    {
        Assert.True(WordForWord.TwoDifferentPlaces(["It costs five dollars.", "It is free."]));
        Assert.False(WordForWord.TwoDifferentPlaces([]));
        Assert.False(WordForWord.TwoDifferentPlaces(["It is free."]));
        Assert.False(WordForWord.TwoDifferentPlaces(["It is free.", "it is  free"]));
        Assert.False(WordForWord.TwoDifferentPlaces(["It costs five dollars.", "It costs five"]));
        Assert.False(WordForWord.TwoDifferentPlaces(["It is free.", "..."]));
        Assert.False(WordForWord.TwoDifferentPlaces(["It is free.", "?!"]));
        Assert.True(WordForWord.TwoDifferentPlaces(["It is free.", "It is free.", "It costs five."]));
    }
}
