using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;
using MissingCell = ExpandedLib.Structures.BlockEntityMultiblockStructure.MissingCell;

namespace IronIndustryExpanded.Tests;

/// <summary>The chimney over a puddling hearth, as the furnace reads it: the alpha 1 form, seven thin hooped
/// courses with the bore open and the old top built on them, and ring and flue courses under the chimney top.</summary>
public class PuddlingChimneyTests {
  private static ExpandedLib.Definitions.ExBlockDef Def() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  private static IEnumerable<(int X, int Z)> RingColumns() =>
    from x in new[] { 2, 3, 4 }
    from z in new[] { -2, -1, 0 }
    where (x, z) != (3, -1)
    select (x, z);

  private sealed record Standing(
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig,
    BlockEntityStackDamper Top
  ) {
    public float Height =>
      (float)ReflectionHelpers.GetProperty(Furnace, "StackHeightMetres")!;

    public List<MissingCell> Missing() {
      var cells = new List<MissingCell>();
      Furnace.IncompleteBlockCount(cells.Add);
      return cells;
    }

    public void Put(int x, int y, int z, string code) =>
      Rig.World.Place(
        Rig.Cell(x, y, z),
        TestBlocks.Configure(new Block(), code, 961)
      );

    public void Clear(int x, int y, int z) =>
      Rig.World.Accessor.SetBlock(0, Rig.Cell(x, y, z));

    public bool Owns(int x, int y, int z) =>
      Furnace.OwnsCell(Rig.Cell(x, y, z));
  }

