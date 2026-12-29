using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where each fastener bench's shaft port is: the cell and face its drawing puts the coupling on, per
/// orientation, and whether a shaft at that lip joins the bench's run.</summary>
public class BenchPortTests {
  private static readonly BlockPos Origin = new(10, 1, 10);

  private static BlockFastenerBench Bench(string type, string orientation) {
    JObject def = MpRunSeed.BenchDef(type);
    var block = (BlockFastenerBench)
      TestBlocks.Configure(
        new BlockFastenerBench(),
        $"iiex:forming-{type}-{orientation}",
        1,
        ("type", type),
        ("orientation", orientation)
      );
    block.Attributes = new JsonObject(def["attributes"]!);
    return block;
  }

  private static void Turned(BlockFastenerBench block, string orientation) =>
    typeof(BlockNetworkNode)
      .GetProperty(nameof(BlockNetworkNode.Orientation))!
      .SetValue(block, orientation);

  private static FillerCell HostedCell(BlockFastenerBench block) =>
    StructureFillers
      .FootprintCells(block, Origin, ((IFillerHost)block).StructureAngle)
      .Single(c => c.Behaviors is { Length: > 0 });

  // Fails when the nail cutter's or the riveter's port is hosted anywhere but the drawn shaft's cell, or on a face
  // but the one the drawn lip points to, at either orientation.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s", 0, 1, -1, "west", false)]
  [InlineData(BlockFastenerBench.NailCutter, "e", -1, 1, 0, "south", false)]
  [InlineData("riveter", "w", 0, 1, 0, "north", true)]
  [InlineData("riveter", "s", 0, 1, 0, "west", true)]
  public void The_hosted_port_is_on_the_drawn_cell_and_face(
    string type,
    string orientation,
    int x,
    int y,
    int z,
    string face,
    bool throughShaft
  ) {
    BlockFastenerBench block = Bench(type, orientation);

    FillerCell cell = HostedCell(block);

    Assert.Equal(Origin.AddCopy(x, y, z), cell.Pos);
    Assert.Equal(cell.Pos, block.PortCell(Origin));
    FillerBehavior port = Assert.Single(cell.Behaviors!);
    Assert.Equal(face, port.ConnectorFace!.Code);
    Assert.Equal(
      throughShaft,
      port.Properties?["passThrough"].AsBool(false) ?? false
    );
  }

  // Fails when the bolt cutter's port leaves its principal for a footprint cell.
  [Theory]
  [InlineData("s")]
  [InlineData("e")]
  [InlineData("n")]
  [InlineData("w")]
  public void The_bolt_cutter_port_stays_on_its_principal(string orientation) {
    BlockFastenerBench block = Bench(
      BlockFastenerBench.BoltCutter,
      orientation
    );

    Assert.Equal(Origin, block.PortCell(Origin));
    Assert.DoesNotContain(
      StructureFillers.FootprintCells(
        block,
        Origin,
        ((IFillerHost)block).StructureAngle
      ),
      c => c.Behaviors is { Length: > 0 }
    );
  }

  // Fails when a principal whose port is hosted still couples a shaft on any face, which would make a second port
  // at the old cell.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s")]
  [InlineData(BlockFastenerBench.NailCutter, "e")]
  [InlineData("riveter", "w")]
  [InlineData("riveter", "s")]
  public void The_principal_of_a_hosted_port_couples_no_face(
    string type,
    string orientation
  ) {
    BlockFastenerBench block = Bench(type, orientation);
    Turned(block, orientation);

    Assert.All(
      BlockFacing.ALLFACES,
      f => Assert.False(block.HasConnectorAt(f))
    );
    Assert.Empty(block.GetConnectorFaces()!);
  }

  private sealed class PortMember : BEBehaviorNetworkMember {
    public PortMember(BlockEntity be, BlockPos principal, FillerBehavior spec)
      : base(be) {
      NetworkType = "mpshaft";
      ConfigureFromFiller(principal, spec.ConnectorFace, spec.Properties);
    }
  }

  private sealed class LineMember : BEBehaviorNetworkMember {
    public LineMember(BlockEntity be, string connectors)
      : base(be) {
      NetworkType = "mpshaft";
      DeclareConnectors(connectors);
    }
  }

  private sealed class Cell : BlockEntity;

  private static int _ids = 9800;

