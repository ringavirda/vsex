using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The built puddling firebox part offers the charge, fill and ignite verbs of the generic firebox.</summary>
public class PuddlingFireboxHelpTests {
  private static (
    StructureRig Rig,
    BlockPos Part,
    BlockPuddlingFirebox Block
  ) Stand(int units, bool lit) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, units, lit: lit);
    BlockPos part = rig
      .Cells.Single(c => c.Wanted.StartsWith("iiex:furnace-puddlingfirebox"))
      .Pos;
    var block = (BlockPuddlingFirebox)
      TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        "iiex:furnace-puddlingfirebox-n",
        900,
        ("type", "puddlingfirebox"),
        ("side", "north")
      );
    rig.World.Place(
      part,
      block,
      rig.World.World.BlockAccessor.GetBlockEntity(part)
    );
    return (rig, part, block);
  }

  private static WorldInteraction[] Help(
    (StructureRig Rig, BlockPos Part, BlockPuddlingFirebox Block) s,
    string? box = BlockPuddlingFirebox.MouthControl
  ) =>
    s.Block.GetPlacedBlockInteractionHelp(
      s.Rig.World.World,
      new BlockSelection { Position = s.Part, SelectionBoxId = box },
      s.Rig.World.Player().Player
    );

  private static string[] Codes(WorldInteraction[] help) =>
    [.. help.Select(w => w.ActionLangCode)];

  // Fails when the help ignores where the click lands: a built part off the firing hole offers verbs.
  [Fact]
  public void Help_off_the_mouth_is_empty() {
    var s = Stand(9, lit: false);

    Assert.Empty(Help(s, box: null));
  }

  // Fails when the built part's help is empty or leaves out a verb, so the player sees no way to charge or light it,
  // or lists a take verb (mutant: the removed take WorldInteraction restored in FireboxHelp while a bed holds fuel).
  [Fact]
  public void A_built_part_with_fuel_offers_charge_fill_and_ignite() {
    var s = Stand(9, lit: false);
    WorldInteraction[] help = Help(s);

    Assert.Equal(
      [
        "iiex:firebox-help-charge",
        "iiex:firebox-help-fill",
        "iiex:firebox-help-ignite",
      ],
      Codes(help)
    );
    WorldInteraction ignite = help[2];
    Assert.Equal("ctrl", help[1].HotKeyCode);
    Assert.Equal("shift", ignite.HotKeyCode);
    Assert.Equal(EnumMouseButton.Right, ignite.MouseButton);
  }

  // Fails when the ignite verb is offered with no fuel laid to light.
  [Fact]
  public void Ignite_is_offered_only_while_a_bed_holds_fuel() {
    var s = Stand(0, lit: false);

    Assert.Equal(
      ["iiex:firebox-help-charge", "iiex:firebox-help-fill"],
      Codes(Help(s))
    );
  }

  // Fails when the charge verb shows no fuel stack, or one the part would refuse.
  [Fact]
  public void Charge_shows_the_fuel_the_part_takes() {
    var s = Stand(0, lit: false);
    var part = (BlockEntityPuddlingFirebox)
      s.Rig.World.World.BlockAccessor.GetBlockEntity(s.Part);

    ItemStack[] stacks = Help(s)[0].Itemstacks!;

    Assert.NotEmpty(stacks);
    Assert.All(stacks, stack => Assert.True(part.Accepts(stack)));
  }

  // Fails when the ignite verb is offered while the furnace cannot ignite (mutant: the CanIgnite test dropped).
  [Fact]
  public void Ignite_is_offered_only_while_the_furnace_can_ignite() {
    Assert.Contains(
      "iiex:firebox-help-ignite",
      Codes(Help(Stand(9, lit: false)))
    );
    Assert.DoesNotContain(
      "iiex:firebox-help-ignite",
      Codes(Help(Stand(9, lit: true)))
    );
  }
}