  // Nine hooped courses, 11 m, round a flue block each.
  private static Standing Whole(bool built = true) {
    TestLang.Init();
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      Def(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    BlockEntityPuddlingTop top = SeatChimney(rig, "north", 9, 9);
    if (!built) {
      var rcc = (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          top.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!;
      rcc.CurrentCompletedStage = rcc.Stages.Length - 2;
    }
    return new(furnace, rig, top);
  }

  [Fact]
  // Fails when the layout draws a ring course over y 3 or the old top (mutant: a layer 4 ring cell added).
  public void The_layout_draws_the_lowest_ring_course_alone() {
    var cells = LayoutOf(Def());

    Assert.Equal(
      RingColumns().Count(),
      cells.Count(c => c.Value == IiexCodes.PuddlingRing)
    );
    Assert.All(
      cells.Where(c => c.Value == IiexCodes.PuddlingRing),
      c => Assert.Equal(3, c.Key.Y)
    );
    Assert.Equal(3, cells.Keys.Max(c => c.Y));
  }

  [Fact]
  // Fails when the walk names the chimney while the lowest course is not laid (mutant: the early return given the
  // missing line).
  public void An_unlaid_lowest_course_is_named_by_the_layout_alone() {
    Standing standing = Whole();
    standing.Clear(2, 3, -2);

    MissingCell cell = Assert.Single(standing.Missing());
    Assert.Null(cell.Reason);
    Assert.Equal(standing.Rig.Cell(2, 3, -2), cell.At);
  }

  [Fact]
  // Fails when a tree without the key reads no stack (mutant: GetInt's default 0).
  public void A_saved_tree_without_a_height_reads_eleven_metres() {
    Standing standing = Whole();
    var tree = new TreeAttribute();
    standing.Furnace.ToTreeAttributes(tree);
    tree.RemoveAttribute("stackMetres");
    standing.Rig.World.UnloadChunkAt(standing.Rig.Cell(3, 3, -2));

    standing.Furnace.FromTreeAttributes(tree, standing.Rig.World.World);
    ReflectionHelpers.Invoke(standing.Furnace, "ScanForOutlets");

    Assert.Equal(11f, standing.Height);
  }

  [Fact]
  // Fails when a whole walk on the server leaves the saved height (mutant: the _stackMetres write dropped).
  public void The_server_reads_the_height_off_the_chimney_and_saves_it() {
    Standing standing = Whole();
    var tree = new TreeAttribute();
    standing.Furnace.ToTreeAttributes(tree);
    tree.SetInt("stackMetres", 9);
    standing.Furnace.FromTreeAttributes(tree, standing.Rig.World.World);
    Assert.Equal(9f, standing.Height);

    standing.Missing();

    var saved = new TreeAttribute();
    standing.Furnace.ToTreeAttributes(saved);
    Assert.Equal(11, saved.GetInt("stackMetres"));
  }

  [Fact]
  // Fails when the ring and flue are not the furnace's (mutant: the Chimney clause dropped from
  // OwnsBeyondLayout), or a walk that meets an unloaded column forgets the last (mutant: ChimneyLoaded always true).
  public void The_ring_and_flue_of_a_whole_chimney_are_the_furnaces() {
    Standing standing = Whole();

    Assert.True(standing.Owns(2, 6, -2));
    Assert.True(standing.Owns(4, 9, 0));
    Assert.True(standing.Owns(3, 11, -1));
    Assert.False(standing.Owns(5, 6, -1));

    standing.Rig.World.UnloadChunkAt(standing.Rig.Cell(3, 3, -2));

    Assert.True(standing.Owns(2, 6, -2));
  }

  [Fact]
  // Fails when the top is the furnace's only once the chimney is whole (mutant: the top clause dropped from
  // OwnsBeyondLayout): an unfinished part finds no anchor.
  public void An_unfinished_top_is_already_the_furnaces() {
    Standing standing = Whole(built: false);

    Assert.True(standing.Owns(3, 12, 1));
    Assert.True(standing.Owns(3, 12, -1));
    Assert.False(standing.Owns(2, 6, -2));
  }

  [Fact]
  // Fails when a placed hearth saves no mark (mutant: OnBlockPlaced leaves _lined), or a tree without the key
  // reads as placed since.
  public void A_hearth_placed_now_saves_the_mark_and_an_older_tree_has_none() {
    Standing standing = Whole();
    var tree = new TreeAttribute();
    standing.Furnace.ToTreeAttributes(tree);
    Assert.False(tree.GetBool("lined"));

    standing.Furnace.OnBlockPlaced();
    standing.Furnace.ToTreeAttributes(tree);
    Assert.True(tree.GetBool("lined"));

    tree.RemoveAttribute("lined");
    standing.Furnace.FromTreeAttributes(tree, standing.Rig.World.World);
    standing.Furnace.ToTreeAttributes(tree);
    Assert.False(tree.GetBool("lined"));
  }

  #region Ring and flue

  private const string Red = "iiex:hoopedbrick-thin-red-n";
  private const string Fire = "iiex:hoopedbrick-thin-fire-n";
  private const string Bare = "game:claybricks-good-fire";

  private static Standing New(
    int courses = 7,
    int ring = 7,
    string brick = Fire,
    string side = "north"
  ) {
    TestLang.Init();
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      Def(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      side,
      complete: false
    );
    return new(furnace, rig, SeatChimney(rig, side, courses, ring, brick));
  }

  private static void Ring(Standing standing, int y, string code) {
    foreach ((int x, int z) in RingColumns())
      standing.Put(x, y, z, code);
  }

  private static void SetFlue(
    Standing standing,
    int y,
    string brick = "tier1",
    string orientation = "ud"
  ) =>
    standing.Rig.World.Place(
      standing.Rig.Cell(3, y, -1),
      Flue(brick, orientation)
    );

  private static void AssertLacks(
    Standing standing,
    string reason,
    int x,
    int y,
    int z
  ) {
    MissingCell cell = Assert.Single(
      standing.Missing(),
      c => c.Reason is not null
    );
    Assert.Equal(reason, cell.Reason);
    Assert.Equal(standing.Rig.Cell(x, y, z), cell.At);
  }

  private static void AssertWhole(Standing standing, int courses) {
    Assert.Equal(
      "",
      string.Join(
        ";",
        standing
          .Missing()
          .Select(c => $"{c.At} {c.Actual?.Code} {c.Wanted} {c.Reason}")
      )
    );
    Assert.Equal(courses + 2f, standing.Height);
  }

  public static IEnumerable<object[]> WholeChimneys() =>
    from side in new[] { "north", "east", "south", "west" }
    from courses in new[] { 7, 14 }
    from ring in new[] { 1, 3, courses }
    from brick in new[] { Red, "iiex:bandedbrick-thin-red-n" }
    select new object[] { side, courses, ring, brick };

  // A furnace with the chimney taken off its foot and whatever is named put back: ring courses, then flue blocks.
  private static Standing Unfinished(
    int ring,
    int flues,
    string brick = Red,
    string side = "north"
  ) {
    Standing standing = New(side: side);
    for (int y = 3; y <= 12; y++)
      foreach (int x in new[] { 2, 3, 4 })
        foreach (int z in new[] { -2, -1, 0, 1 })
          standing.Clear(x, y, z);
    for (int y = 3; y < 3 + ring; y++)
      Ring(standing, y, brick);
    for (int y = 3; y < 3 + flues; y++)
      SetFlue(standing, y);
    return standing;
  }

  // The outline and the list both name flue blocks at each of the levels, and the top over the last.
  private static void AssertGhost(Standing standing, int[] flues, int top) {
    var attributes = new JsonObject(
      (JObject)
        DefinitionLayouts.Resolved(
          BlockPuddlingTop.Definitions("iiex").Single()
        )["attributes"]!
    );
    foreach (
      Block part in standing.Rig.World.World.SearchBlocks(
        new AssetLocation("iiex:furnace-puddlingtop-*")
      )
    )
      part.Attributes = attributes;
    standing.Furnace.Api = standing.Rig.World.ClientApi;
    var outline = standing.Furnace.IncompleteOutline();
    BlockEntityMultiblockStructure.MissingTally tally =
      standing.Furnace.TallyMissing(out _);

    Assert.Equal(
      flues.Append(top).Select(y => standing.Rig.Cell(3, y, -1)),
      outline
        .Select(c => c.At)
        .Where(at =>
          at.X == standing.Rig.Cell(3, 0, -1).X
          && at.Z == standing.Rig.Cell(3, 0, -1).Z
          && at.Y <= standing.Rig.Cell(3, top, -1).Y
        )
        .OrderBy(at => at.Y)
    );
    Assert.Equal(
      standing.Rig.Cell(3, top, -1),
      Assert.Single(outline, c => c.Principal).At
    );
    Assert.Contains(
      outline,
      c => c.At.Equals(standing.Rig.Cell(3, top, 1)) && !c.Principal
    );
    Assert.Equal(
      flues.Length,
      tally.ByCode.GetValueOrDefault(
        new AssetLocation("iiex:flue-straight-tier1-ud")
      )
    );
    MissingCell cap = Assert.Single(tally.Reasoned);
    Assert.Equal(Lang.Get(IiexLang.PuddlingNotop), cap.Reason);
    Assert.Equal(standing.Rig.Cell(3, top, -1), cap.At);
  }

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  // Fails when the least chimney is not drawn whole over a bare foot (mutants: lowest one course short; an early
  // return while the lowest ring course is not laid), or a turned hearth draws it elsewhere.
  public void A_bare_foot_shows_the_least_chimney(string side) {
    Standing standing = Unfinished(0, 0, side: side);

    AssertGhost(standing, [3, 4, 5, 6, 7, 8, 9], 10);
    Assert.Equal(
      RingColumns().Select(c => standing.Rig.Cell(c.X, 3, c.Z)).ToHashSet(),
      standing
        .Missing()
        .Where(c => c.Wanted.ToString() == IiexCodes.PuddlingRing)
        .Select(c => c.At)
        .ToHashSet()
    );
  }

  [Theory]
  [InlineData(1, 0, Red, new[] { 3, 4, 5, 6, 7, 8, 9 }, 10)]
  [InlineData(5, 0, Fire, new[] { 7, 8, 9 }, 10)]
  [InlineData(9, 0, Red, new[] { 3, 4, 5, 6, 7, 8, 9, 10, 11 }, 12)]
  [InlineData(9, 0, Fire, new[] { 11 }, 12)]
  [InlineData(14, 0, Fire, new[] { 16 }, 17)]
  [InlineData(3, 5, Red, new[] { 8, 9 }, 10)]
  [InlineData(1, 7, Red, new int[0], 10)]
  [InlineData(1, 10, Red, new int[0], 13)]
  [InlineData(1, 14, Red, new int[0], 17)]
  // Fails when a ring laid higher (mutant: ringTop left out of last) or a flue going on (mutant: standing left out
  // of last) does not move the top, or the top is drawn at one height (mutant: over at lowest + 1).
  public void What_stands_moves_the_ghost(
    int ring,
    int flues,
    string brick,
    int[] lacking,
    int top
  ) => AssertGhost(Unfinished(ring, flues, brick), lacking, top);

  [Fact]
  // Fails when a gap ends the flue that stands over it (mutant: the scan for standing broken at the first gap).
  public void A_gap_under_standing_flue_blocks_is_named_and_the_top_goes_over_them() {
    Standing standing = Unfinished(1, 10);
    standing.Clear(3, 6, -1);

    Assert.Equal(
      new[]
      {
        (
          standing.Rig.Cell(3, 6, -1),
          Lang.Get(IiexLang.PuddlingNoshaftflue, 4)
        ),
        (standing.Rig.Cell(3, 13, -1), Lang.Get(IiexLang.PuddlingNotop)),
      },
      standing
        .Missing()
        .Where(c => c.At.Y >= standing.Rig.Cell(3, 3, -1).Y)
        .Select(c => (c.At, c.Reason!))
    );
  }

  [Fact]
  // Fails when a cell short of a brick under an ironed course is named as a bare one (mutant: the reason given to
  // an empty cell).
  public void An_empty_ring_cell_is_counted_by_its_block() {
    Standing standing = New(7, 4);
    standing.Clear(2, 4, -2);

    MissingCell cell = Assert.Single(standing.Missing());
    Assert.Null(cell.Reason);
    Assert.Equal(IiexCodes.PuddlingRing, cell.Wanted.ToString());
    Assert.Equal(standing.Rig.Cell(2, 4, -2), cell.At);
  }

  [Fact]
  // Fails when the lowest course's bore is named by the layout and by the walk (mutant: the FootCourse test dropped
  // from FlueLack).
  public void A_block_in_the_lowest_bore_is_named_once() {
    Standing standing = New(7, 1);
    standing.Put(3, 3, -1, "game:slate-gray");

    Assert.Equal(
      standing.Rig.Cell(3, 3, -1),
      Assert.Single(standing.Missing()).At
    );
  }

  [Fact]
  // Fails when a flue block over the top raises the chimney (mutant: topped never set).
  public void A_flue_block_over_a_standing_top_changes_nothing() {
    Standing standing = New(7, 1);
    SetFlue(standing, 14);

    AssertWhole(standing, 7);
  }

  [Theory]
  [MemberData(nameof(WholeChimneys))]
  // Fails when the walk stops at nine courses (mutant: MaxCourses 9), or counts the ring alone (mutant: the walk
  // breaks over ringTop).
  public void A_chimney_of_ring_and_flue_courses_is_whole(
    string side,
    int courses,
    int ring,
    string brick
  ) {
    Standing standing = New(courses, ring, brick, side);

    AssertWhole(standing, courses);
    ReflectionHelpers.Invoke(standing.Furnace, "ScanForOutlets");
    Assert.Same(standing.Top, standing.Furnace.Damper);
  }

  [Theory]
  [InlineData(6)]
  [InlineData(15)]
  // Fails when either limit is one off (mutants: MinCourses 6, MaxCourses 15).
  public void Six_or_fifteen_courses_are_not_whole(int courses) {
    Standing standing = New(courses, 3);

    if (courses < 7)
      AssertLacks(standing, Lang.Get(IiexLang.PuddlingNotop), 3, 10, -1);
    else
      AssertLacks(standing, Lang.Get(IiexLang.PuddlingToohigh), 3, 17, -1);
  }

  [Theory]
  [InlineData(4)]
  [InlineData(9)]
  // Fails when only the last ring course is asked for its flue block (mutant: the flue test from ringTop up).
  public void A_common_ring_wants_a_flue_block_in_every_course(int y) {
    Standing standing = New(7, 7, Red);
    standing.Clear(3, y, -1);

    AssertLacks(
      standing,
      Lang.Get(IiexLang.PuddlingNoshaftflue, y - 2),
      3,
      y,
      -1
    );
  }

  [Fact]
  // Fails when an open ring still wants its flue blocks (mutant: open always false), or its last course does not
  // (mutant: y < ringTop dropped).
  public void A_fire_ring_wants_one_flue_block_in_its_last_course() {
    Standing standing = New();
    for (int y = 3; y < 9; y++)
      standing.Clear(3, y, -1);

    AssertWhole(standing, 7);

    standing.Clear(3, 9, -1);

    AssertLacks(standing, Lang.Get(IiexLang.PuddlingNoshaftflue, 7), 3, 9, -1);
  }

  [Fact]
  // Fails when one ring brick decides for the course (mutant: the open test on the first column alone).
  public void Red_courses_over_fire_ones_keep_their_flue_blocks() {
    Standing standing = New(7, 5);
    Ring(standing, 6, Red);
    Ring(standing, 7, Red);
    for (int y = 3; y < 6; y++)
      standing.Clear(3, y, -1);

    AssertWhole(standing, 7);

    standing.Put(4, 5, 0, Red);
    AssertLacks(standing, Lang.Get(IiexLang.PuddlingNoshaftflue, 3), 3, 5, -1);

    standing.Put(4, 5, 0, Fire);
    standing.Clear(3, 6, -1);
    Assert.Contains(
      standing.Missing(),
      c => c.At.Equals(standing.Rig.Cell(3, 6, -1))
    );
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  // Fails when the foot's bore takes a flue block (mutant: the layers' A given the foot bore code).
  public void A_flue_block_in_the_foot_is_refused(int y) {
    Standing standing = New();
    SetFlue(standing, y);

    Assert.Contains(
      standing.Missing(),
      c => c.At.Equals(standing.Rig.Cell(3, y, -1))
    );
  }

  [Theory]
  [InlineData("red")]
  [InlineData("fire")]
  // Fails when a flue block of any brick counts (mutant: the _flue match dropped).
  public void A_flue_block_of_a_common_brick_is_named(string brick) {
    Standing standing = New(7, 1);
    SetFlue(standing, 6, brick);

    AssertLacks(standing, Lang.Get(IiexLang.PuddlingFluebrick), 3, 6, -1);
  }

  [Theory]
  [InlineData("tier1")]
  [InlineData("red")]
  // Fails when a level flue counts as a course (mutant: any BlockBrickFlue taken for upright).
  public void A_level_flue_in_the_ring_is_no_flue_block(string brick) {
    Standing standing = New();
    SetFlue(standing, 4, brick, "ns");

    AssertLacks(standing, Lang.Get(IiexLang.PuddlingNoshaftflue, 2), 3, 4, -1);
  }

  [Fact]
  // Fails when a top standing over a gap names itself (mutant: the loop over the higher tops dropped).
  public void A_flue_block_out_of_the_shaft_is_named_and_set_again() {
    Standing standing = New(14, 1);
    standing.Clear(3, 10, -1);

    AssertLacks(standing, Lang.Get(IiexLang.PuddlingNoshaftflue, 8), 3, 10, -1);

    SetFlue(standing, 10);
    AssertWhole(standing, 14);
  }

  [Fact]
  // Fails when a bare course under an ironed one is passed (mutant: the ring course loop dropped).
  public void A_bare_course_inside_the_ring_is_named() {
    Standing standing = New(7, 4);
    Ring(standing, 4, Bare);

    List<MissingCell> missing = standing.Missing();
    Assert.All(
      missing,
      c => Assert.Equal(Lang.Get(IiexLang.PuddlingNoringcourse), c.Reason)
    );
    Assert.Equal(
      RingColumns().Select(c => standing.Rig.Cell(c.X, 4, c.Z)).ToHashSet(),
      missing.Select(c => c.At).ToHashSet()
    );
  }

  [Fact]
  // Fails when eight bricks end the chimney or count as ring (mutant: a full course of any brick raises ringTop).
  public void Bricks_closed_round_a_flue_block_over_the_ring_change_nothing() {
    Standing standing = New(9, 3);
    Ring(standing, 6, Bare);
    standing.Put(2, 8, -2, "game:slate-gray");
    standing.Put(3, 13, -1, "game:slate-gray");
    SetFlue(standing, 7);
    standing.Rig.World.Place(standing.Rig.Cell(4, 9, -1), Flue("tier1", "we"));

    AssertWhole(standing, 9);
  }

  [Fact]
  // Fails when a flue course closed in on all eight sides ends the chimney (mutant: the walk breaks at a course
  // over ringTop with its eight cells taken).
  public void A_roof_closed_round_the_flue_later_changes_nothing() {
    Standing standing = Hot(14, 1);
    float open = Settles(standing, true);

    Ring(standing, 8, Bare);
    Ring(standing, 9, "game:slate-gray");

    AssertWhole(standing, 14);
    Assert.Equal(open, Settles(standing, true));
  }

  [Fact]
  // Fails when the walk asks for open air over the top (mutant: the cell over the raised damper wanted empty).
  public void A_slab_and_tiles_over_the_plate_change_nothing() {
    Standing standing = Hot(9, 3);
    float open = Settles(standing, true);

    standing.Put(3, 14, -1, "game:slantedroofing-clay-slab");
    standing.Put(2, 12, -1, "game:slantedroofing-clay-north-free");
    standing.Put(4, 12, -1, "game:slantedroofing-clay-north-free");
    standing.Put(3, 12, -2, "game:slantedroofing-clay-north-free");

    AssertWhole(standing, 9);
    Assert.Equal(open, Settles(standing, true));
  }

  [Fact]
  // Fails when a ring short of a brick ends the chimney (mutant: the count broken at a course over ringTop).
  public void A_ring_short_of_a_brick_at_its_end_is_a_flue_course() {
    Standing standing = New(7, 3);
    standing.Clear(2, 5, -2);

    AssertWhole(standing, 7);
  }

  [Fact]
  // Fails when the top's side or stages are not asked (mutants: the side test and built(over) dropped).
  public void A_top_turned_another_way_or_unfinished_is_not_the_top() {
    Standing standing = New();
    var rcc = (ExpandedLib.Blocks.ExRightClickConstruction)
      ReflectionHelpers.GetField(
        standing.Top.GetBehavior<ExpandedLib.Blocks.ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 2;

    MissingCell unfinished = Assert.Single(standing.Missing());
    Assert.True(unfinished.Unfinished);
    Assert.Null(unfinished.Reason);
    Assert.Equal(standing.Rig.Cell(3, 10, -1), unfinished.At);

    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
    AssertWhole(standing, 7);

    standing.Top.Block = TestBlocks.Configure(
      new BlockPuddlingTop(),
      "iiex:furnace-puddlingtop-e",
      976,
      ("side", "e")
    );
    standing.Rig.World.Place(
      standing.Top.Pos,
      standing.Top.Block,
      standing.Top
    );
    Assert.Contains(
      standing.Missing(),
      c => c.Reason == Lang.Get(IiexLang.PuddlingNotop)
    );
  }

  [Fact]
  // Fails when the new top is not the furnace's before the chimney is whole (mutant: the BlockPuddlingTop
  // clause dropped from OwnsBeyondLayout).
  public void A_new_top_is_the_furnaces_and_so_is_a_whole_ring_and_flue() {
    Standing standing = New(9, 3);

    Assert.True(standing.Owns(2, 4, -2));
    Assert.True(standing.Owns(3, 11, -1));

    standing.Clear(3, 8, -1);

    Assert.True(standing.Owns(3, 12, -1));
    Assert.True(standing.Owns(3, 12, 1));
    Assert.False(standing.Owns(2, 4, -2));
  }

  [Fact]
  // Fails when the height is not read again off a standing chimney (mutant: the _stackMetres write on the first
  // reading alone).
  public void A_course_added_cold_raises_the_stack_at_once() {
    Standing standing = New(7, 1);
    AssertWhole(standing, 7);

    standing.Rig.World.Accessor.SetBlock(0, standing.Top.Pos);
    SetFlue(standing, 10);
    SeatTop(standing.Rig, "north", 8).Hang(1, 10);

    AssertWhole(standing, 8);
  }

  [Theory]
  [InlineData(7, 1447f, 954f)]
  [InlineData(9, 1471f, 983f)]
  [InlineData(14, 1471f, 1043f)]
  // Fails when the stack is not C + 2 m (mutant: Metres = last - 1).
  public void The_chimney_settles_the_heat_of_its_height(
    int courses,
    float open,
    float shut
  ) {
    foreach (int ring in new[] { 1, 5 }) {
      Standing standing = Hot(courses, ring);

      Assert.Equal(open, Settles(standing, true), 1f);
      Assert.Equal(shut, Settles(standing, false), 1f);
    }
  }

  [Fact]
  // Fails when the stack's height is not the chimney's (mutant: StackHeightMetres held at the rated 11 m).
  public void Seven_courses_in_hot_air_and_fourteen_with_the_door_open() {
    Standing low = Hot(7, 7);
    ReflectionHelpers.SetProperty(low.Furnace, "_ambientTemp", 35f);
    Assert.Equal(1426f, Settles(low, true), 1f);

    Assert.Equal(1295f, Settles(Hot(14, 1), true, venting: true), 1f);
  }

  private static Standing Hot(int courses, int ring) {
    Standing standing = New(courses, ring);
    LoadFireboxes(
      standing.Rig,
      standing.Furnace,
      FuelBedText.DefaultCellCapacity,
      "game:ore-bituminouscoal"
    );
    Assert.Empty(standing.Missing());
    return standing;
  }

  private static float Settles(
    Standing standing,
    bool damperOpen,
    bool venting = false
  ) =>
    DraughtSettle.Settles(
      standing.Furnace,
      standing.Height,
      damperOpen,
      venting
    );

  [Theory]
  [InlineData("north")]
  [InlineData("west")]
  // Fails when the top is taken on any height (mutant: SiteRefusal null), a limit is one off, or the hearth's
  // turn is not asked (mutant: the angle compare dropped from CoursesUnder).
  public void The_top_is_refused_on_too_low_or_too_high_a_chimney(string side) {
    Standing standing = New(7, 1, side: side);
    standing.Rig.World.Place(
      standing.Furnace.Pos,
      TestBlocks.Configure(
        new BlockPuddlingHearth(),
        $"iiex:furnace-puddlinghearth-{SideToken(side)}",
        977,
        ("side", SideToken(side))
      ),
      standing.Furnace
    );
    for (int y = 1; y <= 3; y++)
      standing.Rig.World.PlaceFiller(
        standing.Rig.Cell(0, y, 0),
        principal: standing.Furnace.Pos
      );
    var top = (BlockPuddlingTop)
      standing.Rig.World.World.GetBlock(
        new AssetLocation($"iiex:furnace-puddlingtop-{SideToken(side)}")
      );
    IPlayer player = standing.Rig.World.Player().Player;

    string? Refusal(int x, int y, int z) {
      var selection = new BlockSelection {
        Position = standing.Rig.Cell(x, y, z),
        Face = BlockFacing.UP,
      };
      string code = "";
      top.CanPlaceBlock(standing.Rig.World.World, player, selection, ref code);
      return code.StartsWith(
        "iiex-puddlingtop",
        System.StringComparison.Ordinal
      )
        ? code
        : null;
    }

    Assert.Equal("iiex-puddlingtop-low", Refusal(3, 9, -1));
    Assert.Null(Refusal(3, 10, -1));
    Assert.Null(Refusal(3, 17, -1));
    Assert.Equal("iiex-puddlingtop-high", Refusal(3, 18, -1));
    Assert.Null(Refusal(2, 9, -1));
    // The bore's column of a hearth turned any other way.
    Assert.Null(Refusal(1, 9, 3));
    Assert.Null(Refusal(-1, 9, -3));
    Assert.Null(Refusal(-3, 9, 1));
  }

  #endregion
}
