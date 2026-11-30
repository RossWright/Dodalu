using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class EffortFormatTests
{
    [Theory]
    [InlineData(10, "10")]
    [InlineData(1, "1")]
    [InlineData(0.5, "0.5")]
    [InlineData(0.25, "0.25")]
    [InlineData(0.1, "0.1")]
    [InlineData(1.5, "1.5")]
    [InlineData(0.75, "0.75")]
    public void FormatDisplay_uses_minimal_decimals(decimal value, string expected)
    {
        Assert.Equal(expected, EffortFormat.FormatDisplay(value));
        Assert.Equal(expected, EffortFormat.FormatWithSuffix(value, null));
    }

    [Fact]
    public void FormatWithSuffix_appends_trimmed_suffix()
    {
        Assert.Equal("0.5 pts", EffortFormat.FormatWithSuffix(0.5m, "pts"));
        Assert.Equal("0.5", EffortFormat.FormatWithSuffix(0.5m, "  "));
    }

    [Fact]
    public void FormatLeftDone_and_combined_labels()
    {
        Assert.Equal("2 pts", EffortFormat.FormatLeftLabel(2m, "pts"));
        Assert.Equal("4 pts", EffortFormat.FormatDoneLabel(4m, "pts"));
        Assert.Equal("2 pts 4 pts", EffortFormat.FormatCombinedLeftDone(2m, 4m, "pts"));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(0.1, "1")]
    [InlineData(1, "1")]
    [InlineData(1.01, "2")]
    [InlineData(2.5, "3")]
    public void FormatCeiling_rounds_up_to_whole_number(decimal value, string expected)
    {
        Assert.Equal(expected, EffortFormat.FormatCeiling(value));
        Assert.Equal(expected, EffortFormat.FormatLeftLabel(value, null, ceilingWhole: true));
    }

    [Fact]
    public void TryParse_accepts_decimals_and_simple_fractions()
    {
        Assert.True(EffortFormat.TryParse("0.25", out var quarter));
        Assert.Equal(0.25m, quarter);
        Assert.True(EffortFormat.TryParse("1/4", out var fromFraction));
        Assert.Equal(0.25m, fromFraction);
    }

    [Fact]
    public void AutofillRemaining_floors_at_zero()
    {
        Assert.Equal(2m, CardWorkRules.AutofillRemaining(5m, 3m));
        Assert.Equal(0m, CardWorkRules.AutofillRemaining(2m, 5m));
    }

    [Fact]
    public void ProjectedOf_is_spent_plus_remaining()
    {
        var log = new CardWorkLog
        {
            InitialEstimate = 10m,
            Entries =
            [
                new WorkEntry
                {
                    Id = "a",
                    Date = "2026-08-20",
                    Spent = 3m,
                    Remaining = 7m
                }
            ]
        };
        Assert.Equal(10m, CardWorkRules.ProjectedOf(log));
        Assert.False(CardWorkRules.HasEffortSet(null));
        Assert.True(CardWorkRules.HasEffortSet(new CardWorkLog { InitialEstimate = 0m }));
        Assert.True(CardWorkRules.HasEffortSet(log));
    }
}
