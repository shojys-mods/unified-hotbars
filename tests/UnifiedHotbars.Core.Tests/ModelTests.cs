using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Core.Tests;

public sealed class ModelTests
{
    [Fact]
    public void Gatherer_pairs_are_unique_and_swap_both_ways()
    {
        Assert.Equal(28, GathererActions.Pairs.Count);
        foreach (var (miner, botanist) in GathererActions.Pairs)
        {
            Assert.Equal(Slot.Action(botanist), GathererActions.Translate(Slot.Action(miner)));
            Assert.Equal(Slot.Action(miner), GathererActions.Translate(Slot.Action(botanist)));
        }
    }

    [Fact]
    public void Only_actions_are_translated()
    {
        Assert.Equal(new Slot(2, 228), GathererActions.Translate(new Slot(2, 228)));
        Assert.Equal(Slot.Action(1), GathererActions.Translate(Slot.Action(1)));
    }

    [Fact]
    public void Every_crafting_action_translates_between_all_crafters()
    {
        var all = CrafterActions.Jobs.SelectMany(CrafterActions.ActionsOf).ToList();
        Assert.Equal(35 * 8, all.Distinct().Count());
        foreach (var from in CrafterActions.Jobs)
        foreach (var to in CrafterActions.Jobs)
            Assert.Equal(CrafterActions.ActionsOf(to), CrafterActions.ActionsOf(from).Select(a => CrafterActions.Translate(a, to)));
    }

    [Fact]
    public void Crafting_actions_whose_ids_are_out_of_order_go_to_the_right_job()
    {
        const uint leatherworker = 12, weaver = 13, alchemist = 14;
        Assert.Equal(Slot.Action(265), CrafterActions.Translate(Slot.Action(260), leatherworker)); // Great Strides
        Assert.Equal(Slot.Action(264), CrafterActions.Translate(Slot.Action(260), weaver));
        Assert.Equal(Slot.Action(19002), CrafterActions.Translate(Slot.Action(4639), alchemist)); // Waste Not II
        Assert.Equal(new Slot(10, 4), CrafterActions.Translate(new Slot(10, 4), weaver)); // Sprint
    }

    [Fact]
    public void State_survives_a_round_trip()
    {
        var state = new SharedState { ShareFlags = 0x3E3F8 };
        var slots = new Slot[16];
        slots[0] = Slot.Action(24373);
        slots[1] = Slot.Local;
        slots[2] = new Slot(Slot.GearsetType, 0);
        var key = new BarKey(new GroupKey(39, true), 17);
        state.SetBar(key, slots, DateTimeOffset.UnixEpoch, "Someone");

        var read = StateSerializer.Read(StateSerializer.Write(state));

        Assert.Equal(slots, read.Bar(key));
        Assert.Equal(0x3E3F8u, read.ShareFlags);
        Assert.Equal("Someone", read.Groups[key.Group].UpdatedBy);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"format":"other","version":1}""")]
    [InlineData("""{"format":"unified-hotbars"}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:900":{"bars":{}}}}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:1":null}}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:1":{"bars":{"18":"-"}}}}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:1":{"bars":{"0":"- -"}}}}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:1":{"bars":{"0":null}}}}""")]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{"pve:1":{"bars":{"0":"200:1 - - - - - - - - - - - - - - -"}}}}""")]
    public void Bad_files_are_rejected(string text) => Assert.Throws<FormatException>(() => StateSerializer.Read(text));
}
