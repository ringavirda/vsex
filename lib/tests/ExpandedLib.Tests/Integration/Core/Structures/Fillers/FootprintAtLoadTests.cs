using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The load pass that brings the filler cells of a standing footprint up to its block's declaration.</summary>
public class FootprintAtLoadTests {
  private const string Keeps = "test.Keeps";

  private const string Box =
    "\"collisionBox\": { \"x1\": 0, \"y1\": 0, \"z1\": 0, \"x2\": 1, \"y2\": 0.5, \"z2\": 1 }";

  private class Host : Block, IFillerHost {
    public JsonObject? Rows;
    public int Turn;
    public JsonObject? FillerOffsets => Rows;
    public int StructureAngle => Turn;
  }

  private sealed class Tall : Host {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => [new Cuboidf(0f, 0f, 0f, 1f, 2f, 1f)];
  }

  // Reserves only the declared cells at y = 0 and one cell beyond the declaration, west of the principal.
  private sealed class Partial : Host, IMegablockFootprint {
    public List<FillerCell> ReservedCellsAt(
      IWorldAccessor world,
      BlockPos pos
    ) =>
      [
        .. StructureFillers
          .FootprintCells(this, pos, Turn)
          .Where(c => c.Pos.Y == pos.Y),
        new FillerCell(pos.AddCopy(-1, 0, 0), false, null),
      ];

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer? byPlayer,
      BlockSelection blockSel
    ) => this;

    public bool HasRoomAt(IWorldAccessor world, BlockPos pos) => true;

