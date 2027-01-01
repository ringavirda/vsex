using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Brick flues laid one by one: the form a hand lays, which no neighbour turns, and what <see cref="FlueRun"/> reads
/// off the run. Coordinates of a boiler house are the design's: the first boiler's principal at x 0, the
/// chimney's column at z -10.</summary>
[Collection(ItemViewsCollection.Name)]
public class FlueRunTests : IClassFixture<FlueRunTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() {
      Current = ItemViewsCollection.LoadIiex();
      Wire(Current);
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  /// <summary>A structure of one cell that answers with the openings it is given.</summary>
  private sealed class Answering : Block, IFlueAnswer {
    public List<FlueOpening> Openings { get; } = [];

    public FlueOpening? FlueOpeningAt(
      IBlockAccessor blocks,
      BlockPos principal,
      BlockPos cell,
      BlockFacing face
    ) => Openings.Find(o => o.Cell.Equals(cell) && o.Face == face);
  }

  private static int _site;
  private static int _answering = 9500;

  // Every test stands on ground of its own, four chunks from the next.
  private readonly BlockPos _origin = new(992 + 128 * _site++, 100, 992);
  private TestWorld _world = Loaded.Current;

  // The game's neighbour updates, which the accessor of a test world leaves out.
  private static void Wire(TestWorld world) =>
    world
      .Accessor.When(a => a.TriggerNeighbourBlockUpdate(Arg.Any<BlockPos>()))
      .Do(ci => world.NotifyNeighbours(ci.Arg<BlockPos>()));

  private BlockPos At(int x, int y, int z) => _origin.AddCopy(x, y, z);

  private Block Named(string code) =>
    _world.World.GetBlock(new AssetLocation(code))
    ?? throw new ArgumentException(code);

  private Block Brick(string code) =>
    code.StartsWith("game:")
      ? TestBlocks.Configure(new Block(), code, 9401)
      : Named(code);

  // By hand, and the flues it meets in the forms that join them.
  private void Lay(
    int x,
    int y,
    int z,
    string brick = "red",
    BlockFacing? looking = null
  ) {
    ByHand(x, y, z, brick, looking);
    FlueJoining.Join(_world, At(x, y, z));
  }

  // Lays the first form offered over the cell below; returns every form offered, in order.
  private string[] ByHand(
    int x,
    int y,
    int z,
    string brick = "red",
    BlockFacing? looking = null
  ) {
    Vec3i from = (looking ?? BlockFacing.NORTH).Normali;
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      At(x, y, z).ToVec3d().Add(0.5 - 4 * from.X, 0.5, 0.5 - 4 * from.Z)
    );
    player.Entity.Pos.Yaw = MathF.Atan2(from.X, from.Z);
    Block held = Named($"iiex:flue-straight-{brick}-ud");
    player.Hold(new ItemStack(held));
    player.HoldOffHand(
      new ItemStack(_world.World.GetItem(new AssetLocation("iiex:trowel-iron")))
    );
    var aim = new BlockSelection {
      Position = At(x, y, z),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    Block[] offered =
    [
      .. HandAssemblyCandidates
        .Of(_world.World, player.Player, held, aim)
        .Select(c => c.Block),
    ];
    Assert.Null(
      HandAssemblyServer.Fix(
        _world.World,
        player.Player,
        new AssemblyFix {
          X = aim.Position.X,
          Y = aim.Position.Y,
          Z = aim.Position.Z,
          Face = aim.Face.Index,
          HitX = 0.5,
          HitY = 1,
          HitZ = 0.5,
          Slot = player.ActiveNumber,
          PartCode = held.Code.ToString(),
          CandidateCode = offered[0].Code.ToString(),
        }
      )
    );
    _world.NotifyNeighbours(At(x, y, z));
    return [.. offered.Select(b => b.Variant["orientation"])];
  }

  private void Set(int x, int y, int z, Block block) {
    Put(x, y, z, block);
    FlueJoining.Join(_world, At(x, y, z));
  }

  // Nothing beside it is touched.
  private void Put(int x, int y, int z, Block block) {
    _world.Place(At(x, y, z), block);
    _world.NotifyNeighbours(At(x, y, z));
  }

  private void Break(int x, int y, int z) => Set(x, y, z, _world.Air);

  private string Form(int x, int y, int z) {
    Block block = _world.GetBlock(At(x, y, z));
    return $"{block.Variant["type"]} {block.Variant["orientation"]}";
  }

  private FlueOpening Opening(
    FlueOpeningKind kind,
    int x,
    int y,
    int z,
    BlockFacing face,
    bool lit = true,
    bool refractoryOnly = false
  ) => new(kind, At(x, y, z), face, lit, 288, refractoryOnly);

  private FlueOpening Stand(FlueOpening opening) {
    BlockPos cell = opening.Cell.SubCopy(_origin);
    Set(cell.X, cell.Y, cell.Z, Answer(opening));
    return opening;
  }

