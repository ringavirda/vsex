using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.BlockStructures.Boiler;
using PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntities;
using SteelmakingExpanded.BlockStructures.Converter.BlockEntities;
using SteelmakingExpanded.BlockStructures.CowperStove.BlockEntities;
using SteelmakingExpanded.BlockStructures.SmokeStack.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Every machine of ppex and smex with a filler footprint, placed facing each of the four sides: the
/// cells it reserves, the cells and faces its ports stand on, and the structures built round one. Cells
/// and faces are written from the side the machine faces: forward is that side, right is clockwise of it.
/// </summary>
public class FourSidesTests {
  private static readonly BlockPos At = new(500, 20, 500);

  private static readonly string[] Sides = ["north", "east", "south", "west"];

  private static BlockFacing Turned(string side, int quarters) =>
    BlockFacing.FromCode(Sides[(Array.IndexOf(Sides, side) + quarters) % 4]);

  /// <summary>The compass face a relative face name reads as on a machine facing
  /// <paramref name="side"/>.</summary>
  private static BlockFacing Face(string side, string relative) =>
    relative switch {
      "forward" => Turned(side, 0),
      "right" => Turned(side, 1),
      "back" => Turned(side, 2),
      "left" => Turned(side, 3),
      "up" => BlockFacing.UP,
      "down" => BlockFacing.DOWN,
      _ => throw new ArgumentOutOfRangeException(nameof(relative)),
    };

  private static BlockPos Cell(string side, int forward, int up, int right = 0) {
    Vec3i ahead = Turned(side, 0).Normali;
    Vec3i across = Turned(side, 1).Normali;
    return At.AddCopy(
      ahead.X * forward + across.X * right,
      up,
      ahead.Z * forward + across.Z * right
    );
  }

  private static TestWorld WorldWithFillers() {
    var world = new TestWorld();
    world.Filler.EntityClass = nameof(BlockEntityStructureFiller);
    world.Register(world.Filler);
    world.RegisterBlockEntityFactory(
      world.Filler.EntityClass,
      () => new BlockEntityStructureFiller()
    );
    return world;
  }

  /// <summary>Stands the loaded block <paramref name="code"/> at <see cref="At"/> and runs its own
  /// <c>OnBlockPlaced</c>, which lays its fillers.</summary>
  private static Block Placed(
    TestWorld world,
    string code,
    BlockEntity? be = null
  ) {
    Block block = OrientedPartsScene.Loaded(code);
    world.Place(At, block, be);
    block.OnBlockPlaced(world.World, At.Copy());
    return block;
  }

  private static (
    TestWorld World,
    BlockEntityConverterControl Control,
    IPlayer Builder
  ) ConverterSite(string side) {
    TestWorld world = WorldWithFillers();
    foreach (string turn in Sides)
      world.Register(
        OrientedPartsScene.Loaded($"smex:converterbessemer-{turn}")
      );
    world.RegisterBlockEntityFactory(
      "smex.BlockEntityConverterBessemer",
      () => new BlockEntityConverterBessemer()
    );
    var be = new BlockEntityConverterControl();
    world.Place(
      At,
      OrientedPartsScene.Loaded($"smex:convertercontrol-{side}"),
      be
    );
    be.CreateBehaviors(be.Block, LoadedLine.World.World);
    world.Initialize(be);
    var builder = Substitute.For<IPlayer>();
    builder.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    return (world, be, builder);
  }

  private static Dictionary<BlockPos, BlockEntityStructureFiller> Fillers(
    TestWorld world
  ) {
    var fillers = new Dictionary<BlockPos, BlockEntityStructureFiller>();
    for (int x = -8; x <= 8; x++)
      for (int y = -4; y <= 6; y++)
        for (int z = -8; z <= 8; z++)
          if (
            world.GetBlockEntity(At.AddCopy(x, y, z))
            is BlockEntityStructureFiller filler
          )
            fillers[At.AddCopy(x, y, z)] = filler;
    return fillers;
  }

