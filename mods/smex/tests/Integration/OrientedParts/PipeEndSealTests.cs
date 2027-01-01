using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>What shuts an open end of a ppex pipe, asked of the loaded blocks of ppex and smex: a full solid
/// face, a machine, or the port of a fitting that is shut. Everything else lets the run leak.</summary>
public class PipeEndSealTests {
  private static readonly BlockPos At = new(500, 20, 500);

  /// <summary>The first loaded variant of every block a machine of ppex and smex is made of.</summary>
  private static readonly string[] MachineBlocks =
  [
    "ppex:boilercornish-",
    "ppex:boilerlancashire-",
    "ppex:enginewatt-",
    "ppex:enginecornish-",
    "ppex:enginefluidpump-",
    "ppex:enginempgenerator-",
    "ppex:manualfluidpump-",
    "ppex:mpfluidpump-",
    "ppex:steamcondenser-",
    "ppex:pipe-fluidintake-",
    "smex:blastfurnacedoor-",
    "smex:blastfurnacetap-",
    "smex:hopperbell",
    "smex:hopperreinforced",
    "smex:mpblower-",
    "smex:engineairblower-",
    "smex:converterbessemer-",
    "smex:convertercontrol-",
    "smex:converter-intake-",
    "smex:convertertransmission-",
    "smex:cowperstoveheatsink-",
    "smex:cowperstove-",
  ];

  public static TheoryData<string, string> MachineFaces() {
    var rows = new TheoryData<string, string>();
    foreach (string machine in MachineBlocks)
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        rows.Add(machine, face.Code);
    return rows;
  }

  private static string FirstCode(string prefix) =>
    LoadedLine
      .Blocks.Select(b => b.Code.ToString())
      .Where(c => c.StartsWith(prefix, StringComparison.Ordinal))
      .OrderBy(c => c, StringComparer.Ordinal)
      .First();

  /// <summary>The open ends counted on one iron pipe whose end toward <paramref name="face"/> meets
  /// <paramref name="neighbour"/> and whose other end meets rock.</summary>
  private static int OpenEnds(
    BlockFacing face,
    Block neighbour,
    BlockEntity? be = null,
    Block? below = null
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    string axis =
      face.Axis == EnumAxis.X ? "we"
      : face.Axis == EnumAxis.Y ? "ud"
      : "ns";
    world.Place(
      At,
      OrientedPartsScene.Loaded("ppex:pipe-straight-" + axis + "-iron")
    );
    world.Place(
      At.AddCopy(face.Opposite),
      OrientedPartsScene.Loaded("game:rock-granite")
    );
    world.Place(At.AddCopy(face), neighbour, be);
    if (below != null)
      world.Place(At.AddCopy(face).DownCopy(), below);
    world.AddNode(At, "pipe");
    var run = Assert.IsType<PipeNetwork>(world.NetworkAt(At));
    run.TryProduceGas(30f, 200f, "Steam", world.Accessor, 4f);
    Assert.NotNull(run.State);
    world.Tick();
    return run.State.OpeningsCount;
  }

  private static Block Plain(string code, params BlockFacing[] solid) {
    Block block = TestBlocks.Configure(new Block(), code, 28000);
    block.SideSolid = new SmallBoolArray(0);
    foreach (BlockFacing face in solid)
      block.SideSolid[face.Index] = true;
    return block;
  }

  // Fails when the rule names one of these blocks no longer: the stove's heat sink and most machines have no solid face.
  [Theory]
  [MemberData(nameof(MachineFaces))]
  public void A_machine_block_shuts_a_pipe_end(string machine, string face) =>
    Assert.Equal(
      0,
      OpenEnds(
        BlockFacing.FromCode(face),
        OrientedPartsScene.Loaded(FirstCode(machine))
      )
    );

  // Fails when structure cells are left out of the rule: they report their faces solid without covering them.
  [Fact]
  public void A_filler_of_a_machine_shuts_a_pipe_end() =>
    Assert.Equal(0, OpenEnds(BlockFacing.NORTH, new TestWorld().Filler));

