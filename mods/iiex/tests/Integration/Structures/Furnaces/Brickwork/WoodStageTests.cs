using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A plank stage is paid in one wood, the held one first, and a stored plank stage takes that wood
/// alone.</summary>
public class WoodStageTests {
  private sealed class StubBlockEntity : BlockEntity;

  private sealed record Site(
    TestWorld World,
    ExRightClickConstructable Behavior,
    TestPlayer Payer
  ) {
    // Fills the hotbar from its first slot, each stack "wood count", and clicks with the given slot in hand.
    public int Pay(int hand, params string[] stacks) {
      for (int i = 0; i < TestPlayer.HotbarSlots; i++)
        Payer.Hotbar[i].Itemstack =
          i < stacks.Length
            ? new ItemStack(
              World.GetItem(
                new AssetLocation("game:plank-" + stacks[i].Split(' ')[0])
              ),
              int.Parse(stacks[i].Split(' ')[1])
            )
            : null;
      Payer.Select(hand);
      EnumHandling handling = EnumHandling.PassThrough;
      Behavior.OnBlockInteractStart(
        World.World,
        Payer.Player,
        new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
        ref handling
      );
      return Behavior.CurrentCompletedStage;
    }

    public int[] Left(int slots) =>
      [.. Enumerable.Range(0, slots).Select(i => Payer.Hotbar[i].StackSize)];
  }

  // Stage 1 takes two planks of any wood, stage 2 two of the wood stored.
  private static Site Boards() {
    var world = new TestWorld();
    foreach (string wood in new[] { "oak", "pine" })
      world.RegisterItem("game:plank-" + wood).VariantStrict["wood"] = wood;
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:boards", 5006),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    behavior.Initialize(
      world.Api,
      new JsonObject(
        new ConstructionStages()
          .Stage(_ => { })
          .Stage(s => s.RequirePlanks("iiex", 2))
          .Stage(s => s.RequireStoredPlanks("iiex", 2))
          .Build()
      )
    );
    return new Site(world, behavior, world.Player());
  }

  // Fails when a plank stage is paid in two woods, or takes a part of a refused payment (mutant: RequirePlanks
  // without storeWildCard).
  [Fact]
  public void A_plank_stage_refuses_two_woods() {
    Site site = Boards();

    Assert.Equal(0, site.Pay(0, "oak 1", "pine 1"));
    Assert.Equal([1, 1], site.Left(2));
  }

  // Fails when hotbar order beats the held wood, or the later stage passes over the stored one (mutants: exlib's
  // ConstructionPayment.PayingOrder returns the hotbar as it lies; RequireStoredPlanks asks for plank-*).
  [Fact]
  public void The_held_wood_is_stored_and_the_later_stage_takes_it_alone() {
    Site site = Boards();

    Assert.Equal(1, site.Pay(1, "oak 2", "pine 2"));
    Assert.Equal([2, 0], site.Left(2));
    Assert.Equal("pine", site.Behavior.StoredVariant("wood"));

    Assert.Equal(1, site.Pay(0, "oak 2"));
    Assert.Equal([2], site.Left(1));
    Assert.Equal(2, site.Pay(0, "oak 2", "pine 2"));
    Assert.Equal([2, 0], site.Left(2));
    Assert.Equal("pine", site.Behavior.StoredVariant("wood"));
  }
}