  /// <summary>Code, then the box its footprint fills: forward from and to, up from and to, cells to
  /// either hand, and the cells of that box it leaves open.</summary>
  public static TheoryData<string, string, int[], int> Footprints() {
    var rows = new TheoryData<string, string, int[], int>();
    foreach (string side in Sides) {
      rows.Add("ppex:boilercornish", side, [0, 3, 0, 1, 1], 0);
      rows.Add("ppex:boilerlancashire", side, [0, 5, 0, 1, 1], 0);
      // The submachine stands in the low cell at the far end.
      rows.Add("ppex:enginewatt", side, [0, 2, 0, 3, 0], 1);
      rows.Add("ppex:enginecornish", side, [0, 2, 0, 3, 0], 1);
      // Open over the principal and the middle cell.
      rows.Add("ppex:mpfluidpump", side, [0, 2, 0, 1, 0], 2);
      rows.Add("ppex:manualfluidpump", side, [0, 0, 0, 1, 0], 0);
      rows.Add("smex:mpblower", side, [0, 2, 0, 1, 0], 0);
    }
    return rows;
  }

  // Fails when BlockEngine.StructureAngle is Angle, and when BlockBoiler.OnBlockPlaced lays a half turn off.
  [Theory]
  [MemberData(nameof(Footprints))]
  public void A_machine_lays_its_fillers_ahead_of_it_and_states_that_turn(
    string code,
    string side,
    int[] box,
    int open
  ) {
    TestWorld world = WorldWithFillers();
    Block block = Placed(world, $"{code}-{side}");
    HashSet<BlockPos> fillers = [.. Fillers(world).Keys];

    HashSet<BlockPos> volume = [];
    for (int forward = box[0]; forward <= box[1]; forward++)
      for (int up = box[2]; up <= box[3]; up++)
        for (int right = -box[4]; right <= box[4]; right++)
          volume.Add(Cell(side, forward, up, right));
    volume.Remove(At);

    Assert.Subset(volume, fillers);
    Assert.Equal(volume.Count - open, fillers.Count);

    var host = (IFillerHost)block;
    Assert.True(
      fillers.SetEquals(
        StructureFillers
          .FootprintCells(host, At, host.StructureAngle)
          .Select(c => c.Pos)
      ),
      "the turn the block states is not the one its fillers stand at"
    );
  }

  public static TheoryData<string, string, int, int, string> FillerPorts() {
    var rows = new TheoryData<string, string, int, int, string>();
    foreach (string side in Sides) {
      rows.Add("ppex:boilercornish", side, 2, 1, "up");
      rows.Add("ppex:boilerlancashire", side, 4, 1, "up");
      rows.Add("ppex:mpfluidpump", side, 2, 0, "down");
      rows.Add("ppex:mpfluidpump", side, 2, 1, "back");
      rows.Add("smex:mpblower", side, 2, 0, "forward");
    }
    return rows;
  }

  // Fails when a portFace of a blocktype is turned or moved to another cell of its fillerOffsets.
  [Theory]
  [MemberData(nameof(FillerPorts))]
  public void A_pipe_port_on_a_filler_stands_on_its_cell_and_face(
    string code,
    string side,
    int forward,
    int up,
    string face
  ) {
    TestWorld world = WorldWithFillers();
    Placed(world, $"{code}-{side}");

    BlockEntityStructureFiller port = Fillers(world)[Cell(side, forward, up)];
    Assert.Equal("pipe", port.PortNetworkType);
    Assert.Equal(Face(side, face).Code[..1], port.PortFace);
    Assert.Equal(
      code == "ppex:mpfluidpump" ? 2 : 1,
      Fillers(world).Values.Count(f => f.PortFace != null)
    );
  }

  public static TheoryData<string, string, string[]> OwnPorts() {
    var rows = new TheoryData<string, string, string[]>();
    foreach (string side in Sides) {
      rows.Add("ppex:boilercornish", side, ["down"]);
      rows.Add("ppex:boilerlancashire", side, ["down"]);
      rows.Add("ppex:enginewatt", side, ["back", "right"]);
      rows.Add("ppex:enginecornish", side, ["back", "right"]);
      rows.Add("ppex:manualfluidpump", side, ["forward", "back"]);
    }
    return rows;
  }

  // Fails when BlockEngine.HasConnectorAt turns its faces by BodyAngle.
  [Theory]
  [MemberData(nameof(OwnPorts))]
  public void A_machine_opens_to_a_pipe_on_its_own_faces_only(
    string code,
    string side,
    string[] faces
  ) {
    var block = (INetworkConnector)OrientedPartsScene.Loaded($"{code}-{side}");

    Assert.Equal(
      faces.Select(f => Face(side, f).Code).Order(),
      BlockFacing
        .ALLFACES.Where(block.HasConnectorAt)
        .Select(f => f.Code)
        .Order()
    );
  }

