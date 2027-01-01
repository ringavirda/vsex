using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cells of a puddling furnace of the mirrored hand, its firebox east of the hearth on a north turn.
/// Every expected position is the drawing's with x negated, then turned; the hearth stands at (0, 16, 0).</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingMirrorFrameTests {
  private static readonly BlockPos Origin = new(0, 16, 0);

  // The hearth of the mirrored hand, its drawn layout reflected across x.
  private static Block MirroredHearthBlock(string side) {
    Block block = TestBlocks.Configure(
      new BlockPuddlingHearth(),
      $"iiex:furnace-puddlinghearthmirror-{side[0]}",
      1,
      ("type", "puddlinghearthmirror"),
      ("side", side)
    );
    var attributes = (JObject)
      BlockPuddlingHearth.Definitions("iiex").Single().ToJson()[
        "attributes"
      ]!.DeepClone();
    foreach (
      JToken offset in (JArray)attributes["multiblockStructure"]!["offsets"]!
    )
      offset["x"] = -(int)offset["x"]!;
    block.Attributes = new JsonObject(attributes);
    return block;
  }

  private static BlockEntityPuddlingFurnace Furnace(
    out TestWorld world,
    string side = "north",
    BlockPos? principal = null
  ) {
    world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var furnace = new BlockEntityPuddlingFurnace {
      Pos = (principal ?? Origin).Copy(),
      Block = MirroredHearthBlock(side),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    return furnace;
  }

  private static BlockEntityPuddlingFirebox Fire(
    TestWorld world,
    BlockPos pos,
    string side = "north"
  ) {
    var fire = new BlockEntityPuddlingFirebox { Pos = pos };
    fire.Block = TestBlocks.Configure(
      new BlockPuddlingFirebox(),
      $"iiex:furnace-puddlingfireboxmirror-{side[0]}",
      2,
      ("type", "puddlingfireboxmirror"),
      ("side", side)
    );
    world.Place(pos, fire.Block, fire);
    world.Attach(fire);
    return fire;
  }

  private static BlockPos At(int x, int y, int z) => Origin.AddCopy(x, y, z);

  private static PuddlingCasingLayout.Row Casing(int x, int y, int z) =>
    PuddlingCasingLayout.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  private static StackFoot.Row Foot(int x, int y, int z) =>
    StackFoot.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  #region Cells

  // Fails when a cased cell, a fire end face or the fire end is taken in the drawn hand.
  [Fact]
  public void The_cased_cells_and_their_faces_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);
    BlockEntityPuddlingFirebox fire = Fire(world, At(2, 0, 0));

    Assert.Equal(At(-1, 0, -2), furnace.CellPos(Casing(1, 0, -2)));
    Assert.Equal(At(3, 1, -1), fire.CellPos(Casing(-3, 1, -1)));
    Assert.Equal("e", fire.FaceOf(Casing(-3, 1, -1)));
    Assert.Equal("n", furnace.FaceOf(Casing(1, 0, -2)));
    var cells = furnace.CasingCells().ToDictionary(c => c.Row, c => c.Cell);
    Assert.Equal(At(3, 1, -1), cells[Casing(-3, 1, -1)]);
    Assert.Equal(At(-1, 2, 0), cells[Casing(1, 2, 0)]);
    Assert.Same(fire, furnace.FirePart);
  }

  // Fails when a cell is turned before it is reflected, or a face of a turned furnace is not turned.
  [Fact]
  public void A_turned_mirrored_furnace_reflects_before_it_turns() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world, "west");
    BlockEntityPuddlingFirebox fire = Fire(world, At(0, 0, -2), "west");

    Assert.Same(fire, furnace.FirePart);
    Assert.Equal(At(-1, 1, -3), fire.CellPos(Casing(-3, 1, -1)));
    Assert.Equal("n", fire.FaceOf(Casing(-3, 1, -1)));
    Assert.Equal(At(-2, 0, 1), furnace.CellPos(Casing(1, 0, -2)));
    Assert.Equal("w", furnace.FaceOf(Casing(1, 0, -2)));
    Assert.Equal(At(-1, 1, 4), furnace.FootCellPos(Foot(4, 1, -1)));
  }

  // Fails when a foot cell, its wall or its kind is taken in the drawn hand.
  [Fact]
  public void The_foot_cells_their_walls_and_kinds_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out _);

    Assert.Equal(At(-4, 1, -1), furnace.FootCellPos(Foot(4, 1, -1)));
    Assert.Equal("w", furnace.FootSide(Foot(4, 1, -1)));
    Assert.Equal("n", furnace.FootSide(Foot(4, 2, -2)));
    Assert.Equal("stackfootcolumntopcornerw", furnace.FootKind(Foot(4, 2, -2)));
  }

  #endregion

  #region Lining

  private static IEnumerable<(int, int, int, string)> Course(
    ILinedPart part,
    int course
  ) =>
    part
      .Lining.CellsOf(course)
      .Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z, c.Side))
      .Order();

  private static IEnumerable<(int, int, int)> Asked(ILinedPart part) =>
    part.Lining.Asked.Select(a => (a.At.X, a.At.Y, a.At.Z)).Order();

  // Fails when the hearth part's courses or the cells asked are the drawn hand's.
  [Fact]
  public void The_hearth_parts_lining_is_reflected() {
    ILinedPart part = Furnace(out _);

    Assert.Equal(
      new[]
      {
        (-1, 1, -2, "n"),
        (-1, 1, 0, "s"),
        (0, 1, -2, "n"),
        (0, 1, 0, "s"),
      },
      Course(part, 1)
    );
    Assert.Equal(
      new[] { (-1, 1, -2), (-1, 1, 0), (-1, 2, -2), (0, 1, -2), (0, 2, -2) },
      Asked(part)
    );
  }

  // Fails when the fire end's courses or the cells asked are the drawn hand's.
  [Fact]
  public void The_fire_ends_lining_is_reflected() {
    TestWorld world = new();
    ILinedPart part = Fire(world, At(2, 0, 0));

    Assert.Equal(
      new[]
      {
        (-1, 1, -2, "n"),
        (-1, 1, -1, "e"),
        (-1, 1, 0, "s"),
        (0, 1, -2, "n"),
        (0, 1, 0, "s"),
        (1, 1, -1, "e"),
      },
      Course(part, 1)
    );
    Assert.Equal(
      new[]
      {
        (-1, 1, -2),
        (-1, 1, -1),
        (-1, 1, 0),
        (-1, 2, -2),
        (0, 1, -2),
        (0, 2, -2),
        (0, 2, 0),
        (1, 1, -2),
        (1, 1, -1),
        (1, 1, 0),
        (1, 2, -2),
        (1, 2, -1),
        (1, 2, 0),
        (-1, 2, 0),
      }.Order(),
      Asked(part)
    );
  }

  // Fails when the foot's corners stand in the drawn hand's cells.
  [Fact]
  public void The_foots_corners_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out _);
    var lining = (LiningFurnace)
      ReflectionHelpers.GetProperty(furnace, "FootLining")!;

    Assert.Equal(
      new[]
      {
        (-4, 1, -2, "east", "south"),
        (-4, 1, 0, "east", "north"),
        (-4, 2, -2, "east", "south"),
        (-4, 2, 0, "east", "north"),
      },
      lining
        .Corners.Select(c =>
          (c.At.X, c.At.Y, c.At.Z, c.First.Code, c.Second.Code)
        )
        .Order()
    );
  }

  // Fails when a hearth answers for the foot of the other hand, or the mirrored foot is not asked.
  [Fact]
  public void A_foot_cell_is_asked_by_the_hearth_of_its_own_hand() {
    var mirrored = new TestWorld();
    mirrored.Place(Origin, MirroredHearthBlock("north"));
    var drawn = new TestWorld();
    drawn.Place(Origin, PuddlingBed.Furnace(new TestWorld()).Block);

    Assert.Equal(
      Origin,
      LiningCourse.At(mirrored.Accessor, At(-3, 1, -2))?.Hearth
    );
    Assert.Null(LiningCourse.At(mirrored.Accessor, At(3, 1, -2)));
    Assert.Equal(Origin, LiningCourse.At(drawn.Accessor, At(3, 1, -2))?.Hearth);
    Assert.Null(LiningCourse.At(drawn.Accessor, At(-3, 1, -2)));
  }

  #endregion

  #region Chimney

  private const string RingCode = "iiex:hoopedbrick-thin-fire-n";

  // Seven ring courses from y 3 round the bore at x -3, z -1, a flue in each, and the top over them.
  private static Dictionary<BlockPos, Block> Chimney() {
    Block ring = TestBlocks.Configure(new Block(), RingCode, 960);
    Block top = TestBlocks.Configure(
      new BlockPuddlingTop(),
      "iiex:furnace-puddlingtop-n",
      963,
      ("side", "north")
    );
    var cells = new Dictionary<BlockPos, Block>();
    for (int y = 3; y <= 9; y++) {
      for (int x = -4; x <= -2; x++)
        for (int z = -2; z <= 0; z++)
          cells[At(x, y, z)] = ring;
      cells[At(-3, y, -1)] = FurnaceLayoutRig.Flue("tier1");
    }
    cells[At(-3, 10, -1)] = top;
    return cells;
  }

  // Fails when the chimney is read over the drawn hand's bore.
  [Fact]
  public void The_chimney_is_read_over_the_reflected_bore() {
    Dictionary<BlockPos, Block> cells = Chimney();
    var air = new Block { BlockId = 0, Code = new AssetLocation("game:air") };

    PuddlingChimney.Reading read = PuddlingChimney.Read(
      at => cells.GetValueOrDefault(at, air),
      Origin,
      "north",
      _ => true,
      mirrored: true
    );

    Assert.Empty(read.Missing);
    Assert.Equal(At(-3, 9, -1), read.StackTop);
    Assert.Equal(At(-3, 10, -1), read.Top);
  }

  // Fails when the bore that owns a top is the drawn hand's.
  [Fact]
  public void A_top_in_the_reflected_bore_alone_is_the_furnaces() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);
    Block top = Chimney()[At(-3, 10, -1)];
    world.Place(At(-3, 30, -1), top);
    world.Place(At(3, 30, -1), top);

    Assert.True(furnace.OwnsCell(At(-3, 30, -1)));
    Assert.False(furnace.OwnsCell(At(3, 30, -1)));
  }

  // Fails when the chimney is read without the hand, or the chunks asked for are the drawn ring's.
  [Fact]
  public void The_whole_chimney_stays_the_furnaces_with_a_chunk_of_it_unloaded() {
    // East of x 32, so the mirrored ring lies in one chunk and the drawn hand's in the next.
    BlockPos principal = At(33, 0, 0);
    BlockEntityPuddlingFurnace furnace = Furnace(
      out TestWorld world,
      principal: principal
    );
    BlockPos East(int x, int y, int z) => principal.AddCopy(x, y, z);
    foreach ((BlockPos pos, Block block) in Chimney())
      if (block is not BlockPuddlingTop)
        world.Place(pos.AddCopy(33, 0, 0), block);
    var top = new BlockEntityPuddlingTop {
      Pos = East(-3, 10, -1),
      Block = Chimney()[At(-3, 10, -1)],
    };
    world.Place(top.Pos, top.Block, top);
    world.Attach(top);

    Assert.True(furnace.OwnsCell(East(-4, 6, -2)));
    Assert.False(furnace.OwnsCell(East(4, 6, -2)));

    world.UnloadChunkAt(East(-3, 3, -2));

    Assert.True(furnace.OwnsCell(East(-4, 6, -2)));
  }

  #endregion

  #region Courses

  private static TestWorld Hearth(string side = "north") {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.Place(Origin, MirroredHearthBlock(side));
    for (int y = 1; y <= 3; y++)
      world.PlaceFiller(At(0, y, 0), principal: Origin);
    return world;
  }

  // Fails when no mirrored frame is tried for a bore.
  [Fact]
  public void A_course_is_found_round_the_reflected_bore() {
    TestWorld world = Hearth();

    var found = PuddlingCourse.At(world.Accessor, At(-2, 4, -1));

    Assert.Equal(Origin, found?.Principal);
    Assert.Equal(At(-3, 4, -1), found?.Ring.Bore);
    Assert.Null(PuddlingCourse.At(world.Accessor, At(2, 4, -1)));
  }

  // Fails when the courses under a top are counted for a hearth of another frame.
  [Fact]
  public void A_hearth_of_another_turn_has_no_course_on_the_north_bore() {
    TestWorld world = Hearth("west");

    Assert.Null(PuddlingCourse.At(world.Accessor, At(-2, 4, -1)));
    Assert.Null(PuddlingCourse.CoursesUnder(world.Accessor, At(-3, 8, -1)));
  }

  // Fails when no mirrored frame is tried, or a mirrored hearth answers for the drawn bore.
  [Fact]
  public void The_courses_under_a_top_are_counted_in_the_reflected_bore() {
    TestWorld world = Hearth();

    Assert.Equal(5, PuddlingCourse.CoursesUnder(world.Accessor, At(-3, 8, -1)));
    Assert.Null(PuddlingCourse.CoursesUnder(world.Accessor, At(3, 8, -1)));
  }

  // Fails when the ring is taken round the drawn hand's bore.
  [Fact]
  public void The_ring_stands_round_the_reflected_bore() {
    TestWorld world = Hearth();

    CourseRing? ring = PuddlingCourse.RingAt(
      world.Accessor,
      Origin,
      At(-4, 4, -2)
    );

    Assert.Equal(At(-3, 4, -1), ring?.Bore);
    Assert.Null(PuddlingCourse.RingAt(world.Accessor, Origin, At(4, 4, -2)));
  }

  // Fails when a redraw walks the drawn hand's ring.
  [Fact]
  public void A_redraw_reaches_the_ring_round_the_reflected_bore() {
    TestWorld world = Hearth();
    Block Hooped(string kind, string side, int id) {
      Block block = TestBlocks.Configure(
        new BlockHoopedBrick(),
        $"iiex:hoopedbrick-{kind}-red-{side}",
        id
      );
      world.Register(block);
      return block;
    }
    Block face = Hooped("face", "n", 970);
    Hooped("corner", "n", 971);
    Hooped("corner", "w", 972);
    world.Place(At(-2, 4, -2), face);
    world.Place(At(-4, 4, -2), face);

    PuddlingCourse.Redraw(world.World, Origin, world.GetBlock(Origin));

    Assert.Equal(
      "iiex:hoopedbrick-corner-red-n",
      world.GetBlock(At(-2, 4, -2)).Code.ToString()
    );
    Assert.Equal(
      "iiex:hoopedbrick-corner-red-w",
      world.GetBlock(At(-4, 4, -2)).Code.ToString()
    );
  }

  #endregion

  #region Flame and light

  // Fails when a lick or the grate's plan is not reflected.
  [Fact]
  public void The_flame_and_the_grate_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out _);

    FlameLick lick = furnace.BridgeLicks.First();

    Assert.Equal((1.8, 2.08, -0.7), (lick.Min.X, lick.Min.Y, lick.Min.Z));
    Assert.Equal((2.0, 2.2, -0.3), (lick.Max.X, lick.Max.Y, lick.Max.Z));
    Assert.Equal((-1.6f, -0.8f), (lick.MinVelocity.X, lick.MaxVelocity.X));
    Assert.Equal(
      (1.78125, -1.0, 3.0, 0.0),
      ((double, double, double, double))
        ReflectionHelpers.Invoke(furnace, "GratePlan", new Vec3i())!
    );
  }

  // A molten bath behind an open main door, so the hearth's glow is lit.
  private static BlockEntityPuddlingFurnace Glowing(out TestWorld world) {
    BlockEntityPuddlingFurnace furnace = Furnace(out world);
    Assert.True(furnace.Hearth.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(furnace.Hearth.TryChargePig(row));
    Assert.True(furnace.Hearth.MeltDown(1f));
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);
    furnace.ToggleMain();
    Assert.True(furnace.LitGlow > 0);
    return furnace;
  }

  // Fails when a lit cell is read back in the drawn hand.
  [Fact]
  public void The_glow_lights_the_reflected_bed() {
    BlockEntityPuddlingFurnace furnace = Glowing(out TestWorld world);
    var hearth = (BlockPuddlingHearth)furnace.Block;
    byte Light(BlockPos cell) =>
      hearth.GetFillerLightHsv(world.Accessor, Origin, cell, null)[2];

    Assert.Equal(furnace.LitGlow, Light(At(-1, 0, -1)));
    Assert.Equal(furnace.LitGlow, Light(At(-1, 1, -1)));
    Assert.Equal(0, Light(At(1, 0, -1)));
  }

  // Fails when a relight exchanges the drawn hand's cells.
  [Fact]
  public void The_relight_exchanges_the_reflected_bed_cells() {
    Glowing(out TestWorld world);

    foreach (int y in new[] { 0, 1 }) {
      world.Accessor.Received().ExchangeBlock(Arg.Any<int>(), At(-1, y, -1));
      world
        .Accessor.DidNotReceive()
        .ExchangeBlock(Arg.Any<int>(), At(1, y, -1));
    }
  }

  // Fails when a removed hearth takes the light from the drawn hand's cells.
  [Fact]
  public void A_removed_hearth_puts_out_the_reflected_bed_cells() {
    BlockEntityPuddlingFurnace furnace = Glowing(out TestWorld world);

    furnace.OnBlockRemoved();

    foreach (int y in new[] { 0, 1 }) {
      world
        .Accessor.Received()
        .RemoveBlockLight(Arg.Any<byte[]>(), At(-1, y, -1));
      world
        .Accessor.DidNotReceive()
        .RemoveBlockLight(Arg.Any<byte[]>(), At(1, y, -1));
    }
  }

  #endregion

  #region Pull

  // Fails when the pull is asked for at the drawn hand's cell.
  [Fact]
  public void The_pull_is_asked_at_the_reflected_cell() {
    TestLang.Init();
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);
    Block pull = TestBlocks.Configure(
      new BlockPuddlingPull(),
      "iiex:furnace-puddlingpull-n",
      964,
      ("side", "north")
    );
    world.Place(At(-3, 1, 1), pull);
    world.Place(At(3, 1, 1), pull);
    string? Reason(BlockPos at) =>
      (string?)ReflectionHelpers.Invoke(furnace, "UnfinishedReason", at);

    Assert.Equal(Lang.Get(IiexLang.PuddlingNochain), Reason(At(-3, 1, 1)));
    Assert.Null(Reason(At(3, 1, 1)));
  }

  #endregion

  #region Foot

  private static Item Iron(TestWorld world, string code) {
    Item item = world.RegisterItem(code);
    item.MaxStackSize = 64;
    return item;
  }

  private static string CodeAt(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).Code.ToString();

  private static string FootCode(string kind, string side, string brick) =>
    StackFoot.CodeFor(kind, side, StackFoot.KindOf(kind).LastFit, brick);

  // Fails when a fit reads or places a foot cell as its drawn kind.
  [Fact]
  public void The_foot_is_ironed_by_hand_to_completion() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);
    CasingRig.SeatFoot(world, furnace, false);
    Item plates = Iron(world, "iiex:castplate-casing");
    Item stay = Iron(world, "iiex:castbuckstay");
    Item bolt = Iron(world, CasingFit.BoltCode);
    Item wrench = world.RegisterItem("game:wrench-iron");
    wrench.Durability = 100;
    wrench.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    TestPlayer player = world.Player();
    player.HoldOffHand(new ItemStack(wrench));
    player.Hotbar[1].Itemstack = new ItemStack(bolt, 64);

    void Fit(Item iron, int x, int y, int z) {
      player.ActiveSlot.Itemstack = new ItemStack(iron, 64);
      Assert.True(
        CasingFit.TryFit(
          world.World,
          player.ActiveSlot,
          player.Player,
          new BlockSelection { Position = At(x, y, z) },
          false,
          out string failure,
          out _
        ),
        $"{x} {y} {z}: {failure}"
      );
    }

    Assert.False(furnace.FootComplete);
    Fit(plates, -3, 2, -2);
    Fit(plates, -4, 2, -1);
    Fit(plates, -3, 2, 0);
    foreach (int x in new[] { -2, -4 })
      foreach (int z in new[] { -2, 0 })
        Fit(stay, x, 0, z);

    Assert.True(furnace.FootComplete);
    Assert.Equal(
      FootCode("stackfootcolumntopcornerw", "n", "fire"),
      CodeAt(world, At(-4, 2, -2))
    );
    Assert.Equal(
      FootCode("stackfootframe", "w", "tier1"),
      CodeAt(world, At(-4, 2, -1))
    );
  }

  // Fails when a fitted foot is read or seated as the drawn kinds.
  [Fact]
  public void A_fitted_foot_is_seated_in_the_reflected_kinds() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);

    CasingRig.SeatFoot(world, furnace, true);

    Assert.Equal(
      FootCode("stackfootcolumntopcornerw", "n", "fire"),
      CodeAt(world, At(-4, 2, -2))
    );
    Assert.True(furnace.FootComplete);
  }

  #endregion
}
