using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Later;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The forming and machining machines placed looking each of the four ways: the facing they take, the
/// drawing and footprint turned together, the ports and shaft ends on the faces their pages name, and the saved
/// two-orientation blocks mapped onto the facing their drawing shows.</summary>
public class FormingFacingTests {
  private static BlockFacing Side(string side) => BlockFacing.FromCode(side)!;

  /// <summary>One machine: its definitions, the variant held, and the face its worked side lies on when its
  /// footprint is not turned (null where the machine takes the look as its orientation and has no one worked
  /// side).</summary>
  private sealed record Machine(
    ExBlockDef[] Defs,
    System.Func<FacingWorld, Block> Held,
    BlockFacing? Front
  );

  private static Block Bench(FacingWorld w, string type, string token) =>
    w
      .Defined.OfType<BlockFastenerBench>()
      .First(b =>
        b.Variant["type"] == type && b.Variant["orientation"] == token
      );

  private static Block OfSide(FacingWorld w, System.Type type) =>
    w.Defined.First(b => type.IsInstanceOfType(b) && b.Variant["side"] == "n");

  private static Machine Of(string name) =>
    name switch {
      "nailcutter" => new(
        [.. BlockFastenerBench.Definitions("iiex")],
        w => Bench(w, BlockFastenerBench.NailCutter, "s"),
        BlockFacing.SOUTH
      ),
      "riveter" => new(
        [.. BlockFastenerBench.Definitions("iiex")],
        w => Bench(w, BlockFastenerBench.Riveter, "w"),
        BlockFacing.WEST
      ),
      "boltcutter" => new(
        [.. BlockFastenerBench.Definitions("iiex")],
        w => Bench(w, BlockFastenerBench.BoltCutter, "s"),
        BlockFacing.NORTH
      ),
      "shear" => new(
        [.. BlockShear.Definitions("iiex")],
        w => w.Held<BlockShear>("orientation", "n"),
        BlockFacing.NORTH
      ),
      "rollingmill" => new(
        [.. BlockRollingMill.Definitions("iiex")],
        w => w.Held<BlockRollingMill>("orientation", "n"),
        BlockFacing.NORTH
      ),
      "lathe" => new(
        [.. BlockLathe.Definitions("iiex")],
        w => OfSide(w, typeof(BlockLathe)),
        BlockFacing.NORTH
      ),
      "drillingpress" => new(
        [.. BlockDrillingPress.Definitions("iiex")],
        w => OfSide(w, typeof(BlockDrillingPress)),
        BlockFacing.SOUTH
      ),
      "planer" => new(
        [.. BlockPlaner.Definitions("iiex")],
        w => OfSide(w, typeof(BlockPlaner)),
        BlockFacing.SOUTH
      ),
      "horizontalboring" => new(
        [.. BlockHorizontalBoringMachine.Definitions("iiex")],
        w => OfSide(w, typeof(BlockHorizontalBoringMachine)),
        BlockFacing.SOUTH
      ),
      "bendingmachine" => new(
        [.. BlockBendingMachine.Definitions("iiex")],
        w => OfSide(w, typeof(BlockBendingMachine)),
        BlockFacing.SOUTH
      ),
      "shaper" => new(
        [
          IiexFileDefs.Block("forming/shaper"),
          IiexFileDefs.Block("forming/shapermirror"),
        ],
        w => OfSide(w, typeof(BlockShaper)),
        BlockFacing.WEST
      ),
      "bellyhelve" => new(
        [.. BlockBellyHelve.Definitions("iiex")],
        w => w.Held<BlockBellyHelve>("orientation", "n"),
        null
      ),
      _ => new(
        [.. BlockSteamHammer.Definitions("iiex")],
        w => w.Held<BlockSteamHammer>("orientation", "n"),
        BlockFacing.NORTH
      ),
    };

  public static TheoryData<string, string> EveryMachineFromEverySide() {
    var data = new TheoryData<string, string>();
    foreach (
      string machine in new[]
      {
        "nailcutter",
        "riveter",
        "boltcutter",
        "shear",
        "rollingmill",
        "lathe",
        "drillingpress",
        "planer",
        "horizontalboring",
        "bendingmachine",
        "shaper",
        "bellyhelve",
        "steamhammer",
      }
    )
      foreach (string stand in new[] { "north", "east", "south", "west" })
        data.Add(machine, stand);
    return data;
  }

  private static (
    FacingWorld World,
    Machine Machine,
    Block Held,
    Block Placed
  ) Placed(string name, string stand) {
    Machine machine = Of(name);
    var w = new FacingWorld(machine.Defs);
    Block held = machine.Held(w);
    return (w, machine, held, w.Place(held, Side(stand)));
  }

  private static int AngleOf(Block placed) =>
    ((IFillerHost)placed).StructureAngle;

  public static TheoryData<string, string> EveryBenchFromEverySide() {
    var data = new TheoryData<string, string>();
    foreach (string bench in new[] { "nailcutter", "riveter", "boltcutter" })
      foreach (string stand in new[] { "north", "east", "south", "west" })
        data.Add(bench, stand);
    return data;
  }