  // Fails when any block but air shuts an end again.
  [Theory]
  [InlineData("game:tallgrass-tall-free")]
  [InlineData("game:snowlayer-1")]
  [InlineData("game:water-still-7")]
  [InlineData("game:torch-basic-lit-up")]
  public void A_block_without_a_solid_face_lets_the_end_leak(string code) =>
    Assert.Equal(1, OpenEnds(BlockFacing.NORTH, Plain(code)));

  // Fails when the rule asks the neighbour's far face, or any face, instead of the one toward the pipe.
  [Fact]
  public void Only_the_face_toward_the_pipe_counts() {
    Assert.Equal(
      0,
      OpenEnds(BlockFacing.NORTH, Plain("game:slab-toward", BlockFacing.SOUTH))
    );
    Assert.Equal(
      1,
      OpenEnds(BlockFacing.NORTH, Plain("game:slab-away", BlockFacing.NORTH))
    );
  }

  // Fails when a shut valve or a pressure valve, which do not carry the run on, are taken for an open end;
  // the last two fail when a fitting shuts the end with its flank, where it has no port.
  [Theory]
  [InlineData("ppex:pipe-valve-ns-iron", 0)]
  [InlineData("ppex:pipe-pressurevalve-ns-iron", 0)]
  [InlineData("ppex:pipe-valve-we-iron", 1)]
  [InlineData("ppex:pipe-straight-we-iron", 1)]
  public void A_fitting_shuts_a_pipe_end_with_its_port(
    string code,
    int openEnds
  ) =>
    Assert.Equal(
      openEnds,
      OpenEnds(
        BlockFacing.NORTH,
        OrientedPartsScene.Loaded(code),
        code.Contains("-valve-") ? new BlockEntityValve() : null
      )
    );

  /// <summary>The cell the game lays over a two high door.</summary>
  private static BlockMultiblock UpperHalf() {
    var half = TestBlocks.Configure(
      new BlockMultiblock(),
      "game:multiblock-monolithic-0-p1-0",
      28001
    );
    half.SideSolid = new SmallBoolArray(0);
    half.OffsetInv = new Vec3i(0, -1, 0);
    return half;
  }

  // Fails when the upper half of the furnace door is not asked for its door, or shuts an end over any block.
  [Fact]
  public void The_upper_half_of_the_furnace_door_shuts_a_pipe_end() {
    Block door = OrientedPartsScene.Loaded(FirstCode("smex:blastfurnacedoor-"));
    Assert.Equal(0, OpenEnds(BlockFacing.NORTH, UpperHalf(), below: door));
    Assert.Equal(
      1,
      OpenEnds(BlockFacing.NORTH, UpperHalf(), below: Plain("game:door-plain"))
    );
  }

  // Fails when ppex names one of these no longer: smex 0.10.1 ships them without the mark.
  [Theory]
  [InlineData("smex:blastfurnacedoor-tier1")]
  [InlineData("smex:hopperbell")]
  [InlineData("smex:hopperreinforced")]
  [InlineData("smex:converter-intake-north")]
  [InlineData("smex:convertercontrol-north")]
  [InlineData("smex:convertertransmission-north")]
  [InlineData("smex:cowperstoveheatsink-north")]
  public void An_unmarked_part_of_an_older_smex_shuts_a_pipe_end(string code) =>
    Assert.Equal(0, OpenEnds(BlockFacing.NORTH, Plain(code)));

  // Fails for a block of another mod, or a block of smex that is no machine.
  [Theory]
  [InlineData("other:hopperbell")]
  [InlineData("smex:slagpathslab")]
  public void A_block_that_is_no_machine_of_smex_lets_the_end_leak(
    string code
  ) => Assert.Equal(1, OpenEnds(BlockFacing.NORTH, Plain(code)));
}