  private Answering Answer(params FlueOpening[] openings) {
    int id = _answering++;
    var block = (Answering)
      TestBlocks.Configure(new Answering(), $"test:answering{id}", id);
    block.Openings.AddRange(openings);
    _world.Register(block);
    return block;
  }

  // The intake before the column, its front south, and the column's openings to east and west at three levels.
  private FlueOpening[] StandChimney(bool lit = true) {
    FlueOpening[] openings =
    [
      Opening(FlueOpeningKind.Chimney, 0, 0, -9, BlockFacing.SOUTH, lit),
      .. Enumerable
        .Range(0, 4)
        .SelectMany(y =>
          new[] { BlockFacing.EAST, BlockFacing.WEST }.Select(f =>
            Opening(FlueOpeningKind.Chimney, 0, y, -10, f, lit)
          )
        ),
    ];
    Set(0, 0, -9, Answer(openings));
    return openings;
  }

  private FlueRun Through(int x, int y, int z) =>
    FlueRun.Through(_world.Accessor, At(x, y, z))!;

  private static (int Own, int Shared) Lengths(FlueRun run, FlueOpening opening) {
    FlueInlet inlet = run.Inlets.Single(i => i.Opening == opening);
    return (inlet.Own, inlet.Shared);
  }

  [Theory]
  [InlineData("north", "ns we ud")]
  [InlineData("south", "ns we ud")]
  [InlineData("east", "we ns ud")]
  [InlineData("west", "we ns ud")]
  // Fails when a flue on the ground is offered otherwise than a shaft: along the look, across it, then upright (mutant:
  // CandidateRank -1 for every upright straight).
  public void A_flue_on_the_ground_lies_the_way_the_player_looks(
    string looking,
    string order
  ) {
    string[] offered = ByHand(0, 0, 0, looking: BlockFacing.FromCode(looking));
    Assert.Equal(order, string.Join(' ', offered));
    Assert.Equal("straight " + offered[0], Form(0, 0, 0));
  }

  [Theory]
  [InlineData("n", "we ns ud")]
  [InlineData("ns", "we ns ud")]
  [InlineData("w", "we ns ud")]
  [InlineData("d", "ud")]
  // Fails when a flue beside the cell comes before the look, or the one aimed at does not (mutant: JoinedAt always null).
  public void The_first_form_joins_the_flue_aimed_at_and_no_other(
    string sides,
    string order
  ) {
    foreach (char side in sides) {
      Vec3i to = BlockFacing.FromFirstLetter(side).Normali;
      string along =
        side is 'd' ? "ud"
        : side is 'w' ? "we"
        : "ns";
      Put(to.X, to.Y, to.Z, Named("iiex:flue-straight-tier2-" + along));
    }
    Assert.Equal(
      order,
      string.Join(' ', ByHand(0, 0, 0, looking: BlockFacing.EAST))
    );
  }

