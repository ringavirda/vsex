using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The courses of a cold blast furnace with a brick house built against it, and what a broken hearth part
/// gives back of them. Cells are named in the frame of a north-turned hearth.</summary>
[Collection(ItemViewsCollection.Name)]
public class ColdBlastCourseTests : IClassFixture<ColdBlastCourseTests.Loaded> {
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
  private const string Banded = "iiex:bandedbrick";
  private const string Band = "iiex:band";
  private const string Hooped = "iiex:hoopedbrick";

  private static int _site;

  private sealed record Furnace(BlockPos Hearth, int Angle) {
    public BlockPos At(int x, int y, int z) =>
      ExOrientation.GlobalPos(Hearth, x, y, z, Angle);

    public BlockEntityBlastFurnaceCold Entity =>
      (BlockEntityBlastFurnaceCold)World.GetBlockEntity(Hearth)!;
  }

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private static void Set(string code, BlockPos at) =>
    World.Accessor.SetBlock(Get(code).BlockId, at);

  private static string CodeAt(BlockPos at) =>
    World.Accessor.GetBlock(at).Code.ToString();

  private static BlockPos Origin() =>
    new(
      3000 + System.Threading.Interlocked.Increment(ref _site) * 32,
      100,
      3000
    );

  // The wall cells of one course, as the layout page draws them.
  private static IEnumerable<(int X, int Z)> Wall(int y) =>
    from x in Enumerable.Range(-3, 7)
    from z in Enumerable.Range(-3, 7)
    where y < 3 ? Math.Abs(z) == 3 : Math.Abs(x) > 1 || Math.Abs(z) > 1
    select (x, z);

  private static List<BlockPos> Walls(Furnace f, int y) =>
    [.. Wall(y).Select(w => f.At(w.X, y, w.Z))];

  private static string Pass(Furnace f) =>
    $"iiex:pipe-cast-passthrough-red-{(f.Angle % 180 == 0 ? "ns" : "we")}";

  private static BlockPos[] Passes(Furnace f) =>
    [f.At(0, 2, -3), f.At(0, 2, 3)];

  // A hearth with its part cells and the four lowest courses of its walls.
  private static Furnace Stand(string side) {
    Furnace f = new(Origin(), ExOrientation.AngleFromSide(side));
    Block hearth = Get($"iiex:furnace-coldblasthearth-{side}");
    World.Accessor.SetBlock(hearth.BlockId, f.Hearth, new ItemStack(hearth));
    for (int y = 0; y < 4; y++)
      foreach (BlockPos at in Walls(f, y))
        Set(Red, at);
    foreach (BlockPos at in Passes(f))
      Set(Pass(f), at);
    return f;
  }

  // Four courses of a house against the furnace's face `side` quarter turns round: a closed rectangle of walls.
  private static List<BlockPos> House(Furnace f, int side, int near = 4) {
    List<BlockPos> cells = [];
    for (int y = 0; y < 4; y++)
      for (int x = -3; x <= 3; x++)
        for (int z = near; z <= near + 2; z++) {
          if (Math.Abs(x) != 3 && z == near + 1)
            continue;
          BlockPos turned = ExOrientation.GlobalPos(
            new BlockPos(0, 0, 0),
            x,
            y,
            z,
            side * 90
          );
          cells.Add(f.At(turned.X, turned.Y, turned.Z));
          Set(Red, cells[^1]);
        }
    return cells;
  }

  // A wall brick of course y on a face the house of `side` does not cover; side 2 stands before z = -3.
  private static BlockPos FreeBrick(Furnace f, int y, int side) =>
    f.At(1, y, side == 2 ? 3 : -3);

  private static ItemSlot Iron(string code) =>
    new DummySlot(
      new ItemStack(World.World.GetItem(new AssetLocation(code)), 1)
    );

