using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The build outline draws a missing megablock part as its whole footprint, the principal cell flagged.</summary>
public class PartProjectionTests {
  private const string Footprint =
    """[{ "x": 0, "y": 1, "z": 0 }, { "x": 1, "y": 0, "z": 0 }]""";

  private static ExBlockDef Def() =>
    ExBlockDef
      .Create("exlib", "testmega")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "exlib:testmega*")
          .Legend('#', "exlib:testpart*")
          .Layer(0, "C #")
      );

  // The part at (1,0,0), and a stone wanted in its footprint's east cell.
  private static ExBlockDef BesideDef() =>
    ExBlockDef
      .Create("exlib", "testmega")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "exlib:testmega*")
          .Legend('#', "exlib:testpart*")
          .Legend('s', "exlib:teststone")
          .Layer(0, "C # s")
      );

  private sealed class ColouredPart : BlockFilledMegastructure {
    public int Angle;

    public override int StructureAngle => Angle;

    public override int GetColor(ICoreClientAPI capi, BlockPos pos) => 0x336699;
  }

  private static BlockFilledMegastructure Part(
    int angle = 0,
    string footprint = Footprint
  ) =>
    TestBlocks.Configure(
      new ColouredPart {
        Angle = angle,
        Shape = new CompositeShape {
          Base = new AssetLocation("exlib:testpart"),
          rotateY = angle,
        },
        Attributes = new JsonObject(
          JToken.Parse($$"""{"fillerOffsets":{{footprint}}}""")
        ),
      },
      "exlib:testpart-north",
      2
    );

  private sealed class ColouredStone : Block {
    public override int GetColor(ICoreClientAPI capi, BlockPos pos) => 0x808080;
  }

  private const string Chimney = """[{ "x": 0, "y": 1, "z": 0 }]""";

  private static readonly Vec3i[] RoundChimney =
  [
    new(0, 1, -1),
    new(1, 1, -1),
    new(1, 1, 0),
    new(0, 1, 1),
    new(-1, 1, 0),
  ];

  // Brick half a cell thick at the four sides of the cell over the principal and past its north east corner, the
  // west side only as high as westTop, in voxels.
  private static Shape Brickwork(double westTop = 32) {
    static ShapeElement Brick(double[] from, double[] to) =>
      new() {
        From = from,
        To = to,
        FacesResolved = [new ShapeElementFace()],
      };
    return new Shape {
      Elements =
      [
        Brick([0, 16, -8], [16, 32, 0]),
        Brick([16, 16, -8], [24, 32, 0]),
        Brick([16, 16, 0], [24, 32, 16]),
        Brick([0, 16, 16], [16, 32, 24]),
        Brick([-8, 16, 0], [0, westTop, 16]),
      ],
    };
  }

  private static void Draw(ICoreAPI api, Block part, Shape shape) =>
    ExMeshCache.KeepShape(api, ExMeshCache.ShapePathOf(part), shape);

  private static (TestMegablock Machine, BlockPos Part) Stand(
    BlockPos anchor,
    bool placePart,
    bool unfinished = false,
    int partAngle = 0,
    string footprint = Footprint,
    Shape? shape = null,
    ExBlockDef? def = null,
    bool wrongBeside = false
  ) {
    var world = new TestWorld();
    var machine = new TestMegablock();
    Block core = TestBlocks.Configure(new Block(), "exlib:testmega-n", 1);
    world.Place(anchor, core, machine);
    world.Attach(machine);
    machine.Block = core;
    BlockFilledMegastructure part = Part(partAngle, footprint);
    world.Register(part);
    if (shape != null)
      Draw(world.Api, part, shape);
    BlockPos at = anchor.AddCopy(1, 0, 0);
    StructureRig rig = StructureRig.Around(world, machine, def ?? Def());
    if (def != null)
      world.Register(
        TestBlocks.Configure(new ColouredStone(), "exlib:teststone", 3)
      );
    if (wrongBeside)
      rig.Occupy(
        at.EastCopy(),
        TestBlocks.Configure(new Block(), "exlib:testother", 4)
      );
    if (placePart) {
      var entity = new TestPlainBlockEntity { Block = part };
      if (unfinished) {
        var rcc = new ExRightClickConstructable(entity);
        ReflectionHelpers.SetField(
          rcc,
          "rcc",
          new ExRightClickConstruction {
            Stages = [new ExConstructionStage(), new ExConstructionStage()],
            CurrentCompletedStage = 0,
          }
        );
        entity.Behaviors.Add(rcc);
      }
      rig.Occupy(at, part, entity);
    }
    return (machine, at);
  }

  // Fails when a missing part is outlined by its principal cell alone.
  [Fact]
  public void A_missing_part_is_outlined_as_its_whole_footprint() {
    var (machine, at) = Stand(new BlockPos(12000, 10, 0), placePart: false);

    var outline = machine.IncompleteOutline();

    Assert.Equal(
      new[] { at, at.UpCopy(), at.EastCopy() }
        .Select(p => p.ToString())
        .Order(),
      outline.Select(c => c.At.ToString()).Order()
    );
    Assert.Equal(at, Assert.Single(outline, c => c.Principal).At);
    Assert.Equal(
      ProjectionColors.Of(0x336699),
      Assert.Single(outline.Select(c => c.Color).Distinct())
    );
  }

  // Fails when an unfinished standing part is drawn red like a wrong block, or only at its principal cell.
  [Fact]
  public void An_unfinished_part_is_outlined_whole_in_the_open_colour() {
    var (machine, at) = Stand(
      new BlockPos(12200, 10, 0),
      placePart: true,
      unfinished: true
    );

    var outline = machine.IncompleteOutline();

    Assert.Equal(3, outline.Count);
    Assert.All(outline, c => Assert.Equal(ProjectionColors.Open, c.Color));
    Assert.Equal(at, Assert.Single(outline, c => c.Principal).At);
  }

  // Mutations: a wrong cell takes the part's tint; an empty cell takes its own in place of the part's.
  [Theory]
  [InlineData(true, 12500)]
  [InlineData(false, 12550)]
  public void A_wrong_block_under_a_missing_part_stays_red(bool wrong, int x) {
    var (machine, at) = Stand(
      new BlockPos(x, 10, 0),
      placePart: false,
      def: BesideDef(),
      wrongBeside: wrong
    );

    var outline = machine.IncompleteOutline();

    Assert.Equal(
      wrong ? ProjectionColors.Refused : ProjectionColors.Of(0x336699),
      Assert.Single(outline, c => c.At.Equals(at.EastCopy())).Color
    );
  }

  // Fails when a standing unfinished part is turned by the layout's angle instead of its own.
  [Fact]
  public void An_unfinished_part_turns_by_its_own_angle() {
    var (machine, at) = Stand(
      new BlockPos(12300, 10, 0),
      placePart: true,
      unfinished: true,
      partAngle: 90
    );

    var outline = machine.IncompleteOutline();

    Assert.Equal(
      new[] { at, at.UpCopy(), at.AddCopy(0, 0, -1) }
        .Select(p => p.ToString())
        .Order(),
      outline.Select(c => c.At.ToString()).Order()
    );
  }

  // Mutation: PartOutline leaves the buried cells' neighbours out, or does not turn them by the angle.
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 90)]
  public void A_cell_the_brick_buries_is_outlined_round_it(
    bool standing,
    int angle
  ) {
    var (machine, at) = Stand(
      new BlockPos(12400 + angle, 10, 0),
      placePart: standing,
      unfinished: standing,
      partAngle: angle,
      footprint: Chimney,
      shape: Brickwork()
    );

    var outline = machine.IncompleteOutline();

    Assert.Equal(
      RoundChimney
        .Append(new Vec3i(0, 0, 0))
        .Append(new Vec3i(0, 1, 0))
        .Select(c => ExOrientation.RotateOffset(c, angle))
        .Select(c => at.AddCopy(c.X, c.Y, c.Z).ToString())
        .Order(),
      outline.Select(c => c.At.ToString()).Order()
    );
    Assert.Equal(at, Assert.Single(outline, c => c.Principal).At);
    Assert.Single(outline.Select(c => c.Color).Distinct());
  }

  // Mutations: a side face counts as covered when any brick stands in front of it; a cell with a footprint cell
  // beside it is taken too.
  [Theory]
  [InlineData(16, Chimney)]
  [InlineData(24, Chimney)]
  [InlineData(
    32,
    """[{ "x": 0, "y": 1, "z": 0 }, { "x": 1, "y": 1, "z": 0 }]"""
  )]
  public void A_part_with_a_side_in_sight_is_outlined_in_its_own_cells(
    double westTop,
    string footprint
  ) {
    var world = new TestWorld();
    BlockFilledMegastructure part = Part(0, footprint);
    Draw(world.Api, part, Brickwork(westTop));

    Assert.Empty(BuriedCells.Round(world.Api, part));
  }

  // Mutation: IncompleteBlockCount reports the cells round a buried one with the missing part.
  [Fact]
  public void The_cells_round_a_buried_one_are_shown_and_never_wanted() {
    BlockPos anchor = new(12600, 10, 0);
    var (missing, at) = Stand(
      anchor,
      placePart: false,
      footprint: Chimney,
      shape: Brickwork()
    );
    Assert.Equal(1, missing.IncompleteBlockCount());
    Assert.All(
      RoundChimney,
      c => Assert.False(missing.OwnsCell(at.AddCopy(c.X, c.Y, c.Z)))
    );

    var (whole, _) = Stand(
      anchor,
      placePart: true,
      footprint: Chimney,
      shape: Brickwork()
    );
    Assert.Equal(0, whole.IncompleteBlockCount());
    Assert.Empty(whole.IncompleteOutline());
  }

  // Fails when the footprint is not turned to the layout's angle.
  [Fact]
  public void The_footprint_cells_turn_with_the_angle() {
    BlockPos at = new(12100, 10, 0);

    var cells = StructureFillers
      .PartCells(Part(), at, 90)
      .Select(c => c.At.ToString())
      .Order();

    Assert.Equal(
      new[] { at, at.UpCopy(), at.AddCopy(0, 0, -1) }
        .Select(p => p.ToString())
        .Order(),
      cells
    );
  }

  /// <summary>An unfinished part standing alone at <paramref name="at"/>, turned 90 degrees, its filler cells
  /// linked to it, with the player making the projection gesture empty-handed.</summary>
  private static (
    IWorldAccessor World,
    BlockFilledMegastructure Part,
    ExRightClickConstruction Construction,
    IPlayer Player
  ) Alone(BlockPos at, string footprint = Footprint, Shape? shape = null) {
    var world = new TestWorld();
    BlockFilledMegastructure part = Part(90, footprint);
    world.Register(part);
    if (shape != null)
      Draw(world.ClientApi, part, shape);
    var entity = new TestPlainBlockEntity { Block = part };
    var construction = new ExRightClickConstruction {
      Stages = [new ExConstructionStage(), new ExConstructionStage()],
      CurrentCompletedStage = 0,
    };
    var rcc = new ExRightClickConstructable(entity);
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    entity.Behaviors.Add(rcc);
    world.Place(at, part, entity);
    Block filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      StructureFillers.FillerCode.ToString(),
      90
    );
    world.Register(filler);
    foreach (var (cell, principal) in StructureFillers.PartCells(part, at, 90))
      if (!principal)
        world.Place(
          cell,
          filler,
          new BlockEntityStructureFiller { Principal = at.Copy() }
        );

    TestPlayer player = world.Player();
    player.CtrlHeld = true;
    player.Entity.Controls.ShiftKey = true;
    // The client twin keeps no entities of its own; this view reads the server's and records the outlines.
    var client = Substitute.For<IWorldAccessor>();
    client.Side.Returns(EnumAppSide.Client);
    client.BlockAccessor.Returns(world.Accessor);
    client.Api.Returns(world.ClientApi);
    return (client, part, construction, player.Player);
  }

  private static bool Gesture(
    IWorldAccessor world,
    BlockFilledMegastructure part,
    IPlayer player,
    BlockPos at
  ) {
    var handling = EnumHandling.PassThrough;
    bool consumed = new BlockBehaviorMultiblockStructure(
      part
    ).OnBlockInteractStart(
      world,
      player,
      new BlockSelection { Position = at },
      ref handling
    );
    return consumed && handling == EnumHandling.PreventSubsequent;
  }

  private static List<(List<BlockPos> Positions, List<int> Colors)> Drawn(
    IWorldAccessor world
  ) =>
    world
      .ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
        && (int)c.GetArguments()[1]! == MultiblockStructure.HighlightSlotId
      )
      .Select(c =>
        ((List<BlockPos>)c.GetArguments()[2]!, (List<int>)c.GetArguments()[3]!)
      )
      .ToList();

  [Theory]
  [InlineData(false, 13000)]
  [InlineData(true, 13200)]
  public void A_gesture_on_an_unfinished_part_with_no_anchor_outlines_its_footprint(
    bool onFiller,
    int x
  ) {
    BlockPos at = new(x, 10, 0);
    var (world, part, _, player) = Alone(at);
    BlockPos clicked = onFiller ? at.UpCopy() : at;

    bool consumed = Gesture(world, part, player, clicked);

    Assert.True(consumed);
    var (positions, colors) = Assert.Single(Drawn(world));
    var expected = StructureFillers.PartCells(part, at, 90);
    Assert.Equal(
      expected.Select(c => c.At.ToString()).Order(),
      positions.Select(p => p.ToString()).Order()
    );
    for (int i = 0; i < positions.Count; i++)
      Assert.Equal(
        positions[i].Equals(at)
          ? ProjectionColors.Marked(ProjectionColors.Open)
          : ProjectionColors.Open,
        colors[i]
      );
  }

  // Mutation: the gesture on a lone part outlines its footprint alone.
  [Fact]
  public void The_gesture_on_a_lone_part_outlines_round_its_buried_cell() {
    BlockPos at = new(13300, 10, 0);
    var (world, part, _, player) = Alone(at, Chimney, Brickwork());

    Gesture(world, part, player, at);

    var (positions, colors) = Assert.Single(Drawn(world));
    Assert.Equal(2 + RoundChimney.Length, positions.Count);
    foreach (Vec3i cell in RoundChimney) {
      Vec3i turned = ExOrientation.RotateOffset(cell, 90);
      int i = positions.IndexOf(at.AddCopy(turned.X, turned.Y, turned.Z));
      Assert.Equal(ProjectionColors.Open, colors[i]);
    }
  }

  [Fact]
  public void The_second_gesture_clears_the_part_outline() {
    BlockPos at = new(13400, 10, 0);
    var (world, part, _, player) = Alone(at);

    Gesture(world, part, player, at);
    Gesture(world, part, player, at);
    Gesture(world, part, player, at);

    var drawn = Drawn(world);
    Assert.Equal(3, drawn.Count);
    Assert.Equal(3, drawn[0].Positions.Count);
    Assert.Empty(drawn[1].Positions);
    Assert.Equal(3, drawn[2].Positions.Count);
  }

  [Fact]
  public void A_finished_part_drops_its_outline() {
    BlockPos at = new(13500, 10, 0);
    var (world, part, construction, player) = Alone(at);
    Gesture(world, part, player, at);
    var behavior = (ExRightClickConstructable)
      world
        .BlockAccessor.GetBlockEntity(at)!
        .GetBehavior<ExRightClickConstructable>()!;
    construction.CurrentCompletedStage = 1;
    var tree = new TreeAttribute();
    construction.ToTreeAttributes(tree);

    behavior.FromTreeAttributes(tree, world);

    var drawn = Drawn(world);
    Assert.Equal(2, drawn.Count);
    Assert.Empty(drawn[1].Positions);
    Assert.Null(BlockBehaviorMultiblockStructure.ShownPart);
  }

  // Fails when a part with only an optional stage left keeps the outline it can no longer toggle off.
  [Fact]
  public void A_part_with_only_an_optional_stage_left_drops_its_outline() {
    BlockPos at = new(13600, 10, 0);
    var (world, part, construction, player) = Alone(at);
    construction.Stages =
    [
      new ExConstructionStage(),
      new ExConstructionStage(),
      new ExConstructionStage { Optional = true },
    ];
    Gesture(world, part, player, at);
    var behavior = (ExRightClickConstructable)
      world
        .BlockAccessor.GetBlockEntity(at)!
        .GetBehavior<ExRightClickConstructable>()!;
    construction.CurrentCompletedStage = 1;
    var tree = new TreeAttribute();
    construction.ToTreeAttributes(tree);

    behavior.FromTreeAttributes(tree, world);

    var drawn = Drawn(world);
    Assert.Equal(2, drawn.Count);
    Assert.Empty(drawn[1].Positions);
    Assert.False(Gesture(world, part, player, at));
  }
}
