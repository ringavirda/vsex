using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The courses over a puddling hearth: which bricks are its ring, and what they take.</summary>
[Collection(ItemViewsCollection.Name)]
public class PuddlingRingTests : IClassFixture<PuddlingRingTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() => Current = Load();

    private static TestWorld Load() {
      TestWorld world = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in world.World.Blocks.Where(b =>
          b?.Code?.Path is { } path
          && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
        )
      )
        block.OnLoadedNative(world.Api);
      return world;
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private static TestWorld World => Loaded.Current;

  private const string Red = "game:brickcourse-four-running-red";
  private const string Flue = "iiex:flue-straight-red-ud";
  private const string Hoop = "iiex:hoop-thin";
  private const string Band = "iiex:band-thin";

  private static int _row;

  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(3000 + row * 20, 100, 3000);
  }

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private static void Set(string code, BlockPos pos) =>
    World.Accessor.SetBlock(Get(code).BlockId, pos);

  private static string CodeAt(BlockPos pos) =>
    World.GetBlock(pos).Code.ToString();

  /// <summary>The eight cells of a ring as they lie on a hearth facing north: offset from the bore, corner,
  /// side.</summary>
  private static readonly (int X, int Z, bool Corner, string Side)[] Places =
  [
    (-1, -1, true, "w"),
    (0, -1, false, "n"),
    (1, -1, true, "n"),
    (-1, 0, false, "w"),
    (1, 0, false, "e"),
    (-1, 1, true, "s"),
    (0, 1, false, "s"),
    (1, 1, true, "e"),
  ];

  /// <summary>A hearth and the column of its chimney.</summary>
  private sealed record Chimney(BlockPos Hearth, Block Block) {
    public BlockPos Bore(int y) {
      Vec3i off = ExOrientation.RotateOffset(
        3,
        y,
        -1,
        ExOrientation.AngleFromSide(Block.Variant["side"])
      );
      return Hearth.AddCopy(off.X, off.Y, off.Z);
    }

    public List<BlockPos> Ring(int y) =>
      [.. Places.Select(p => Bore(y).AddCopy(p.X, 0, p.Z))];

    public List<BlockPos> Lay(int y, string code = Red) {
      List<BlockPos> ring = Ring(y);
      foreach (BlockPos at in ring)
        Set(code, at);
      return ring;
    }

    /// <summary>A wall of three bricks against the ring at <paramref name="y"/>, on the side away from the
    /// hearth.</summary>
    public List<BlockPos> Wall(int y, string code) {
      Vec3i off = ExOrientation.RotateOffset(
        0,
        0,
        -2,
        ExOrientation.AngleFromSide(Block.Variant["side"])
      );
      Vec3i along = ExOrientation.RotateOffset(
        1,
        0,
        0,
        ExOrientation.AngleFromSide(Block.Variant["side"])
      );
      List<BlockPos> wall =
      [
        .. Enumerable
          .Range(-1, 3)
          .Select(i =>
            Bore(y).AddCopy(off.X + i * along.X, 0, off.Z + i * along.Z)
          ),
      ];
      foreach (BlockPos at in wall)
        Set(code, at);
      return wall;
    }
  }

  private static Chimney Stand(string side = "n", BlockPos? at = null) {
    Block block = Get($"iiex:furnace-puddlinghearth-{side}");
    BlockPos hearth = at ?? Origin();
    World.Accessor.SetBlock(block.BlockId, hearth, new ItemStack(block));
    return new(hearth, block);
  }

  private static (bool Done, string Code, int Spent) Iron(
    string item,
    BlockPos at
  ) {
    ItemStack stack = new(World.World.GetItem(new AssetLocation(item)), 1) {
      StackSize = 2,
    };
    DummySlot slot = new(stack);
    BlockSelection sel = new() { Position = at };
    string code;
    bool done = item.Contains("hoop")
      ? ItemHoop.TryHoop(
        World.World,
        slot,
        sel,
        item == Hoop,
        false,
        true,
        out code
      )
      : ItemBand.TryBand(World.World, slot, sel, false, true, out code);
    return (done, code, 2 - (slot.Itemstack?.StackSize ?? 0));
  }

  private static List<string> Codes(IEnumerable<BlockPos> cells) =>
    [.. cells.Select(CodeAt)];

  private static bool Unhoop(BlockPos at) =>
    BrickUnhoop.TryUnhoop(World.World, World.Player().Player, at);

  private static CourseRing? At(BlockPos cell) =>
    CourseRing.At(World.Accessor, cell);

  private static string Ironed(string item, bool corner, string side) =>
    item == Hoop
      ? $"iiex:hoopedbrick-{(corner ? "thincorner" : "thin")}-red-{side}"
      : $"iiex:bandedbrick-{(corner ? "thincorner" : "thin")}-red-{side}";

  // Three walls long, its near wall against the ring's face `side`; index 9 is in that wall.
  private static List<BlockPos> House(BlockPos bore, int side) {
    List<BlockPos> cells = [];
    for (int x = -3; x <= 3; x++)
      for (int z = 2; z <= 4; z++) {
        if (Math.Abs(x) != 3 && z == 3)
          continue;
        Vec3i off = ExOrientation.RotateOffset(x, 0, z, side * 90);
        cells.Add(bore.AddCopy(off.X, off.Y, off.Z));
        Set(Red, cells[^1]);
      }
    return cells;
  }

  // A right click with the iron in hand and a hammer in the off hand, or with the crowbar.
  private static void Click(BlockPos at, string? iron) {
    TestPlayer player = World.Player();
    if (iron == null) {
      player.Interact(at, CrowbarTool.In(World), seconds: 1f);
      return;
    }
    Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));
    ItemStack held = new(World.World.GetItem(new AssetLocation(iron)), 2);
    if (!player.Interact(at, held))
      player.UseHeld(at, held, null, BlockFacing.UP, false, false, 0f);
  }

  private static void Strip(IEnumerable<BlockPos> house) {
    // A bare brick breaks a course: each ironed stretch takes its own crowbar.
    foreach (BlockPos at in house)
      if (CodeAt(at) != Red)
        Click(at, null);
  }

  // The same codes cell for cell. A wide band shows on open faces only, so under it a brick touched from outside
  // its own cells is not compared.
  private static void AssertLaidAlike(
    List<BlockPos> expected,
    List<BlockPos> actual,
    string iron
  ) {
    for (int i = 0; i < actual.Count; i++) {
      bool touched = BlockFacing.HORIZONTALS.Any(f =>
        !actual.Contains(actual[i].AddCopy(f))
        && World.Accessor.GetBlock(actual[i].AddCopy(f)).BlockId != 0
      );
      if (iron != "iiex:band" || !touched)
        Assert.Equal(CodeAt(expected[i]), CodeAt(actual[i]));
    }
  }

  public static TheoryData<string, string> IronsAndTurns() {
    TheoryData<string, string> data = [];
    foreach (string iron in new[] { "iiex:band", Band, "iiex:hoop", Hoop })
      foreach (string turn in new[] { "n", "e" })
        data.Add(iron, turn);
    return data;
  }

  // Fails when an iron laid on or taken off a house against the chimney does other than on a free house, or
  // touches the ring; or one on the ring does other than the ring's rule, or touches the house.
  [Theory]
  [MemberData(nameof(IronsAndTurns))]
  public void A_house_against_the_chimney_and_its_ring_share_no_iron(
    string iron,
    string turn
  ) {
    bool narrow = iron == Hoop || iron == Band;
    for (int side = 0; side < 4; side++) {
      Chimney chimney = Stand(turn);
      BlockPos apart = Origin();
      int[] courses = [3, 4];
      List<BlockPos>[] rings = [.. courses.Select(y => chimney.Lay(y))];
      foreach (int y in courses)
        Set(Flue, chimney.Bore(y));
      List<BlockPos>[] houses =
      [
        .. courses.Select(y => House(chimney.Bore(y), side)),
      ];
      List<BlockPos>[] free =
      [
        .. courses.Select(y => House(apart.AddCopy(0, y, 0), side)),
      ];
      List<BlockPos> ringCells = [.. rings.SelectMany(r => r)];
      List<BlockPos> houseCells = [.. houses.SelectMany(h => h)];

      for (int level = 0; level < courses.Length; level++) {
        List<BlockPos> house = houses[level];
        List<BlockPos> ring = rings[level];
        Vec3i near = ExOrientation.RotateOffset(0, 0, 1, side * 90);
        BlockPos face = chimney
          .Bore(courses[level])
          .AddCopy(near.X, near.Y, near.Z);

        Click(house[9], iron);
        Click(free[level][9], iron);

        Assert.All(ringCells, at => Assert.Equal(Red, CodeAt(at)));
        AssertLaidAlike(free[level], house, iron);
        Assert.Equal(iron != Band, house.Any(at => CodeAt(at) != Red));

        Strip(house);
        Strip(free[level]);

        Assert.All(
          ringCells.Concat(houseCells),
          at => Assert.Equal(Red, CodeAt(at))
        );

        CourseRing found = At(face)!;
        if (!narrow) {
          (bool done, string code, int spent) = Iron(iron, face);
          Assert.False(done);
          Assert.Equal(PuddlingCourse.NarrowOnlyCode, code);
          Assert.Equal(0, spent);
        }
        Click(face, iron);

        foreach (BlockPos at in ring) {
          (bool corner, string place) = found.Place(at);
          Assert.Equal(narrow ? Ironed(iron, corner, place) : Red, CodeAt(at));
        }
        Assert.All(
          rings[1 - level].Concat(houseCells),
          at => Assert.Equal(Red, CodeAt(at))
        );

        // With both ironed, the crowbar on the house leaves the ring its iron.
        List<string> strapped = Codes(ring);
        Click(house[9], iron);
        Strip(house);

        Assert.Equal(strapped, Codes(ring));
        Assert.All(houseCells, at => Assert.Equal(Red, CodeAt(at)));

        Click(house[9], iron);
        List<string> hooped = Codes(house);
        Click(face, null);

        Assert.All(ringCells, at => Assert.Equal(Red, CodeAt(at)));
        Assert.Equal(hooped, Codes(house));
        Strip(house);
      }
    }
  }

  [Theory]
  [InlineData("n")]
  [InlineData("w")]
  [InlineData("s")]
  [InlineData("e")]
  // Fails when the hearth's ring is not known at some turn, or a brick wall against it is ironed or unironed with
  // it (mutants: PuddlingCourse.At answers nothing; one angle alone).
  public void A_course_against_a_wall_takes_its_iron_alone(string side) {
    foreach (string item in new[] { Hoop, Band })
      foreach (string brick in new[] { Red, "iiex:bandedbrick-face-red-n" }) {
        Chimney chimney = Stand(side);
        List<BlockPos> ring = chimney.Lay(4);
        List<BlockPos> wall = chimney.Wall(4, brick);
        List<string> stood = Codes(wall);
        CourseRing found = At(ring[1])!;

        (bool done, _, int spent) = Iron(item, ring[1]);

        Assert.True(done);
        Assert.Equal(1, spent);
        Assert.Equal(stood, Codes(wall));
        foreach (BlockPos at in ring) {
          (bool corner, string place) = found.Place(at);
          Assert.Equal(Ironed(item, corner, place), CodeAt(at));
        }

        Assert.True(Unhoop(ring[1]));

        Assert.Equal(stood, Codes(wall));
        Assert.All(ring, at => Assert.DoesNotContain("thin", CodeAt(at)));
      }
  }

  [Theory]
  [InlineData("iiex:band", "iiex-chimneynarrow")]
  [InlineData("iiex:hoop", "iiex-chimneynarrow")]
  // Fails when a wide iron goes on the ring.
  public void A_wide_iron_is_refused(string item, string refusal) {
    Chimney chimney = Stand();
    List<BlockPos> ring = chimney.Lay(5);
    List<string> stood = Codes(ring);

    (bool done, string code, int spent) = Iron(item, ring[0]);

    Assert.False(done);
    Assert.Equal(refusal, code);
    Assert.Equal(0, spent);
    Assert.Equal(stood, Codes(ring));
  }

  [Theory]
  [InlineData(Hoop, Band, "iiex-chimneyhooped")]
  [InlineData(Band, Hoop, "iiex-chimneybanded")]
  // Fails when the second kind goes on another course of the ring, or a wide iron left on it sets a kind.
  public void One_kind_on_the_whole_ring(
    string first,
    string second,
    string refusal
  ) {
    Chimney chimney = Stand();
    chimney.Lay(3, "iiex:hoopedbrick-face-red-n");
    chimney.Lay(4, "iiex:bandedbrick-face-red-n");
    List<BlockPos> low = chimney.Lay(5);
    List<BlockPos> high = chimney.Lay(12);

    Assert.True(Iron(first, low[0]).Done);
    (bool done, string code, int spent) = Iron(second, high[0]);

    Assert.False(done);
    Assert.Equal(refusal, code);
    Assert.Equal(0, spent);
    Assert.All(high, at => Assert.Equal(Red, CodeAt(at)));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  // Fails when the ring runs past the bare flue, a search begun on the wall takes the ring's cells, or a flue in
  // the bore hides the ring.
  public void The_ring_ends_where_the_flue_stands_bare(bool flued) {
    Chimney chimney = Stand();
    for (int y = 3; y <= 5; y++)
      chimney.Lay(y);
    if (flued)
      for (int y = 3; y <= 9; y++)
        Set(Flue, chimney.Bore(y));
    List<BlockPos> wall = chimney.Wall(4, Red);
    // Two bricks of a wall in cells the ring would hold at its eighth course.
    BlockPos beside = chimney.Ring(10)[1],
      next = chimney.Ring(10)[2];
    Set(Red, beside);
    Set(Red, next);
    if (flued)
      Set(Flue, chimney.Bore(10));
    List<BlockPos> ring = chimney.Ring(4);
    List<string> stood = Codes(ring);

    Assert.Equal(!flued, At(beside) != null);
    Assert.Equal(flued ? 5 : 16, At(ring[0])!.LastY - chimney.Hearth.Y);

    Assert.True(Iron("iiex:band", wall[1]).Done);

    Assert.Equal(stood, Codes(ring));
    Assert.All(wall, at => Assert.StartsWith("iiex:bandedbrick", CodeAt(at)));
  }

  [Fact]
  // Fails when an ironed course over a short one does not carry the ring past it.
  public void An_ironed_course_over_a_short_one_keeps_the_ring() {
    Chimney chimney = Stand();
    Set(Flue, chimney.Bore(5));
    Set(Red, chimney.Ring(5)[0]);
    List<BlockPos> over = chimney.Lay(7);
    Assert.False(At(over[0])!.Narrow);

    chimney.Lay(7, "iiex:hoopedbrick-thin-red-n");

    Assert.True(At(over[0])!.Narrow);
  }

  [Theory]
  [InlineData(2, false)]
  [InlineData(3, true)]
  [InlineData(16, true)]
  [InlineData(17, false)]
  // Fails when the ring starts or ends a course off.
  public void The_ring_runs_from_three_to_sixteen(int y, bool held) {
    Chimney chimney = Stand();

    Assert.Equal(
      held,
      At(chimney.Lay(y)[1]) != null && At(chimney.Ring(y)[1])!.Narrow
    );
  }

  [Theory]
  [InlineData("iiex:furnace-puddlinghearth-n")]
  [InlineData("iiex:furnace-puddlinghearth-e")]
  [InlineData("iiex:furnace-puddlinghearth-s")]
  [InlineData("iiex:furnace-puddlinghearth-w")]
  [InlineData("iiex:furnace-puddlinghearthmirror-n")]
  [InlineData("iiex:furnace-puddlinghearthmirror-e")]
  [InlineData("iiex:furnace-puddlinghearthmirror-s")]
  [InlineData("iiex:furnace-puddlinghearthmirror-w")]
  // Fails when a height or a hand of the hearth is passed over, or a column beside its bore's counts (mutants:
  // HearthTall 5; the mirrored frames dropped; the guards of Under on the filler's column and on the highest dropped).
  public void Every_height_of_a_chimney_finds_its_hearth(string hearth) {
    Block block = Get(hearth);
    BlockPos at = Origin();
    World.Accessor.SetBlock(block.BlockId, at, new ItemStack(block));
    Vec3i off = PuddlingFrame.Of(block).Offset(new Vec3i(3, 0, -1));
    BlockPos bore = at.AddCopy(off.X, 0, off.Z);

    Assert.Equal(
      Enumerable.Range(3, 14),
      Enumerable
        .Range(0, 24)
        .Where(y =>
          PuddlingCourse
            .At(World.Accessor, bore.AddCopy(1, y, 0))
            ?.Principal.Equals(at) == true
        )
    );
    Assert.Equal(
      Enumerable.Range(3, 30).Select(y => (int?)(y - 3)),
      Enumerable
        .Range(0, 40)
        .Select(y =>
          PuddlingCourse.CoursesUnder(World.Accessor, bore.UpCopy(y))
        )
        .Where(n => n != null)
    );
    Assert.All(
      Places,
      p =>
        Assert.Null(
          PuddlingCourse.CoursesUnder(World.Accessor, bore.AddCopy(p.X, 9, p.Z))
        )
    );
  }

  [Fact]
  // Fails when a chimney top does not end the ring under it.
  public void The_ring_ends_under_a_top() {
    const int y = 9;
    Chimney chimney = Stand();
    Set("iiex:furnace-puddlingtop-n", chimney.Bore(y));

    CourseRing ring = At(chimney.Lay(5)[1])!;

    Assert.Equal(y - 1, ring.LastY - chimney.Hearth.Y);
    Assert.Null(At(chimney.Ring(y + 1)[1]));
  }

  [Fact]
  // Fails when two chimneys wall to wall are read as one course.
  public void Two_chimneys_side_by_side_keep_their_own_iron() {
    Chimney west = Stand();
    Chimney east = Stand(at: west.Hearth.AddCopy(3, 0, 0));
    List<BlockPos> first = west.Lay(4);
    List<BlockPos> second = east.Lay(4);

    Assert.True(Iron(Hoop, first[1]).Done);
    Assert.True(Iron(Band, second[1]).Done);

    Assert.All(first, at => Assert.StartsWith("iiex:hoopedbrick", CodeAt(at)));
    Assert.All(second, at => Assert.StartsWith("iiex:bandedbrick", CodeAt(at)));
  }

  [Theory]
  [InlineData(Hoop, "iiex:hoopedbrick-thin")]
  [InlineData(Band, "iiex:bandedbrick-thin")]
  // Fails when placing the hearth does not draw the ring over it by place, or breaking it does not pick the ring
  // again by its neighbours (mutants: no redraw on placing; none on removal).
  public void The_hearth_redraws_the_ring_over_it(string item, string family) {
    BlockPos at = Origin();
    Block block = Get("iiex:furnace-puddlinghearth-n");
    Chimney chimney = new(at, block);
    List<BlockPos> ring = chimney.Ring(4);
    // Every cell a thin brick of one side, as no place of a ring draws them all.
    chimney.Lay(4, $"{family}-red-n");
    // A banded wall joins the ring's course once no hearth holds the ring.
    const string Banded = "iiex:bandedbrick-face-red-n";
    List<BlockPos> wall = chimney.Wall(4, Banded);

    World.Accessor.SetBlock(block.BlockId, at, new ItemStack(block));

    for (int i = 0; i < ring.Count; i++)
      Assert.Equal(
        Ironed(item, Places[i].Corner, Places[i].Side),
        CodeAt(ring[i])
      );
    List<string> owned = Codes(ring);

    World.Accessor.SetBlock(0, at);
    block.OnBlockRemoved(World.World, at);

    Assert.Null(At(ring[1]));
    if (item == Hoop)
      Assert.NotEqual(owned, Codes(ring));
    else
      Assert.Equal(owned, Codes(ring));
    Assert.All(wall, p => Assert.Equal(Banded, CodeAt(p)));
  }

  [Fact]
  // Fails when an upright flue in the bore hides a ring with no hearth under it (mutant: an open bore is air).
  public void A_free_ring_round_a_flue_takes_the_small_band() {
    BlockPos bore = Origin();
    List<BlockPos> ring = [.. Places.Select(p => bore.AddCopy(p.X, 0, p.Z))];
    foreach (BlockPos at in ring)
      Set(Red, at);
    Set(Flue, bore);

    Assert.True(Iron(Band, ring[1]).Done);

    Assert.Equal("iiex:bandedbrick-step-red-n", CodeAt(ring[1]));
  }
}