  private static bool Strap(BlockPos at, out string code, string iron = Band) =>
    ItemBand.TryBand(
      World.World,
      Iron(iron),
      new BlockSelection { Position = at },
      false,
      true,
      out code
    );

  private static TestPlayer Player(EnumGameMode mode) {
    TestPlayer player = World.Player();
    player.GameMode = mode;
    player.Hold(CrowbarTool.In(World));
    return player;
  }

  private static int Held(TestPlayer player) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == Band)
      .Sum(s => s.StackSize);

  private static List<string> Codes(IEnumerable<BlockPos> cells) =>
    [.. cells.Select(CodeAt)];

  private static void AllRed(IEnumerable<BlockPos> cells) =>
    Assert.All(cells, at => Assert.Equal(Red, CodeAt(at)));

  // Fails when a course is found by neighbours (mutant: no ColdBlastCourse in ItemBand.Plot or
  // BrickUnhoop.Cells) or without the hearth's turn (mutant: every turn of ColdBlastCourse.Turns is 0).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_house_against_any_face_shares_no_course(string turn) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      List<BlockPos> house = House(f, side);
      for (int y = 0; y < 4; y++) {
        List<BlockPos> walls = Walls(f, y);
        List<string> bare = Codes(walls);
        BlockPos free = FreeBrick(f, y, side);

        Assert.True(Strap(free, out string why), why);

        AllRed(house);
        Assert.Equal(y < 3, f.Entity.IsBanded(y));
        Assert.StartsWith(Banded, CodeAt(free));
        if (y == 2)
          Assert.All(
            Passes(f),
            at => Assert.Contains("passthroughbanded", CodeAt(at))
          );
        TestPlayer player = Player(EnumGameMode.Survival);

        Assert.True(BrickUnhoop.TryUnhoop(World.World, player.Player, free));

        Assert.Equal(bare, Codes(walls));
        Assert.False(f.Entity.IsBanded(y));
        Assert.Equal(1, Held(player));
        AllRed(house);
      }
    }
  }

  // Fails when a click on the house takes in the furnace's cells (mutant: no cell is foreign to the house's
  // course, in ItemBand.Plot or in BrickUnhoop.Cells).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_houses_own_course_takes_in_no_cell_of_the_furnace(string turn) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      List<BlockPos> house = House(f, side);
      for (int y = 0; y < 4; y++) {
        List<BlockPos> walls = Walls(f, y);
        List<string> bare = Codes(walls);
        List<BlockPos> level = [.. house.Where(at => at.Y == f.Hearth.Y + y)];

        Assert.True(Strap(level[^1], out string why), why);

        Assert.Equal(bare, Codes(walls));
        Assert.False(f.Entity.IsBanded(y));
        BlockPos banded = level.First(at => CodeAt(at).StartsWith(Banded));
        Assert.True(Strap(FreeBrick(f, y, side), out why), why);
        List<string> strapped = Codes(walls);

        Assert.True(
          BrickUnhoop.TryUnhoop(
            World.World,
            Player(EnumGameMode.Survival).Player,
            banded
          )
        );

        Assert.Equal(Red, CodeAt(banded));
        Assert.Equal(strapped, Codes(walls));
        Assert.Equal(y < 3, f.Entity.IsBanded(y));
      }
    }
  }

  // Fails when the cold blast hearth's band is not wrapped in HeldPress.Once.
  [Fact]
  public void A_click_that_bands_the_hearth_spends_the_press() {
    Furnace f = Stand("n");
    TestPlayer player = World.Player();
    Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));
    player.Hold(new ItemStack(World.World.GetItem(new AssetLocation(Band)), 2));
    Block block = World.Accessor.GetBlock(f.Hearth);
    var aim = new BlockSelection {
      Position = f.Hearth,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

    Assert.True(block.OnBlockInteractStart(World.World, player.Player, aim));

    Assert.True(ControlPress.Holds(player.Player, f.Hearth));
    Assert.True(
      block.OnBlockInteractStep(0.3f, World.World, player.Player, aim)
    );
  }

  // A click with a hoop in hand and a hammer in the off hand, through the item.
  private static void DriveHoop(BlockPos at) {
    TestPlayer player = World.Player();
    Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));
    player.UseHeld(
      at,
      new ItemStack(World.World.GetItem(new AssetLocation("iiex:hoop")), 2),
      null,
      BlockFacing.UP,
      false,
      false,
      0f
    );
  }

  private static void AllHooped(IEnumerable<BlockPos> cells) =>
    Assert.All(cells, at => Assert.StartsWith(Hooped, CodeAt(at)));

  // Fails when a hoop on the house takes in the furnace's cells (mutant: FurnaceCourse.ForIron finds no cell
  // foreign).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_hoop_on_a_house_against_the_furnace_stays_on_the_house(
    string turn
  ) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      List<BlockPos> house = House(f, side);
      for (int y = 0; y < 4; y++) {
        List<BlockPos> walls = Walls(f, y);
        List<string> bare = Codes(walls);
        List<BlockPos> level = [.. house.Where(at => at.Y == f.Hearth.Y + y)];

        DriveHoop(level[^1]);

        Assert.Equal(bare, Codes(walls));
        AllHooped(level);
      }
    }
  }

  // Fails when a hoop on the furnace's own course reads it by its neighbours and takes in the house (mutant:
  // FurnaceCourse.ForIron never takes the drawn cells), or hoops nothing.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_hoop_on_the_furnace_leaves_the_house_against_it(string turn) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      Furnace alone = Stand(turn);
      List<BlockPos> house = House(f, side);
      for (int y = 0; y < 4; y++) {
        BlockPos free = FreeBrick(f, y, side);

        DriveHoop(free);
        DriveHoop(FreeBrick(alone, y, side));

        // The two lowest courses are two walls and no rectangle: no hoop goes on them.
        Assert.Equal(y >= 2, CodeAt(free).StartsWith(Hooped));
        Assert.Equal(Codes(Walls(alone, y)), Codes(Walls(f, y)));
        AllRed(house);
      }
    }
  }

  // Fails when a house near a furnace is hooped otherwise than a house with none (mutant: FurnaceCourse.ForIron
  // finds every cell foreign).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_house_two_cells_off_is_hooped_as_a_free_one(string turn) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      Furnace none = new(Origin(), f.Angle);
      List<BlockPos> house = House(f, side, 5);
      List<BlockPos> free = House(none, side, 5);

      DriveHoop(house[^1]);
      DriveHoop(free[^1]);

      AllHooped(house.Where(at => at.Y == house[^1].Y));
      Assert.Equal(Codes(free), Codes(house));
      AllRed(Walls(f, house[^1].Y - f.Hearth.Y));
    }
  }

  // Fails when a wall with no hearth near is banded otherwise than by its neighbours (mutant: every cell is
  // foreign).
  [Fact]
  public void A_free_wall_with_no_hearth_bands_by_its_neighbours() {
    BlockPos at = Origin();
    List<BlockPos> wall =
    [
      .. from x in Enumerable.Range(0, 3)
      from z in Enumerable.Range(0, 3)
      where x != 1 || z != 1
      select at.AddCopy(x, 0, z),
    ];
    foreach (BlockPos cell in wall)
      Set(Red, cell);

    Assert.True(Strap(wall[0], out string why), why);

    Assert.All(wall, cell => Assert.StartsWith(Banded, CodeAt(cell)));
    Assert.Equal("iiex:bandedbrick-corner-red-w", CodeAt(at));
    Assert.Equal("iiex:bandedbrick-face-red-n", CodeAt(at.AddCopy(1, 0, 0)));
  }

  // Fails when the eight bricks round the throat's level are taken for a free ring under a hearth (mutant:
  // ItemBand.Plot asks CourseRing.At whatever ColdBlastCourse says).
  [Fact]
  public void The_small_band_finds_no_ring_in_a_furnace_wall() {
    Furnace f = new(Origin(), 0);
    Set("iiex:furnace-coldblasthearth-n", f.Hearth);
    List<BlockPos> round =
    [
      .. from x in Enumerable.Range(-1, 3)
      from z in Enumerable.Range(-1, 3)
      where x != 0 || z != 0
      select f.At(x, 9, z),
    ];
    foreach (BlockPos cell in round)
      Set(Red, cell);

    Assert.False(Strap(round[0], out string why, "iiex:band-thin"));

    Assert.Equal(ItemBand.SmallOffRingCode, why);
    AllRed(round);
  }

  // The block's own interaction first, then the held item's, as a right click runs.
  private static void Lay(string iron, BlockPos at) {
    TestPlayer player = World.Player();
    Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));
    ItemStack held = new(World.World.GetItem(new AssetLocation(iron)), 2);
    if (!player.Interact(at, held))
      player.UseHeld(at, held, null, BlockFacing.UP, false, false, 0f);
  }

  private static void TakeOff(BlockPos at) =>
    World.Player().Interact(at, CrowbarTool.In(World), seconds: 1f);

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
      if (iron != Band || !touched)
        Assert.Equal(CodeAt(expected[i]), CodeAt(actual[i]));
    }
  }

  public static TheoryData<string, string> Irons() {
    TheoryData<string, string> data = [];
    foreach (
      string iron in new[]
      {
        Band,
        "iiex:band-thin",
        "iiex:hoop",
        "iiex:hoop-thin",
      }
    )
      foreach (string turn in new[] { "n", "e" })
        data.Add(iron, turn);
    return data;
  }

  // Fails when an iron laid on or taken off a house against the furnace does other than on a free house, or
  // touches the furnace.
  [Theory]
  [MemberData(nameof(Irons))]
  public void A_click_on_a_house_against_the_furnace_works_as_on_a_free_one(
    string iron,
    string turn
  ) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      Furnace none = new(Origin(), f.Angle);
      List<BlockPos> house = House(f, side);
      List<BlockPos> free = House(none, side);
      for (int y = 0; y < 4; y++) {
        List<BlockPos> walls = Walls(f, y);
        List<string> bare = Codes(walls);
        int click = house.FindLastIndex(at => at.Y == f.Hearth.Y + y);

        Lay(iron, house[click]);
        Lay(iron, free[click]);

        Assert.Equal(bare, Codes(walls));
        AssertLaidAlike(free, house, iron);
        Assert.Equal(
          iron != "iiex:band-thin",
          house.Any(at => CodeAt(at) != Red)
        );

        // A bare brick breaks a course: each ironed stretch takes its own crowbar.
        foreach (BlockPos at in house.Concat(free))
          if (CodeAt(at) != Red)
            TakeOff(at);

        Assert.Equal(bare, Codes(walls));
        Assert.Equal(Codes(free), Codes(house));
        AllRed(house);
      }
    }
  }

  // Fails when an iron laid on or taken off the furnace's course does other than with no house against it, or
  // touches the house.
  [Theory]
  [MemberData(nameof(Irons))]
  public void A_click_on_the_furnace_works_as_with_no_house_against_it(
    string iron,
    string turn
  ) {
    for (int side = 0; side < 4; side++) {
      Furnace f = Stand(turn);
      Furnace alone = Stand(turn);
      List<BlockPos> house = House(f, side);
      for (int y = 0; y < 4; y++) {
        List<BlockPos> walls = Walls(f, y);
        List<string> bare = Codes(walls);
        BlockPos free = FreeBrick(f, y, side);

        Lay(iron, free);
        Lay(iron, FreeBrick(alone, y, side));

        AssertLaidAlike(Walls(alone, y), walls, iron);
        // The two lowest courses are two walls and no rectangle: no hoop goes on them.
        if (iron == Band || (iron == "iiex:hoop" && y >= 2))
          Assert.NotEqual(bare, Codes(walls));
        Assert.Equal(alone.Entity.IsBanded(y), f.Entity.IsBanded(y));
        AllRed(house);

        // With both ironed, the crowbar on the house leaves the furnace its iron.
        List<string> strapped = Codes(walls);
        Lay(iron, house.FindLast(at => at.Y == f.Hearth.Y + y)!);
        foreach (BlockPos at in house)
          if (CodeAt(at) != Red)
            TakeOff(at);

        Assert.Equal(strapped, Codes(walls));
        AllRed(house);

        TakeOff(free);
        TakeOff(FreeBrick(alone, y, side));

        Assert.Equal(bare, Codes(walls));
        Assert.False(f.Entity.IsBanded(y));
        AllRed(house);
      }
    }
  }

  private static int Dropped() =>
    World
      .Drops.Where(s => s.Collectible.Code.ToString() == Band)
      .Sum(s => s.StackSize);

  // Fails when a broken hearth gives other than a band a banded foot course (mutants: none, one, every course),
  // leaves the foot banded (OnBlockBroken bares nothing) or gives a creative player one.
  [Theory]
  [InlineData("n", 0, EnumGameMode.Survival)]
  [InlineData("e", 3, EnumGameMode.Survival)]
  [InlineData("s", 10, EnumGameMode.Survival)]
  [InlineData("w", 3, EnumGameMode.Survival)]
  [InlineData("n", 10, EnumGameMode.Creative)]
  [InlineData("e", 3, EnumGameMode.Creative)]
  [InlineData("s", 0, EnumGameMode.Creative)]
  public void A_broken_hearth_gives_back_the_bands_of_its_foot(
    string turn,
    int courses,
    EnumGameMode mode
  ) {
    Furnace f = Stand(turn);
    for (int y = 4; y < courses; y++)
      foreach ((int x, int z) in Wall(y))
        if (y < 6 || (Math.Abs(x) <= 2 && Math.Abs(z) <= 2))
          Set(Red, f.At(x, y, z));
    for (int y = 0; y < courses; y++)
      Assert.True(Strap(f.At(1, y, y < 6 ? -3 : -2), out string why), why);
    List<BlockPos> foot =
    [
      .. Enumerable.Range(0, 3).SelectMany(y => Walls(f, y)),
    ];
    List<BlockPos> above =
    [
      .. Enumerable
        .Range(3, Math.Max(0, courses - 3))
        .SelectMany(y => Walls(f, y)),
    ];
    List<string> kept = Codes(above);
    int before = Dropped();

    // A part cell, so the break comes through a filler.
    World.Accessor.BreakBlock(f.At(3, 0, 2), Player(mode).Player);

    Assert.Equal(0, World.Accessor.GetBlock(f.Hearth).BlockId);
    Assert.Equal(
      mode == EnumGameMode.Creative ? 0 : Math.Min(courses, 3),
      Dropped() - before
    );
    Assert.DoesNotContain(Codes(foot), c => c.Contains("banded"));
    Assert.All(Passes(f), at => Assert.Equal(Pass(f), CodeAt(at)));
    Assert.Equal(kept, Codes(above));
  }

  // Fails when only the part's own mask is read (mutant: BandedCourses asks the principal's course alone).
  [Fact]
  public void A_banded_brick_on_the_foot_counts_with_no_band_on_the_part() {
    Furnace f = Stand("n");
    Set("iiex:bandedbrick-face-red-n", f.At(0, 1, -3));
    int before = Dropped();

    World.Accessor.BreakBlock(f.Hearth, Player(EnumGameMode.Survival).Player);

    Assert.Equal(1, Dropped() - before);
    Assert.DoesNotContain("banded", CodeAt(f.At(0, 1, -3)));
  }
}