  public static TheoryData<string, string> Drives() {
    var rows = new TheoryData<string, string>();
    foreach (string side in Sides) {
      rows.Add("ppex:mpfluidpump", side);
      rows.Add("smex:mpblower", side);
    }
    return rows;
  }

  // Fails when BlockMpFluidPump.DriveFace turns by Angle.
  [Theory]
  [MemberData(nameof(Drives))]
  public void An_axle_couples_on_the_left_hand(string code, string side) {
    TestWorld world = WorldWithFillers();
    Block block = Placed(world, $"{code}-{side}");

    if (block is IMechanicalPowerBlock drive)
      Assert.Equal(
        [Face(side, "left")],
        BlockFacing.ALLFACES.Where(f =>
          drive.HasMechPowerConnectorAt(world.World, At, f, null!)
        )
      );
    else {
      BlockEntityStructureFiller port = Fillers(world)[Cell(side, 0, 1)];
      Assert.Equal(
        Face(side, "left"),
        Assert.Single(port.HostedBehaviors!).ConnectorFace
      );
    }
  }

  public static TheoryData<string, string, string, string[]> Submachines() {
    var rows = new TheoryData<string, string, string, string[]>();
    foreach (string engine in new[] { "enginewatt", "enginecornish" })
      foreach (string side in Sides) {
        rows.Add(engine, side, "ppex:enginefluidpump", ["down", "forward"]);
        rows.Add(engine, side, "smex:engineairblower", ["forward"]);
        rows.Add(engine, side, "ppex:enginempgenerator", ["left", "right"]);
      }
    return rows;
  }

  // Fails when BlockEngine.OnBlockPlaced does not turn the submachine.
  [Theory]
  [MemberData(nameof(Submachines))]
  public void An_engine_turns_the_submachine_at_its_far_end_to_itself(
    string engine,
    string side,
    string submachine,
    string[] faces
  ) {
    TestWorld world = WorldWithFillers();
    foreach (string turn in Sides)
      world.Register(OrientedPartsScene.Loaded($"{submachine}-{turn}"));
    BlockPos far = Cell(side, 2, 0);
    world.Place(far, OrientedPartsScene.Loaded($"{submachine}-{side}"));
    Placed(world, $"ppex:{engine}-{side}");

    Block standing = world.GetBlock(far);
    IEnumerable<BlockFacing> open = standing is IMechanicalPowerBlock drive
      ? BlockFacing.ALLFACES.Where(f =>
        drive.HasMechPowerConnectorAt(world.World, far, f, null!)
      )
      : BlockFacing.ALLFACES.Where(
        ((INetworkConnector)standing).HasConnectorAt
      );
    Assert.Equal(
      faces.Select(f => Face(side, f).Code).Order(),
      open.Select(f => f.Code).Order()
    );
  }

  public static TheoryData<string, string, int> Boilers() {
    var rows = new TheoryData<string, string, int>();
    foreach (string side in Sides) {
      rows.Add("ppex:boilercornish", side, 4);
      rows.Add("ppex:boilerlancashire", side, 6);
    }
    return rows;
  }

  // Fails when BlockBoiler.OnBlockPlaced lays its fillers a half turn off.
  [Theory]
  [MemberData(nameof(Boilers))]
  public void A_boiler_completes_round_its_own_fillers(
    string code,
    string side,
    int exhaust
  ) {
    TestWorld world = WorldWithFillers();
    BlockEntityBoiler be = code.EndsWith("cornish")
      ? new BlockEntityBoilerCornish()
      : new BlockEntityBoilerLancashire();
    var block = (BlockBoiler)Placed(world, $"{code}-{side}", be);

    Assert.True(Built(world, be, block.StructureAngle).StructureComplete);
    Assert.Equal(Cell(side, -1, 0), block.FuelWorldPos(At));
    Assert.Equal(Cell(side, exhaust, 1), block.ExhaustOutletWorldPos(At));
    Assert.StartsWith(
      "pipe-outlet",
      world.GetBlock(Cell(side, exhaust, 1)).Code.Path
    );
  }