  private static void Put(
    TestWorld world,
    BlockPos pos,
    BlockEntity be,
    BEBehaviorNetworkMember member
  ) {
    be.Behaviors.Add(member);
    int id = _ids++;
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), $"test:benchport{id}", id),
      be
    );
    world.Initialize(be);
  }

  private static void Shaft(TestWorld world, BlockPos pos, string connectors) {
    var cell = new Cell();
    Put(world, pos, cell, new LineMember(cell, connectors));
  }

  // Fails when the principal still couples the faces it coupled before the port moved (a shaft at the old cell joins
  // the bench), or the hosted cell's port does not meet a shaft at the lip the drawing shows.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s", "south")]
  [InlineData(BlockFastenerBench.NailCutter, "e", "east")]
  [InlineData("riveter", "w", "north")]
  [InlineData("riveter", "s", "west")]
  public void A_shaft_at_the_drawn_lip_joins_and_one_at_the_old_cell_does_not(
    string type,
    string orientation,
    string oldFace
  ) {
    using var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    BlockFastenerBench block = Bench(type, orientation);
    Turned(block, orientation);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(Origin, block, bench);
    world.Initialize(bench);
    bench.Feeding = true;
    FillerCell cell = HostedCell(block);
    FillerBehavior spec = cell.Behaviors![0];
    var host = new BlockEntityStructureFiller { Principal = Origin };
    Put(world, cell.Pos, host, new PortMember(host, Origin, spec));

    BlockFacing lipFace = spec.ConnectorFace!;
    BlockPos lip = cell.Pos.AddCopy(lipFace);
    BlockPos old = Origin.AddCopy(BlockFacing.FromCode(oldFace)!);
    Shaft(world, lip, lipFace.Axis == EnumAxis.X ? "we" : "ns");
    Shaft(
      world,
      old,
      BlockFacing.FromCode(oldFace)!.Axis == EnumAxis.X ? "we" : "ns"
    );

    Assert.Same(world.NetworkAt(cell.Pos), world.NetworkAt(lip));
    Assert.NotSame(world.NetworkAt(cell.Pos), world.NetworkAt(old));
    Assert.Null(world.NetworkAt(Origin));
  }

  private static NodeKey RunAnchor(BlockEntity be, byte slot) {
    var runs = (System.Collections.IDictionary)
      typeof(BEBehaviorTurningParts)
        .GetField(
          "_runs",
          System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic
        )!
        .GetValue(be.GetBehavior<BEBehaviorTurningParts>())!;
    var run = ((NodeKey Anchor, float Ratio))runs[slot]!;
    return run.Anchor;
  }

  // Fails when a bench whose port is hosted still joins the run as a node of its own: the principal's one-node run
  // then names the cell's turning parts after itself and the shaft's run never reaches them.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s")]
  [InlineData(BlockFastenerBench.NailCutter, "e")]
  [InlineData("riveter", "w")]
  [InlineData("riveter", "s")]
  public void A_hosted_port_bench_turns_with_the_run_its_shaft_names(
    string type,
    string orientation
  ) {
    using var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    BlockFastenerBench block = Bench(type, orientation);
    Turned(block, orientation);
    var bench = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(Origin, block, bench);
    world.Initialize(bench);
    FillerCell cell = HostedCell(block);
    FillerBehavior spec = cell.Behaviors![0];
    var host = new BlockEntityStructureFiller { Principal = Origin };
    Put(world, cell.Pos, host, new PortMember(host, Origin, spec));
    BlockFacing lipFace = spec.ConnectorFace!;
    var shaft = new Cell();
    var turning = new BEBehaviorTurningParts(shaft);
    turning.UseParts([]);
    shaft.Behaviors.Add(turning);
    Put(
      world,
      cell.Pos.AddCopy(lipFace),
      shaft,
      new LineMember(shaft, lipFace.Axis == EnumAxis.X ? "we" : "ns")
    );

    world.Tick(1);

    Assert.Null(world.NetworkAt(Origin));
    Assert.NotNull(world.NetworkAt(cell.Pos));
    Assert.Equal(RunAnchor(shaft, 0), RunAnchor(bench, 0));
  }

  private static IEnumerable<(string, Block, JObject, int)> Footprints() {
    foreach (
      (string type, string[] orientations) in new[]
      {
        (BlockFastenerBench.NailCutter, new[] { "n", "e", "s", "w" }),
        (BlockFastenerBench.BoltCutter, new[] { "n", "e", "s", "w" }),
        (BlockFastenerBench.Riveter, new[] { "n", "e", "s", "w" }),
      }
    )
      foreach (string o in orientations) {
        BlockFastenerBench b = Bench(type, o);
        yield return (
          $"{type}-{o}",
          b,
          MpRunSeed.BenchDef(type),
          ((IFillerHost)b).StructureAngle
        );
      }
    foreach (string o in new[] { "n", "e", "s", "w" }) {
      var shear = (BlockShear)
        TestBlocks.Configure(
          new BlockShear(),
          $"iiex:forming-shear-{o}",
          1,
          ("type", "shear"),
          ("orientation", o)
        );
      yield return (
        $"shear-{o}",
        shear,
        DefinitionLayouts.Resolved(BlockShear.Definitions("iiex").First()),
        shear.StructureAngle
      );
      var mill = (BlockRollingMill)
        TestBlocks.Configure(
          new BlockRollingMill(),
          $"iiex:forming-rollingmill-{o}",
          1,
          ("type", "rollingmill"),
          ("orientation", o)
        );
      yield return (
        $"rollingmill-{o}",
        mill,
        DefinitionLayouts.Resolved(
          BlockRollingMill.Definitions("iiex").Single()
        ),
        mill.StructureAngle
      );
    }
  }

  // Fails when a block's footprint preview leaves out one of the cells its placement fills, at any orientation.
  [Fact]
  public void Each_block_previews_every_cell_its_placement_fills() {
    var world = new TestWorld();
    int checkedCount = 0;
    foreach ((string name, Block block, JObject def, int angle) in Footprints()) {
      block.Attributes = new JsonObject(def["attributes"]!);
      block.BlockBehaviors = [new BlockBehaviorMegablock(block)];
      block.CollectibleBehaviors = [.. block.BlockBehaviors];
      var offsets = def["attributes"]!["fillerOffsets"]!;
      HashSet<BlockPos> expected =
      [
        .. offsets.Select(f =>
        {
          Vec3i r = ExpandedLib.Helpers.ExOrientation.RotateOffset(
            (int)f["x"]!,
            (int)f["y"]!,
            (int)f["z"]!,
            angle
          );
          return Origin.AddCopy(r.X, r.Y, r.Z);
        }),
      ];

      List<FillerCell> reported = MegablockFootprint
        .Of(block)!
        .ReservedCellsAt(world.World, Origin);

      Assert.True(expected.Count > 0, name);
      Assert.Equal(
        expected.OrderBy(p => (p.X, p.Y, p.Z)),
        reported.Select(c => c.Pos).OrderBy(p => (p.X, p.Y, p.Z))
      );
      checkedCount++;
    }
    Assert.Equal(20, checkedCount);
  }
}
