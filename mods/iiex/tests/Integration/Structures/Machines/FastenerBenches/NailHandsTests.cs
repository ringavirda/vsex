using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The nail machine's two hands: the side each stands to, its drive port, its work and what a standing one
/// gives back.</summary>
public class NailHandsTests {
  private const string Drawn = BlockFastenerBench.NailCutter;
  private const string Mirror = "nailcuttermirror";

  private static FacingWorld World() =>
    new(BlockFastenerBench.Definitions("iiex").ToArray());

  private static Block Of(TestWorld world, string hand, string side) =>
    world.World.GetBlock(new AssetLocation($"iiex:forming-{hand}-{side[..1]}"));

  public static TheoryData<string> Looks => ["north", "east", "south", "west"];

  // Fails when the hands are declared to mirror along the worked side's axis (face south), the mirrored operator then
  // away from the player.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Both_hands_stand_with_the_operator_toward_the_player(string side) {
    BlockFacing stand = BlockFacing.FromCode(side);
    FacingWorld w = World();
    Block held = Of(w.World, Drawn, "south");
    Block drawn = w.Place(held, stand);

    Assert.Equal(Drawn, drawn.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.SOUTH, drawn));

    List<MegablockStand> stands = MegablockStands.Of(
      w.World.World,
      held,
      FacingWorld.Pos
    );
    Block mirrored = MegablockStands
      .Flipped(stands, stands.Single(s => s.Block == drawn))
      .Block;
    FacingWorld second = World();
    Block other = Of(second.World, Drawn, "south");
    MegablockStands.Choose(
      second.World.World,
      second.World.Player().Player,
      other,
      second.World.World.GetBlock(mirrored.Code)
    );
    Block placed = second.Place(other, stand);

    Assert.Equal(Mirror, placed.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.SOUTH, placed));
  }

  // Fails when the mirrored hand's port faces west, or its lip is picked for the drawn hand's face.
  [Theory]
  [MemberData(nameof(Looks))]
  public void The_port_and_its_lip_look_to_the_shaft_end(string side) {
    foreach (
      (string hand, BlockFacing end) in new[]
      {
        (Drawn, BlockFacing.WEST),
        (Mirror, BlockFacing.EAST),
      }
    ) {
      using TestWorld world = PortLips.World(
        BlockFastenerBench.Definitions("iiex")
      );
      Block placed = Of(world, hand, side);
      BlockFacing outward = FacingWorld.MeshFacing(end, placed);

      PreviewPort port = Assert.Single(
        CollectibleBehaviorMegablockPreview.Ports(
          world.World,
          placed,
          FacingWorld.Pos
        )
      );

      Assert.Equal(outward, port.Face);
      Assert.Equal(
        ["CouplingW" + ShaftEnds.Other(ShaftEnds.Lip(outward))],
        BlockFastenerBench.HiddenLips(placed, world.World)
      );
    }
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Either_hand_picks_and_drops_the_drawn_south_stack(string side) {
    foreach (string hand in new[] { Drawn, Mirror }) {
      FacingWorld w = World();
      Block placed = Of(w.World, hand, side);
      w.World.Place(FacingWorld.Pos, placed);

      ItemStack picked = placed.OnPickBlock(w.World.World, FacingWorld.Pos);
      ItemStack[] dropped = placed.GetDrops(
        w.World.World,
        FacingWorld.Pos,
        w.World.Player().Player
      );

      Assert.Equal("iiex:forming-nailcutter-s", picked.Block.Code.ToString());
      Assert.Equal(
        "iiex:forming-nailcutter-s",
        Assert.Single(dropped).Block.Code.ToString()
      );
    }
  }

  private static int Nails(FastenerBenchTests.Rig rig) =>
    rig.Bench.Bin?.StackSize ?? 0;

  // The strokes' trace of three held plates at the shipped job, then what is left in the hand, the bin and the die.
  private static List<string> Cut(string hand) {
    FastenerBenchTests.Rig rig = FastenerBenchTests.Fed(
      3,
      w => {
        ItemStack die = FastenerBenchTests.ShippedNailDie(w);
        die.Collectible.Durability = 50;
        return die;
      },
      hand
    );
    Assert.True(rig.Start());
    var trace = new List<string>();
    for (
      int i = 0;
      i < 200 && Nails(rig) < 3 * BenchDieItemDefinitions.NailsPerPlate;
      i++
    ) {
      rig.Step();
      rig.Bench.AdvanceStroke(0.25f);
      trace.Add($"{rig.Held} {rig.Bench.BinPieces} {Nails(rig)}");
    }
    rig.Stop();

    Assert.Equal(3 * BenchDieItemDefinitions.NailsPerPlate, Nails(rig));
    ItemStack left = rig.Bench
      .Inventory[BlockEntityFastenerBench.DieSlot]
      .Itemstack;
    trace.Add($"bin {rig.Bench.Bin!.Collectible.Code}");
    trace.Add($"die {left.Collectible.GetRemainingDurability(left)}");
    return trace;
  }

  // Fails when the mirrored hand reads its machine key off its own type state (mutant: MachineOf returns the type),
  // which then has no job.
  [Fact]
  public void The_shipped_job_runs_the_same_on_both_hands() =>
    Assert.Equal(Cut(Drawn), Cut(Mirror));

  // Fails when the mirrored hand's machine key names no machine, which then takes no die, or takes any.
  [Fact]
  public void Both_hands_take_the_nail_cutters_and_refuse_a_rivet_die() {
    foreach (string hand in new[] { Drawn, Mirror }) {
      FastenerBenchTests.Rig rig = FastenerBenchTests.Fed(1, type: hand);

      Assert.True(
        rig.Bench.TryFitDie(FastenerBenchTests.ShippedNailDie(rig.World), out _)
      );
      Assert.False(
        rig.Bench.TryFitDie(FastenerBenchTests.RivetDie(rig.World), out _)
      );
    }
  }
}

/// <summary>The bill of the nail machine's two hands.</summary>
[Collection(SharedIiex.Name)]
public class NailHandsBillTests(SharedIiex shared) {
  private string Bill(string type) =>
    shared
      .World.World.GetBlock(new AssetLocation($"iiex:forming-{type}-s"))
      .BlockEntityBehaviors.Single(b => b.Name == "ExRightClickConstructable")
      .properties.Token["stages"]!.ToString();

  // Fails when a cost row misses the mirrored hand, which then pays the normal bill at the cheap level (mutant: the
  // nailcutter-rcc row back to iiex:forming-nailcutter-*).
  [Fact]
  public void Both_hands_cost_the_same_at_every_recipe_level() {
    string normal = Bill("nailcutter");
    Assert.Equal(normal, Bill("nailcuttermirror"));

    using var cheap = new CheapLevel(shared.World);

    Assert.NotEqual(normal, Bill("nailcutter"));
    Assert.Equal(Bill("nailcutter"), Bill("nailcuttermirror"));
  }
}