    public bool PreviewsPlacedShape => true;
  }

  private sealed class Claiming : BlockFilledMegastructure {
    public JsonObject? Rows;
    public override JsonObject? FillerOffsets => Rows;
    public override int StructureAngle => 0;
  }

  private sealed class Holder : BlockEntity, IClaimedCells {
    public readonly List<FillerCell> Held = [];
    public IReadOnlyList<FillerCell> ClaimedCells => Held;
  }

  private sealed class Kept(BlockEntity be) : BlockEntityBehavior(be) {
    public int Held;

    // Two of one code on a cell write into one tree; the prefix keeps their keys apart.
    public string Prefix = "";

    public override void Initialize(ICoreAPI api, JsonObject properties) {
      base.Initialize(api, properties);
      Prefix = properties["prefix"].AsString("");
    }

    public override void ToTreeAttributes(ITreeAttribute tree) =>
      tree.SetInt(Prefix + "held", Held);

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) => Held = tree.GetInt(Prefix + "held");
  }

  private sealed class Rig : IDisposable {
    public readonly TestWorld World = new();
    public readonly FootprintAtLoad Sys = new();
    private int _ids = 700;

    public Rig() {
      World.Register(World.Filler);
      World.RegisterBlockEntityBehaviorFactory(Keeps, be => new Kept(be));
      ReflectionHelpers.SetField(Sys, "_sapi", World.Api);
    }

    public Host Stand(Host host, BlockPos at, string rows, int turn = 0) {
      host.Rows = Rows(rows);
      host.Turn = turn;
      TestBlocks.Configure(host, $"test:host-{_ids}", _ids++);
      World.Place(at, host);
      return host;
    }

    public BlockEntityStructureFiller Cell(
      BlockPos at,
      BlockPos principal,
      FillerBehavior[]? hosted = null
    ) {
      World.PlaceFiller(at, hosted, principal);
      return (BlockEntityStructureFiller)World.Accessor.GetBlockEntity(at);
    }

    // Lays the footprint as placement does.
    public void Lay(Host block, BlockPos principal) {
      World.RegisterBlockEntityFactory(
        "test.Filler",
        () => new BlockEntityStructureFiller()
      );
      World.Filler.EntityClass = "test.Filler";
      StructureFillers.PlaceFillers(
        World.World,
        principal,
        StructureFillers.FootprintCells(block, principal, block.StructureAngle)
      );
    }

    public void Load(params BlockPos[] positions) {
      ReflectionHelpers.Invoke(Sys, "EnsureInitialized");
      foreach (BlockPos at in positions)
        ReflectionHelpers.Invoke(Sys, "VisitCell", World.Accessor, at, 0);
      Sys.Run();
    }

    public BlockEntityStructureFiller? FillerAt(BlockPos at) =>
      World.Accessor.GetBlockEntity(at) as BlockEntityStructureFiller;

    public string[] Lines() =>
      [
        .. World
          .Log.Entries.Select(e => e.Message)
          .Where(m => m.Contains("left as it is")),
      ];

    public void Dispose() => World.Dispose();
  }

  private static JsonObject Rows(string rows) => new(JToken.Parse(rows));

  private static string Row(int x, int y, int z, string more = "") =>
    $"{{ \"x\": {x}, \"y\": {y}, \"z\": {z}{(more.Length > 0 ? ", " : "")}{more} }}";

  private static string Behaved(string properties) =>
    $"\"behaviors\": [ {{ \"code\": \"{Keeps}\", \"properties\": {properties} }} ]";

  private static FillerBehavior[] Hosted(string properties) =>
    [new FillerBehavior(Keeps, null, Rows(properties))];

  private static Kept KeptOf(BlockEntityStructureFiller be) =>
    Assert.Single(be.Behaviors.OfType<Kept>());

  [Fact]
  public void An_equal_cell_is_not_touched() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    string more =
      "\"allowAttach\": true, \"attachFaces\": \"n\", \"portFace\": \"north\", \"portNetwork\": \"pipe\", "
      + Box
      + ", "
      + Behaved("{ \"n\": 1 }");
    Host host = rig.Stand(new Host(), at, $"[{Row(1, 0, 0, more)}]");
    rig.Lay(host, at);
    BlockPos cell = at.AddCopy(1, 0, 0);
    Kept kept = KeptOf(rig.FillerAt(cell)!);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Load(at);

    rig.World.Accessor.DidNotReceive()
      .MarkBlockEntityDirty(Arg.Any<BlockPos>());
    Assert.Same(kept, KeptOf(rig.FillerAt(cell)!));
    Assert.Empty(rig.Lines());
  }

  [Fact]
  public void A_port_and_an_attach_flag_are_laid() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(
      new Host(),
      at,
      "["
        + Row(
          1,
          0,
          0,
          "\"allowAttach\": true, \"portFace\": \"east\", \"portNetwork\": \"pipe\""
        )
        + "]"
    );
    BlockEntityStructureFiller be = rig.Cell(at.AddCopy(1, 0, 0), at);

    rig.Load(at);

    Assert.True(be.AllowAttach);
    Assert.Equal("east", be.PortFace);
    Assert.Equal("pipe", be.PortNetworkType);
    rig.World.Accessor.Received().MarkBlockEntityDirty(be.Pos);
  }

  [Fact]
  public void Attach_faces_alone_are_laid() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0, "\"attachFaces\": \"nu\"")}]");
    BlockEntityStructureFiller be = rig.Cell(at.AddCopy(1, 0, 0), at);

    rig.Load(at);

    Assert.Equal("nu", be.AttachFaces);
  }

  [Fact]
  public void A_box_is_laid() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0, Box)}]");
    BlockEntityStructureFiller be = rig.Cell(at.AddCopy(1, 0, 0), at);
    be.CollisionBoxes = [new Cuboidf(0, 0, 0, 1, 1, 1)];

    rig.Load(at);

    Assert.Equal(0.5f, Assert.Single(be.CollisionBoxes!).Y2);
  }

  [Fact]
  public void A_laid_cell_indexes_the_overhang_of_its_principal() {
    using var rig = new Rig();
    BlockPos at = new(32100, 5, 100);
    rig.Stand(new Tall(), at, $"[{Row(1, 0, 0, Box)}]");
    rig.Cell(at.AddCopy(1, 0, 0), at);
    FreeCellReach.Forget(at);

    rig.Load(at);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  [Fact]
  public void A_behaviour_of_the_same_code_keeps_what_it_saved() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0, Behaved("{ \"n\": 2 }"))}]");
    BlockEntityStructureFiller be = rig.Cell(
      at.AddCopy(1, 0, 0),
      at,
      Hosted("{ \"n\": 1 }")
    );
    Kept before = KeptOf(be);
    before.Held = 7;

    rig.Load(at);

    Kept after = KeptOf(be);
    Assert.NotSame(before, after);
    Assert.Equal(7, after.Held);
    Assert.Equal(2, be.HostedBehaviors![0].Properties!["n"].AsInt());
    rig.World.Accessor.Received().MarkBlockEntityDirty(be.Pos);
  }

  [Fact]
  public void Two_behaviours_of_one_code_each_keep_what_they_saved() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(
      new Host(),
      at,
      $"[{Row(1, 0, 0, $"\"behaviors\": [ {{ \"code\": \"{Keeps}\", \"properties\": {{ \"prefix\": \"a_\", \"n\": 2 }} }}, {{ \"code\": \"{Keeps}\", \"properties\": {{ \"prefix\": \"b_\", \"n\": 2 }} }} ]")}]"
    );
    BlockEntityStructureFiller be = rig.Cell(
      at.AddCopy(1, 0, 0),
      at,
      [.. Hosted("{ \"prefix\": \"a_\" }"), .. Hosted("{ \"prefix\": \"b_\" }")]
    );
    Kept[] before = [.. be.Behaviors.OfType<Kept>()];
    before[0].Held = 40;
    before[1].Held = 7;

    rig.Load(at);

    Kept[] after = [.. be.Behaviors.OfType<Kept>()];
    Assert.NotSame(before[0], after[0]);
    Assert.Equal([40, 7], after.Select(k => k.Held));
  }

  [Fact]
  public void A_number_within_a_ten_thousandth_is_no_change() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(
      new Host(),
      at,
      $"[{Row(1, 0, 0, Behaved("{ \"e\": [ 3.1478395462036133 ] }"))}]"
    );
    BlockEntityStructureFiller be = rig.Cell(
      at.AddCopy(1, 0, 0),
      at,
      Hosted("{ \"e\": [ 3.1478395 ] }")
    );
    Kept before = KeptOf(be);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Load(at);

    Assert.Same(before, KeptOf(be));
    rig.World.Accessor.DidNotReceive()
      .MarkBlockEntityDirty(Arg.Any<BlockPos>());
  }

  [Fact]
  public void A_gone_cell_and_a_held_one_are_left_and_logged_once() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0)}, {Row(2, 0, 0)}]");
    var stone = TestBlocks.Configure(new Block(), "test:stone", 690);
    BlockPos held = at.AddCopy(2, 0, 0);
    rig.World.Place(held, stone);

    rig.Load(at);
    rig.Load(at);

    Assert.Equal(0, rig.World.Accessor.GetBlock(at.AddCopy(1, 0, 0)).Id);
    Assert.Same(stone, rig.World.Accessor.GetBlock(held));
    string[] lines = rig.Lines();
    Assert.Equal(2, lines.Length);
    Assert.Contains("is gone", lines[0]);
    Assert.Contains("holds test:stone", lines[1]);
  }

  [Fact]
  public void A_filler_of_a_neighbour_is_not_laid_over() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0, "\"allowAttach\": true")}]");
    BlockEntityStructureFiller other = rig.Cell(
      at.AddCopy(1, 0, 0),
      at.AddCopy(2, 0, 0)
    );

    rig.Load(at);

    Assert.False(other.AllowAttach);
    Assert.Single(rig.Lines());
  }

  [Fact]
  public void A_filler_the_principal_no_longer_reserves_is_cleared() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0)}]");
    BlockPos kept = at.AddCopy(1, 0, 0);
    BlockPos stray = at.AddCopy(0, 0, 1);
    rig.Cell(kept, at);
    rig.Cell(stray, at);

    rig.Load(stray, kept);

    Assert.Equal(0, rig.World.Accessor.GetBlock(stray).Id);
    Assert.NotNull(rig.FillerAt(kept));
  }

  [Fact]
  public void The_reserved_cells_decide_what_is_compared_and_cleared() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Partial(), at, $"[{Row(1, 0, 0)}, {Row(0, 1, 0)}]");
    BlockPos beyond = at.AddCopy(-1, 0, 0);
    BlockPos declared = at.AddCopy(1, 0, 0);
    rig.Cell(beyond, at);
    rig.Cell(declared, at);

    rig.Load(at, beyond, declared);

    Assert.NotNull(rig.FillerAt(beyond));
    Assert.NotNull(rig.FillerAt(declared));
    // The unreserved cell at y + 1 is gone and is not asked for.
    Assert.Empty(rig.Lines());
  }

  [Fact]
  public void A_principal_without_a_footprint_keeps_its_fillers() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    var shaft = TestBlocks.Configure(new Block(), "test:shaft", 691);
    rig.World.Place(at, shaft);
    rig.Stand(new Host(), at.AddCopy(9, 0, 0), $"[{Row(1, 0, 0)}]");
    BlockPos ring = at.AddCopy(0, 1, 0);
    rig.Cell(ring, at);
    BlockPos orphan = at.AddCopy(0, 2, 0);
    rig.Cell(orphan, at).Principal = null;

    rig.Load(at, ring, orphan);

    Assert.NotNull(rig.FillerAt(ring));
    Assert.NotNull(rig.FillerAt(orphan));
  }

  [Fact]
  public void A_part_broken_before_its_cell_loads_leaves_none() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at.AddCopy(9, 0, 0), $"[{Row(1, 0, 0)}]");
    BlockPos orphan = at.AddCopy(1, 0, 0);
    rig.Cell(orphan, at);

    rig.Load(orphan);

    Assert.Equal(0, rig.World.Accessor.GetBlock(orphan).Id);
  }

  [Fact]
  public void An_unknown_block_at_the_principal_keeps_its_fillers() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at.AddCopy(9, 0, 0), $"[{Row(1, 0, 0)}]");
    rig.World.Place(at, TestBlocks.Configure(new Block(), "game:unknown", 692));
    BlockPos cell = at.AddCopy(1, 0, 0);
    rig.Cell(cell, at);

    rig.Load(cell);

    Assert.NotNull(rig.FillerAt(cell));
  }

  [Fact]
  public void A_claimed_cell_is_left_at_load() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    var part = TestBlocks.Configure(new Claiming(), "test:claiming", 693);
    part.Rows = Rows($"[{Row(1, 0, 0)}]");
    var entity = new Holder();
    rig.World.Place(at, part, entity);
    BlockPos claimed = at.UpCopy();
    BlockPos stray = at.AddCopy(0, 0, 1);
    entity.Held.Add(new FillerCell(claimed, false, null));
    rig.Cell(claimed, at);
    rig.Cell(stray, at);

    rig.Load(at, claimed, stray);

    Assert.NotNull(rig.FillerAt(claimed));
    Assert.Equal(0, rig.World.Accessor.GetBlock(stray).Id);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void A_turned_block_frees_what_it_no_longer_reserves(int turn) {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0)}]", turn);
    BlockPos Turned(int x, int z) {
      Vec3i offset = ExOrientation.RotateOffset(x, 0, z, turn);
      return at.AddCopy(offset.X, 0, offset.Z);
    }
    BlockPos[] cells = [Turned(1, 0), Turned(0, 1), Turned(2, 0)];
    foreach (BlockPos cell in cells)
      rig.Cell(cell, at);

    rig.Load(cells);

    Assert.NotNull(rig.FillerAt(cells[0]));
    Assert.All(
      cells[1..],
      cell => Assert.Equal(0, rig.World.Accessor.GetBlock(cell).Id)
    );
  }

  [Fact]
  public void A_neighbours_filler_beside_a_freed_cell_stays() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    BlockPos other = at.AddCopy(3, 0, 0);
    rig.Stand(new Host(), at, $"[{Row(-1, 0, 0)}]");
    rig.Stand(new Host(), other, $"[{Row(-1, 0, 0)}]");
    BlockPos freed = at.AddCopy(1, 0, 0);
    BlockPos kept = at.AddCopy(2, 0, 0);
    rig.Cell(freed, at);
    rig.Cell(kept, other);

    rig.Load(freed, kept);

    Assert.Equal(0, rig.World.Accessor.GetBlock(freed).Id);
    Assert.NotNull(rig.FillerAt(kept));
  }

  [Fact]
  public void A_turned_and_a_mirrored_block_follow_their_own_rows() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    BlockPos mirrored = new(200, 5, 100);
    string port = "\"portFace\": \"north\", \"portNetwork\": \"pipe\"";
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0, port)}]", turn: 90);
    rig.Stand(new Host(), mirrored, $"[{Row(-1, 0, 0, port)}]", turn: 90);
    Vec3i turned = ExOrientation.RotateOffset(new Vec3i(1, 0, 0), 90);
    BlockEntityStructureFiller be = rig.Cell(
      at.AddCopy(turned.X, 0, turned.Z),
      at
    );
    BlockEntityStructureFiller other = rig.Cell(
      mirrored.AddCopy(-turned.X, 0, -turned.Z),
      mirrored
    );

    rig.Load(at, mirrored);

    string word = ExOrientation.RotateSideWord("north", 90);
    Assert.Equal(word, be.PortFace);
    Assert.Equal(word, other.PortFace);
    Assert.Empty(rig.Lines());
  }

  [Fact]
  public void A_machine_across_an_unloaded_column_is_done_when_it_loads() {
    using var rig = new Rig();
    ICoreServerAPI api = rig.World.Api;
    Action<float>? tick = null;
    api.Event.When(e =>
        e.RegisterGameTickListener(
          Arg.Any<Action<float>>(),
          Arg.Any<int>(),
          Arg.Any<int>()
        )
      )
      .Do(c => tick = c.Arg<Action<float>>());
    int size = GlobalConstants.ChunkSize;
    BlockPos at = new(size - 1, 5, 100);
    BlockPos near = at.AddCopy(-1, 0, 0);
    BlockPos far = at.AddCopy(1, 0, 0);
    Host host = rig.Stand(
      new Host(),
      at,
      $"[{Row(1, 0, 0, "\"allowAttach\": true")}, {Row(-1, 0, 0)}]"
    );
    rig.Cell(far, at);
    rig.Cell(near, at);
    rig.Sys.StartServerSide(api);
    rig.World.UnloadChunkAt(far);

    api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(0, 3),
      new[] { ChunkOf(at, host.BlockId) }
    );
    tick!(0.2f);

    rig.World.LoadChunkAt(far);
    Assert.False(rig.FillerAt(far)!.AllowAttach);
    api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(1, 3),
      new[] { ChunkOf(far, 0) }
    );
    tick!(0.2f);

    Assert.True(rig.FillerAt(far)!.AllowAttach);
    Assert.Empty(rig.Lines());
  }

  [Fact]
  public void A_filler_waits_for_the_column_of_its_principal() {
    using var rig = new Rig();
    ICoreServerAPI api = rig.World.Api;
    Action<float>? tick = null;
    api.Event.When(e =>
        e.RegisterGameTickListener(
          Arg.Any<Action<float>>(),
          Arg.Any<int>(),
          Arg.Any<int>()
        )
      )
      .Do(c => tick = c.Arg<Action<float>>());
    int size = GlobalConstants.ChunkSize;
    BlockPos at = new(size - 1, 5, 100);
    BlockPos cell = at.AddCopy(1, 0, 0);
    rig.Stand(new Host(), at.AddCopy(9, 0, 0), $"[{Row(1, 0, 0)}]");
    rig.Cell(cell, at);
    rig.Sys.StartServerSide(api);
    rig.World.UnloadChunkAt(at);

    api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(1, 3),
      new[] { ChunkOf(cell, rig.World.Filler.BlockId) }
    );
    tick!(0.2f);

    Assert.NotNull(rig.FillerAt(cell));
    rig.World.LoadChunkAt(at);
    api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(0, 3),
      new[] { ChunkOf(at, 0) }
    );
    tick!(0.2f);

    Assert.Equal(0, rig.World.Accessor.GetBlock(cell).Id);
  }

  [Fact]
  public void A_column_holding_a_filler_alone_is_walked() {
    using var rig = new Rig();
    BlockPos at = new(100, 5, 100);
    rig.Stand(new Host(), at, $"[{Row(1, 0, 0)}]");
    BlockPos stray = new(101, 5, 101);
    rig.Cell(stray, at);

    ReflectionHelpers.Invoke(rig.Sys, "EnsureInitialized");
    ReflectionHelpers.Invoke(
      rig.Sys,
      "SweepColumn",
      3,
      3,
      new[] { ChunkOf(stray, rig.World.Filler.BlockId) }
    );
    rig.Sys.Run();

    Assert.Equal(0, rig.World.Accessor.GetBlock(stray).Id);
  }

  // A chunk holding one block, at pos, when the column swept is the one holding pos at y = 0.
  private static IWorldChunk ChunkOf(BlockPos pos, int id) {
    int size = GlobalConstants.ChunkSize;
    int index = (pos.Y % size * size + pos.Z % size) * size + pos.X % size;
    var data = Substitute.For<IChunkBlocks>();
    var chunk = Substitute.For<IWorldChunk>();
    chunk.Data.Returns(data);
    data.Length.Returns(size * size * size);
    data.ContainsBlock(Arg.Any<int>()).Returns(c => c.Arg<int>() == id);
    data[Arg.Any<int>()].Returns(c => c.Arg<int>() == index ? id : 0);
    return chunk;
  }
}