  [Theory]
  [InlineData("straight-red-ns")]
  [InlineData("straight-red-we")]
  [InlineData("straight-red-ud")]
  [InlineData("junction-red-sw")]
  [InlineData("junction-red-nu")]
  [InlineData("junction-red-esw")]
  [InlineData("junction-red-wud")]
  // Fails when a flue that stands takes another form for a flue, an opening or a wall beside it, coming or going (mutant:
  // OnNeighbourBlockChange exchanges the flue for another of its Placements).
  public void A_neighbour_turns_nothing(string code) {
    Block flue = Named("iiex:flue-" + code);
    Put(0, 0, 0, flue);
    void Stays() => Assert.Equal(flue.Code, _world.GetBlock(At(0, 0, 0)).Code);

    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      Vec3i to = face.Normali;
      foreach (
        Block beside in new[]
        {
          Named("iiex:flue-straight-red-ns"),
          Named("iiex:flue-straight-red-we"),
          Named("iiex:flue-straight-red-ud"),
          Answer(
            Opening(FlueOpeningKind.Fire, to.X, to.Y, to.Z, face.Opposite)
          ),
          Brick("game:claybricks-red"),
        }
      ) {
        Put(to.X, to.Y, to.Z, beside);
        Stays();
        Put(to.X, to.Y, to.Z, _world.Air);
        Stays();
      }
      ByHand(to.X, to.Y, to.Z);
      Stays();
    }
  }

  [Fact]
  // Fails when a run is read on through a flue's closed side (mutant: Follow does not ask the next flue OpensTo).
  public void A_flue_against_a_closed_side_is_not_on_the_run() {
    Put(0, 0, 0, Named("iiex:flue-junction-red-esw"));
    Put(-1, 0, 0, Named("iiex:flue-straight-red-we"));
    Put(1, 0, 0, Named("iiex:flue-straight-red-we"));
    Put(0, 0, 1, Named("iiex:flue-straight-red-ns"));
    Put(0, 0, -1, Named("iiex:flue-straight-red-ns"));

    Assert.Equal(4, Through(0, 0, 0).Cells.Count);
    Assert.Equal([At(0, 0, -1)], Through(0, 0, -1).Cells);
  }

  [Fact]
  // Fails when a run is not followed up and down (mutant: Follow asks the level sides alone), or a climbing flue's top is no
  // open end.
  public void A_climbing_run_draws_into_the_stacks_side() {
    StandChimney();
    FlueOpening fire = Stand(
      Opening(FlueOpeningKind.Fire, 2, 0, -9, BlockFacing.NORTH)
    );
    Put(2, 0, -10, Named("iiex:flue-junction-red-su"));
    Put(2, 1, -10, Named("iiex:flue-straight-red-ud"));
    FlueEnd above = Assert.Single(Through(2, 0, -10).OpenEnds);
    Assert.Equal((At(2, 1, -10), BlockFacing.UP), (above.Cell, above.Face));

    Put(2, 2, -10, Named("iiex:flue-junction-red-wd"));
    Put(1, 2, -10, Named("iiex:flue-straight-red-we"));
    FlueRun run = Through(1, 2, -10);
    Assert.Equal(4, run.Cells.Count);
    Assert.Empty(run.OpenEnds);
    Assert.Equal(
      (At(0, 2, -10), BlockFacing.EAST),
      (run.Inlets.Single().Chimney!.Cell, run.Inlets.Single().Chimney!.Face)
    );
    Assert.Equal((4, 0), Lengths(run, fire));
  }

  [Fact]
  // Fails when a solid face does not close an end, or anything that lets air through does.
  public void An_end_is_shut_by_a_wall_and_open_to_air() {
    Lay(0, 0, 0);
    Lay(1, 0, 0);
    Assert.Equal(
      [(At(0, 0, 0), BlockFacing.WEST), (At(1, 0, 0), BlockFacing.EAST)],
      Through(0, 0, 0).OpenEnds.Select(e => (e.Cell, e.Face))
    );

    Set(2, 0, 0, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.Equal(
      [BlockFacing.WEST],
      Through(1, 0, 0).OpenEnds.Select(e => e.Face)
    );

    Block grate = TestBlocks.Configure(new Block(), "test:grate", 9400);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      grate.SideSolid[face.Index] = false;
    Set(-1, 0, 0, grate);
    Assert.Single(Through(1, 0, 0).OpenEnds);
  }

  [Fact]
  // Fails when a flue opens up or down, or an opening answers a run a level under or over it.
  public void Runs_one_over_the_other_stay_apart() {
    FlueOpening[] chimney = StandChimney();
    FlueOpening hood = Stand(
      Opening(FlueOpeningKind.Hood, 3, 1, -9, BlockFacing.NORTH)
    );
    FlueOpening fire = Stand(
      Opening(FlueOpeningKind.Fire, 4, 2, -9, BlockFacing.NORTH)
    );
    for (int x = 1; x <= 4; x++) {
      Lay(x, 2, -10);
      Lay(x, 1, -10);
    }

    FlueRun lower = Through(1, 1, -10);
    FlueRun upper = Through(1, 2, -10);
    Assert.Equal([hood], lower.Inlets.Select(i => i.Opening));
    Assert.Equal([fire], upper.Inlets.Select(i => i.Opening));
    Assert.Equal([chimney[3]], lower.Chimneys);
    Assert.Equal([chimney[5]], upper.Chimneys);
    Assert.All(lower.Cells, c => Assert.Equal(At(0, 1, 0).Y, c.Y));
    // The hood's run goes on past it to an open end.
    Assert.Single(lower.OpenEnds);
    Assert.Null(lower.Inlets.Single().Chimney);
    Set(5, 1, -10, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.Equal((3, 0), Lengths(Through(1, 1, -10), hood));
    Assert.Equal((4, 0), Lengths(upper, fire));
    Assert.Equal("junction sw", Form(4, 2, -10));
    Assert.Equal("junction esw", Form(3, 1, -10));
  }

  [Fact]
  // Fails when the column answers over its third level.
  public void A_column_answers_at_its_three_levels() {
    StandChimney();
    for (int y = 0; y <= 3; y++)
      Assert.Equal(
        y <= FlueOpenings.ColumnReach,
        FlueOpenings.At(_world.Accessor, At(0, y, -10), BlockFacing.EAST)
          != null
      );
  }

  [Fact]
  // Fails when a structure is not asked through its filler cells.
  public void An_opening_in_a_filler_cell_is_its_principals() {
    FlueOpening neck = Opening(
      FlueOpeningKind.Fire,
      0,
      2,
      0,
      BlockFacing.NORTH
    );
    Set(0, 0, 0, Answer(neck));
    _world.PlaceFiller(At(0, 2, 0), principal: At(0, 0, 0));
    Lay(0, 2, -1, looking: BlockFacing.EAST);

    Assert.Equal("straight ns", Form(0, 2, -1));
    Assert.Equal([neck], Through(0, 2, -1).Inlets.Select(i => i.Opening));
  }

  [Fact]
  // Fails when a block two ways in use counts as one's own, or a boiler's way is not counted to the column.
  public void Boilers_on_one_side_share_the_blocks_past_their_corner() {
    StandChimney();
    FlueOpening second = Stand(
      Opening(FlueOpeningKind.Boiler, 3, 0, -8, BlockFacing.NORTH)
    );
    FlueOpening third = Stand(
      Opening(FlueOpeningKind.Boiler, 6, 0, -8, BlockFacing.NORTH, lit: false)
    );
    Lay(1, 0, -10);
    Lay(3, 0, -9);
    Lay(3, 0, -10);
    Lay(2, 0, -10);
    Assert.Equal("junction sw", Form(3, 0, -10));
    Assert.Equal((4, 0), Lengths(Through(1, 0, -10), second));

    Lay(6, 0, -9);
    Lay(6, 0, -10);
    Lay(5, 0, -10);
    Lay(4, 0, -10);
    Assert.Equal("junction esw", Form(3, 0, -10));
    FlueRun run = FlueRun.From(_world.Accessor, third)!;
    Assert.Equal((1, 3), Lengths(run, second));
    Assert.Equal((4, 3), Lengths(run, third));
    Assert.Empty(run.OpenEnds);
    Assert.Equal(8, run.Cells.Count);

    Break(6, 0, -9);
    FlueEnd end = Assert.Single(Through(1, 0, -10).OpenEnds);
    Assert.Equal((At(6, 0, -10), BlockFacing.EAST), (end.Cell, end.Face));
    Assert.Equal(6, end.Block);
    Assert.All(Through(1, 0, -10).Inlets, i => Assert.Null(i.Chimney));
  }

  [Fact]
  // Fails when a run broken in the middle still reaches the chimney.
  public void A_broken_run_reaches_no_chimney() {
    StandChimney();
    FlueOpening boiler = Stand(
      Opening(FlueOpeningKind.Boiler, 5, 0, -10, BlockFacing.WEST)
    );
    for (int x = 1; x <= 4; x++)
      Lay(x, 0, -10);
    Assert.NotNull(Through(4, 0, -10).Inlets.Single().Chimney);

    Break(2, 0, -10);
    FlueRun run = FlueRun.From(_world.Accessor, boiler)!;
    Assert.Null(run.Inlets.Single().Chimney);
    Assert.Equal((0, 0), Lengths(run, boiler));
    Assert.Equal(At(3, 0, -10), run.OpenEnds.Single().Cell);
    Assert.Equal(At(1, 0, -10), Through(1, 0, -10).OpenEnds.Single().Cell);
  }

  [Fact]
  // Fails when an opening takes the farther chimney, or one that does not draw.
  public void Of_two_chimneys_the_nearest_that_draws_is_taken() {
    FlueOpening near = Opening(
      FlueOpeningKind.Chimney,
      0,
      0,
      0,
      BlockFacing.EAST
    );
    FlueOpening far = Stand(
      Opening(FlueOpeningKind.Chimney, 6, 0, 0, BlockFacing.WEST)
    );
    FlueOpening hood = Stand(
      Opening(FlueOpeningKind.Hood, 2, 0, 1, BlockFacing.NORTH)
    );
    Stand(near);
    for (int x = 1; x <= 5; x++)
      Lay(x, 0, 0);
    Assert.Equal(near, Through(5, 0, 0).Inlets.Single().Chimney);
    Assert.Equal((2, 0), Lengths(Through(5, 0, 0), hood));

    Stand(near with { Lit = false });
    Assert.Equal(far, Through(1, 0, 0).Inlets.Single().Chimney);
    Assert.Equal((4, 0), Lengths(Through(1, 0, 0), hood));
    Assert.Equal(2, Through(1, 0, 0).Chimneys.Count);
  }

  [Fact]
  // Fails when a common flue joins an opening for refractory brick, or a refractory one does not.
  public void Some_openings_take_refractory_brick_only() {
    FlueOpening foot = Stand(
      Opening(
        FlueOpeningKind.Fire,
        0,
        0,
        0,
        BlockFacing.NORTH,
        refractoryOnly: true
      )
    );
    Lay(0, 0, -1, "fire", BlockFacing.EAST);
    Assert.Equal("straight we", Form(0, 0, -1));
    Assert.Empty(Through(0, 0, -1).Inlets);

    Break(0, 0, -1);
    Lay(0, 0, -1, "tier1", BlockFacing.EAST);
    Assert.Equal("straight ns", Form(0, 0, -1));
    Assert.Equal([foot], Through(0, 0, -1).Inlets.Select(i => i.Opening));
  }

  [Fact]
  // Fails when a boiler straight against the intake is not on it, or an uncovered front is not an open end.
  public void Openings_face_to_face_are_a_run_of_no_blocks() {
    FlueOpening front = StandChimney()[0];
    Assert.Equal(
      (front.Cell, front.Face),
      FlueRun
        .From(_world.Accessor, front)!
        .OpenEnds.Select(e => (e.Cell, e.Face))
        .Single()
    );

    FlueOpening boiler = Stand(
      Opening(FlueOpeningKind.Boiler, 0, 0, -8, BlockFacing.NORTH)
    );
    foreach (FlueOpening from in new[] { front, boiler }) {
      FlueRun run = FlueRun.From(_world.Accessor, from)!;
      Assert.Empty(run.Cells);
      Assert.Empty(run.OpenEnds);
      Assert.Equal(front, run.Inlets.Single().Chimney);
      Assert.Equal((0, 0), Lengths(run, boiler));
    }
  }

  [Fact]
  // Fails when a solid face against an opening leaves it an open end.
  public void A_wall_against_an_opening_shuts_it() {
    FlueOpening front = StandChimney()[0];
    Set(0, 0, -8, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.Empty(FlueRun.From(_world.Accessor, front)!.OpenEnds);
  }

  // Six flues from x 30 to 34, the last loaded one a junction; returns its x. The next chunk begins past it.
  private int LayOverAChunksEdge() {
    for (int x = 30; x <= 34; x++)
      Lay(x, 0, 0, looking: BlockFacing.EAST);
    int edge = Enumerable
      .Range(30, 4)
      .Single(x => At(x, 0, 0).X / 32 != At(x + 1, 0, 0).X / 32);
    Lay(edge, 0, 1);
    Assert.Equal("junction esw", Form(edge, 0, 0));
    Assert.Equal(6, Through(30, 0, 0).Cells.Count);
    return edge;
  }

  [Fact]
  // Fails when what is not loaded is not read from the last run.
  public void An_unloaded_run_keeps_its_result() {
    int last = LayOverAChunksEdge();
    FlueRun before = Through(30, 0, 0);

    _world.UnloadChunkAt(At(34, 0, 0));
    Assert.True(before.Stands(_world.Accessor));
    FlueOpening across = Opening(
      FlueOpeningKind.Boiler,
      last,
      0,
      0,
      BlockFacing.EAST
    );
    foreach (
      FlueRun? again in new[]
      {
        FlueRun.Through(_world.Accessor, At(30, 0, 0), before),
        FlueRun.Through(_world.Accessor, At(34, 0, 0), before),
        FlueRun.From(_world.Accessor, across, before),
      }
    ) {
      Assert.Equal(6, again!.Cells.Count);
      Assert.Equal(before.OpenEnds.Count, again.OpenEnds.Count);
      Assert.Empty(again.Unread);
    }
  }

  [Fact]
  // Fails when an unloaded cell never read ends a run open, or its loading does not have the run read again.
  public void A_run_is_read_up_to_what_was_never_loaded() {
    int last = LayOverAChunksEdge();
    _world.UnloadChunkAt(At(34, 0, 0));
    Assert.Null(FlueRun.Through(_world.Accessor, At(34, 0, 0)));

    FlueRun part = Through(30, 0, 0);
    // The air past the junction's foot could be an opening of what stands beside it in the next chunk.
    Assert.Equal([At(last + 1, 0, 0), At(last, 0, 2)], part.Unread);
    Assert.DoesNotContain(part.OpenEnds, e => e.Face == BlockFacing.EAST);
    Assert.True(part.Stands(_world.Accessor));
    FlueOpening across = Opening(
      FlueOpeningKind.Boiler,
      last,
      0,
      0,
      BlockFacing.EAST
    );
    Assert.Empty(FlueRun.From(_world.Accessor, across).OpenEnds);

    _world.LoadChunkAt(At(34, 0, 0));
    Assert.False(part.Stands(_world.Accessor));
    Assert.True(part.IsUnchanged(_world.Accessor));
    Assert.Equal(6, Through(30, 0, 0).Cells.Count);
  }

  [Fact]
  // Fails when a change in the loaded part waits for the rest, or a flue broken at the edge is still read from the last run.
  public void A_run_half_unloaded_follows_its_loaded_part() {
    int last = LayOverAChunksEdge();
    FlueRun before = Through(30, 0, 0);
    _world.UnloadChunkAt(At(34, 0, 0));

    _world.Place(At(last, 0, 0), _world.Air);
    Assert.False(before.Stands(_world.Accessor));
    FlueRun broken = FlueRun.Through(_world.Accessor, At(30, 0, 0), before)!;
    Assert.Equal(last - 30, broken.Cells.Count);
    Assert.Equal([At(last, 0, 0)], broken.Unread);
    Assert.True(broken.Stands(_world.Accessor));
  }

  [Fact]
  // Fails when an end that cannot be read is taken for shut, or one that a wall, a flue, an opening or its own loss ended for open.
  public void An_end_met_before_may_be_open_until_it_is_read_as_shut() {
    Lay(31, 0, 0, looking: BlockFacing.EAST);
    bool East() =>
      FlueRun.MayEndOpen(_world.Accessor, At(31, 0, 0), BlockFacing.EAST);
    Assert.True(East());
    Assert.False(
      FlueRun.MayEndOpen(_world.Accessor, At(31, 0, 0), BlockFacing.NORTH)
    );
    Set(32, 0, 0, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.False(East());
    foreach (int side in new[] { 31, 32 }) {
      _world.UnloadChunkAt(At(side, 0, 0));
      Assert.True(East());
      _world.LoadChunkAt(At(side, 0, 0));
    }

    Break(32, 0, 0);
    Stand(Opening(FlueOpeningKind.Hood, 32, 0, 0, BlockFacing.WEST));
    Assert.False(East());
    Answering refractory = Answer(
      Opening(
        FlueOpeningKind.Hood,
        32,
        0,
        0,
        BlockFacing.WEST,
        refractoryOnly: true
      )
    );
    refractory.SideSolid = new SmallBoolArray(0);
    Set(32, 0, 0, refractory);
    Assert.Equal("straight we", Form(31, 0, 0));
    Assert.True(East());

    Answering fitting = Answer(
      Opening(FlueOpeningKind.Hood, 32, 0, 0, BlockFacing.WEST)
    );
    fitting.SideSolid = new SmallBoolArray(0);
    Set(32, 0, 0, fitting);
    Assert.False(East());

    Break(32, 0, 0);
    _world.PlaceFiller(At(32, 0, 0), null, At(80, 0, 0));
    _world.UnloadChunkAt(At(80, 0, 0));
    Assert.True(East());
    _world.LoadChunkAt(At(80, 0, 0));

    Break(32, 0, 0);
    Lay(32, 0, 0);
    Assert.False(East());
    Break(32, 0, 0);
    Break(31, 0, 0);
    Assert.False(East());

    Block level = Named("iiex:flue-straight-red-we");
    SmallBoolArray solid = level.SideSolid;
    // A flue that opens back ends nothing, whatever its sides say.
    level.SideSolid = new SmallBoolArray(0);
    try {
      _world.Place(At(28, 0, 0), level);
      _world.Place(At(29, 0, 0), level);
      Assert.False(
        FlueRun.MayEndOpen(_world.Accessor, At(28, 0, 0), BlockFacing.EAST)
      );
    } finally {
      level.SideSolid = solid;
    }
  }

  [Fact]
  // Fails when a wall taken away at the edge of the loaded part still shuts the run.
  public void A_wall_gone_at_the_edge_is_not_read_from_the_last_run() {
    int last = LayOverAChunksEdge();
    Set(last, 0, 2, Named("iiex:bandedbrick-face-tier1-n"));
    FlueRun before = Through(30, 0, 0);
    _world.UnloadChunkAt(At(34, 0, 0));

    _world.Place(At(last, 0, 2), _world.Air);
    Assert.Equal(
      [At(last, 0, 2)],
      FlueRun.Through(_world.Accessor, At(30, 0, 0), before)!.Unread
    );
  }

  [Fact]
  // Fails when two openings of one column are told apart by the order the walk met them.
  public void A_loop_round_a_column_reads_the_same_from_every_block() {
    StandChimney();
    FlueOpening midway = Stand(
      Opening(FlueOpeningKind.Boiler, 0, 0, -12, BlockFacing.SOUTH)
    );
    FlueOpening corner = Stand(
      Opening(FlueOpeningKind.Boiler, 1, 0, -12, BlockFacing.SOUTH)
    );
    (int X, int Z)[] loop =
    [
      (-1, -10),
      (-1, -11),
      (0, -11),
      (1, -11),
      (1, -10),
    ];
    foreach ((int x, int z) in loop)
      Lay(x, 0, z);

    foreach ((int x, int z) in loop) {
      FlueRun run = Through(x, 0, z);
      Assert.Equal((1, 2), Lengths(run, midway));
      Assert.Equal((0, 2), Lengths(run, corner));
    }
  }

  // A straight run along z, `count` blocks long, from z 0.
  private void Line(int count) {
    for (int z = 0; z < count; z++)
      _world.Place(At(0, 0, z), Named("iiex:flue-straight-red-ns"));
  }

  [Fact]
  // Fails when a run of the limit's length is cut, a longer one is read past it or not said to be, or the block past the cut is broken unseen.
  public void A_run_is_cut_at_the_limit_and_says_so() {
    using IDisposable lang = RealLang.Use("en");
    IPlayer player = _world.Player().Player;
    string Info() =>
      _world
        .GetBlock(At(0, 0, 0))
        .GetPlacedBlockInfo(_world.World, At(0, 0, 0), player);
    Line(FlueRun.CellLimit);
    FlueRun whole = Through(0, 0, 0);
    Assert.Equal(256, whole.Cells.Count);
    Assert.False(whole.Cut);
    Assert.Equal(2, whole.OpenEnds.Count);
    Assert.DoesNotContain("Too long", Info());

    Line(FlueRun.CellLimit + 4);
    FlueRun cut = Through(0, 0, 0);
    Assert.Equal(256, cut.Cells.Count);
    Assert.True(cut.Cut);
    Assert.Equal([At(0, 0, 0)], cut.OpenEnds.Select(e => e.Cell));
    Assert.Contains("Too long: over 256 blocks", Info());
    Assert.DoesNotContain("no finished stack", Info());

    Assert.True(cut.Stands(_world.Accessor));
    Break(0, 0, FlueRun.CellLimit);
    Assert.False(cut.Stands(_world.Accessor));
  }

  [Fact]
  // Fails when a flue that is gone, or a block that is none, has the last result of a run.
  public void A_flue_that_is_gone_has_no_run() {
    Lay(0, 0, 0);
    FlueRun last = Through(0, 0, 0);
    Set(1, 0, 0, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.Null(FlueRun.Through(_world.Accessor, At(1, 0, 0), last));
    Break(0, 0, 0);
    Assert.Null(FlueRun.Through(_world.Accessor, At(0, 0, 0), last));
  }

  [Fact]
  // Fails when a run takes a common flue that lies against an opening for refractory brick.
  public void A_common_flue_lying_against_a_refractory_opening_is_not_on_it() {
    FlueOpening foot = Stand(
      Opening(
        FlueOpeningKind.Fire,
        0,
        0,
        0,
        BlockFacing.NORTH,
        refractoryOnly: true
      )
    );
    Lay(0, 0, -1, "fire");
    Lay(0, 0, -2, "fire");
    Assert.Equal("straight ns", Form(0, 0, -1));
    Assert.Empty(Through(0, 0, -1).Inlets);
    Assert.Empty(FlueRun.From(_world.Accessor, foot)!.Cells);
  }

  [Fact]
  // Fails when a flue's first line runs on from what the block says already.
  public void A_flues_lines_start_under_the_blocks_own() {
    using IDisposable lang = RealLang.Use("en");
    Lay(0, 0, 0);
    string info = _world
      .GetBlock(At(0, 0, 0))
      .GetPlacedBlockInfo(_world.World, At(0, 0, 0), _world.Player().Player);
    int first = info.IndexOf("No draught", StringComparison.Ordinal);
    Assert.True(first > 0, info);
    Assert.Equal('\n', info[first - 1]);
  }

  [Theory]
  [InlineData("straight-red-ns")]
  [InlineData("straight-tier3-we")]
  [InlineData("junction-red-ne")]
  [InlineData("junction-fire-nu")]
  [InlineData("junction-fire-new")]
  [InlineData("junction-red-wud")]
  [InlineData("straight-red-ud")]
  [InlineData("straight-tier3-ud")]
  // Fails when a form has no description of its own or of the flue-* line.
  public void A_flue_is_described_in_every_form(string code) {
    using IDisposable lang = RealLang.Use("en");
    Put(0, 0, 0, Named("iiex:flue-" + code));
    Assert.Contains(
      code.StartsWith("junction")
        ? "A brick frame open on all six sides, closed by a trowel."
        : "This brick channel runs straight, level or upright.",
      _world
        .GetBlock(At(0, 0, 0))
        .GetPlacedBlockInfo(_world.World, At(0, 0, 0), _world.Player().Player)
    );
  }

  private void Ring(int y, string brick) {
    for (int x = -1; x <= 1; x++)
      for (int z = -1; z <= 1; z++)
        if ((x, z) != (0, 0))
          Set(x, y, z, Brick(brick));
  }

  [Theory]
  [InlineData("game:brickcourse-four-running-red")]
  [InlineData("iiex:bandedbrick-face-tier1-n")]
  [InlineData("iiex:hoopedbrick-face-tier1-n")]
  // Fails when a ring of eight bricks does not stand a flue upright, or seven do.
  public void A_flue_stands_upright_in_a_ring_of_eight(string brick) {
    Ring(0, brick);
    Lay(0, 0, 0);
    Assert.Equal("straight ud", Form(0, 0, 0));
    Break(1, 0, 1);
    Assert.Equal("straight ud", Form(0, 0, 0));

    Break(0, 0, 0);
    Lay(0, 0, 0);
    Assert.Equal("straight ns", Form(0, 0, 0));
  }

  [Fact]
  // Fails when a flue on an upright one lies level, or a level run opens to an upright's side.
  public void An_upright_flue_is_stood_on_and_never_joined_from_the_side() {
    Set(0, 0, 0, Named("iiex:flue-straight-red-ud"));
    Lay(0, 1, 0);
    Assert.Equal("straight ud", Form(0, 1, 0));

    Lay(1, 1, 0);
    Assert.Equal("straight ns", Form(1, 1, 0));
    Lay(2, 1, 0);
    Assert.Equal("straight we", Form(1, 1, 0));
    Assert.Equal("straight ud", Form(0, 1, 0));
    FlueRun run = Through(2, 1, 0);
    Assert.Equal(2, run.Cells.Count);
    Assert.Equal([At(2, 1, 0)], run.OpenEnds.Select(e => e.Cell));
    Assert.Equal(
      [At(0, 0, 0), At(0, 1, 0)],
      Through(0, 1, 0).Cells.OrderBy(c => c.Y)
    );
  }

  [Fact]
  // Fails when the shipped release leaves a form out, or remaps an upright flue of 0.7.0, standing or held (mutants:
  // PlatedToRivetedBlocks remaps flue-straight-*-ud to the item, PreviewRailingStacks makes it an item).
  public void In_the_shipped_release_an_older_upright_flue_loads_unchanged() {
    using var shipped = new TestWorld();
    shipped.LoadAsShipped([RepoPaths.Mod("iiex")]);
    Wire(shipped);
    _world = shipped;
    Block[] flues =
    [
      .. shipped.World.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("flue-") == true
      ),
    ];
    Assert.Equal(
      BrickFlueDefinitions.Bricks.Length
        * (
          BrickFlueDefinitions.Straights.Length
          + BrickFlueDefinitions.Junctions.Length
        ),
      flues.Length
    );
    BlockMigrationModSystem migrations = Migrations(shipped);
    Assert.All(
      flues,
      flue => {
        Put(0, 0, 0, flue);
        ReflectionHelpers.Invoke(
          migrations,
          "VisitCell",
          shipped.Accessor,
          At(0, 0, 0),
          flue.BlockId
        );
        Assert.Equal(flue.Code, shipped.GetBlock(At(0, 0, 0)).Code);
        Assert.Null(migrations.RelocatedStack(new ItemStack(flue)));
      }
    );
    Assert.DoesNotContain(
      Directory.EnumerateFiles(
        Path.Combine(RepoPaths.Mod("iiex"), "assets"),
        "*.json",
        SearchOption.AllDirectories
      ),
      file =>
        Path.GetFileName(file) == "remaps.json"
        || File.ReadAllText(file).Contains("config/remaps")
    );

    Put(0, 0, 0, Named("iiex:flue-straight-red-ud"));
    ByHand(1, 0, 0);
    Assert.Equal("straight ud", Form(0, 0, 0));
  }

  // The remaps of every loaded mod, resolved as a server resolves them at its start.
  private static BlockMigrationModSystem Migrations(TestWorld world) {
    var system = new BlockMigrationModSystem();
    ReflectionHelpers.SetField(system, "_sapi", world.Api);
    ReflectionHelpers.SetField(
      system,
      "<Mod>k__BackingField",
      world.Mods.GetMod("exlib")!
    );
    system.BuildRemapTable();
    return system;
  }

  [Fact]
  // Fails when a flue does not name its own open side, names another's, or says no stack where one draws.
  public void A_flue_tells_its_open_end_and_a_missing_stack() {
    using IDisposable lang = RealLang.Use("en");
    Lay(1, 0, -10);
    Lay(2, 0, -10);
    IPlayer player = _world.Player().Player;
    string Info(int x) =>
      _world
        .GetBlock(At(x, 0, -10))
        .GetPlacedBlockInfo(_world.World, At(x, 0, -10), player);

    Assert.Contains("No draught: this block is open to the east.", Info(2));
    Assert.DoesNotContain("to the west", Info(2));
    Assert.Contains("No draught: this block is open to the west.", Info(1));
    Assert.Contains("This flue meets no finished stack.", Info(2));

    StandChimney();
    Assert.DoesNotContain("this block", Info(1));
    Assert.Contains(
      "No draught: block 1 from here is open to the east.",
      Info(1)
    );
    Put(2, 0, -10, Named("iiex:flue-junction-red-ewu"));
    Assert.Contains(
      "Open sides: east, west, above\n"
        + "Leads nowhere: east, above\n"
        + "No draught.\n",
      Info(2).Replace("\r", "")
    );
    Put(2, 0, -10, Named("iiex:bandedbrick-face-tier1-n"));
    Assert.DoesNotContain("No draught", Info(1));
    Assert.DoesNotContain("no finished stack", Info(1));
  }
}
