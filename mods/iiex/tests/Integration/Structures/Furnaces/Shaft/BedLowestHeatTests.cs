using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A bed's own <c>minBurnC</c> decides what each firebox and the boiler take, and which refusal a click
/// gets.</summary>
public class BedLowestHeatTests {
  private const string NotFuel = "iiex-firebox-notfuel";

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static void LowestHeat(BEBehaviorFuelBed bed, float minBurnC) =>
    ReflectionHelpers.SetField(bed, "_minBurnC", (float?)minBurnC);

  private static ItemStack Fuel(TestWorld world, float burnC) =>
    new(
      world.RegisterItem(
        "game:fuel-" + burnC,
        burnTemperature: burnC,
        burnDuration: 1
      ),
      4
    );

  private static (IPlayer Player, List<string> Errors) Holding(
    TestWorld world,
    ItemStack stack
  ) {
    var player = world.Player();
    player.Hold(stack);
    var errors = new List<string>();
    ((IServerPlayer)player.Player)
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add(ci.ArgAt<string>(0)));
    return (player.Player, errors);
  }

  [Theory]
  [InlineData(500, 700, true)]
  [InlineData(1300, 1200, false)]
  public void A_firebox_under_a_furnace_takes_what_its_bed_burns(
    int minBurnC,
    int burnC,
    bool takes
  ) {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    BlockPos cell = hearth.FireboxCells[0];
    LoadFireboxes(rig, hearth, 0, where: c => c.Equals(cell), lit: false);
    BEBehaviorFuelBed bed = rig
      .World.World.BlockAccessor.GetBlockEntity(cell)
      .GetBehavior<BEBehaviorFuelBed>();
    LowestHeat(bed, minBurnC);
    var (player, errors) = Holding(rig.World, Fuel(rig.World, burnC));
    var block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-tier1-n",
      900,
      ("side", "north")
    );

    block.OnBlockInteractStart(
      rig.World.World,
      player,
      new BlockSelection { Position = cell.Copy() }
    );

    Assert.Equal(takes, bed.Units > 0);
    Assert.Equal(takes ? [] : [NotFuel], errors);
  }

  private static (
    StructureRig Rig,
    BlockPos Part,
    BlockPuddlingFirebox Block,
    BlockEntityPuddlingFirebox Entity
  ) PuddlingPart(int minBurnC) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, 0, lit: false);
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
    var entity = (BlockEntityPuddlingFirebox)
      rig.World.World.BlockAccessor.GetBlockEntity(part);
    rig.World.Place(part, block, entity);
    LowestHeat(entity.Grate!, minBurnC);
    LowestHeat(entity.Fireplace!, minBurnC);
    return (rig, part, block, entity);
  }

  private static BlockSelection Mouth(BlockPos part) =>
    new() {
      Position = part,
      SelectionBoxId = BlockPuddlingFirebox.MouthControl,
    };

  [Theory]
  [InlineData(500, 700, true)]
  [InlineData(1300, 1200, false)]
  public void A_puddling_firebox_takes_what_its_beds_burn(
    int minBurnC,
    int burnC,
    bool takes
  ) {
    var s = PuddlingPart(minBurnC);
    var (player, errors) = Holding(s.Rig.World, Fuel(s.Rig.World, burnC));

    s.Block.OnBlockInteractStart(s.Rig.World.World, player, Mouth(s.Part));

    Assert.Equal(takes, s.Entity.HoldsFuel);
    Assert.Equal(takes ? [] : [NotFuel], errors);
  }

  [Fact]
  public void A_puddling_fireboxs_help_shows_a_fuel_only_its_beds_burn() {
    var s = PuddlingPart(500);
    ItemStack fuel = Fuel(s.Rig.World, 700);

    var help = s.Block.GetPlacedBlockInteractionHelp(
      s.Rig.World.World,
      Mouth(s.Part),
      s.Rig.World.Player().Player
    );

    Assert.Contains(
      help[0].Itemstacks!,
      stack => stack.Collectible == fuel.Collectible
    );
  }

  [Theory]
  [InlineData(500, 700, true)]
  [InlineData(1300, 1200, false)]
  public void A_boiler_takes_what_its_bed_burns(
    int minBurnC,
    int burnC,
    bool takes
  ) {
    var rig = new BoilerRig();
    rig.Bed.Clear();
    LowestHeat(rig.Bed, minBurnC);
    ItemStack fuel = Fuel(rig.World, burnC);
    var (player, errors) = Holding(rig.World, fuel);

    rig.Be.TryChargeBed(player, new DummySlot(fuel));

    Assert.Equal(takes, rig.Bed.Units > 0);
    Assert.Equal(takes ? [] : [NotFuel], errors);
  }
}