  // Fails when the control of a standing converter takes a plumb and square's click, or one without its vessel lets it by.
  [Fact]
  public void A_converters_control_leaves_a_plumb_and_square_to_the_item() {
    var (world, be, builder) = ConverterSite("north");
    TestPlayer player = world.Player();
    player.Hold(
      new ItemStack(new Vintagestory.GameContent.ItemPlumbAndSquare())
    );
    var aim = new BlockSelection { Position = be.Pos.Copy() };
    Block control = world.GetBlock(be.Pos);

    Assert.True(control.OnBlockInteractStart(world.World, player.Player, aim));
    Assert.True(be.TrySpawnConverter(builder, out string error), error);
    Assert.False(control.OnBlockInteractStart(world.World, player.Player, aim));
  }

  // Fails when the vessel states no turn of its side.
  [Theory]
  [InlineData("north", 180)]
  [InlineData("east", 90)]
  [InlineData("south", 0)]
  [InlineData("west", 270)]
  public void A_converter_completes_round_its_vessel(
    string side,
    int layoutAngle
  ) {
    var (world, be, builder) = ConverterSite(side);

    Assert.True(be.TrySpawnConverter(builder, out string error), error);

    BlockPos vesselAt = Cell(side, 2, 0);
    var vessel = (IFillerHost)world.GetBlock(vesselAt);
    Assert.True(
      Fillers(world)
        .Keys.ToHashSet()
        .SetEquals(
          StructureFillers
            .FootprintCells(vessel, vesselAt, vessel.StructureAngle)
            .Select(c => c.Pos)
        ),
      "the turn the vessel states is not the one its fillers stand at"
    );
    Assert.Equal(25, Fillers(world).Count);
    StructureRig rig = StructureRig.Around(world, be, layoutAngle).Raise();
    Assert.True(rig.AwaitCompletion(), rig.MissingReport);
  }

  // Fails when the vessel's own cell or one of its filler cells is taken without asking the claims.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_vessel_is_refused_on_claimed_land(bool ownCell) {
    var (world, be, builder) = ConverterSite("north");
    BlockPos vesselAt = Cell("north", 2, 0);
    var vessel = (IFillerHost)
      OrientedPartsScene.Loaded("smex:converterbessemer-north");
    BlockPos claimed = ownCell
      ? vesselAt
      : StructureFillers
        .FootprintCells(vessel, vesselAt, vessel.StructureAngle)[^1]
        .Pos;
    world
      .World.Claims.TestAccess(
        builder,
        Arg.Is<BlockPos>(p => claimed.Equals(p)),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

    Assert.False(be.TrySpawnConverter(builder, out _));

    Assert.Equal(0, world.GetBlock(vesselAt).Id);
    Assert.Empty(Fillers(world));
    world
      .World.Claims.Received(1)
      .TryAccess(
        builder,
        Arg.Is<BlockPos>(p => claimed.Equals(p)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  // Fails when either machine turns its layout by a fixed angle.
  [Theory]
  [InlineData("smex:cowperstove-intake-tier1-north", 180)]
  [InlineData("smex:cowperstove-intake-tier1-east", 90)]
  [InlineData("smex:cowperstove-intake-tier1-south", 0)]
  [InlineData("smex:cowperstove-intake-tier1-west", 270)]
  [InlineData("smex:smokestack-intake-tier1-n", 0)]
  [InlineData("smex:smokestack-intake-tier1-e", 270)]
  [InlineData("smex:smokestack-intake-tier1-s", 180)]
  [InlineData("smex:smokestack-intake-tier1-w", 90)]
  public void A_stove_and_a_stack_complete_at_every_side(
    string code,
    int layoutAngle
  ) {
    var world = new TestWorld();
    BlockEntityMultiblockStructure be = code.Contains("cowper")
      ? new BlockEntityCowperStove()
      : new BlockEntitySmokeStack();
    world.Place(At, OrientedPartsScene.Loaded(code), be);

    Assert.True(Built(world, be, layoutAngle).StructureComplete);
  }

  /// <summary>Raises the rest of the structure round <paramref name="be"/>, whose layout is turned to
  /// <paramref name="layoutAngle"/>. Throws with the cells it cannot satisfy.</summary>
  private static BlockEntityMultiblockStructure Built(
    TestWorld world,
    BlockEntityMultiblockStructure be,
    int layoutAngle
  ) {
    be.CreateBehaviors(be.Block, LoadedLine.World.World);
    world.Attach(be);
    if (be is BlockEntityBoiler)
      SaveFixtures.CompleteConstruction(be, world);
    StructureRig.Around(world, be, layoutAngle).Complete();
    return be;
  }
}