  // Fails when a broken or picked bench gives an orientation the bench recipe does not craft: the first one its
  // variant group lists, or the one it stood in.
  [Theory]
  [MemberData(nameof(EveryBenchFromEverySide))]
  public void A_bench_broken_or_picked_gives_the_item_its_recipe_crafts(
    string name,
    string stand
  ) {
    (FacingWorld w, _, _, Block placed) = Placed(name, stand);
    string crafted = FormingRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => (JArray)d.ToJson())
      .Select(r => (string)r["output"]!["code"]!)
      .Distinct()
      .Single(code => code.StartsWith($"iiex:forming-{name}-"));

    Assert.Equal(
      crafted,
      placed
        .GetDrops(w.World.World, FacingWorld.Pos, null!)
        .Single()
        .Collectible.Code.ToString()
    );
    Assert.Equal(
      crafted,
      placed
        .OnPickBlock(w.World.World, FacingWorld.Pos)
        .Collectible.Code.ToString()
    );
  }

  // Fails when a machine placed looking one way takes another facing: a bench's sided placement off, a quarter turn
  // out of StructureAngle, or a Variant call that drops the worked face.
  [Theory]
  [MemberData(nameof(EveryMachineFromEverySide))]
  public void A_machine_placed_from_a_side_has_its_worked_side_toward_the_player(
    string name,
    string stand
  ) {
    BlockFacing from = Side(stand);
    var (w, machine, held, placed) = Placed(name, stand);

    if (machine.Front is { } front)
      Assert.Equal(from, ExOrientation.RotateFacing(front, AngleOf(placed)));
    else
      Assert.Equal(from.Opposite.Code[..1], placed.Variant["orientation"]);
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when a machine's drawing is turned by another angle than its footprint (a shape rotateY out of step with
  // StructureAngle): the worked side then draws toward the player only on two sides.
  [Theory]
  [MemberData(nameof(EveryMachineFromEverySide))]
  public void A_machine_draws_turned_as_its_footprint_is(
    string name,
    string stand
  ) {
    BlockFacing from = Side(stand);
    var (_, machine, _, placed) = Placed(name, stand);

    Assert.Equal(
      ExOrientation.RotateFacing(BlockFacing.NORTH, AngleOf(placed)),
      FacingWorld.MeshFacing(BlockFacing.NORTH, placed)
    );
    if (machine.Front is { } front)
      Assert.Equal(from, FacingWorld.MeshFacing(front, placed));
  }

  // Fails when a bench's WorkedFaceDirection reads another face than the one its drawing works from (a Fronts entry
  // swapped), or its shaft port cell is not carried round with it.
  [Theory]
  [InlineData("nailcutter", "north")]
  [InlineData("nailcutter", "east")]
  [InlineData("nailcutter", "south")]
  [InlineData("nailcutter", "west")]
  [InlineData("riveter", "north")]
  [InlineData("riveter", "east")]
  [InlineData("riveter", "south")]
  [InlineData("riveter", "west")]
  [InlineData("boltcutter", "north")]
  [InlineData("boltcutter", "east")]
  [InlineData("boltcutter", "south")]
  [InlineData("boltcutter", "west")]
  public void A_bench_works_toward_the_player_and_its_port_lies_behind_or_above(
    string name,
    string stand
  ) {
    BlockFacing from = Side(stand);
    var (_, _, _, block) = Placed(name, stand);
    var placed = (BlockFastenerBench)block;
    BlockPos pos = FacingWorld.Pos;

    Vec3i face = placed.WorkedFaceDirection();
    Assert.Equal((from.Normali.X, from.Normali.Z), (face.X, face.Z));

    BlockPos expectedPort = name switch {
      "nailcutter" => pos.AddCopy(from.Opposite).UpCopy(),
      "riveter" => pos.UpCopy(),
      _ => pos,
    };
    Assert.Equal(expectedPort, placed.PortCell(pos));
    Assert.Equal(name == "boltcutter", placed.GetConnectorFaces()?.Length > 0);
    if (name == "boltcutter")
      Assert.Equal([from.Opposite], placed.GetConnectorFaces());
  }

  // Fails when the shear's shaft ends leave the axis of the face the stock is fed from (the axis taken from the
  // wrong end of the token), or the mill's axle runs along its deck's axis and not across it.
  [Theory]
  [InlineData("shear", "north")]
  [InlineData("shear", "east")]
  [InlineData("shear", "south")]
  [InlineData("shear", "west")]
  [InlineData("rollingmill", "north")]
  [InlineData("rollingmill", "east")]
  [InlineData("rollingmill", "south")]
  [InlineData("rollingmill", "west")]
  public void A_shaft_machine_takes_its_shaft_ends_on_the_axis_its_page_names(
    string name,
    string stand
  ) {
    BlockFacing from = Side(stand);
    var (_, _, _, placed) = Placed(name, stand);
    BlockFacing[] expected =
      name == "shear" ? [from, from.Opposite] : [from.GetCW(), from.GetCCW()];

    var node = (BlockNetworkNode)placed;
    Assert.Equal(
      expected.OrderBy(f => f.Index),
      node.GetConnectorFaces()!.OrderBy(f => f.Index)
    );
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      Assert.Equal(expected.Contains(face), node.HasConnectorAt(face));
  }

  // Fails when the ports a footprint hosts do not turn with it: a port cell's offset and face, brought back by the
  // turn of the placement, differ from the machine placed toward the north.
  [Theory]
  [MemberData(nameof(EveryMachineFromEverySide))]
  public void A_machine_carries_its_ports_round_with_its_front(
    string name,
    string stand
  ) {
    var (_, _, held, placed) = Placed(name, stand);
    var (_, _, _, reference) = Placed(name, "north");

    HashSet<(int, int, int, string?)> Ports(Block block, Block of) {
      int back = (360 - AngleOf(block) + AngleOf(of)) % 360;
      return
      [
        .. StructureFillers
          .FootprintCells((IFillerHost)block, FacingWorld.Pos, AngleOf(block))
          .Where(c => c.PortFace != null)
          .Select(c =>
          {
            Vec3i off = ExOrientation.RotateOffset(
              new Vec3i(
                c.Pos.X - FacingWorld.Pos.X,
                c.Pos.Y - FacingWorld.Pos.Y,
                c.Pos.Z - FacingWorld.Pos.Z
              ),
              back
            );
            return (
              off.X,
              off.Y,
              off.Z,
              ExOrientation.RotateSideWord(c.PortFace!, back)
            );
          }),
      ];
    }

    Assert.Equal(Ports(reference, reference), Ports(placed, reference));
  }

  public static TheoryData<string, string, int> SavedCodes() {
    var data = new TheoryData<string, string, int>();
    foreach ((string saved, string facing) in MachineFacingMigration.Mapped)
      data.Add(saved, facing, saved.EndsWith("-ns") ? 0 : 90);
    return data;
  }

  // Fails when a saved code is mapped onto a facing whose drawing differs from the one it was saved with (a Mapped
  // entry swapped): the machine then loads turned a quarter turn from where it stood.
  [Theory]
  [MemberData(nameof(SavedCodes))]
  public void A_saved_orientation_maps_to_the_facing_its_drawing_showed(
    string saved,
    string facing,
    int savedRotateY
  ) {
    var map = new MachineFacingMigration()
      .GetRemaps(Substitute.For<ICoreServerAPI>())
      .ToDictionary(r => r.oldCode.Path, r => r.newCode.Path);
    int drawnBefore = saved.StartsWith("forming-rollingmill-")
      ? (saved.EndsWith("-we") ? 0 : 90)
      : savedRotateY;

    Assert.Equal(facing, map[saved]);
    string type = facing["forming-".Length..facing.LastIndexOf('-')];
    var w = new FacingWorld(
      type is "nailcutter" or "riveter"
        ? [.. BlockFastenerBench.Definitions("iiex")]
      : type == "shear" ? [.. BlockShear.Definitions("iiex")]
      : [.. BlockRollingMill.Definitions("iiex")]
    );
    Block block = w.Defined.First(b => b.Code.Path == facing);
    Assert.Equal(drawnBefore, ((int)block.Shape.rotateY % 360 + 360) % 360);
  }

  // Fails when the block entity migration drops the saved state (a die fitted in the nail cutter): the machine then
  // loads empty.
  [Theory]
  [InlineData("forming-nailcutter-ns", "forming-nailcutter-s", "s")]
  [InlineData("forming-nailcutter-we", "forming-nailcutter-e", "e")]
  public void A_saved_nail_cutter_keeps_its_die_and_takes_its_new_facing(
    string saved,
    string facing,
    string token
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block oldBlock = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.NailCutter),
      },
      "iiex:" + saved,
      1,
      ("type", BlockFastenerBench.NailCutter),
      ("orientation", saved.EndsWith("-ns") ? "s" : "e")
    );
    Block newBlock = TestBlocks.Configure(
      new BlockFastenerBench {
        Attributes = ShippedAttributes.Bench(BlockFastenerBench.NailCutter),
      },
      "iiex:" + facing,
      2,
      ("type", BlockFastenerBench.NailCutter),
      ("orientation", token)
    );
    var before = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(new BlockPos(0, 1, 0), oldBlock, before);
    world.Initialize(before);
    Item die = world.RegisterItem("iiex:die-nailmachine-facing");
    BenchJobs.Add(
      BenchJobs.Of(world),
      die.Code.ToString(),
      BenchDieItemDefinitions.NailMachine,
      "iiex:nailplate",
      "game:metalnailsandstrips-iron"
    );
    Assert.True(before.TryFitDie(new ItemStack(die), out _));
    var state = new TreeAttribute();
    before.ToTreeAttributes(state);
    state.SetString("orientation", saved.EndsWith("-ns") ? "ns" : "we");

    var after = BenchJobs.Bind(world, new BlockEntityFastenerBench());
    world.Place(new BlockPos(4, 1, 0), newBlock, after);
    world.Initialize(after);
    new MachineFacingMigration().MigrateBlockEntity(
      new AssetLocation("iiex", saved),
      new AssetLocation("iiex", facing),
      state,
      after,
      world.World
    );

    Assert.True(after.HasDie);
  }
}
