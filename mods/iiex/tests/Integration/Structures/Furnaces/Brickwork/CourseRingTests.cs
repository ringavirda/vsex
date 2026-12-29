using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ring of bricks round an open cell: whose it is, and what its bricks wear.</summary>
public class CourseRingTests {
  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = Load();

      private static TestWorld Load() {
        TestWorld world = ItemViewsCollection.LoadIiex();
        foreach (
          Block block in world.World.Blocks.Where(b =>
            b?.Code?.Path is { } path
            && (
              path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick")
            )
          )
        )
          block.OnLoadedNative(world.Api);
        world.Register(
          new Hearth {
            Code = new AssetLocation("test:ringhearth"),
            BlockId = 64001,
          }
        );
        return world;
      }

      public void Dispose() {
        Current.Dispose();
        ItemViewsCollection.Reseed();
      }
    }

    /// <summary>A hearth whose ring stands round the column straight above its principal.</summary>
    private sealed class Hearth : Block, ICourseRingOwner {
      /// <summary>The refusal of the hearth at each of these cells.</summary>
      public static readonly Dictionary<BlockPos, string> Refusals = [];

      public CourseRing? RingAt(
        IBlockAccessor blocks,
        BlockPos principal,
        BlockPos cell
      ) {
        int x = Math.Abs(cell.X - principal.X),
          z = Math.Abs(cell.Z - principal.Z);
        return Math.Max(x, z) != 1
          ? null
          : new CourseRing(
            new BlockPos(principal.X, cell.Y, principal.Z),
            principal.Y + 1,
            principal.Y + 18,
            true
          );
      }

      public string? Refusal(
        IBlockAccessor blocks,
        BlockPos principal,
        BlockPos cell,
        CourseIron iron
      ) => Refusals.GetValueOrDefault(principal);
    }

    private static TestWorld World => Loaded.Current;

    private const string Red = "game:brickcourse-four-running-red";

    private static int _row;

    private static BlockPos Origin() {
      int row = System.Threading.Interlocked.Increment(ref _row);
      return new BlockPos(1400 + row * 16, 100, 1400);
    }

    private static Block Get(string code) =>
      World.World.GetBlock(new AssetLocation(code));

    private static void Set(string code, BlockPos pos) =>
      World.Accessor.SetBlock(Get(code).BlockId, pos);

    private static string CodeAt(BlockPos pos) =>
      World.GetBlock(pos).Code.ToString();

    /// <summary>The eight cells of a ring by their place: offset from the bore, corner, side.</summary>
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

    private static List<BlockPos> Lay(string code, BlockPos bore) {
      List<BlockPos> cells = [];
      foreach ((int x, int z, _, _) in Places) {
        cells.Add(bore.AddCopy(x, 0, z));
        Set(code, cells[^1]);
      }
      return cells;
    }

    private static void Own(BlockPos bore, int depth) =>
      Set("test:ringhearth", bore.DownCopy(depth));

    private static CourseRing? At(BlockPos cell) =>
      CourseRing.At(World.Accessor, cell);

    // Three walls long, its near wall against the ring's face `side`.
    private static List<BlockPos> House(BlockPos bore, int side) {
      List<BlockPos> cells = [];
      for (int x = -3; x <= 3; x++)
        for (int z = 2; z <= 4; z++) {
          if (Math.Abs(x) != 3 && z == 3)
            continue;
          BlockPos turned = ExOrientation.GlobalPos(
            new BlockPos(0, 0, 0),
            x,
            0,
            z,
            side * 90
          );
          cells.Add(bore.AddCopy(turned.X, turned.Y, turned.Z));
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

    private static List<string> Codes(IEnumerable<BlockPos> cells) =>
      [.. cells.Select(CodeAt)];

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

    // Fails when an iron laid on or taken off a house against an owned ring does other than on a free house, or
    // touches the ring; or one on the ring does other than with no house, or touches the house.
    [Theory]
    [InlineData("iiex:band")]
    [InlineData("iiex:band-thin")]
    [InlineData("iiex:hoop")]
    [InlineData("iiex:hoop-thin")]
    public void A_house_against_an_owned_ring_and_the_ring_share_no_iron(
      string iron
    ) {
      for (int side = 0; side < 4; side++) {
        BlockPos bore = Origin(),
          alone = Origin();
        Own(bore, 2);
        Own(alone, 2);
        List<BlockPos> ring = Lay(Red, bore),
          lone = Lay(Red, alone);
        List<BlockPos> house = House(bore, side),
          free = House(Origin(), side);
        // The middle of the wall that stands against the ring.
        const int click = 9;

        Click(house[click], iron);
        Click(free[click], iron);

        Assert.All(ring, at => Assert.Equal(Red, CodeAt(at)));
        AssertLaidAlike(free, house, iron);
        Assert.Equal(
          iron != "iiex:band-thin",
          house.Any(at => CodeAt(at) != Red)
        );

        // A bare brick breaks a course: each ironed stretch takes its own crowbar.
        foreach (BlockPos at in house.Concat(free))
          if (CodeAt(at) != Red)
            Click(at, null);

        Assert.All(ring.Concat(house), at => Assert.Equal(Red, CodeAt(at)));

        Click(ring[1], iron);
        Click(lone[1], iron);

        AssertLaidAlike(lone, ring, iron);
        Assert.All(ring, at => Assert.NotEqual(Red, CodeAt(at)));
        Assert.All(house, at => Assert.Equal(Red, CodeAt(at)));

        // With both ironed, the crowbar on the house leaves the ring its iron.
        List<string> strapped = Codes(ring);
        Click(house[click], iron);
        foreach (BlockPos at in house)
          if (CodeAt(at) != Red)
            Click(at, null);

        Assert.Equal(strapped, Codes(ring));
        Assert.All(house, at => Assert.Equal(Red, CodeAt(at)));

        Click(ring[1], null);

        Assert.All(ring.Concat(house), at => Assert.Equal(Red, CodeAt(at)));
      }
    }

    [Fact]
    // Fails when a wall against an owner's ring changes the ring's cells or places (mutant: no owner is sought).
    public void A_wall_against_an_owned_ring_changes_neither_cells_nor_places() {
      BlockPos bore = Origin();
      Own(bore, 2);
      List<BlockPos> ring = Lay(Red, bore);
      for (int x = 2; x < 5; x++)
        Set(Red, bore.AddCopy(x, 0, -1));
      Assert.Equal(
        11,
        BrickCourse.Find(ring[0], p => World.GetBlock(p).BlockId != 0)!.Count
      );

      foreach ((int x, int z, bool corner, string side) in Places) {
        CourseRing found = At(bore.AddCopy(x, 0, z))!;
        Assert.Equal(bore, found.Bore);
        Assert.Equal(ring.ToHashSet(), found.Cells(bore.Y).ToHashSet());
        Assert.Equal((corner, side), found.Place(bore.AddCopy(x, 0, z)));
        Assert.True(found.Narrow);
      }
    }

    [Fact]
    // Fails when two rings that touch share a bore or lose their places.
    public void Two_rings_side_by_side_each_keep_their_own_bore() {
      BlockPos west = Origin();
      BlockPos east = west.AddCopy(3, 0, 0);
      foreach (BlockPos bore in new[] { west, east }) {
        Own(bore, 1);
        Lay(Red, bore);
      }

      Assert.Equal(west, At(west.AddCopy(1, 0, 0))!.Bore);
      Assert.Equal(east, At(east.AddCopy(-1, 0, 0))!.Bore);
    }

    [Fact]
    // Fails when a ring answers a place for a cell outside it.
    public void Only_the_eight_round_the_bore_have_a_place() {
      CourseRing ring = new(Origin(), 0, 0, false);

      Assert.Throws<ArgumentException>(() => ring.Place(ring.Bore));
      Assert.Equal(
        ring.Bore.AddCopy(-1, 4, -1),
        ring.Cells(ring.Bore.Y + 4)[0]
      );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    // Fails when a cell in two rings takes the first owner found rather than the nearer in height.
    public void The_nearer_of_two_owners_has_the_cell(bool eastNearer) {
      BlockPos west = Origin();
      BlockPos east = west.AddCopy(2, 0, 0);
      Own(west, eastNearer ? 4 : 2);
      Own(east, eastNearer ? 2 : 4);

      Assert.Equal(eastNearer ? east : west, At(west.AddCopy(1, 0, 0))!.Bore);
    }

    [Theory]
    [InlineData(18, true)]
    [InlineData(19, false)]
    // Fails when the walk down the bore stops short of 18 cells or passes them.
    public void The_owner_is_sought_eighteen_cells_down(int depth, bool found) {
      BlockPos bore = Origin();
      Own(bore, depth);
      for (int down = 1; down < depth; down += 2)
        Set("iiex:furnace-chargepile", bore.DownCopy(down));

      Assert.Equal(found, At(bore.AddCopy(1, 0, 0)) != null);
    }

    [Fact]
    // Fails when a filler over an owner does not stand for it (mutant: the block of the cell alone is asked).
    public void A_filler_stands_for_its_owner() {
      BlockPos bore = Origin();
      BlockPos principal = bore.UpCopy(5);
      Set("test:ringhearth", principal);
      World.PlaceFiller(bore.DownCopy(1), principal: principal);

      Assert.Equal(bore, At(bore.AddCopy(1, 0, 0))!.Bore);
    }

    [Theory]
    [InlineData("iiex:furnace-chargepile")]
    [InlineData("iiex:flue-straight-fire-ud")]
    // Fails when charge or a flue in the bore hides an owner's ring from its irons (mutant: an owner's bore is air).
    public void An_owned_ring_takes_and_gives_its_band_round_a_filled_bore(
      string fill
    ) {
      BlockPos bore = Origin();
      Own(bore, 2);
      List<BlockPos> ring = Lay(Red, bore);
      Set(fill, bore);
      // Off the ring path these two would take the straps the ring's cells get without them.
      for (int x = 2; x < 5; x++) {
        Set(Red, bore.AddCopy(x, 0, -1));
        Set(Red, bore.AddCopy(-x, 0, -1));
      }
      var player = World.Player();
      player.GameMode = EnumGameMode.Survival;
      player.ActiveSlot.Itemstack = new ItemStack(
        World.World.GetItem(new AssetLocation("iiex:band")),
        2
      );

      Assert.True(
        ItemBand.TryBand(
          World.World,
          player.ActiveSlot,
          new BlockSelection { Position = ring[1] },
          false,
          true,
          out _
        )
      );
      Assert.Equal("iiex:bandedbrick-face-red-n", CodeAt(ring[1]));
      Assert.Equal("iiex:bandedbrick-corner-red-w", CodeAt(ring[0]));
      Assert.True(BrickUnhoop.TryUnhoop(World.World, player.Player, ring[1]));
      Assert.All(ring, at => Assert.Equal(Red, CodeAt(at)));
    }

    [Fact]
    // Fails when a filled cell is still taken for a free ring's bore.
    public void A_filled_bore_gives_no_free_ring() {
      BlockPos bore = Origin();
      Lay(Red, bore);
      Set("iiex:furnace-chargepile", bore);

      Assert.Null(At(bore.AddCopy(1, 0, 0)));
    }

    [Fact]
    // Fails when a free ring's foot or top is not the end of the courses in line with it.
    public void A_free_ring_runs_over_the_courses_in_line() {
      BlockPos bore = Origin();
      foreach (int dy in new[] { -3, -1, 0, 1, 2 })
        Lay(Red, bore.AddCopy(0, dy, 0));

      CourseRing ring = At(bore.AddCopy(0, 0, 1))!;

      Assert.Equal(new CourseRing(bore, bore.Y - 1, bore.Y + 2, false), ring);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(0, -1)]
    [InlineData(2, -1)]
    // Fails when a course of nine bricks, of seven, or of eight that are not the ring passes for a free ring.
    public void A_free_ring_is_eight_bricks_exactly(int extra, int missing) {
      BlockPos bore = Origin();
      Lay(Red, bore);
      if (extra != 0)
        Set(Red, bore.AddCopy(extra, 0, 0));
      if (missing != 0)
        World.Accessor.SetBlock(0, bore.AddCopy(0, 0, missing));

      Assert.Null(At(bore.AddCopy(-1, 0, 0)));
    }

    private static void Change(BlockPos pos) =>
      World.GetBlock(pos).OnNeighbourBlockChange(World.World, pos, pos);

    [Theory]
    [InlineData("banded", "face", "corner", "bandedbrick")]
    [InlineData("banded", "thin", "thincorner", "bandedbrick")]
    [InlineData("hooped", "face", "corner", "hoopedbrick")]
    [InlineData("hooped", "thin", "thincorner", "hoopedbrick")]
    // Fails when a wall beside an owner's ring re-picks its bricks (mutant: the neighbours are asked), or an exchange loses the brick's colour or width.
    public void A_wall_beside_a_ring_leaves_its_places(
      string wall,
      string face,
      string corner,
      string family
    ) {
      BlockPos bore = Origin();
      Own(bore, 2);
      foreach ((int x, int z, bool isCorner, _) in Places)
        Set(
          $"iiex:{family}-{(isCorner ? corner : face)}-red-n",
          bore.AddCopy(x, 0, z)
        );
      for (int x = 2; x < 5; x++)
        Set($"iiex:{wall}brick-face-red-n", bore.AddCopy(x, 0, -1));

      foreach ((int x, int z, _, _) in Places)
        Change(bore.AddCopy(x, 0, z));

      foreach ((int x, int z, bool isCorner, string side) in Places)
        Assert.Equal(
          $"iiex:{family}-{(isCorner ? corner : face)}-red-{side}",
          CodeAt(bore.AddCopy(x, 0, z))
        );
    }

    [Theory]
    [InlineData("iiex:hoopedbrick-plain-red-n", "iiex:hoopedbrick-face-red-n")]
    [InlineData(
      "iiex:hoopedbrick-thinplain-red-n",
      "iiex:hoopedbrick-thin-red-n"
    )]
    [InlineData("iiex:bandedbrick-plain-red", "iiex:bandedbrick-face-red-n")]
    [InlineData("iiex:bandedbrick-end-red-s", "iiex:bandedbrick-face-red-n")]
    // Fails when a brick set in a ring does not take its place (mutant: the placed hook settles by neighbours).
    public void A_brick_set_in_a_ring_takes_its_place(
      string placed,
      string expected
    ) {
      BlockPos bore = Origin();
      Own(bore, 2);
      BlockPos at = bore.AddCopy(0, 0, -1);
      Set(placed, at);

      World.GetBlock(at).OnBlockPlaced(World.World, at);

      Assert.Equal(expected, CodeAt(at));
    }

    [Theory]
    [InlineData("iiex:bandedbrick-lined-red-n")]
    [InlineData("iiex:bandedbrick-linedcorner-red-n")]
    [InlineData("iiex:bandedbrick-linedface-red-n")]
    [InlineData("iiex:bandedbrick-cornerleft-red-n")]
    [InlineData("iiex:hoopedbrick-linedface-red-s")]
    // Fails when a lined brick or a door corner in a ring is re-picked.
    public void A_lined_brick_or_a_door_corner_stays_as_placed(string code) {
      BlockPos bore = Origin();
      Own(bore, 2);
      BlockPos at = bore.AddCopy(1, 0, 0);
      Set(code, at);
      Set(Red, at.AddCopy(1, 0, 0));

      Change(at);

      Assert.Equal(code, CodeAt(at));
    }

    [Fact]
    // Fails when a thin brick with no owner is re-picked, where only an owner's ring turns it.
    public void A_thin_banded_brick_with_no_owner_stays_as_placed() {
      BlockPos bore = Origin();
      Lay("iiex:bandedbrick-thin-red-n", bore);

      Change(bore.AddCopy(1, 0, 1));

      Assert.Equal(
        "iiex:bandedbrick-thin-red-n",
        CodeAt(bore.AddCopy(1, 0, 1))
      );
    }

    private static ItemSlot Irons(string code, int count = 2) {
      ItemStack stack = new(World.World.GetItem(new AssetLocation(code)), 1);
      stack.StackSize = count;
      return new DummySlot(stack);
    }

    private static (bool Done, string Code) Iron(
      string item,
      BlockPos at,
      ItemSlot? slot = null,
      bool hammered = true
    ) {
      slot ??= Irons(item);
      BlockSelection sel = new() { Position = at };
      string code;
      bool done = item.StartsWith("iiex:hoop")
        ? ItemHoop.TryHoop(
          World.World,
          slot,
          sel,
          item.EndsWith("-thin"),
          false,
          hammered,
          out code
        )
        : ItemBand.TryBand(World.World, slot, sel, false, hammered, out code);
      return (done, code);
    }

    private const string Clinker = "iiex-hoop-clinker";

    /// <summary>A 3x3 course of lined bricks, ironed and bare,, by offset from the bore.</summary>
    private static readonly (int X, int Z, string Before)[] LinedCourse =
    [
      (-1, -1, "bandedbrick-linedcorner-red-w"),
      (0, -1, "bandedbrick-lined-red-n"),
      (1, -1, "bandedbrick-linedcorner-red-n"),
      (-1, 0, "bandedbrick-linedface-red-w"),
      (1, 0, "hoopedbrick-linedface-red-e"),
      (-1, 1, "bandedbrick-linedcorner-red-s"),
      (0, 1, "bandedbrick-lined-red-s"),
      (1, 1, "bandedbrick-linedcorner-red-e"),
    ];

    [Theory]
    [InlineData(false, "iiex:hoop", "iiex:hoopedbrick-linedface-red-n")]
    [InlineData(false, "iiex:band", "iiex:bandedbrick-linedface-red-n")]
    [InlineData(true, "iiex:hoop", "iiex:hoopedbrick-linedface-red-n")]
    [InlineData(true, "iiex:band", "iiex:bandedbrick-linedface-red-n")]
    // Fails when an open lined side takes no iron or loses its lining, a covered one, a corner or a lined and
    // ironed brick is turned, or the preview names another cell.
    public void Iron_on_a_lined_course_turns_the_open_lined_side_alone(
      bool owned,
      string item,
      string faced
    ) {
      BlockPos bore = Origin();
      if (owned)
        Own(bore, 2);
      // Off a ring a course holds the ironed bricks of its own family alone.
      string family = item == "iiex:hoop" ? "hoopedbrick" : "bandedbrick";
      foreach ((int x, int z, string before) in LinedCourse)
        Set(
          "iiex:"
            + (
              owned || !before.Contains("-linedface-")
                ? before
                : family + before[before.IndexOf('-')..]
            ),
          bore.AddCopy(x, 0, z)
        );
      // A wall covers a side from a band, not from a hoop: elsewhere the south brick's lined side looks into the
      // course.
      if (!owned && item == "iiex:band")
        Set("game:rock-granite", bore.AddCopy(0, 0, 2));
      else
        Set("iiex:bandedbrick-lined-red-n", bore.AddCopy(0, 0, 1));
      BlockPos open = bore.AddCopy(0, 0, -1);
      Dictionary<BlockPos, string> kept = LinedCourse.ToDictionary(
        c => bore.AddCopy(c.X, 0, c.Z),
        c => CodeAt(bore.AddCopy(c.X, 0, c.Z))
      );
      var (change, _) =
        item == "iiex:hoop"
          ? ItemHoop.Preview(World.World, open, false)
          : ItemBand.Preview(World.World, open);

      Assert.True(Iron(item, open).Done);

      Assert.Equal(faced, CodeAt(open));
      foreach ((BlockPos at, string code) in kept)
        if (!at.Equals(open))
          Assert.Equal(code, CodeAt(at));
      Assert.Equal([open], change);
    }

    [Theory]
    [InlineData(false, "iiex:bandedbrick-lined-clinkerrough-n")]
    [InlineData(true, "iiex:bandedbrick-lined-clinkerrough-n")]
    [InlineData(true, null)]
    // Fails when a hoop rings rough clinker, lined or plain, or lays a part of the course first.
    public void A_hoop_refuses_a_course_of_rough_clinker_whole(
      bool owned,
      string? clinker
    ) {
      BlockPos bore = Origin();
      if (owned)
        Own(bore, 2);
      List<BlockPos> ring = Lay(Red, bore);
      Set(
        clinker ?? BandedBrick.PlacedCode("clinkerrough"),
        bore.AddCopy(0, 0, -1)
      );
      List<string> before = [.. ring.Select(CodeAt)];
      ItemSlot slot = Irons("iiex:hoop");

      var (done, code) = Iron("iiex:hoop", ring[0], slot);

      Assert.False(done);
      Assert.Equal(Clinker, code);
      Assert.Equal(before, ring.Select(CodeAt));
      Assert.Equal(2, slot.StackSize);
    }

    [Theory]
    [InlineData("iiex:hoop", "iiex:hoopedbrick-linedface-red-n")]
    [InlineData("iiex:hoop-thin", "iiex:hoopedbrick-linedface-red-n")]
    // Fails when a course lined first and then hooped is left lined or made a bare hooped brick.
    public void A_course_lined_then_hooped_ends_as_linedface(
      string item,
      string north
    ) {
      BlockPos bore = Origin();
      Own(bore, 2);
      List<BlockPos> ring = Lay("iiex:bandedbrick-lined-red-n", bore);

      Assert.True(Iron(item, ring[1]).Done);

      // Every letter is north, so only the north three look out of the ring.
      Assert.Equal([north, north, north], ring.Take(3).Select(CodeAt));
      Assert.All(
        ring.Skip(3),
        at => Assert.Equal("iiex:bandedbrick-lined-red-n", CodeAt(at))
      );
    }

    private static TestPlayer Survivor() {
      TestPlayer player = World.Player();
      player.GameMode = EnumGameMode.Survival;
      player.Hold(CrowbarTool.In(World));
      return player;
    }

    private static int Held(TestPlayer player, string code) =>
      player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    private static readonly string[] IronItems =
    [
      "iiex:band",
      "iiex:band-thin",
      "iiex:hoop",
      "iiex:hoop-thin",
    ];

    [Theory]
    [InlineData("hoopedbrick-thin-red-n", null, "iiex:hoop-thin")]
    [InlineData("bandedbrick-thin-red-n", null, "iiex:band-thin")]
    [InlineData("bandedbrick-face-red-n", null, "iiex:band")]
    [InlineData("hoopedbrick-face-red-n", null, "iiex:hoop")]
    [InlineData(
      "bandedbrick-linedface-red-n",
      "bandedbrick-lined-red-n",
      "iiex:band"
    )]
    [InlineData(
      "hoopedbrick-linedface-red-n",
      "bandedbrick-lined-red-n",
      "iiex:hoop"
    )]
    // Fails when the crowbar gives another iron for a kind, or drops a lining.
    public void A_crowbar_gives_each_kind_its_iron_and_keeps_a_lining(
      string laid,
      string? bare,
      string item
    ) {
      BlockPos at = Origin();
      Set("iiex:" + laid, at);
      Set("iiex:" + laid, at.AddCopy(1, 0, 0));
      TestPlayer player = Survivor();

      Assert.True(BrickUnhoop.TryUnhoop(World.World, player.Player, at));

      string expected = bare == null ? Red : "iiex:" + bare;
      Assert.Equal(expected, CodeAt(at));
      Assert.Equal(expected, CodeAt(at.AddCopy(1, 0, 0)));
      foreach (string each in IronItems)
        Assert.Equal(each == item ? 1 : 0, Held(player, each));
    }

    [Fact]
    // Fails when a ring of two kinds gives one back twice, or one not at all.
    public void A_ring_of_two_irons_gives_each_back_once() {
      BlockPos bore = Origin();
      Own(bore, 2);
      List<BlockPos> ring = Lay(Red, bore);
      Set("iiex:bandedbrick-thin-red-n", ring[1]);
      Set("iiex:bandedbrick-thin-red-w", ring[3]);
      Set("iiex:hoopedbrick-face-red-e", ring[4]);
      Set("iiex:hoopedbrick-face-red-s", ring[6]);
      TestPlayer player = Survivor();

      Assert.True(BrickUnhoop.TryUnhoop(World.World, player.Player, ring[1]));

      Assert.All(ring, at => Assert.Equal(Red, CodeAt(at)));
      Assert.Equal(1, Held(player, "iiex:band-thin"));
      Assert.Equal(1, Held(player, "iiex:hoop"));
    }

    [Theory]
    [InlineData("iiex:band")]
    [InlineData("iiex:hoop")]
    // Fails when a wall against an owned ring keeps its iron off, the preview names a cell the click leaves, or
    // the owner's refusal comes after the hammer's or the empty hand's, or takes something.
    public void A_walled_owned_ring_takes_its_iron_unless_its_owner_refuses(
      string item
    ) {
      BlockPos bore = Origin();
      Own(bore, 2);
      List<BlockPos> ring = Lay(Red, bore);
      for (int x = 2; x < 5; x++) {
        Set(Red, bore.AddCopy(x, 0, -1));
        Set(Red, bore.AddCopy(-x, 0, 1));
      }
      BlockPos principal = bore.DownCopy(2);
      Hearth.Refusals[principal] = "iiex-test-refusal";
      ItemSlot slot = Irons(item),
        empty = Irons(item, 0);

      Assert.Equal(
        (false, "iiex-test-refusal"),
        Iron(item, ring[1], slot, false)
      );
      Assert.Equal((false, "iiex-test-refusal"), Iron(item, ring[1], empty));
      Assert.All(ring, at => Assert.Equal(Red, CodeAt(at)));
      Assert.Equal(2, slot.StackSize);

      Hearth.Refusals.Remove(principal);
      var (change, _) =
        item == "iiex:hoop"
          ? ItemHoop.Preview(World.World, ring[1], false)
          : ItemBand.Preview(World.World, ring[1]);
      Assert.True(Iron(item, ring[1], slot).Done);

      Assert.Equal(1, slot.StackSize);
      Assert.Equal(ring.ToHashSet(), change.ToHashSet());
      Assert.All(ring, at => Assert.NotEqual(Red, CodeAt(at)));
      Assert.Equal(Red, CodeAt(bore.AddCopy(2, 0, -1)));
    }

    [Fact]
    // Fails when the small band asks for an owner before it takes a ring.
    public void The_small_band_takes_a_ring_with_no_owner() {
      BlockPos bore = Origin();
      List<BlockPos> ring = Lay(Red, bore);

      Assert.True(Iron("iiex:band-thin", ring[1]).Done);

      Assert.Equal("iiex:bandedbrick-thin-red-n", CodeAt(ring[1]));
      Assert.Equal("iiex:bandedbrick-thincorner-red-w", CodeAt(ring[0]));
    }

    [Fact]
    // Fails when the small band straps a house wall.
    public void The_small_band_is_refused_on_a_house_wall() {
      BlockPos at = Origin();
      for (int x = 0; x < 4; x++)
        Set(Red, at.AddCopy(x, 0, 0));
      ItemSlot slot = Irons("iiex:band-thin");

      var (done, code) = Iron("iiex:band-thin", at.AddCopy(1, 0, 0), slot);

      Assert.False(done);
      Assert.Equal(ItemBand.SmallOffRingCode, code);
      Assert.Equal(Red, CodeAt(at.AddCopy(1, 0, 0)));
      Assert.Equal(2, slot.StackSize);
    }
  }
}
