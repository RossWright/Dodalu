using RossWright.Dodalu.Core.Models;
using Xunit;

namespace RossWright.Dodalu.Core.Tests;

public sealed class CardIdsTests
{
    [Fact]
    public void Format_zero_pads_to_five_digits()
    {
        Assert.Equal("00001", CardIds.Format(1));
        Assert.Equal("00042", CardIds.Format(42));
        Assert.Equal("100000", CardIds.Format(100000));
    }

    [Fact]
    public void EnsureCounter_starts_after_highest_numeric_id()
    {
        var state = new DodaluState
        {
            Cards =
            [
                new CardRecord { Id = "00007", Title = "Seven" },
                new CardRecord { Id = "00002", Title = "Two" }
            ],
            NextCardNumber = 1
        };

        CardIds.EnsureCounter(state);
        Assert.Equal(8, state.NextCardNumber);
    }

    [Fact]
    public void AllocateNextId_advances_counter_and_skips_collisions()
    {
        var state = new DodaluState
        {
            Cards = [new CardRecord { Id = "00001", Title = "Taken" }],
            NextCardNumber = 1
        };

        var id = CardIds.AllocateNextId(state);
        Assert.Equal("00002", id);
        Assert.Equal(3, state.NextCardNumber);
    }
}
