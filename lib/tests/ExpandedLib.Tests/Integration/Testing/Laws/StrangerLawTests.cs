using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The stranger law against blocks that ask the padlock and blocks that do not.</summary>
public class StrangerLawTests {
  private const string Crucible = "game:crucible-blue-smelted";

  private static BlockLaws.Law Run(string code, Type block) =>
    StrangerLaw.Run(
      BlockLaws.Stand(
        [ExBlockDef.Create("test", code).Class("test-" + code)],
        [typeof(BlockStructureFiller).Assembly],
        world => {
          world.RegisterClass("test-" + code, block);
        },
        [ExItemDef.Create("test", "token")]
      ),
      "test"
    );

  // Fails when the law names a block that asks before it gives.
  [Fact]
  public void A_block_that_asks_the_padlock_is_accepted() {
    BlockLaws.Law law = Run("asking", typeof(Asking));

    Assert.Equal(1, law.Blocks);
    Assert.Empty(law.Findings);
  }

  // Fails when a gift past the padlock is not named, or the free use of a reinforced block is.
  [Fact]
  [PlantedDefect(typeof(StrangerLaw), nameof(StrangerLaw.Run))]
  public void A_block_that_gives_past_the_padlock_is_found() {
    BlockLaws.Law law = Run("giving", typeof(Giving));

    Assert.Equal(3, law.Findings.Count);
    Assert.All(
      law.Findings,
      f =>
        Assert.StartsWith(
          "test:giving padlocked, clicked with an empty hand",
          f
        )
    );
    Assert.All(law.Findings, f => Assert.Contains("gave the stranger", f));
  }

  // Fails when a click that takes a reinforced block away, or a break that ignores its strength, is not named.
  [Fact]
  [PlantedDefect(typeof(StrangerLaw), nameof(StrangerLaw.Run))]
  public void A_reinforced_block_that_goes_is_found() {
    BlockLaws.Law law = Run("leaving", typeof(Leaving));

    Assert.Contains(
      law.Findings,
      f => f.StartsWith("test:leaving reinforced, clicked")
    );
    Assert.Contains(
      law.Findings,
      f => f.StartsWith("test:leaving reinforced, broken")
    );
    Assert.Contains(
      law.Findings,
      f => f.StartsWith("test:leaving claimed, struck")
    );
  }

  // Fails when the law pours a crucible without tongs, which the hand then drops in the middle of the pour.
  [Fact]
  [PlantedDefect(typeof(StrangerLaw), nameof(StrangerLaw.Run))]
  public void A_sink_that_fills_past_the_padlock_is_found() {
    BlockLaws.Law law = StrangerLaw.Run(
      BlockLaws.Stand(
        [
          ExBlockDef
            .Create("test", "sink")
            .Class("test-sink")
            .EntityClass("test-sinkentity"),
        ],
        [typeof(BlockStructureFiller).Assembly],
        world => {
          world.RegisterClass("test-sink", typeof(Sink));
          world.RegisterClass("test-sinkentity", typeof(SinkEntity));
          world.Register(
            TestBlocks.Configure(new BlockSmeltedContainer(), Crucible, 9000)
          );
        },
        []
      ),
      "test"
    );

    Assert.NotEmpty(law.Findings);
    Assert.All(
      law.Findings,
      f => {
        Assert.StartsWith($"test:sink padlocked, clicked with {Crucible}", f);
        Assert.Contains("changed", f);
      }
    );
  }

  // Fails when a listed finding is still reported, or an entry that covers nothing is not.
  [Fact]
  [PlantedDefect(typeof(StrangerLaw), nameof(StrangerLaw.Unexplained))]
  public void A_stale_exception_is_named() {
    var law = new BlockLaws.Law("stranger", 1, 1, ["a:b padlocked, broken"]);

    Assert.Equal(
      ["stale exception: a:c"],
      StrangerLaw.Unexplained(
        law,
        new Dictionary<string, string> { ["a:b"] = "known", ["a:c"] = "gone" }
      )
    );
  }

  private abstract class Protected : Block {
    public override void OnLoaded(ICoreAPI api) {
      base.OnLoaded(api);
      BlockBehaviors =
      [
        new BlockBehaviorReinforcable(this),
        new BlockBehaviorLockable(this),
      ];
      CollectibleBehaviors = [.. BlockBehaviors];
    }

    protected static void Give(IWorldAccessor world, IPlayer player) =>
      player.InventoryManager.ActiveHotbarSlot.Itemstack = new ItemStack(
        world.GetItem(new AssetLocation("test:token"))
      );
  }

  private sealed class Asking : Protected {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      if (
        !Protection.Refuses(
          world,
          byPlayer,
          EnumBlockAccessFlags.Use,
          blockSel.Position
        )
      )
        Give(world, byPlayer);
      return true;
    }
  }

  private sealed class Giving : Protected {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      Give(world, byPlayer);
      return true;
    }
  }

  private sealed class Sink : Protected {
    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) =>
      [
        new WorldInteraction
        {
          ActionLangCode = "test:pour",
          MouseButton = EnumMouseButton.Right,
          Itemstacks =
          [
            new ItemStack(world.GetBlock(new AssetLocation(Crucible))),
          ],
        },
      ];
  }

  private sealed class SinkEntity : BlockEntity, ILiquidMetalSink {
    private int _units;

    public bool CanReceiveAny => true;

    public bool CanReceive(ItemStack metal) => true;

    public void BeginFill(Vec3d hitPosition) { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      _units += amount;
      amount = 0;
    }

    public void OnPourOver() { }

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetInt("units", _units);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) {
      base.FromTreeAttributes(tree, worldAccessForResolve);
      _units = tree.GetInt("units");
    }
  }

  private sealed class Leaving : Protected {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      world.BlockAccessor.SetBlock(0, blockSel.Position);
      return true;
    }

    public override float OnGettingBroken(
      IPlayer player,
      BlockSelection blockSel,
      ItemSlot itemslot,
      float remainingResistance,
      float dt,
      int counter
    ) {
      api.World.BlockAccessor.SetBlock(0, blockSel.Position);
      return 0f;
    }

    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) => world.BlockAccessor.SetBlock(0, pos);
  }
}
