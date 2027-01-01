using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Creative;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace ExpandedLib.Tests;

/// <summary>The refused break law against blocks that keep what they hold, that give it up unasked and that ask
/// twice, and over the blocks exlib gives its mods.</summary>
public class RefusedBreakLawTests(ITestOutputHelper output) {
  private static readonly Assembly[] Exlib =
  [
    typeof(BlockStructureFiller).Assembly,
    typeof(BlockPipe).Assembly,
  ];

  private BlockLaws.Law Run(IEnumerable<ExBlockDef> defs) {
    BlockLaws.Law law = RefusedBreakLaw.Run(
      BlockLaws.Stand(
        defs,
        Exlib,
        world => {
          world.RegisterClass("test-keeps", typeof(Keeps));
          world.RegisterClass("test-spills", typeof(Spills));
          world.RegisterClass("test-empties", typeof(Empties));
          world.RegisterClass("test-askstwice", typeof(AsksTwice));
          world.RegisterClass("test-loses", typeof(Loses));
          world.RegisterClass("test-named", typeof(Named));
          world.RegisterClass("test-rolls", typeof(Rolls));
          world.RegisterClass("test-hoard", typeof(Hoard));
          world.RegisterNetwork("pipe", system => new PipeNetwork(system));
          world.RegisterNetwork(
            "mpshaft",
            system => new MpShaftNetwork(system)
          );
        },
        [ExItemDef.Create("test", "token")]
      ),
      "test"
    );
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures.Concat(law.Findings)));
    return law;
  }

  private static ExBlockDef Holder(string code) =>
    ExBlockDef
      .Create("test", code)
      .Class("test-" + code)
      .EntityClass("test-hoard");

  // Fails when a block that asks after its base call is named, or its fill leaves it empty.
  [Fact]
  public void A_block_that_asks_first_is_accepted_and_was_filled() {
    BlockLaws.Law law = Run([Holder("keeps")]);

    Assert.Empty(law.Findings);
    Assert.Equal(
      ["test:keeps dropped [1 test:keeps, 1 test:token]"],
      law.Structures
    );
  }

  // Fails when the items a block's help names are not pressed on it (mutant: RefusedBreakLaw.Press answers at once).
  [Fact]
  public void A_block_whose_help_names_its_item_was_filled() {
    BlockLaws.Law law = Run([Holder("named")]);

    Assert.Empty(law.Findings);
    Assert.Equal(
      ["test:named dropped [1 test:named, 1 test:token]"],
      law.Structures
    );
  }

  // Fails when the world rolls on between the two breaks (mutant: RefusedBreakLaw.Run leaves the world its random).
  [Fact]
  public void A_block_that_rolls_its_drops_is_accepted() {
    BlockLaws.Law law = Run([Holder("rolls")]);

    Assert.Empty(law.Findings);
    Assert.Equal(
      ["test:rolls dropped [1 test:rolls, 1 test:token]"],
      law.Structures
    );
  }

  // Fails when the drops of a strike, the trees around it, the askings of the refuser or the drops of the unstruck
  // twin are not compared.
  [Fact]
  [PlantedDefect(typeof(RefusedBreakLaw), nameof(RefusedBreakLaw.Run))]
  public void A_block_that_gives_up_or_asks_twice_is_named() {
    BlockLaws.Law law = Run([
      Holder("spills"),
      Holder("empties"),
      Holder("askstwice"),
      Holder("loses"),
    ]);

    Assert.Equal(4, law.Blocks);
    Assert.Contains(
      "test:spills struck at its principal with an empty hand under Refuser dropped [1 test:token]",
      law.Findings
    );
    Assert.Contains(
      law.Findings,
      f =>
        f.StartsWith(
          "test:empties struck at its principal with an empty hand under Refuser changed: "
        )
    );
    Assert.Contains(
      "test:askstwice struck at its principal with an empty hand under Refuser was refused 2 times for one strike",
      law.Findings
    );
    Assert.Equal(
      [
        "test:loses once refused broke for [1 test:loses], never refused for [1 test:loses, 1 test:token]",
      ],
      law.Findings.Where(f => f.StartsWith("test:loses"))
    );
  }

  // Fails when a pipe, a passthrough or the creative power source leaves its network ahead of a refused break, or
  // one of the six pipe segments is not judged (mutant: BlockPipe.Definitions out of the run).
  [Fact]
  public void The_blocks_exlib_gives_its_mods_keep_everything() {
    BlockLaws.Law law = Run([
      .. BlockPipe.Definitions("test"),
      .. BlockPipePassthrough.Definitions("test"),
      .. BlockCreativeMpEnergy.Definitions("test"),
    ]);

    Assert.Equal(3, law.Blocks);
    Assert.Empty(law.Findings);
    foreach (
      string code in new[]
      {
        "pipe-straight-ns",
        "pipe-bend-nw",
        "pipe-tjunction-uns",
        "pipe-corner-unw",
        "pipe-xjunction-nswe",
        "pipe-junction-nsweud",
        "pipe-passthrough-fire-ns",
        "pipe-passthroughbend-fire-nw",
        "creativempenergy",
      }
    )
      Assert.Contains($"test:{code} dropped [1 test:{code}]", law.Structures);
  }

  private class Hoard : BlockEntity {
    public ItemStack? Held;
    public bool Lost;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      if (Held != null)
        tree.SetItemstack("held", Held);
    }
  }

  private abstract class Holding : Block {
    protected static Hoard? At(IWorldAccessor world, BlockPos pos) =>
      world.BlockAccessor.GetBlockEntity(pos) as Hoard;

    protected static void Give(IWorldAccessor world, BlockPos pos, Hoard? hoard) {
      if (hoard?.Held is { } held && !hoard.Lost)
        world.SpawnItemEntity(held.Clone(), pos.ToVec3d());
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) =>
      [
        new()
        {
          ActionLangCode = "test:use",
          MouseButton = EnumMouseButton.Right,
        },
      ];

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      ItemSlot hand = byPlayer.InventoryManager.ActiveHotbarSlot;
      if (
        hand.Itemstack?.Collectible.Code.Path != "token"
        || At(world, blockSel.Position) is not { Held: null } hoard
      )
        return false;
      hoard.Held = hand.TakeOut(1);
      return true;
    }
  }

  private class Keeps : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      Hoard? hoard = At(world, pos);
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      if (!BlockBreak.Stands(this, world, pos))
        Give(world, pos, hoard);
    }
  }

  private sealed class Named : Keeps {
    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) =>
      [
        new()
        {
          ActionLangCode = "test:use",
          MouseButton = EnumMouseButton.Right,
          Itemstacks =
          [
            new ItemStack(world.GetItem(new AssetLocation("test:token"))),
          ],
        },
      ];
  }

  private sealed class Rolls : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      Hoard? hoard = At(world, pos);
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      if (BlockBreak.Stands(this, world, pos) || hoard?.Held is not { } held)
        return;
      ItemStack rolled = held.Clone();
      rolled.StackSize = 1 + (int)(world.Rand.NextDouble() * 100);
      world.SpawnItemEntity(rolled, pos.ToVec3d());
    }
  }

  private sealed class Spills : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      Give(world, pos, At(world, pos));
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    }
  }

  private sealed class Empties : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      if (At(world, pos) is { } hoard)
        hoard.Held = null;
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    }
  }

  private sealed class AsksTwice : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      BlockBreak.Refused(this, world, pos, byPlayer, dropQuantityMultiplier);
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    }
  }

  private sealed class Loses : Holding {
    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) {
      Hoard? hoard = At(world, pos);
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      if (!BlockBreak.Stands(this, world, pos))
        Give(world, pos, hoard);
      else if (hoard != null)
        hoard.Lost = true;
    }
  }
}
