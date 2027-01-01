using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>A smoke stack: its layout, the irons of its shaft, and the draught it gives the fires joined.</summary>
[Collection(ItemViewsCollection.Name)]
public class SmokeStackTests : IClassFixture<SmokeStackSite.Loaded> {
  private static List<BlockEntityMultiblockStructure.MissingCell> Missing(
    Stack stack
  ) {
    List<BlockEntityMultiblockStructure.MissingCell> cells = [];
    stack.Entity.IncompleteBlockCount(cells.Add);
    return cells;
  }

  // Fails when the layout wants another cell, or turns otherwise than the intake.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_outline_of_a_lone_intake_is_its_ninety_six_bricks(string side) {
    Stack stack = Stand(side);
    IEnumerable<BlockPos> wanted = stack
      .Base()
      .Concat(Enumerable.Range(0, 8).SelectMany(stack.Course));

    Assert.Equal(
      wanted.Select(p => p.ToString()).Order(),
      Missing(stack).Select(m => m.At.ToString()).Order()
    );
    Assert.Equal(96, Missing(stack).Count);
    Assert.False(stack.Whole());
  }

  // Fails when Counted reads a course wrongly, or the taper's courses count before the third.
  [Theory]
  [InlineData("bbbbbbb", 7, false)]
  [InlineData("bbbbbbbb", 8, true)]
  [InlineData("hhhhhhhh", 8, true)]
  [InlineData("BBBBBBBB", 8, true)]
  [InlineData("HHHHHHHH", 8, true)]
  [InlineData("BBBBhhhh", 8, true)]
  [InlineData("BBBBBBbb", 8, true)]
  [InlineData("HHHHHhhh", 8, true)]
  [InlineData("HHHHHHhh", 6, false)]
  [InlineData("HHHHHHHh", 7, false)]
  [InlineData("HHHHHHHb", 8, true)]
  [InlineData("HHHHHHHHh", 8, true)]
  [InlineData("bbbb.bbb", 4, false)]
  [InlineData("bbbbbbbb.", 8, true)]
  [InlineData("bbbbbbbbb", 9, true)]
  [InlineData("bbbbbbbb.bb", 8, true)]
  [InlineData("BBBBBBhhhhhhhhhh", 16, true)]
  public void A_shaft_is_whole_from_eight_courses_that_count(
    string shaft,
    int courses,
    bool whole
  ) {
    Stack stack = Stand().Lay(shaft);

    Assert.Equal(courses, stack.Entity.Courses);
    Assert.Equal(whole, stack.Whole());
  }

  private static string[] BaseKinds(Stack stack, int y) =>
    [
      .. new[] { (-1, 1), (1, 1), (0, 2) }.Select(c =>
        World.GetBlock(stack.At(c.Item1, y, c.Item2)).Code.Path.Split('-')[1]
      ),
    ];

  // Fails when a band on the intake's course leaves a middle brick without its strap.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_band_on_the_base_straps_every_brick_beside_the_intake(
    string side
  ) {
    Stack stack = Stand(side).Lay("bbbbbbbb");

    Assert.Equal((true, 1), Spend('B', stack.At(-1, 0, 0)));

    Assert.Equal(["face", "face", "face"], BaseKinds(stack, 0));
  }

  private static string Banded(Stack stack, int y) {
    Set(stack.At(0, 0, -1), Red);
    Assert.Equal((true, 1), Spend('B', stack.At(-1, y, 0)));
    return stack.Kinds(y - Foot);
  }

  private static int BandsBack(Stack stack, int y) {
    var player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(CrowbarTool.In(World));
    foreach (BlockPos at in stack.Course(y - Foot))
      BrickUnhoop.TryUnhoop(World.World, player.Player, at);
    return Held(player);
  }

  private static int Held(TestPlayer player) =>
    player
      .Hotbar.Where(s =>
        s.Itemstack?.Collectible.Code.ToString() == "iiex:band"
      )
      .Sum(s => s.StackSize);

  // Fails when a flue in a side opening leaves a brick of its course unstrapped, or a crowbar gives a band for each piece
  // the flues part it into (mutant: FurnaceCourse.Drawn gives no base).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_band_parts_at_the_flues_and_is_given_back_once(int y) {
    Stack stack = Stand().Lay("bbbbbbbb");
    foreach (int x in new[] { -1, 1 })
      Set(stack.At(x, y, 1), "iiex:flue-straight-red-we");

    string kinds = Banded(stack, y);

    string front =
      y == 0 ? "smokestack-intake-red-n" : "bandedbrick-face-red-n";
    Assert.Equal(
      $"bandedbrick-corner-red-w {front} bandedbrick-corner-red-n "
        + "flue-straight-red-we flue-straight-red-we "
        + "bandedbrick-corner-red-s bandedbrick-face-red-s bandedbrick-corner-red-e",
      kinds
    );
    Assert.True(stack.Whole());
    Assert.Equal(1, BandsBack(stack, y));
  }

  // Fails when a change beside a base course the flues part takes a strap off it (mutant: BlockBandedBrick.CourseAt without
  // the base's rectangle).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_banded_base_course_parted_by_flues_keeps_its_straps(int y) {
    Stack stack = Stand().Lay("bbbbbbbb");
    foreach (int x in new[] { -1, 1 })
      Set(stack.At(x, y, 1), "iiex:flue-straight-red-we");
    string kinds = Banded(stack, y);

    foreach (BlockPos at in stack.Course(y - Foot))
      World.NotifyNeighbours(at);

    Assert.Equal(kinds, stack.Kinds(y - Foot));
  }

  // Fails when a brick laid where a flue was stays bare in a banded course (mutant: no Rejoin), or takes a second band's worth.
  [Fact]
  public void A_brick_put_back_in_a_banded_base_course_takes_its_strap() {
    Stack stack = Stand().Lay("bbbbbbbb");
    BlockPos opening = stack.At(1, 0, 1);
    Set(opening, "iiex:flue-straight-red-we");
    Banded(stack, 0);

    Set(opening, null);
    Set(opening, Red);

    Assert.Equal(["face", "face", "face"], BaseKinds(stack, 0));
    Assert.Equal(1, BandsBack(stack, 0));
  }

  // Fails when a brick laid in a course with a bare brick left is strapped (mutant: Rejoin asks nothing of the others).
  [Fact]
  public void A_brick_put_back_in_a_half_banded_course_stays_bare() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Banded(stack, 1);
    World.Accessor.SetBlock(Named(Red).BlockId, stack.At(-1, 1, 1));
    BlockPos at = stack.At(1, 1, 1);
    Set(at, null);

    Set(at, Red);

    Assert.Equal(new AssetLocation(Red), World.GetBlock(at).Code);
  }

  // Fails when an intake set in a banded ring leaves a strap as the ring drew it until a neighbour changes, then none
  // (mutant: no SettleBase).
  [Fact]
  public void An_intake_set_in_a_banded_ring_keeps_every_strap() {
    Stack stack = new(Origin(), "n");
    foreach (BlockPos at in stack.Course(-Foot))
      Set(at, Red);
    Assert.Equal((true, 1), Spend('B', stack.At(0, 0, 2)));
    World.Accessor.SetBlock(
      Named("iiex:bandedbrick-plain-red").BlockId,
      stack.At(0, 0, 2)
    );

    stack.SetIntake();
    Assert.Equal(["face", "face", "face"], BaseKinds(stack, 0));
    foreach (BlockPos at in stack.Course(-Foot))
      World.NotifyNeighbours(at);

    Assert.Equal(["face", "face", "face"], BaseKinds(stack, 0));
  }

  private static int BandsDropped(params BlockPos[] broken) =>
    IronDropped("band", EnumGameMode.Survival, broken);

  // The outline of four by four bricks, round it from a corner.
  private static List<BlockPos> FreeCourse() {
    BlockPos at = Origin();
    List<BlockPos> laid =
    [
      .. new[]
      {
        (0, 0),
        (1, 0),
        (2, 0),
        (3, 0),
        (3, 1),
        (3, 2),
        (3, 3),
        (2, 3),
        (1, 3),
        (0, 3),
        (0, 2),
        (0, 1),
      }.Select(c => at.AddCopy(c.Item1, 0, c.Item2)),
    ];
    foreach (BlockPos brick in laid)
      Set(brick, Red);
    return laid;
  }

  // Fails when a free course broken up loses its iron (mutant: Settle drops nothing), gives one a piece (mutant: Settle
  // bares no piece) or gives a creative player one (mutant: Drops is always true).
  [Theory]
  [InlineData('B', "band", 1, EnumGameMode.Survival, 0)]
  [InlineData('B', "band", 12, EnumGameMode.Survival, 1)]
  [InlineData('B', "band", 12, EnumGameMode.Creative, 0)]
  [InlineData('H', "hoop", 1, EnumGameMode.Survival, 0)]
  [InlineData('H', "hoop", 12, EnumGameMode.Survival, 1)]
  [InlineData('H', "hoop", 12, EnumGameMode.Creative, 0)]
  [InlineData('h', "hoop-thin", 12, EnumGameMode.Survival, 1)]
  public void A_free_course_broken_brick_by_brick_gives_its_iron_once(
    char iron,
    string code,
    int broken,
    EnumGameMode mode,
    int dropped
  ) {
    List<BlockPos> laid = FreeCourse();
    Assert.Equal((true, 1), Spend(iron, laid[0]));

    // Every other brick first, so the course falls into the most pieces.
    BlockPos[] order =
    [
      .. laid.Where((_, i) => i % 2 == 0),
      .. laid.Where((_, i) => i % 2 == 1),
    ];
    Assert.Equal(dropped, IronDropped(code, mode, [.. order.Take(broken)]));

    Assert.Equal(broken == 1 ? 1 : 0, IronBack(code, laid));
  }

  // Fails when the smaller piece keeps its iron, or the larger one loses it (mutant: OrderBy for OrderByDescending), or
  // the course laid whole again pays twice (mutant: Lay always takes one).
  [Theory]
  [InlineData('B', "band", "bandedbrick")]
  [InlineData('H', "hoop", "hoopedbrick")]
  public void A_course_split_in_two_keeps_its_iron_on_the_larger_piece(
    char iron,
    string code,
    string family
  ) {
    List<BlockPos> laid = FreeCourse();
    Assert.Equal((true, 1), Spend(iron, laid[0]));

    Assert.Equal(0, IronDropped(code, EnumGameMode.Survival, laid[1], laid[5]));

    bool Worn(int i) => World.GetBlock(laid[i]).Code.Path.StartsWith(family);
    Assert.All(new[] { 2, 3, 4 }, i => Assert.False(Worn(i)));
    Assert.All(new[] { 6, 7, 8, 9, 10, 11, 0 }, i => Assert.True(Worn(i)));

    Set(laid[1], Red);
    Set(laid[5], Red);
    Assert.Equal((true, 0), Spend(iron, laid[0]));
    Assert.All(Enumerable.Range(0, 12), i => Assert.True(Worn(i)));
    Assert.Equal(1, IronBack(code, laid));
  }

  // Fails when walls on two sides part the strap and the crowbar gives a band for each piece (mutant: Lay covers nothing).
  [Fact]
  public void A_course_covered_on_two_sides_gives_its_band_back_once() {
    List<BlockPos> laid = FreeCourse();
    foreach (int i in new[] { 1, 2 })
      Set(laid[i].AddCopy(0, 0, -1), "game:rock-granite");
    foreach (int i in new[] { 7, 8 })
      Set(laid[i].AddCopy(0, 0, 1), "game:rock-granite");

    Assert.Equal((true, 1), Spend('B', laid[0]));

    Assert.Equal(1, IronBack("band", laid));
  }

  // Fails when a blast loses the iron by its drop chance or gives one a brick (mutants: Explode notes nothing; IsIn is
  // always false).
  [Theory]
  [InlineData('B', "band", 12, 1, 0)]
  [InlineData('H', "hoop", 12, 1, 0)]
  [InlineData('B', "band", 3, 0, 1)]
  public void A_blast_gives_the_iron_of_a_course_once(
    char iron,
    string code,
    int taken,
    int dropped,
    int left
  ) {
    List<BlockPos> laid = FreeCourse();
    Assert.Equal((true, 1), Spend(iron, laid[0]));

    Assert.Equal(dropped, Blown(code, [.. laid.Take(taken)]));

    Assert.Equal(left, IronBack(code, laid));
  }

  // Fails when a blast on the intake and a brick of its base counts a band twice, or leaves the base banded (mutant:
  // Explode ignores the stripped cells).
  [Fact]
  public void A_blast_on_the_intake_gives_each_band_of_the_base_once() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Banded(stack, 0);
    Banded(stack, 2);

    Assert.Equal(2, Blown("band", stack.At(-1, 0, 0), stack.Intake));

    Assert.Equal(0, BandsBack(stack, 0) + BandsBack(stack, 2));
  }

  // Fails when a blast or a hit that the intake stands up to takes the bands off its base (mutants: Explode strips
  // without asking BlockBreak.Stands; Break does not ask it).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_intake_that_stands_keeps_the_bands_of_its_base(bool blast) {
    Stack stack = Stand().Lay("bbbbbbbb");
    Banded(stack, 0);
    Banded(stack, 2);
    Block intake = World.GetBlock(stack.Intake);
    BlockBehavior[] own = intake.BlockBehaviors;
    var refusal = new BreakRefusal(intake);
    intake.BlockBehaviors = [.. own, refusal];
    intake.CollectibleBehaviors = [.. intake.BlockBehaviors];
    TestPlayer player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    int dropped;
    try {
      World.World.ClearReceivedCalls();
      if (!blast)
        intake.OnBlockBroken(World.World, stack.Intake, player.Player);
      dropped = blast ? Blown("band", stack.Intake) : Spawned("band");
    } finally {
      intake.BlockBehaviors = own;
      intake.CollectibleBehaviors = [.. intake.BlockBehaviors];
    }

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(intake.Id, World.GetBlock(stack.Intake).Id);
    Assert.Equal(0, dropped);
    Assert.Equal((1, 1), (BandsBack(stack, 0), BandsBack(stack, 2)));
  }

  // Fails when a shaft course in two pieces gives an iron for each once the intake is gone (mutant: the intake breaks with
  // no shaft cells).
  [Fact]
  public void A_parted_shaft_course_keeps_one_iron_when_the_intake_goes() {
    Stack stack = Stand().Lay("bbbbbbbb");
    IReadOnlyList<BlockPos> course = stack.Course(1);
    BlockPos bore = course[1].AddCopy(0, 0, 1);
    Assert.Equal(
      0,
      IronDropped(
        "band-thin",
        EnumGameMode.Survival,
        bore.AddCopy(-1, 0, 0),
        bore.AddCopy(1, 0, 0),
        stack.Intake
      )
    );

    Assert.Equal(1, IronBack("band-thin", course));
  }

  // Fails when a broken intake leaves its bands on the base, where every free piece gives one (mutant: Break strips
  // nothing), or drops none (mutant: Settle drops nothing).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_broken_intake_gives_back_one_band_a_course(bool flues) {
    Stack stack = Stand().Lay("bbbbbbbb");
    if (flues)
      foreach (int x in new[] { -1, 1 })
        Set(stack.At(x, 0, 1), "iiex:flue-straight-red-we");
    Banded(stack, 0);
    Banded(stack, 2);

    Assert.Equal(2, BandsDropped(stack.Intake));

    Assert.Equal(0, BandsBack(stack, 0) + BandsBack(stack, 2));
  }

  // Fails when a broken brick takes the band while others wear it (mutant: Read gives each brick a course), or the
  // last one broken loses it (mutant: Settle drops nothing).
  [Theory]
  [InlineData(1, 0, 1)]
  [InlineData(7, 0, 1)]
  [InlineData(8, 1, 0)]
  public void The_last_brick_broken_out_of_a_banded_base_course_gives_its_band(
    int broken,
    int dropped,
    int left
  ) {
    Stack stack = Stand().Lay("bbbbbbbb");
    Banded(stack, 1);

    Assert.Equal(
      dropped,
      BandsDropped([.. stack.Course(1 - Foot).Take(broken)])
    );

    Assert.Equal(left, BandsBack(stack, 1));
  }

  // Fails when the small band goes on a base course, or takes an item (mutant: ItemBand reads the base as a ring).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void The_small_band_is_refused_on_the_base(int y) {
    Stack stack = Stand().Lay("bbbbbbbb");

    Assert.Equal(
      (false, ItemBand.SmallOffRingCode, 0),
      Iron('b', stack.At(-1, y, 0))
    );

    Assert.DoesNotContain("bandedbrick", stack.Kinds(y - Foot));
  }

  // Fails when a gap one brick wide leaves a middle brick of a free course unstrapped (mutant: RectOf allows no opening), or
  // one two wide is passed over (mutant: IsOpening asks one neighbour).
  [Theory]
  [InlineData(1, "corner face corner")]
  [InlineData(2, "corner plain corner")]
  public void A_free_course_is_strapped_past_a_gap_one_brick_wide(
    int gap,
    string back
  ) {
    BlockPos at = Origin();
    List<BlockPos> laid =
    [
      .. from x in Enumerable.Range(0, 4)
      from z in Enumerable.Range(0, 3)
      where x is 0 or 3 || z == 2 || z == 0 && x > gap
      select at.AddCopy(x, 0, z),
    ];
    foreach (BlockPos brick in laid)
      Set(brick, Red);

    Assert.Equal((true, 1), Spend('B', at));

    Assert.Equal(
      back,
      string.Join(
        ' ',
        new[] { (0, 2), (1, 2), (3, 2) }.Select(c =>
          World.GetBlock(at.AddCopy(c.Item1, 0, c.Item2)).Code.Path.Split('-')[
            1
          ]
        )
      )
    );
  }

  // Fails when the base refuses a brick under any band or hoop, or takes a lined one (mutant: StackBase accepts
  // bandedbrick-.*).
  [Theory]
  [InlineData("iiex:bandedbrick-plain-red", true)]
  [InlineData("iiex:bandedbrick-end-red-n", true)]
  [InlineData("iiex:bandedbrick-thin-red-n", true)]
  [InlineData("iiex:hoopedbrick-face-red-n", true)]
  [InlineData("iiex:bandedbrick-linedface-red-n", false)]
  public void The_base_takes_a_brick_under_any_iron_and_no_lined_one(
    string code,
    bool taken
  ) {
    Stack stack = Stand().Lay("bbbbbbbb");
    foreach ((int x, int y, int z) in new[] { (1, -1, 2), (1, 1, 1) })
      World.Accessor.SetBlock(Named(code).BlockId, stack.At(x, y, z));

    Assert.Equal(taken ? 0 : 2, Missing(stack).Count);
  }

  // Fails when a shaft stands on one side of the intake only.
  [Theory]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_stack_is_whole_whichever_way_it_looks(string side) {
    Stack stack = Stand(side).Lay("BBBBhhhh");

    Assert.True(stack.Whole());
    Assert.True(stack.Entity.Draws);
  }

  // Fails when the last course is off by one, or a refused iron is spent.
  [Fact]
  public void The_seventeenth_iron_is_refused_and_kept() {
    Stack stack = Stand().Lay("bbbbbbbbbbbbbbbb.");
    string bare = stack.Kinds(16);

    foreach (char iron in "bhBH")
      Assert.Equal(
        (false, SmokeStackCourse.TooHighCode, 0),
        Iron(iron, stack.Course(16)[3])
      );
    Assert.Equal(bare, stack.Kinds(16));
    Assert.Equal(16, stack.Entity.Courses);
  }

  // Fails when a course short of a brick takes an iron.
  [Fact]
  public void A_course_short_of_a_brick_takes_no_iron() {
    Stack stack = Stand().Lay("bbb.");
    Set(stack.Course(3)[7], null);
    string left = stack.Kinds(3);

    foreach (char iron in "bhBH")
      Assert.Equal(
        (false, SmokeStackCourse.GapCode, 0),
        Iron(iron, stack.Course(3)[0])
      );
    Assert.Equal(left, stack.Kinds(3));
  }

  // Fails when an iron is held against the course beside it and not against the nearest iron, or a refused one is spent.
  [Theory]
  [InlineData("bb..", 'h', SmokeStackCourse.SquareCode)]
  [InlineData("hh..", 'b', SmokeStackCourse.RoundCode)]
  [InlineData("bb..", 'B', SmokeStackCourse.WideOnBandCode)]
  [InlineData("hh..", 'H', SmokeStackCourse.WideOnHoopCode)]
  [InlineData("BB..", 'H', SmokeStackCourse.WideBandedCode)]
  [InlineData("HH..", 'B', SmokeStackCourse.WideHoopedCode)]
  public void An_iron_that_does_not_join_is_refused_and_kept(
    string shaft,
    char iron,
    string code
  ) {
    Stack stack = Stand().Lay(shaft);

    Assert.Equal((false, code, 0), Iron(iron, stack.Course(3)[4]));
    Assert.DoesNotContain("iiex", stack.Kinds(3));
  }

  // Fails when a course with a brick laid anew takes another iron, or pays again for its own (mutant: Lay always takes one).
  [Theory]
  [InlineData("HHHHHHHH", 'b', false)]
  [InlineData("HHHHHHHH", 'h', false)]
  [InlineData("HHHHHHHH", 'B', false)]
  [InlineData("HHHHHHHH", 'H', true)]
  [InlineData("bbbbbbbb", 'h', false)]
  [InlineData("bbbbbbbb", 'b', true)]
  public void A_course_with_an_iron_on_takes_that_one_only(
    string shaft,
    char iron,
    bool taken
  ) {
    Stack stack = Stand().Lay(shaft);
    Set(stack.Course(7)[4], Red);

    Assert.Equal(
      taken ? (true, "", 0) : (false, SmokeStackCourse.MixedCode, 0),
      Iron(iron, stack.Course(7)[4])
    );
    Assert.Equal(taken ? 8 : 7, stack.Entity.Courses);
  }

  [Theory]
  [InlineData('h', true)]
  [InlineData('b', false)]
  // Fails when the lined face of a thin hooped course reads as another iron, or as no iron.
  public void A_lined_face_goes_with_both_irons_of_its_family(
    char iron,
    bool taken
  ) {
    BlockPos bore = Origin();
    List<BlockPos> ring =
    [
      .. CourseRing.Round.Select(o => bore.AddCopy(o.X, 0, o.Z)),
    ];
    ring.ForEach(at => Set(at, Red));
    Set(bore.NorthCopy(), "iiex:hoopedbrick-linedface-red-n");

    var (done, code, _) = Iron(iron, bore.SouthCopy());
    Assert.Equal(
      (taken, taken ? "" : SmokeStackCourse.MixedCode),
      (done, code)
    );
  }

  // Fails when a lined face counts as a wide hoop over the eighth course.
  [Fact]
  public void A_course_with_a_lined_face_does_not_count() {
    Stack stack = Stand().Lay("HHHHHHHHH");
    Assert.Equal(9, stack.Entity.Courses);

    BlockPos face = stack.Course(8)[1];
    string side = World.GetBlock(face).Code.Path[^1..];
    Set(face, $"iiex:hoopedbrick-linedface-red-{side}");
    Assert.Equal(8, stack.Entity.Courses);
  }

  // Fails when the order the irons go on in shows in the blocks.
  [Theory]
  [InlineData("bbbbbbbb")]
  [InlineData("BBBBBBBB")]
  [InlineData("HHHHHHHH")]
  [InlineData("BBBBhhhh")]
  public void Irons_from_the_top_down_give_the_shaft_of_the_foot_up(
    string shaft
  ) {
    Stack up = Stand().Lay(shaft),
      down = Stand().Lay(new string('.', shaft.Length));
    for (int c = shaft.Length - 1; c >= 0; c--)
      Assert.Equal((true, 1), Spend(shaft[c], down.Course(c)[c % 8]));

    for (int c = 0; c < shaft.Length; c++)
      Assert.Equal(up.Kinds(c), down.Kinds(c));
    Assert.True(down.Whole());
  }

  // Fails when a stack goes on whole with a brick out, or a brick over the eighth course unmakes it.
  [Fact]
  public void A_broken_brick_unmakes_the_eight_courses_and_shortens_the_rest() {
    Stack stack = Stand().Lay("BBBBhhhhhhhh");
    Assert.True(stack.Whole());
    Assert.Equal(12, stack.Entity.Courses);

    World.Accessor.BreakBlock(stack.Course(9)[2], World.Player().Player);
    Assert.Equal(9, stack.Entity.Courses);
    Assert.True(stack.Whole());

    World.Accessor.BreakBlock(stack.Course(5)[2], World.Player().Player);
    Assert.Equal(5, stack.Entity.Courses);
    Assert.False(stack.Whole());
    Assert.False(stack.Entity.Draws);
  }

  // Fails when the crowbar gives back another iron, or an iron out of the eight leaves the stack whole.
  [Fact]
  public void An_iron_taken_off_the_shaft_shortens_it() {
    Stack stack = Stand().Lay("HHHHHhhhhh");
    Assert.True(stack.Whole());

    Assert.True(TakeIron(stack.Course(8)[1]));
    Assert.Equal(8, stack.Entity.Courses);
    Assert.True(stack.Whole());

    Assert.True(TakeIron(stack.Course(2)[1]));
    Assert.Equal(2, stack.Entity.Courses);
    Assert.False(stack.Whole());
    Assert.Equal((false, 0), Spend('h', stack.Course(2)[1]));
    Assert.Equal((true, 1), Spend('H', stack.Course(2)[1]));
    Assert.True(stack.Whole());
  }

  // Fails when a broken intake drops the turned block, or something besides it.
  [Fact]
  public void A_broken_intake_drops_itself_and_leaves_the_bricks() {
    Stack stack = Stand("e").Lay("bbbbbbbb");
    World.Drops.Clear();

    World.Accessor.BreakBlock(stack.Intake, World.Player().Player);

    Assert.Equal(
      ["iiex:smokestack-intake-red-n x1"],
      World.Drops.Select(d => $"{d.Collectible.Code} x{d.StackSize}")
    );
    Assert.Null(World.GetBlockEntity(stack.Intake));
    Assert.All(stack.Course(0), p => Assert.NotEqual(0, World.GetBlock(p).Id));
  }

  [Theory]
  [InlineData("bbbbbb", "Unfinished: 6 courses of 8.")]
  [InlineData("bbbbb...", "Unfinished: 3 courses without iron.")]
  [InlineData("HHHHHHhh", "3 thin hoop courses over the wide ones")]
  // Fails when the intake's info names another state than the shaft is in.
  public void The_intake_tells_what_the_shaft_wants(string shaft, string info) {
    Stack stack = Stand().Lay(shaft);
    stack.Whole();

    Assert.Equal(info, stack.Info());
  }

  [Theory]
  [InlineData("bbbbbbbb", 8, "")]
  [InlineData("BBBBBBBBhh", 10, "")]
  [InlineData("bbbbbbbb.", 8, "The next course is not finished. Draws at 8.")]
  [InlineData(
    "HHHHHHHHhh",
    8,
    "The next course is not finished. Draws at 8.\n3 thin hoop courses over the wide ones"
  )]
  [InlineData("bbbbbbbbbbbbbbbb.", 16, "")]
  // Fails when a begun course is not told, or bricks over the highest one are.
  public void A_finished_stack_tells_its_height_and_the_course_begun(
    string shaft,
    int courses,
    string next
  ) {
    Stack stack = Closed(shaft);
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.Equal(
      $"Height: {courses} courses, 16 at most. Carries 6 forges.\n"
        + (next == "" ? "" : next + "\n")
        + "Nothing joined.",
      stack.Info()
    );
  }

  // Fails when bricks out of the base are told as courses.
  [Fact]
  public void The_intake_counts_the_bricks_missing_from_the_base() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Set(stack.At(1, -1, 2), null);
    Set(stack.At(-1, 1, 1), null);
    stack.Whole();

    Assert.Equal("Unfinished: 2 bricks missing.", stack.Info());
  }

  // Fails when what fills the column is passed over (mutant: blocked left false), or a shaft that is all laid is
  // told as short of courses (mutant: bricks > 0 dropped).
  [Theory]
  [InlineData(0, "")]
  [InlineData(5, "")]
  [InlineData(0, "\nUnfinished: 1 brick missing.")]
  public void The_intake_tells_of_a_flue_in_its_column(int up, string more) {
    Stack stack = Stand().Lay("bbbbbbbb");
    Set(stack.At(0, up, 1), "iiex:flue-straight-red-ud");
    if (more != "")
      Set(stack.At(1, -1, 2), null);
    stack.Whole();

    Assert.Equal(
      "Unfinished: something stands inside the chimney." + more,
      stack.Info()
    );
  }

  // Fails when a client whose layout was never outlined counts no brick missing (mutant: EnsureStructureLoaded
  // dropped from IncompleteBlockCount).
  [Theory]
  [InlineData("bbbbbbbb", true, "Unfinished: 2 bricks missing.")]
  [InlineData("bbbbbb", false, "Unfinished: 6 courses of 8.")]
  public void A_client_that_never_clicked_tells_what_the_shaft_wants(
    string shaft,
    bool open,
    string info
  ) {
    Stack stack = Stand().Lay(shaft);
    if (open) {
      Set(stack.At(1, -1, 2), null);
      Set(stack.At(-1, 1, 1), null);
    }
    stack.Whole();
    TreeAttribute tree = new();
    stack.Entity.ToTreeAttributes(tree);
    BlockEntitySmokeStackIntake client = new() {
      Pos = stack.Intake.Copy(),
      Block = stack.Entity.Block,
    };
    client.FromTreeAttributes(tree, World.World);
    client.Api = World.Api;
    StringBuilder text = new();
    using IDisposable lang = RealLang.Use("en");

    client.GetBlockInfo(World.Player().Player, text);

    Assert.Equal(info, text.ToString().Trim());
  }

  // Fails when a roof over the column leaves the chimney drawing.
  [Fact]
  public void A_block_over_the_column_stops_the_draught() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Assert.True(stack.Whole());
    BlockPos column = stack.At(0, 0, 1);
    World
      .Accessor.GetRainMapHeightAt(
        Arg.Is<BlockPos>(p => p.X == column.X && p.Z == column.Z)
      )
      .Returns(column.Y + 20);

    Assert.False(stack.Entity.Draws);
    Assert.EndsWith("Something stands over the chimney.", stack.Info());
  }

  // Fails when the floor under the column or the cell over it is not marked, or another cell is.
  [Fact]
  public void The_floor_under_the_column_and_the_cell_over_it_take_no_snow() {
    Stack stack = Stand("w").Lay("bbbbbbbb");

    Assert.Equal(
      [stack.At(0, -1, 1), stack.At(0, 0, 1)],
      stack.Entity.CellsWithRole(CellRoles.NoSnow).OrderBy(c => c.Y)
    );
  }

  // Fails when a side is left out of the openings, the column reads another way than the intake, or a flue in a side cell turns
  // when the intake comes or goes (mutant: the intake's OnBlockPlaced exchanges the flues beside the column).
  [Theory]
  [InlineData("n", "we", "ns")]
  [InlineData("e", "ns", "we")]
  [InlineData("s", "we", "ns")]
  [InlineData("w", "ns", "we")]
  public void The_six_side_openings_come_and_go_with_the_intake(
    string side,
    string across,
    string along
  ) {
    Stack stack = new Stack(Origin(), side).Lay("bbbbbbbb");
    List<BlockPos> openings = stack.SideOpenings();
    BlockPos closed = openings[0];
    foreach (BlockPos at in openings)
      Set(at, $"iiex:flue-straight-red-{(at == closed ? along : across)}");
    void Stays() =>
      Assert.All(
        openings,
        p =>
          Assert.Equal(
            $"flue-straight-red-{(p == closed ? along : across)}",
            World.GetBlock(p).Code.Path
          )
      );

    stack.SetIntake();
    Stays();
    Assert.True(stack.Whole());
    Assert.All(openings, p => Assert.True(ColumnOpening(p).Lit));
    Assert.All(
      openings,
      p =>
        Assert.Equal(
          p == closed ? 0 : 1,
          FlueRun.Through(World.Accessor, p)!.Chimneys.Count
        )
    );

    World.Accessor.BreakBlock(stack.Intake, World.Player().Player);
    Stays();
    Assert.All(
      openings,
      p =>
        Assert.DoesNotContain(
          BlockFacing.HORIZONTALS,
          f => FlueOpenings.At(World.Accessor, p.AddCopy(f), f.Opposite) != null
        )
    );
  }

  // Fails when an unfinished stack's openings draw, or a flue waits for the eighth course to be on them.
  [Fact]
  public void A_stack_a_course_short_takes_flues_and_does_not_draw() {
    Stack stack = new Stack(Origin(), "n").Lay("bbbbbbb.");
    List<BlockPos> openings = stack.SideOpenings();
    foreach (BlockPos at in openings)
      Set(at, "iiex:flue-straight-red-we");
    stack.SetIntake();

    Assert.All(
      openings,
      p => Assert.Single(FlueRun.Through(World.Accessor, p)!.Chimneys)
    );
    Assert.False(stack.Whole());
    Assert.All(openings, p => Assert.False(ColumnOpening(p).Lit));

    Assert.Equal((true, 1), Spend('b', stack.Course(7)[0]));
    Assert.True(stack.Whole());
    Assert.All(openings, p => Assert.True(ColumnOpening(p).Lit));
  }

  private static FlueOpening ColumnOpening(BlockPos flue) {
    FlueOpening opening = Assert.Single(
      BlockFacing
        .HORIZONTALS.Select(f =>
          FlueOpenings.At(World.Accessor, flue.AddCopy(f), f.Opposite)
        )
        .OfType<FlueOpening>()
    );
    Assert.Equal(FlueOpeningKind.Chimney, opening.Kind);
    return opening;
  }

  // Fails when the front looks away from the player, or a flue it is set against is not followed.
  [Theory]
  [InlineData(false, "s")]
  [InlineData(true, "w")]
  public void An_intake_looks_at_the_player_or_the_flue_it_is_set_against(
    bool against,
    string side
  ) {
    BlockPos at = Origin();
    if (against)
      Set(at.WestCopy(), "iiex:flue-straight-red-we");
    TestPlayer player = World.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(at.ToVec3d().Add(0.5, 0.5, 4.5));
    Block held = Named("iiex:smokestack-intake-red-n");
    string failure = "";

    Assert.True(
      held.TryPlaceBlock(
        World.World,
        player.Player,
        new ItemStack(held),
        new BlockSelection {
          Position = at,
          Face = against ? BlockFacing.EAST : BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(side, World.GetBlock(at).Variant["side"]);
  }

  private static void InRelease(string release, Action act) {
    PropertyInfo shipped = typeof(ExReleases).GetProperty(
      "Override",
      BindingFlags.Static | BindingFlags.NonPublic
    )!;
    object? before = shipped.GetValue(null);
    try {
      shipped.SetValue(null, release);
      act();
    } finally {
      shipped.SetValue(null, before);
    }
  }

  private static int BlockReads() =>
    World
      .Accessor.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == nameof(IBlockAccessor.GetBlock));

  // Fails when the search for an intake reads the blocks round the bore at more than one level, or that for a
  // puddling hearth reads every height (mutant: Under steps by 1).
  [Fact]
  public void A_brick_of_a_ring_without_a_stack_reads_few_blocks_on_an_update() {
    BlockPos bore = Origin().Up(20);
    for (int y = 0; y < 3; y++) {
      foreach ((int x, int z) in CourseRing.Round)
        Set(bore.AddCopy(x, y, z), Red);
      Assert.Equal((true, 1), Spend('b', bore.AddCopy(1, y, 0)));
    }
    Set(bore.DownCopy(), Red);
    BlockPos brick = bore.AddCopy(1, 1, 0);
    int before = BlockReads();
    World.GetBlock(brick).OnNeighbourBlockChange(World.World, brick, brick);

    int reads = BlockReads() - before;
    Assert.True(reads <= 360, $"{reads} reads");
  }

  #region Draught

  [Theory]
  [InlineData("f", "1")]
  [InlineData("h", "1")]
  [InlineData("hhh hhh", "111 111")]
  [InlineData("hhhh", "0000")]
  [InlineData("ffff f", "0000 1")]
  [InlineData("ffff", "0000")]
  [InlineData("fffx", "1110")]
  [InlineData("hhh hhh f", "000 000 0")]
  [InlineData("h+ h", "0 1")]
  [InlineData("f+", "0")]
  [InlineData("f+ hh", "0 11")]
  [InlineData("ffff+", "0000")]
  [InlineData("fff", "111")]
  // Fails when a limit is off by one, an unlit forge is counted, or an open end is not held against its own run.
  public void Forges_draw_by_their_count_and_the_ends_of_their_run(
    string joined,
    string shares
  ) {
    Stack stack = Closed("bbbbbbbb");
    List<Fire>[] fires = JoinAll(stack, joined);
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.Equal(
      shares,
      string.Join(
        ' ',
        fires.Select(run =>
          string.Concat(
            run.Select(f =>
              ShareOf(stack, f).ToString("0.##", CultureInfo.InvariantCulture)
            )
          )
        )
      )
    );
  }

  [Fact]
  // Fails when a fire, a boiler or a hood of a run with an open end reaches the stack, or stops the run on the other side
  // (mutant: `draws` always true in FlueRun.Result and `open[i] ? []` dropped).
  public void An_open_end_keeps_its_run_alone_off_the_stack() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> west = Join(stack, -1, 0, "fbh", open: true),
      east = Join(stack, 1, 0, "f");
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.All(west, f => Assert.Equal(0f, ShareOf(stack, f)));
    Assert.Equal(1f, ShareOf(stack, east[0]));
    Assert.Single(stack.Entity.Draught!.Fires);

    Set(stack.At(-10, 0, 1), Red);
    Tick(stack);
    Assert.All(west, f => Assert.True(ShareOf(stack, f) > 0f));
    Assert.Equal(4, stack.Entity.Draught!.Fires.Count);
  }

  [Fact]
  // Fails when a stack smokes or sounds for a fire whose run has an open end (mutant as above).
  public void A_run_with_an_open_end_gives_the_stack_no_smoke_and_no_sound() {
    Stack stack = Closed("bbbbbbbb");
    Join(stack, -1, 2, "f", open: true);
    Assert.True(stack.Whole());
    int Sounds() {
      // A sound is due only once the clock is past its clip.
      World.AdvanceBlockEntityTime((int)ExSounds.ClipLengthMs(ExSounds.Fire));
      World.World.ClearReceivedCalls();
      Tick(stack);
      return World
        .World.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
          && c.GetArguments()
            .Any(a => a is double x && Math.Abs(x - stack.Intake.X) <= 1)
        );
    }

    Assert.Equal(0, Sounds());
    Assert.Empty(Smoke(stack));

    Set(stack.At(-4, 2, 1), Red);
    Tick(stack);
    Assert.NotEqual(0, Sounds());
    Assert.NotEmpty(Smoke(stack));
  }

  [Theory]
  [InlineData(8, 0.58f, 0.66f)]
  [InlineData(12, 0.65f, 0.75f)]
  [InlineData(16, 0.70f, 0.82f)]
  // Fails when the share of a hollow fire follows the height or the heat of the hoods otherwise than before.
  public void A_hollow_fire_draws_by_the_height_and_the_hoods_beside_it(
    int courses,
    float besideTwoSmall,
    float besideFourLarge
  ) {
    float Share(string joined, float heatKw) {
      Stack stack = Closed(new string('b', courses));
      List<Fire>[] fires = JoinAll(stack, joined);
      foreach (Fire hood in fires[0].Concat(fires[1]))
        hood.Opening = hood.Opening with { HeatKw = heatKw };
      Assert.True(stack.Whole());
      Tick(stack);
      return ShareOf(stack, fires[2][0]);
    }

    float small = Share("h h f", 27f),
      large = Share("hh hh f", 54f);
    Assert.True(
      Math.Abs(small - besideTwoSmall) < 0.0051f
        && Math.Abs(large - besideFourLarge) < 0.0051f,
      $"{small} {large}"
    );
  }

  [Fact]
  // Fails when a stack counts or draws the forges of a run that go to another stack.
  public void Of_two_stacks_on_a_run_each_draws_the_forges_nearer_to_it() {
    Stack west = Closed("bbbbbbbb");
    Stack east = new(west.At(20, 0, 0), west.Side);
    east.SetIntake();
    east.Lay("bbbbbbbb");
    Set(east.At(0, 0, -1), Red);
    for (int x = 1; x < 20; x++)
      Set(west.At(x, 0, 1), "iiex:flue-straight-red-we");
    List<Fire> hoods =
    [
      .. new[] { 2, 5, 8, 12 }.Select(x =>
        SetFire('h', west.At(x, 0, 2), BlockFacing.NORTH)
      ),
    ];
    for (int x = 1; x < 20; x++)
      FlueJoining.Join(World, west.At(x, 0, 1));
    Assert.True(west.Whole());
    Assert.True(east.Whole());
    Tick(west);

    Assert.Equal([1f, 1f, 1f, 0f], hoods.Select(h => ShareOf(west, h)));
    Assert.Equal([0f, 0f, 0f, 1f], hoods.Select(h => ShareOf(east, h)));
  }

  [Fact]
  // Fails when a boiler at the front or on a run gets another part of the bore than the figures of the stack say.
  public void Five_boilers_burn_what_eight_courses_leave_them() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Fire front = SetFire('b', stack.At(0, 0, -1), BlockFacing.SOUTH);
    List<Fire> west = Join(stack, -1, 0, "bb"),
      east = Join(stack, 1, 0, "bb");
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.InRange(134 * ShareOf(stack, front), 129, 133);
    Assert.All(
      west.Concat(east),
      f => Assert.InRange(134 * ShareOf(stack, f), 108, 112)
    );
  }

  [Fact]
  // Fails when the draught is worked out again with nothing changed, or kept when a fire, an end or the height changed.
  public void The_draught_is_worked_out_again_only_when_something_changed() {
    Stack stack = Closed("bbbbbbbb.");
    Fire fire = Join(stack, -1, 1, "f")[0];
    List<Fire> hoods = [.. Join(stack, -1, 0, "h"), .. Join(stack, 1, 0, "h")];
    Assert.True(stack.Whole());
    SmokeStackDraught first = Tick(stack);
    float share = ShareOf(stack, fire);
    Assert.InRange(share, 0.55f, 0.67f);
    Assert.Same(first, Tick(stack));

    Assert.Equal((true, 1), Spend('b', stack.Course(8)[0]));
    SmokeStackDraught higher = Tick(stack);
    Assert.Equal((8, 9), (first.Courses, higher.Courses));
    Assert.True(ShareOf(stack, fire) > share);

    hoods[0].Opening = hoods[0].Opening with { Lit = false };
    Assert.NotSame(higher, Tick(stack));
    Assert.Equal([0f, 1f], hoods.Select(h => ShareOf(stack, h)));

    Set(stack.At(-4, 1, 1), null);
    Tick(stack);
    Assert.Equal(0f, ShareOf(stack, fire));
  }

  [Fact]
  // Fails when an open front lets no cold air in, or its end is held against the runs at the sides.
  public void An_open_front_cools_the_gas_and_stops_no_forge() {
    Stack stack = Closed("bbbbbbbb");
    Fire fire = Join(stack, -1, 1, "f")[0],
      hood = Join(stack, 1, 0, "h")[0];
    Assert.True(stack.Whole());
    Tick(stack);
    float closed = ShareOf(stack, fire);

    Set(stack.At(0, 0, -1), null);
    Tick(stack);

    Assert.InRange(ShareOf(stack, fire), 0.25f, closed - 0.05f);
    Assert.Equal(1f, ShareOf(stack, hood));
  }

  [Fact]
  // Fails when a stack that lost a brick goes on giving draught.
  public void An_unfinished_stack_gives_no_draught() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Join(stack, 1, 2, "f");
    Assert.True(stack.Whole());
    Tick(stack);

    World.Accessor.BreakBlock(stack.Course(3)[0], World.Player().Player);
    Assert.False(stack.Whole());

    Assert.Null(stack.Entity.Draught);
  }

  // Fails when bricks without their iron count, a course laid leaves the stack unfinished, or one taken off goes on counting.
  [Fact]
  public void A_course_laid_with_the_fires_lit_counts_with_its_iron() {
    Stack stack = Closed("bbbbbbbb");
    Fire fire = JoinAll(stack, "h h f")[2][0];
    Assert.True(stack.Whole());
    SmokeStackDraught standing = Tick(stack);
    float share = ShareOf(stack, fire);

    foreach (BlockPos at in stack.Course(8)) {
      Set(at, Red);
      Assert.True(stack.Whole());
      Assert.Same(standing, Tick(stack));
    }
    Assert.Equal((true, 1), Spend('b', stack.Course(8)[0]));
    Assert.True(stack.Whole());
    Assert.Equal(9, Tick(stack).Courses);
    Assert.True(ShareOf(stack, fire) > share);

    Assert.True(TakeIron(stack.Course(8)[1]));
    Assert.Equal(8, stack.Entity.Courses);
    Assert.True(stack.Whole());
    Tick(stack);
    Assert.Equal(share, ShareOf(stack, fire));
  }

  // Fails when the shares stay those of the air they were first worked out in, or follow every breath of it.
  [Fact]
  public void The_draught_follows_the_air_outside_by_two_degrees() {
    Stack stack = Closed("bbbbbbbb");
    Fire fire = JoinAll(stack, "h h f")[2][0];
    Assert.True(stack.Whole());
    try {
      SetAir(20f);
      SmokeStackDraught first = Tick(stack);
      float share = ShareOf(stack, fire);

      SetAir(18.5f);
      Assert.Same(first, Tick(stack));
      SetAir(-10f);
      Tick(stack);
      Assert.True(ShareOf(stack, fire) > share);
    } finally {
      SetAir(20f);
    }
  }

  // A run of fires at every third block crosses into the next chunk before the sixth, and into the one after before the seventeenth.
  private static BlockPos InChunk(Stack stack, int past) =>
    stack.At(-20 - 32 * (past - 1), 0, 1);

  private static void Relight(Fire fire, bool lit) =>
    fire.Opening = fire.Opening with { Lit = lit };

  private static void Restart(Stack stack) {
    World.UnloadChunkAt(stack.Intake, unloadEntities: true);
    World.LoadChunkAt(stack.Intake);
  }

  // Fails when a stack stops answering its loaded fires and flues once the far end of a run is unloaded.
  [Fact]
  public void A_run_half_unloaded_goes_on_drawing_and_changing() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> fires = Join(stack, -1, 0, "xhxxxhh");
    Assert.True(stack.Whole());
    SmokeStackDraught whole = Tick(stack);
    World.UnloadChunkAt(InChunk(stack, 1));
    try {
      Assert.Same(whole, Tick(stack));
      Relight(fires[2], true);
      Assert.Equal([BlockFacing.WEST], Tick(stack).CrowdedSides);
      Assert.Equal(0f, ShareOf(stack, fires[1]));
      Relight(fires[2], false);
      Tick(stack);
      Assert.Equal([1f, 1f], fires[5..].Select(f => ShareOf(stack, f)));

      Set(stack.At(-3, 0, 1), null);
      Assert.Empty(Tick(stack).Fires);
    } finally {
      World.LoadChunkAt(InChunk(stack, 1));
    }
  }

  // Fails when a restart forgets the shares, or reckons them anew before the far end of a run is loaded.
  [Fact]
  public void The_shares_outlast_a_restart_while_a_run_loads_chunk_by_chunk() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> fires = Join(stack, -1, 0, "fxxxx" + "fxxxxxxxxxx" + "f");
    Assert.True(stack.Whole());
    SmokeStackDraught whole = Tick(stack);
    Assert.Equal(3, whole.Fires.Count);
    World.UnloadChunkAt(InChunk(stack, 1));
    World.UnloadChunkAt(InChunk(stack, 2));
    Restart(stack);

    SmokeStackDraught first = Tick(stack);
    Assert.NotSame(whole, first);
    Assert.True(first.Gives(whole));
    Assert.Same(first, Tick(stack));
    World.LoadChunkAt(InChunk(stack, 1));
    SmokeStackDraught second = Tick(stack);
    Assert.NotSame(first, second);
    Assert.True(second.Gives(whole));

    Relight(fires[1], true);
    Assert.Equal([BlockFacing.WEST], Tick(stack).CrowdedSides);
    Relight(fires[1], false);
    Relight(fires[5], false);
    Assert.Equal(2, Tick(stack).Fires.Count);
    Relight(fires[5], true);

    World.LoadChunkAt(InChunk(stack, 2));
    Assert.True(Tick(stack).Gives(whole));
    Relight(fires[^1], false);
    Assert.Equal(2, Tick(stack).Fires.Count);
  }

  // Fails when a fire that went out past a chunk not loaded since a restart still counts on its run.
  [Fact]
  public void A_fire_out_beyond_an_unloaded_chunk_counts_no_more() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> fires = Join(stack, -1, 0, "fxxxx" + "fxxxxxxxxxx" + "f");
    Assert.True(stack.Whole());
    Tick(stack);
    World.UnloadChunkAt(InChunk(stack, 1));
    Restart(stack);
    Tick(stack);
    try {
      Relight(fires[1], true);
      Assert.Equal([BlockFacing.WEST], Tick(stack).CrowdedSides);
      Relight(fires[^1], false);
      Relight(fires[1], false);
      Tick(stack);
      Relight(fires[1], true);
      Assert.Empty(Tick(stack).CrowdedSides);
    } finally {
      World.LoadChunkAt(InChunk(stack, 1));
    }
  }

  // Fails when a change after a restart lets the forges of a run draw whose open end is not loaded, or an end shut, loaded or cut
  // off since still stops them.
  [Theory]
  [InlineData("shut")]
  [InlineData("loaded")]
  [InlineData("cut")]
  public void An_open_end_not_loaded_since_a_restart_still_opens_its_run(
    string then
  ) {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> fires = Join(stack, -1, 0, "hx" + new string('x', 16), true);
    BlockPos end = stack.At(-55, 0, 1);
    Assert.True(stack.Whole());
    Assert.Equal([BlockFacing.WEST], Tick(stack).OpenSides);
    World.UnloadChunkAt(InChunk(stack, 1));
    World.UnloadChunkAt(InChunk(stack, 2));
    try {
      for (int restart = 0; restart < 2; restart++) {
        Restart(stack);
        Assert.Equal([BlockFacing.WEST], Tick(stack).OpenSides);
        Relight(fires[1], restart == 0);
        SmokeStackDraught changed = Tick(stack);
        Assert.Equal([BlockFacing.WEST], changed.OpenSides);
        Assert.False(changed.IsFrontOpen);
        Assert.Equal(0f, ShareOf(stack, fires[0]));
      }

      if (then == "cut")
        Set(stack.At(-3, 0, 1), Red);
      else {
        World.LoadChunkAt(InChunk(stack, 2));
        Set(end, Red);
        if (then == "loaded")
          World.LoadChunkAt(InChunk(stack, 1));
        Relight(fires[1], true);
      }
      Assert.Empty(Tick(stack).OpenSides);
      Assert.Equal(1f, ShareOf(stack, fires[0]));
    } finally {
      World.LoadChunkAt(InChunk(stack, 1));
      World.LoadChunkAt(InChunk(stack, 2));
    }
  }

  // Fails when a restart lets a fourth forge draw because the others of its run are not loaded, or keeps those of a run cut off.
  [Fact]
  public void Forges_not_loaded_since_a_restart_still_count_on_their_run() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire> fires = Join(stack, -1, 0, "xhxxxhh"),
      east = Join(stack, 1, 0, "hxx");
    Assert.True(stack.Whole());
    Tick(stack);
    World.UnloadChunkAt(InChunk(stack, 1));
    Restart(stack);
    Tick(stack);
    try {
      Relight(fires[2], true);
      Assert.Equal([BlockFacing.WEST], Tick(stack).CrowdedSides);
      Assert.All(fires, f => Assert.Equal(0f, ShareOf(stack, f)));
      Assert.Equal(1f, ShareOf(stack, east[0]));

      Relight(fires[2], false);
      Assert.Empty(Tick(stack).CrowdedSides);
      Assert.Equal(
        [1f, 1f, 1f],
        new[] { 1, 5, 6 }.Select(i => ShareOf(stack, fires[i]))
      );

      Relight(east[1], true);
      Relight(east[2], true);
      Assert.False(Tick(stack).IsCrowded);
      Fire seventh = Join(stack, 1, 1, "h")[0];
      Assert.True(Tick(stack).IsCrowded);
      Relight(seventh, false);

      Set(stack.At(-3, 0, 1), null);
      Assert.Equal(3, Tick(stack).Fires.Count);
    } finally {
      World.LoadChunkAt(InChunk(stack, 1));
    }
  }

  // Fails when a live heat has the draught worked out each second, or a slow drift of it is never noticed.
  [Fact]
  public void The_draught_follows_the_heat_of_a_fire_by_steps() {
    Stack stack = Closed("bbbbbbbb");
    Fire hood = JoinAll(stack, "h f")[0][0];
    Assert.True(stack.Whole());
    SmokeStackDraught standing = Tick(stack);
    void Turn(float gasC, float heatKw) =>
      hood.Opening = hood.Opening with { GasHeat = gasC, HeatKw = heatKw };

    foreach ((float gasC, float kw) in new[] { (324f, 40.9f), (276f, 39.1f) }) {
      Turn(gasC, kw);
      Assert.Same(standing, Tick(stack));
    }
    Turn(326f, 40f);
    SmokeStackDraught hotter = Tick(stack);
    Assert.NotSame(standing, hotter);
    Turn(326f, 41.1f);
    Assert.NotSame(hotter, Tick(stack));
  }

  private static void SetAir(float heat) =>
    World
      .Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(new ClimateCondition { Temperature = heat });

  [Theory]
  [InlineData("f", "Hollow fires drawing: 1, draught 100%.")]
  [InlineData(
    "hh f+",
    "Hoods drawing: 2.\nNo draught in the east flue: block 3 from the stack is open to the east."
  )]
  [InlineData("s", "Forges drawing: 0.")]
  [InlineData("fs", "Hollow fires drawing: 1, draught 100%.")]
  [InlineData("hhhh", "Forges drawing: 0.\nToo many forges on the west flue.")]
  [InlineData(
    "hhh hhh f",
    "Forges drawing: 0.\nToo many forges on the chimney."
  )]
  [InlineData("x", "Forges drawing: 0.")]
  // Fails when a line names another side, a fire that gets no draught or has its bricks in, or an open end that is closed.
  public void The_intake_tells_what_draws_and_what_hinders_it(
    string joined,
    string lines
  ) {
    Stack stack = Closed("bbbbbbbb");
    JoinAll(stack, joined);
    Assert.True(stack.Whole());
    Tick(stack);

    string info = stack.Info();
    Assert.Equal(lines, info[(info.IndexOf('\n') + 1)..]);

    Set(stack.At(0, 0, -1), null);
    Tick(stack);
    Assert.Contains("Cold air: the front is open.", stack.Info());
  }

  // Fails when an open flue or front with no fire on the chimney goes untold, or one that is shut is told.
  [Fact]
  public void An_open_end_is_told_with_nothing_joined() {
    const string nothing = "Nothing joined.",
      west =
        "\nNo draught in the west flue: block 1 from the stack is open to the west.",
      front = "\nCold air: the front is open.";
    Stack stack = Closed("bbbbbbbb");
    Assert.True(stack.Whole());
    string Told() {
      Tick(stack);
      string info = stack.Info();
      return info[(info.IndexOf('\n') + 1)..];
    }

    Set(stack.At(-1, 0, 1), "iiex:flue-straight-fire-we");
    Assert.Equal(nothing + west, Told());
    Set(stack.At(0, 0, -1), null);
    Assert.Equal(nothing + front + west, Told());
    Set(stack.At(0, 0, -1), Red);
    Set(stack.At(-2, 0, 1), Red);
    Assert.Equal(nothing, Told());
  }

  // Fails when a client reads another share, side or cell than the server wrote.
  [Fact]
  public void A_client_reads_the_draught_the_server_worked_out() {
    Stack stack = Closed("bbbbbbbb");
    List<Fire>[] fires = JoinAll(stack, "hhhh f+ s");
    Set(stack.At(0, 0, -1), null);
    Assert.True(stack.Whole());
    Tick(stack);
    TreeAttribute tree = new();
    stack.Entity.ToTreeAttributes(tree);
    BlockEntitySmokeStackIntake client = new() {
      Pos = stack.Intake.Copy(),
      Block = stack.Entity.Block,
    };

    client.FromTreeAttributes(tree, World.World);
    client.Api = World.Api;

    SmokeStackDraught read = Assert.IsType<SmokeStackDraught>(client.Draught);
    Assert.True(read.Gives(stack.Entity.Draught));
    Assert.Equal(5, read.Fires.Count);
    Assert.True(read.Fires[^1].Stopped);
    Assert.True(read.IsFrontOpen);
    Assert.Equal([BlockFacing.WEST], read.CrowdedSides);
    Assert.Equal([BlockFacing.EAST], read.OpenSides);
    Assert.Equal(3, read.OpenFlues.Single().Block);
    FlueOpening open = fires[1][0].Opening;
    Assert.Equal(0f, read.ShareAt(open.Cell, open.Face));
  }

  private static string FlueInfo(BlockPos at) {
    using IDisposable lang = RealLang.Use("en");
    return World
      .World.BlockAccessor.GetBlock(at)
      .GetPlacedBlockInfo(World.World, at, World.Player().Player)
      .Replace("\r", "");
  }

  // Fails when a flue counts a forge that joins nearer the stack than it, or one the stack does not draw.
  [Fact]
  public void A_flue_tells_the_forges_that_draw_through_it() {
    Stack stack = Closed("bbbbbbbb");
    JoinAll(stack, "hfx hhhh");
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.Contains(
      "Forges drawing through it: 2\n",
      FlueInfo(stack.At(-1, 0, 1))
    );
    Assert.Contains(
      "Forges drawing through it: 1\n",
      FlueInfo(stack.At(-4, 0, 1))
    );
    Assert.DoesNotContain("through it", FlueInfo(stack.At(-7, 0, 1)));
    Assert.DoesNotContain("through it", FlueInfo(stack.At(1, 0, 1)));
  }

  // Fails when a flue counts a hollow fire with its bricks in, or drops it from the draught.
  [Fact]
  public void A_flue_leaves_out_a_stopped_fire() {
    Stack stack = Closed("bbbbbbbb");
    Fire stopped = JoinAll(stack, "hs")[0][1];
    Assert.True(stack.Whole());
    Tick(stack);

    Assert.True(ShareOf(stack, stopped) > 0f);
    Assert.Contains(
      "Forges drawing through it: 1\n",
      FlueInfo(stack.At(-1, 0, 1))
    );
    Assert.DoesNotContain("through it", FlueInfo(stack.At(-4, 0, 1)));
  }

  // Fails when boilers are named in a release without one, or counted among the forges.
  [Fact]
  public void A_flue_names_boilers_only_where_a_boiler_ships() {
    Stack stack = Closed("bbbbbbbb");
    JoinAll(stack, "bf");
    Assert.True(stack.Whole());
    Tick(stack);
    InRelease(
      "*",
      () =>
        Assert.Contains(
          "Forges drawing through it: 1\nBoilers drawing through it: 1\n",
          FlueInfo(stack.At(-1, 0, 1))
        )
    );
    InRelease(
      "alpha",
      () => Assert.DoesNotContain("Boiler", FlueInfo(stack.At(-1, 0, 1)))
    );
  }

  // Runs as in JoinAll, a boiler at the front where a b stands before them.
  private static float SmokeOf(string joined) {
    Stack stack = Closed("bbbbbbbb");
    if (joined.StartsWith('b'))
      SetFire('b', stack.At(0, 0, -1), BlockFacing.SOUTH);
    JoinAll(stack, joined.TrimStart('b'));
    Assert.True(stack.Whole());
    Tick(stack);
    return Smoke(stack).Sum(p => p.MinQuantity + p.AddQuantity);
  }

  // Fails when the smoke does not grow with the fires, grows past the sixth, rises over a fire that is out, or is missing
  // over a lit hollow fire that gets no draught.
  [Fact]
  public void The_smoke_grows_with_the_fires_that_draw_up_to_six() {
    float one = SmokeOf("f"),
      six = SmokeOf("hhh hhh");

    Assert.Equal(0f, SmokeOf("x"));
    Assert.Equal(0f, SmokeOf("x+"));
    Assert.Equal(0f, SmokeOf("hhhh"));
    Assert.True(one > 0f);
    Assert.Equal(8f / 3f, six / one, 0.01f);
    Assert.Equal(six, SmokeOf("bhhh hhh"));
    Assert.Equal(1.5f, one / SmokeOf("s"), 0.01f);
    Assert.Equal(1.5f, one / SmokeOf("ffff"), 0.01f);
  }

  // Fails when the smoke starts over the foot of the shaft (mutant: depth 2.5 in SmokeUp), leaves at a course that does not
  // count, beside the bore, or out of a covered stack.
  [Fact]
  public void The_smoke_leaves_the_last_course_that_counts() {
    Stack stack = Closed("bbbbbbbb.");
    JoinAll(stack, "f");
    Assert.True(stack.Whole());
    Tick(stack);
    BlockPos bore = stack.At(0, 0, 1);

    SimpleParticleProperties low = Smoke(stack)[0];
    Assert.Equal(bore.Y, low.MinPos.Y, 0.01);
    Assert.InRange(low.MinPos.X, bore.X, bore.X + 1);
    Assert.InRange(low.MinPos.Z, bore.Z, bore.Z + 1);

    Assert.Equal((true, 1), Spend('b', stack.Course(8)[0]));
    Tick(stack);
    SimpleParticleProperties high = Smoke(stack)[0];
    Assert.Equal(bore.Y, high.MinPos.Y, 0.01);
    Assert.Equal(1.0, high.AddPos.Y - low.AddPos.Y, 0.01);

    World
      .Accessor.GetRainMapHeightAt(
        Arg.Is<BlockPos>(p => p.X == bore.X && p.Z == bore.Z)
      )
      .Returns(bore.Y + 20);
    Assert.Empty(Smoke(stack));
  }

  [Theory]
  [InlineData("f", true)]
  [InlineData("x+", false)]
  // Fails when a stack without a lit fire sounds, or one with a fire is silent.
  public void The_draught_is_heard_while_a_fire_draws(string joined, bool heard) {
    Stack stack = Closed("bbbbbbbb");
    JoinAll(stack, joined);
    // The world is the class's; a sound is due only once the clock is past its clip.
    World.AdvanceBlockEntityTime((int)ExSounds.ClipLengthMs(ExSounds.Fire));
    World.World.ClearReceivedCalls();
    Assert.True(stack.Whole());
    Tick(stack);

    object?[][] plays =
    [
      .. World
        .World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
        )
        .Select(c => c.GetArguments())
        .Where(a =>
          ExSounds.Fire.Equals(a[0])
          && Math.Abs((double)a[1]! - stack.Intake.X) < 2
        ),
    ];
    Assert.Equal(heard, plays.Length > 0);
    Assert.All(plays, a => Assert.Equal([32f, 0.3f], a[^2..]));
  }

  // The mouth of a hood in m2, and the room's air in kg a m3.
  private const float HoodMouth = 1.44f;
  private const float AirDensity = 1.2f;

  [Theory]
  [InlineData(27f, 0.34f, true)]
  [InlineData(54f, 0.41f, false)]
  // Fails when three hoods on a run take in another m/s, 0.3 being what a hood spills at, or a fourth leaves the smallest fires over it.
  public void Three_hoods_on_a_run_keep_the_speed_a_fourth_takes(
    float heatKw,
    float least,
    bool spills
  ) {
    float[] speeds =
    [
      .. new[] { "hhh", "hhhh" }.Select(run =>
      {
        Stack stack = Closed("bbbbbbbb");
        List<Fire> hoods = JoinAll(stack, run)[0];
        foreach (Fire hood in hoods)
          hood.Opening = hood.Opening with { HeatKw = heatKw };
        Assert.True(stack.Whole());
        SmokeStackDraught draught = Tick(stack);
        return hoods.Min(h =>
            draught.KgPerSecondAt(h.Opening.Cell, h.Opening.Face)
          )
          / AirDensity
          / HoodMouth;
      }),
    ];

    Assert.True(
      Math.Abs(speeds[0] - least) < 0.0051f,
      string.Join(' ', speeds)
    );
    Assert.Equal(spills, speeds[1] < 0.3f);
  }

  #endregion

  // Fails when a course worked by its owner waits for the tick (mutant: CourseRing.Changed emptied).
  [Fact]
  public void A_course_changed_is_checked_at_once() {
    Stack stack = Stand().Lay("bbbbbbb.");
    Assert.False(stack.Whole());

    Assert.Equal((true, 1), Spend('b', stack.Course(7)[0]));
    Assert.True(stack.Entity.StructureComplete);
    Assert.True(TakeIron(stack.Course(7)[0]));
    Assert.False(stack.Entity.StructureComplete);
    Assert.Equal((true, 1), Spend('b', stack.Course(7)[0]));

    BlockPos brick = stack.Course(3)[2];
    Block held = World.GetBlock(brick);
    World.Accessor.SetBlock(0, brick);
    CourseWatch.OnChanged(World.World, brick, held);
    Assert.False(stack.Entity.StructureComplete);
    World.Accessor.SetBlock(held.BlockId, brick);
    CourseWatch.OnChanged(World.World, brick, held);
    Assert.True(stack.Entity.StructureComplete);
  }

  // Fails when a block that is no brick is sought a ring (mutant: the IsBrick guard of OnChanged dropped), or a
  // brick far from any is sought over the map (mutants: Under steps by 1; Nearest asks for the entity of every cell).
  [Fact]
  public void A_brick_far_from_any_ring_reads_few_blocks() {
    BlockPos at = Origin().Up(60);
    Set(at, Red);
    Block brick = World.GetBlock(at);
    World.Accessor.ClearReceivedCalls();

    CourseWatch.OnChanged(
      World.World,
      at,
      TestBlocks.Configure(new Block(), "game:soil-medium-none", 9690)
    );
    Assert.Empty(World.Accessor.ReceivedCalls());

    CourseWatch.OnChanged(World.World, at, brick);
    int reads = World.Accessor.ReceivedCalls().Count();
    Assert.True(reads <= 750, $"{reads} reads");
  }

  // Fails when a count takes the noun of another (mutant: CountForm answers 3).
  [Theory]
  [InlineData("en", 1, "Unfinished: 1 brick missing.")]
  [InlineData("en", 2, "Unfinished: 2 bricks missing.")]
  [InlineData("en", 21, "Unfinished: 21 bricks missing.")]
  [InlineData("ru", 1, "положить 1 блок кирпича")]
  [InlineData("ru", 2, "положить 2 блока кирпича")]
  [InlineData("ru", 5, "положить 5 блоков кирпича")]
  [InlineData("ru", 11, "положить 11 блоков кирпича")]
  [InlineData("ru", 21, "положить 21 блок кирпича")]
  [InlineData("uk", 1, "покласти 1 блок цегли")]
  [InlineData("uk", 2, "покласти 2 блоки цегли")]
  [InlineData("uk", 5, "покласти 5 блоків цегли")]
  [InlineData("uk", 11, "покласти 11 блоків цегли")]
  [InlineData("uk", 21, "покласти 21 блок цегли")]
  public void The_bricks_missing_take_the_noun_of_their_count(
    string lang,
    int count,
    string text
  ) {
    Stack stack = Stand().Lay("bbbbbbbb");
    foreach (BlockPos at in stack.Base().Take(count))
      Set(at, null);
    stack.Whole();
    using IDisposable real = RealLang.Use(lang);
    StringBuilder info = new();
    stack.Entity.GetBlockInfo(World.Player().Player, info);

    Assert.Contains(text, info.ToString());
  }

  // Fails when the watch leaves out a brick laid (mutant: the DidPlaceBlock line dropped) or broken (mutant: the
  // DidBreakBlock line dropped).
  [Fact]
  public void The_watch_hears_a_brick_laid_and_a_brick_broken() {
    Stack stack = Stand().Lay("bbbbbbbb");
    Assert.True(stack.Whole());
    new CourseWatch().StartServerSide(World.Api);
    BlockPos brick = stack.Course(3)[2];
    BlockSelection at = new() { Position = brick };
    Block held = World.GetBlock(brick);

    World.Accessor.SetBlock(0, brick);
    World.Api.Event.DidBreakBlock += Raise.Event<BlockBrokenDelegate>(
      World.Player().ServerPlayer!,
      held.BlockId,
      at
    );
    Assert.False(stack.Entity.StructureComplete);

    World.Accessor.SetBlock(held.BlockId, brick);
    World.Api.Event.DidPlaceBlock += Raise.Event<BlockPlacedDelegate>(
      World.Player().ServerPlayer!,
      0,
      at,
      null
    );
    Assert.True(stack.Entity.StructureComplete);
  }

  // Fails when the grate of an intake does not lie in its front (mutant: the rotateY of the `*-s` or the `*-w` shape
  // dropped).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_grate_lies_in_the_front_of_every_side(string side) {
    CompositeShape shape = Named("iiex:smokestack-intake-red-" + side).Shape;
    JObject bar = JObject
      .Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            shape.Base.Path + ".json"
          )
        )
      )
      .Descendants()
      .OfType<JObject>()
      .Single(e => (string?)e["name"] == "FrameBottom");
    float[] from = bar["from"]!.ToObject<float[]>()!;
    float[] to = bar["to"]!.ToObject<float[]>()!;
    Cuboidf box = new Cuboidf(
      from[0] / 16f,
      from[1] / 16f,
      from[2] / 16f,
      to[0] / 16f,
      to[1] / 16f,
      to[2] / 16f
    ).RotatedCopy(0f, shape.rotateY, 0f, new Vec3d(0.5, 0.5, 0.5));
    Vec3i front = BlockFacing.FromFirstLetter(side[0]).Normali;

    float depth =
      0.5f
      - (front.X * (box.X1 + box.X2) / 2f)
      - (front.Z * (box.Z1 + box.Z2) / 2f)
      + ((front.X + front.Z) / 2f);
    Assert.Equal(1.625f / 16f, depth, 1e-4f);
  }
}
