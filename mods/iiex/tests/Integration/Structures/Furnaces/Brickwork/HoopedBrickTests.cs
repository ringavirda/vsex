using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hooped brick: the kind each neighbourhood picks, what a hoop pays, and what a broken one drops.</summary>
public class HoopedBrickTests {
  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = Load();

      private static TestWorld Load() {
        TestWorld world = ItemViewsCollection.LoadIiex();
        foreach (
          Block block in world.World.Blocks.Where(b =>
            b?.Code?.Path.StartsWith("hoopedbrick") == true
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

    private const string Lining = "game:refractorybricks-good-tier2";

    private static int _row;

    private static BlockPos Origin() {
      int row = System.Threading.Interlocked.Increment(ref _row);
      return new BlockPos(900 + row * 12, 100, 900);
    }

    private static Block Get(string code) =>
      World.World.GetBlock(new AssetLocation(code));

    private static BlockPos Set(string code, BlockPos pos) {
      World.Accessor.SetBlock(Get(code).BlockId, pos);
      return pos;
    }

    private static BlockPos Wall(string brick, params BlockFacing[] solid) {
      BlockPos at = Set(brick, Origin());
      foreach (BlockFacing face in solid)
        Set("iiex:hoopedbrick-plain-tier2-n", at.AddCopy(face));
      return at;
    }

    private static BlockFacing[] Faces(string[] letters) =>
      [.. letters.Select(l => BlockFacing.FromFirstLetter(l)!)];

    private static string Settled(string brick, params string[] closed) {
      BlockPos at = Wall(brick, Faces(closed));
      ((BlockHoopedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);
      return World.GetBlock(at).Code.ToString();
    }

    [Theory]
    [InlineData("iiex:hoopedbrick-face-tier2-n", "S", "E", "W")]
    [InlineData("iiex:hoopedbrick-face-tier2-e", "N", "S", "W")]
    [InlineData("iiex:hoopedbrick-face-tier2-s", "N", "E", "W")]
    [InlineData("iiex:hoopedbrick-face-tier2-w", "N", "E", "S")]
    // Fails when a cell with one open face does not pick the face kind on that side.
    public void A_brick_with_one_open_face_picks_the_face_kind(
      string expected,
      params string[] closed
    ) =>
      Assert.Equal(
        expected,
        Settled("iiex:hoopedbrick-corner-tier2-n", closed)
      );

    [Theory]
    [InlineData("iiex:hoopedbrick-corner-tier2-n", "S", "W")]
    [InlineData("iiex:hoopedbrick-corner-tier2-w", "S", "E")]
    [InlineData("iiex:hoopedbrick-corner-tier2-s", "N", "E")]
    [InlineData("iiex:hoopedbrick-corner-tier2-e", "N", "W")]
    // Fails when two adjacent open faces do not pick the corner kind turned to them.
    public void A_brick_with_two_adjacent_open_faces_picks_the_corner_kind(
      string expected,
      params string[] closed
    ) =>
      Assert.Equal(expected, Settled("iiex:hoopedbrick-face-tier2-n", closed));

    [Theory]
    [InlineData("iiex:hoopedbrick-thin-tier2-n", "S", "E", "W")]
    [InlineData("iiex:hoopedbrick-thin-tier2-w", "N", "E", "S")]
    // Fails when a thin brick with one open face re-picks into a wide kind.
    public void A_thin_brick_with_one_open_face_stays_thin(
      string expected,
      params string[] closed
    ) =>
      Assert.Equal(
        expected,
        Settled("iiex:hoopedbrick-thincorner-tier2-n", closed)
      );

    [Theory]
    [InlineData("iiex:hoopedbrick-thincorner-tier2-n", "S", "W")]
    [InlineData("iiex:hoopedbrick-thincorner-tier2-e", "N", "W")]
    // Fails when a thin brick with two adjacent open faces re-picks into the wide corner.
    public void A_thin_brick_with_two_adjacent_open_faces_stays_thin(
      string expected,
      params string[] closed
    ) =>
      Assert.Equal(expected, Settled("iiex:hoopedbrick-thin-tier2-n", closed));

    [Theory]
    [InlineData("N", "E", "S", "W")]
    [InlineData("N", "S")]
    [InlineData("E", "W")]
    [InlineData("S")]
    [InlineData]
    // Fails when a brick with no face or pair to hoop keeps its hoops, so a lone brick or a 1-thick wall wears them.
    public void A_brick_with_no_shape_to_hoop_settles_plain(
      params string[] closed
    ) =>
      Assert.Equal(
        "iiex:hoopedbrick-plain-tier2-n",
        Settled("iiex:hoopedbrick-corner-tier2-s", closed)
      );

    [Theory]
    [InlineData("N", "E", "S", "W")]
    [InlineData("N", "S")]
    [InlineData]
    // Fails when a thin brick with no face or pair to hoop settles into the wide plain kind or keeps its hoops.
    public void A_thin_brick_with_no_shape_to_hoop_settles_thinplain(
      params string[] closed
    ) =>
      Assert.Equal(
        "iiex:hoopedbrick-thinplain-tier2-n",
        Settled("iiex:hoopedbrick-thincorner-tier2-s", closed)
      );

    [Theory]
    [InlineData("iiex:hoopedbrick-corner-tier2-n", "S", "W")]
    [InlineData("iiex:hoopedbrick-face-tier2-w", "N", "E", "S")]
    // Fails when a plain brick is not re-picked once its neighbours give it a face or a corner.
    public void A_plain_brick_re_picks_when_a_shape_fits(
      string expected,
      params string[] closed
    ) =>
      Assert.Equal(expected, Settled("iiex:hoopedbrick-plain-tier2-n", closed));

    [Fact]
    // Fails when the bricks of a 2 x 2 course do not each re-pick a corner turned to their two open faces from plain.
    public void A_two_by_two_course_re_picks_four_corners_from_plain() {
      BlockPos origin = Origin();
      (int X, int Z, string Side)[] cells =
      [
        (0, 0, "w"),
        (1, 0, "n"),
        (0, 1, "s"),
        (1, 1, "e"),
      ];
      foreach ((int x, int z, _) in cells)
        Set("iiex:hoopedbrick-plain-tier2-n", origin.AddCopy(x, 0, z));
      foreach ((int x, int z, _) in cells) {
        BlockPos at = origin.AddCopy(x, 0, z);
        World.GetBlock(at).OnNeighbourBlockChange(World.World, at, at);
      }

      Assert.Equal(
        cells.Select(c => $"iiex:hoopedbrick-corner-tier2-{c.Side}"),
        cells.Select(c =>
          World.GetBlock(origin.AddCopy(c.X, 0, c.Z)).Code.ToString()
        )
      );
    }

    [Fact]
    // Fails when a neighbour's change does not re-pick the brick.
    public void A_neighbour_change_re_picks_the_look() {
      BlockPos at = Wall(
        "iiex:hoopedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      World.Accessor.SetBlock(0, at.AddCopy(BlockFacing.EAST));
      ((BlockHoopedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
        World.World,
        at,
        at.AddCopy(BlockFacing.EAST)
      );

      Assert.Equal(
        "iiex:hoopedbrick-corner-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Theory]
    [InlineData(
      "iiex:hoopedbrick-corner-tier3-e",
      "game:refractorybricks-good-tier3"
    )]
    [InlineData(
      "iiex:hoopedbrick-face-tier1-w",
      "game:refractorybricks-good-tier1"
    )]
    [InlineData(
      "iiex:hoopedbrick-thincorner-tier2-s",
      "game:refractorybricks-good-tier2"
    )]
    [InlineData(
      "iiex:hoopedbrick-thin-tier2-e",
      "game:refractorybricks-good-tier2"
    )]
    [InlineData(
      "iiex:hoopedbrick-plain-tier2-n",
      "game:refractorybricks-good-tier2"
    )]
    [InlineData(
      "iiex:hoopedbrick-thinplain-tier3-n",
      "game:refractorybricks-good-tier3"
    )]
    // Fails when a hooped brick drops itself, in any kind, instead of the plain refractory brick of its tier.
    public void A_hooped_brick_drops_its_plain_brick(
      string code,
      string expected
    ) {
      Block block = Get(code);

      ItemStack[] drops = block.GetDrops(
        World.World,
        new BlockPos(0, 0, 0),
        World.Player().Player
      );

      Assert.Equal(expected, Assert.Single(drops).Block.Code.ToString());
      Assert.Equal(
        expected,
        block
          .OnPickBlock(World.World, new BlockPos(0, 0, 0))
          .Block.Code.ToString()
      );
    }

    private const string Stone = "game:rock-granite";

    private static BlockSelection Aimed(BlockPos at) =>
      new() {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      };

    /// <summary>Lays <paramref name="brick"/> at each <c>X</c> of <paramref name="rows"/> from a fresh origin, rows running south, and stone under each brick's south side when <paramref name="stoneSouth"/>.</summary>
    private static BlockPos Course(
      string brick,
      bool stoneSouth,
      params string[] rows
    ) {
      BlockPos origin = Origin();
      for (int z = 0; z < rows.Length; z++)
        for (int x = 0; x < rows[z].Length; x++) {
          if (rows[z][x] != 'X')
            continue;
          Set(brick, origin.AddCopy(x, 0, z));
          BlockPos south = origin.AddCopy(x, 0, z + 1);
          if (
            stoneSouth
            && (
              z + 1 >= rows.Length
              || x >= rows[z + 1].Length
              || rows[z + 1][x] != 'X'
            )
          )
            Set(Stone, south);
        }
      return origin;
    }

    private static string At(BlockPos origin, int x, int z) =>
      World.GetBlock(origin.AddCopy(x, 0, z)).Code.ToString();

    private static void HoldHammer(TestPlayer player) {
      Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
      hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(hammer));
    }

    private static (int Left, string Block) Hoop(
      BlockPos at,
      int hoops,
      bool thin = false,
      TestPlayer? user = null,
      bool hammer = true
    ) {
      var player = user ?? World.Player();
      if (hammer)
        HoldHammer(player);
      ItemStack stack = new(
        World.World.GetItem(
          new AssetLocation(thin ? "iiex:hoop-thin" : "iiex:hoop")
        ),
        hoops
      );
      player.ActiveSlot.Itemstack = stack;
      var handling = EnumHandHandling.NotHandled;
      stack.Collectible.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Aimed(at),
        null,
        true,
        ref handling
      );
      return (player.ActiveSlot.StackSize, World.GetBlock(at).Code.ToString());
    }

    [Fact]
    // Fails when a held button hoops again or says its refusal again (mutant: no HeldPress.Repeats in ItemHoop).
    public void A_held_button_hoops_nothing_and_says_no_second_line() {
      BlockPos bareAim = Course(Lining, true, "XXXX");
      Item item = World.World.GetItem(new AssetLocation("iiex:hoop"));
      EnumHandHandling Press(TestPlayer player, BlockPos at, bool firstEvent) {
        var handling = EnumHandHandling.NotHandled;
        item.OnHeldInteractStart(
          player.ActiveSlot,
          player.Entity,
          Aimed(at),
          null,
          firstEvent,
          ref handling
        );
        return handling;
      }
      var player = World.Player();
      HoldHammer(player);
      player.ActiveSlot.Itemstack = new ItemStack(item, 40);
      string before = World.GetBlock(bareAim).Code.ToString();

      Assert.Equal(
        EnumHandHandling.PreventDefault,
        Press(player, bareAim, false)
      );
      Assert.Equal(40, player.ActiveSlot.StackSize);
      Assert.Equal(before, World.GetBlock(bareAim).Code.ToString());

      // No hammer: the press is refused aloud.
      var bare = World.Player();
      bare.ActiveSlot.Itemstack = new ItemStack(item, 2);
      using var ear = new HeldPressEar(World, bare);
      Press(bare, bareAim, true);
      Assert.Equal(1, ear.Lines);

      Assert.Equal(
        EnumHandHandling.PreventDefault,
        Press(bare, bareAim, false)
      );
      Assert.Equal(1, ear.Lines);
    }

    private static readonly string[] Ring = ["XXX", "X.X", "XXX"];

    private static readonly (int X, int Z, string Code)[] RingCodes =
    [
      (0, 0, "iiex:hoopedbrick-corner-tier2-w"),
      (1, 0, "iiex:hoopedbrick-face-tier2-n"),
      (2, 0, "iiex:hoopedbrick-corner-tier2-n"),
      (0, 1, "iiex:hoopedbrick-face-tier2-w"),
      (2, 1, "iiex:hoopedbrick-face-tier2-e"),
      (0, 2, "iiex:hoopedbrick-corner-tier2-s"),
      (1, 2, "iiex:hoopedbrick-face-tier2-s"),
      (2, 2, "iiex:hoopedbrick-corner-tier2-e"),
    ];

    private static readonly int[][] LayingOrders =
    [
      [0, 1, 2, 3, 4, 5, 6, 7],
      [7, 6, 5, 4, 3, 2, 1, 0],
      [0, 1, 2, 4, 7, 6, 5, 3],
    ];

    private static List<string> Drift(BlockPos origin, string label) =>
      [
        .. RingCodes
          .Where(c => At(origin, c.X, c.Z) != c.Code)
          .Select(c =>
            $"{label}: ({c.X},{c.Z}) is {At(origin, c.X, c.Z)}, want {c.Code}"
          ),
      ];

    private static BlockPos HoopedRing(BlockPos origin, int[] order) {
      foreach (int i in order)
        Set(Lining, origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z));
      Hoop(origin, 1);
      return origin;
    }

    [Fact]
    // Fails when a 3 x 3 ring hooped from any of its cells, laid in any order, at any offset comes out in other kinds or turns than the rounded ring.
    public void A_ring_hoops_the_same_from_every_cell_order_and_offset() {
      List<string> drift = [];
      foreach (int[] order in LayingOrders)
        foreach (int shift in new[] { 0, 7, 20 })
          for (int from = 0; from < RingCodes.Length; from++) {
            BlockPos origin = Origin().AddCopy(0, 0, shift);
            foreach (int i in order)
              Set(Lining, origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z));
            Hoop(origin.AddCopy(RingCodes[from].X, 0, RingCodes[from].Z), 1);
            drift.AddRange(
              Drift(
                origin,
                $"order {order[0]}-{order[1]} shift {shift} from {from}"
              )
            );
          }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a stone standing within reach of a ring before it is hooped closes a face of an outline brick, so the ring takes another kind or turn.
    public void A_ring_hoops_the_same_beside_stone_laid_before() {
      List<string> drift = [];
      for (int x = -4; x <= 6; x++)
        for (int z = -4; z <= 6; z++)
          foreach (int y in new[] { -1, 0, 1 }) {
            if (y != 0 && (x < 0 || x > 2 || z < 0 || z > 2))
              continue;
            if (y == 0 && RingCodes.Any(c => c.X == x && c.Z == z))
              continue;
            BlockPos origin = Origin();
            Set(Stone, origin.AddCopy(x, y, z));
            foreach (var c in RingCodes)
              Set(Lining, origin.AddCopy(c.X, 0, c.Z));
            Hoop(origin, 1);
            drift.AddRange(Drift(origin, $"stone ({x},{y},{z})"));
          }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    // Fails when a brick laid against a big hooped ring joins its course, so the course reads as no rectangle and the inward faces of the other bricks turn open.
    public void A_brick_laid_against_a_big_hooped_ring_leaves_the_rest_of_it(
      int size
    ) {
      BlockPos origin = Course(Lining, false, BigRing(size));
      Hoop(origin, 1);
      BlockPos at = origin.AddCopy(size / 2, 0, -1);

      Set(Lining, at);
      World.NotifyNeighbours(at);
      for (int i = 0; i < size; i++)
        for (int j = 0; j < size; j++)
          if (i is 0 || j is 0 || i == size - 1 || j == size - 1)
            World
              .GetBlock(origin.AddCopy(j, 0, i))
              .OnNeighbourBlockChange(World.World, origin.AddCopy(j, 0, i), at);

      List<string> drift = [];
      for (int i = 0; i < size; i++)
        for (int j = 0; j < size; j++)
          if (
            (i is 0 || j is 0 || i == size - 1 || j == size - 1)
            && At(origin, j, i) != BigRingCode(size, j, i)
          )
            drift.Add(
              $"({j},{i}) is {At(origin, j, i)}, want {BigRingCode(size, j, i)}"
            );
      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a hooped ring that loses a side brick reads its hole through the gap as outside, so the bricks beside the gap and round the hole turn plain.
    public void A_hooped_ring_with_a_gap_keeps_its_hole_closed() {
      BlockPos origin = HoopedRing(Origin(), LayingOrders[0]);
      BlockPos gap = origin.AddCopy(1, 0, 0);

      World.Accessor.SetBlock(0, gap);
      World.NotifyNeighbours(gap);

      Assert.Equal(
        RingCodes.Where(c => c is not (1, 0, _)).Select(c => c.Code),
        RingCodes
          .Where(c => c is not (1, 0, _))
          .Select(c => At(origin, c.X, c.Z))
      );
    }

    [Fact]
    // Fails when a hoop leaves the wrongly picked bricks of a ring that is hooped already as they are, so a broken ring cannot be mended with one hoop.
    public void A_hoop_mends_the_wrong_kinds_of_a_hooped_ring() {
      BlockPos origin = HoopedRing(Origin(), LayingOrders[0]);
      Set("iiex:hoopedbrick-plain-tier2-n", origin);
      Set("iiex:hoopedbrick-face-tier2-s", origin.AddCopy(2, 0, 2));

      (int left, _) = Hoop(origin, 3);

      Assert.Equal(3, left);
      Assert.True(
        Drift(origin, "mended").Count == 0,
        string.Join("\n", Drift(origin, "mended"))
      );
    }

    [Fact]
    // Fails when a thin hoop rewrites the bricks of a ring hooped in the wide kinds.
    public void A_thin_hoop_leaves_a_ring_hooped_wide() {
      BlockPos origin = HoopedRing(Origin(), LayingOrders[0]);

      (int left, _) = Hoop(origin, 3, thin: true);

      Assert.Equal(3, left);
      Assert.True(
        Drift(origin, "wide").Count == 0,
        string.Join("\n", Drift(origin, "wide"))
      );
    }

    [Fact]
    // Fails when a ring of hooped bricks settled by neighbour changes comes out differently for the order the bricks are settled in.
    public void A_hooped_ring_settles_the_same_in_any_order() {
      List<string> drift = [];
      foreach (int[] order in LayingOrders) {
        BlockPos origin = Origin();
        foreach (var c in RingCodes)
          Set("iiex:hoopedbrick-plain-tier2-n", origin.AddCopy(c.X, 0, c.Z));
        foreach (int i in order) {
          BlockPos at = origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z);
          World.GetBlock(at).OnNeighbourBlockChange(World.World, at, at);
        }
        foreach (int i in order) {
          BlockPos at = origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z);
          World.GetBlock(at).OnNeighbourBlockChange(World.World, at, at);
        }
        drift.AddRange(Drift(origin, $"order {order[0]}-{order[1]}"));
      }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a brick placed into a course settles against the course so far only, so a ring laid cell by cell keeps the plain kinds of its early cells (mutant: OnBlockPlaced settles only the placed brick).
    public void A_ring_placed_cell_by_cell_settles_whole_in_any_order() {
      List<string> drift = [];
      foreach (int[] order in LayingOrders) {
        BlockPos origin = Origin();
        foreach (int i in order) {
          BlockPos at = Set(
            "iiex:hoopedbrick-face-tier2-n",
            origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z)
          );
          World.GetBlock(at).OnBlockPlaced(World.World, at);
        }
        drift.AddRange(Drift(origin, $"order {order[0]}-{order[1]}"));
      }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    private static IEnumerable<(
      string Label,
      int X,
      int Y,
      int Z
    )> Neighbourhood() {
      for (int x = -1; x <= 3; x++)
        for (int z = -1; z <= 3; z++)
          if (!RingCodes.Any(c => c.X == x && c.Z == z))
            yield return ("beside", x, 0, z);
      for (int x = 0; x <= 2; x++)
        for (int z = 0; z <= 2; z++) {
          yield return ("above", x, 1, z);
          yield return ("below", x, -1, z);
        }
    }

    [Theory]
    [InlineData(Lining)]
    [InlineData(Stone)]
    // Fails when a block laid beside, above or below a hooped ring, or in its hole, re-picks any of its bricks: a plain brick beside it joins the course and reads the hole as outside, a stone beside it closes a face.
    public void A_block_laid_near_a_hooped_ring_leaves_its_kinds(string block) {
      List<string> drift = [];
      foreach ((string label, int x, int y, int z) in Neighbourhood()) {
        BlockPos origin = HoopedRing(Origin(), LayingOrders[0]);
        BlockPos at = origin.AddCopy(x, y, z);
        Set(block, at);
        World.NotifyNeighbours(at);
        drift.AddRange(Drift(origin, $"{label} ({x},{y},{z})"));
      }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a 3 x 3 ring is hooped a brick at a time, paying more than the one hoop, or an outline brick takes another kind or turn.
    public void A_three_by_three_ring_hoops_whole_for_one_hoop() {
      BlockPos origin = Course(Lining, false, Ring);

      (int left, _) = Hoop(origin, 5);

      Assert.Equal(4, left);
      Assert.Equal(
        [
          "iiex:hoopedbrick-corner-tier2-w",
          "iiex:hoopedbrick-face-tier2-n",
          "iiex:hoopedbrick-corner-tier2-n",
          "iiex:hoopedbrick-face-tier2-w",
          "iiex:hoopedbrick-face-tier2-e",
          "iiex:hoopedbrick-corner-tier2-s",
          "iiex:hoopedbrick-face-tier2-s",
          "iiex:hoopedbrick-corner-tier2-e",
        ],
        new[]
        {
          (0, 0),
          (1, 0),
          (2, 0),
          (0, 1),
          (2, 1),
          (0, 2),
          (1, 2),
          (2, 2),
        }.Select(c => At(origin, c.Item1, c.Item2))
      );
    }

    [Theory]
    [InlineData("game:claybricks-good-fire", "fire")]
    [InlineData("game:brickcourse-four-running-red", "red")]
    // Fails when the hoop takes the refractory tiers alone, leaving a fire or common brick ring unhooped.
    public void Hoop_takes_fire_and_common_brick(string placed, string brick) {
      BlockPos origin = Course(placed, false, Ring);

      (int left, _) = Hoop(origin, 5);

      Assert.Equal(4, left);
      Assert.Equal(
        [
          $"iiex:hoopedbrick-corner-{brick}-w",
          $"iiex:hoopedbrick-face-{brick}-n",
          $"iiex:hoopedbrick-corner-{brick}-n",
          $"iiex:hoopedbrick-face-{brick}-w",
          $"iiex:hoopedbrick-face-{brick}-e",
          $"iiex:hoopedbrick-corner-{brick}-s",
          $"iiex:hoopedbrick-face-{brick}-s",
          $"iiex:hoopedbrick-corner-{brick}-e",
        ],
        new[]
        {
          (0, 0),
          (1, 0),
          (2, 0),
          (0, 1),
          (2, 1),
          (0, 2),
          (1, 2),
          (2, 2),
        }.Select(c => At(origin, c.Item1, c.Item2))
      );
      Assert.Equal(
        placed,
        Get($"iiex:hoopedbrick-plain-{brick}-n")
          .GetDrops(World.World, new BlockPos(0, 0, 0), World.Player().Player)[
            0
          ]
          .Block.Code.ToString()
      );
    }

    private static string[] BigRing(int size) =>
      [
        .. Enumerable
          .Range(0, size)
          .Select(z =>
            string.Concat(
              Enumerable
                .Range(0, size)
                .Select(x =>
                  x is 0 || z is 0 || x == size - 1 || z == size - 1 ? 'X' : '.'
                )
            )
          ),
      ];

    private static string BigRingCode(int size, int j, int i) {
      string kind =
        (i is 0 || i == size - 1) && (j is 0 || j == size - 1)
          ? "corner"
          : "face";
      string side =
        i is 0 && j is 0 ? "w"
        : i is 0 && j == size - 1 ? "n"
        : i == size - 1 && j is 0 ? "s"
        : i == size - 1 && j == size - 1 ? "e"
        : i is 0 ? "n"
        : i == size - 1 ? "s"
        : j is 0 ? "w"
        : "e";
      return $"iiex:hoopedbrick-{kind}-tier2-{side}";
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    // Fails when a big ring's outline brick reads its hole as outside, so its inward face is hooped and it falls back to plain, or the neighbour re-pick forgets the course and does the same.
    public void A_big_ring_hoops_only_its_outward_faces(int size) {
      string[] rows = BigRing(size);
      BlockPos origin = Course(Lining, false, rows);

      Hoop(origin, 5);

      for (int i = 0; i < size; i++)
        for (int j = 0; j < size; j++) {
          if (i is not 0 && j is not 0 && i != size - 1 && j != size - 1)
            continue;
          (
            (BlockHoopedBrick)World.GetBlock(origin.AddCopy(j, 0, i))
          ).OnBlockPlaced(World.World, origin.AddCopy(j, 0, i));
          Assert.Equal(BigRingCode(size, j, i), At(origin, j, i));
        }
    }

    [Fact]
    // Fails when the rectangle test is off by one, so a 2 x 2 course is refused or its four bricks do not each hoop a corner.
    public void A_two_by_two_course_hoops_four_corners() {
      BlockPos origin = Course(Lining, false, "XX", "XX");

      (int left, _) = Hoop(origin.AddCopy(1, 0, 1), 3);

      Assert.Equal(2, left);
      Assert.Equal(
        [
          "iiex:hoopedbrick-corner-tier2-w",
          "iiex:hoopedbrick-corner-tier2-n",
          "iiex:hoopedbrick-corner-tier2-s",
          "iiex:hoopedbrick-corner-tier2-e",
        ],
        new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Select(c =>
          At(origin, c.Item1, c.Item2)
        )
      );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    // Fails when the preview's cells are off the course by one, so they differ from the cells the click then hoops.
    public void The_preview_cells_are_the_cells_the_click_hoops(bool thin) {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      BlockPos aim = origin.AddCopy(1, 0, 0);
      var cells = Enumerable
        .Range(0, 9)
        .Select(i => origin.AddCopy(i % 3, 0, i / 3))
        .ToList();
      var before = cells.Select(c => World.GetBlock(c).BlockId).ToList();

      var (change, refuse) = ItemHoop.Preview(World.World, aim, thin);
      Hoop(aim, 1, thin);

      var hooped = cells
        .Where((c, i) => World.GetBlock(c).BlockId != before[i])
        .ToHashSet();
      Assert.NotEmpty(hooped);
      Assert.Equal(hooped, change.ToHashSet());
      Assert.Empty(refuse);
    }

    private static List<List<BlockPos>> Tints(int slotId) =>
      World
        .ClientApi.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
          && (int)c.GetArguments()[1]! == slotId
        )
        .Select(c => (List<BlockPos>)c.GetArguments()[2]!)
        .ToList();

    [Fact]
    // Fails when the hoop keeps its cached preview after a click that hooped the course, so the next tick still tints the cells just hooped.
    public void A_tick_after_a_click_tints_against_the_hooped_course() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      BlockPos aim = origin.AddCopy(1, 0, 0);
      var item = new ItemHoop {
        Code = new AssetLocation("iiex:hoop-clicktest"),
      };
      item.OnLoaded(World.ClientApi);
      int slotId = ExHighlightSlots.Reserve("iiex:hoop-preview-hoop-clicktest");
      var player = World.Player();
      HoldHammer(player);
      player.ActiveSlot.Itemstack = new ItemStack(item, 2);
      player.Player.CurrentBlockSelection.Returns(Aimed(aim));

      item.OnHeldIdle(player.ActiveSlot, player.Entity);
      var handling = EnumHandHandling.NotHandled;
      item.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Aimed(aim),
        null,
        true,
        ref handling
      );
      item.OnHeldIdle(player.ActiveSlot, player.Entity);

      var tints = Tints(slotId);
      Assert.Equal(3, tints.Count);
      Assert.NotEmpty(tints[0]);
      Assert.Empty(tints[1]);
      Assert.Empty(tints[2]);
    }

    [Fact]
    // Fails when a refused L course lists none of the bricks that stop its outline, or lists the ones that do not.
    public void A_refused_L_course_lists_the_bricks_that_break_its_outline() {
      BlockPos origin = Course(Lining, false, "XXX", "X..", "X..");

      var (change, refuse) = ItemHoop.Preview(
        World.World,
        origin.AddCopy(1, 0, 0),
        false
      );

      Assert.Empty(change);
      Assert.Equal(
        new HashSet<BlockPos>
        {
          origin.AddCopy(2, 0, 0),
          origin.AddCopy(0, 0, 2),
        },
        refuse.ToHashSet()
      );
    }

    [Theory]
    [InlineData("X")]
    [InlineData("XX")]
    [InlineData("XXX")]
    // Fails when a lone brick, a pair or a line is hooped: the size guard is the only thing that refuses them, stone under each keeping a hooped shape in reach.
    public void A_lone_brick_a_pair_and_a_line_are_refused(string row) {
      BlockPos origin = Course(Lining, true, row);

      (int left, _) = Hoop(origin, 5);

      Assert.Equal(5, left);
      Assert.All(
        Enumerable.Range(0, row.Length),
        x => Assert.Equal(Lining, At(origin, x, 0))
      );
    }

    [Fact]
    // Fails when an L of three bricks is hooped: only the missing-corner guard refuses it, its 2 x 2 outline being wide enough.
    public void An_L_shaped_course_is_refused() {
      BlockPos origin = Course(Lining, false, "XX", "X.");

      (int left, _) = Hoop(origin, 5);

      Assert.Equal(5, left);
      Assert.All(
        new[] { (0, 0), (1, 0), (0, 1) },
        c => Assert.Equal(Lining, At(origin, c.Item1, c.Item2))
      );
    }

    [Fact]
    // Fails when a thin hoop on a ring outside any furnace gives wide kinds, or needs a furnace layout to give the thin ones.
    public void A_thin_hoop_on_a_ring_outside_any_furnace_gives_the_thin_kinds() {
      BlockPos origin = Course(Lining, false, Ring);

      (int left, _) = Hoop(origin, 5, thin: true);

      Assert.Equal(4, left);
      Assert.Equal(
        [
          "iiex:hoopedbrick-thincorner-tier2-w",
          "iiex:hoopedbrick-thin-tier2-n",
          "iiex:hoopedbrick-thin-tier2-w",
          "iiex:hoopedbrick-thincorner-tier2-e",
        ],
        new[] { (0, 0), (1, 0), (0, 1), (2, 2) }.Select(c =>
          At(origin, c.Item1, c.Item2)
        )
      );
    }

    [Fact]
    // Fails when a hoop rings a course with no hammer in the off hand or a tool that is no hammer there, or a hammer
    // there stops hooping (mutant: the off-hand test in ItemHoop.OnHeldInteractStart is removed, or reads the main hand).
    public void A_course_is_ringed_only_with_a_hammer_in_the_off_hand() {
      BlockPos origin = Course(Lining, false, "XX", "XX");

      (int left, string block) = Hoop(origin, 5, hammer: false);
      Assert.Equal(5, left);
      Assert.Equal(Lining, block);

      TestPlayer player = World.Player();
      Item wrench = World.World.GetItem(new AssetLocation("game:wrench-iron"));
      wrench.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(wrench));
      (left, block) = Hoop(origin, 5, user: player, hammer: false);
      Assert.Equal(5, left);

      (left, block) = Hoop(origin, 5);
      Assert.Equal(4, left);
      Assert.NotEqual(Lining, block);
    }

    [Fact]
    // Fails when a hooped course is hooped again, or refused with the nothing-to-hoop code instead of the already-hooped one.
    public void A_hooped_course_is_refused_as_hooped() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      Hoop(origin, 5);
      var player = World.Player();
      player.ActiveSlot.Itemstack = new ItemStack(
        World.World.GetItem(new AssetLocation("iiex:hoop")),
        3
      );

      bool hooped = ItemHoop.TryHoop(
        World.World,
        player.ActiveSlot,
        Aimed(origin),
        thin: false,
        free: false,
        hammered: true,
        out string failure
      );

      Assert.False(hooped);
      Assert.Equal(ItemHoop.AlreadyHoopedCode, failure);
      Assert.Equal(3, player.ActiveSlot.StackSize);
    }

    [Fact]
    // Fails when a rectangle walled in by stone on every side is refused or picks plain bricks, as a hooped brick follows no block but a hooped or banded one.
    public void A_rectangle_walled_in_by_stone_still_hoops_its_corners() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      foreach (int i in new[] { -1, 0, 1, 2 })
        foreach ((int x, int z) in new[] { (i, -1), (i, 2), (-1, i), (2, i) })
          if (World.GetBlock(origin.AddCopy(x, 0, z)).BlockId == 0)
            Set(Stone, origin.AddCopy(x, 0, z));

      (int left, string now) = Hoop(origin, 5);

      Assert.Equal(4, left);
      Assert.Equal("iiex:hoopedbrick-corner-tier2-w", now);
    }

    [Fact]
    // Fails when a hooped brick laid two cells from an open face re-picks the brick that read that cell as open.
    public void A_hooped_brick_is_left_when_a_hooped_brick_is_laid_two_cells_off() {
      BlockPos at = Wall(
        "iiex:hoopedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.WEST
      );
      ((BlockHoopedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);

      BlockPos far = Set(
        "iiex:hoopedbrick-face-tier2-n",
        at.AddCopy(BlockFacing.NORTH, 2)
      );
      ((BlockHoopedBrick)World.GetBlock(far)).OnBlockPlaced(World.World, far);

      Assert.Equal(
        "iiex:hoopedbrick-corner-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Theory]
    [InlineData(
      "game:refractorybricks-good-tier1",
      "iiex:hoopedbrick-corner-tier1-w"
    )]
    [InlineData(
      "game:refractorybricks-good-tier3",
      "iiex:hoopedbrick-corner-tier3-w"
    )]
    // Fails when the tier a hoop rings is read from the wrong block.
    public void A_hoop_keeps_the_tier_it_rings(string placed, string expected) {
      BlockPos origin = Course(placed, false, "XX", "XX");

      Assert.Equal(expected, Hoop(origin, 5).Block);
    }

    [Theory]
    [InlineData("game:claybricks-clinkerrough")]
    [InlineData("game:refractorybricks-damaged-tier1")]
    [InlineData("iiex:bandedbrick-face-tier2-n")]
    // Fails when a hoop rings a course that is not a good brick: rough clinker, damaged brick and banded brick stay as laid.
    public void Hoops_hoop_only_a_good_brick(string placed) {
      BlockPos origin = Course(placed, false, "XX", "XX");

      (int left, string now) = Hoop(origin, 5);

      Assert.Equal(placed, now);
      Assert.Equal(5, left);
    }

    [Fact]
    // Fails when an empty hand hoops a course anyway.
    public void An_empty_hand_leaves_the_course_unhooped() {
      BlockPos origin = Course(Lining, false, "XX", "XX");

      (int left, string now) = Hoop(origin, 0);

      Assert.Equal(Lining, now);
      Assert.Equal(0, left);
    }

    [Fact]
    // Fails when a hoop asks the claim of the clicked brick alone and changes the rest of a course over a border (mutant:
    // Changed returns the clicked cell only).
    public void A_hoop_leaves_a_course_that_reaches_into_a_claim() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      var player = Survivor();
      BlockPos far = origin.AddCopy(1, 0, 1);
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(far)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      try {
        Hoop(origin, 5, user: player);
      } finally {
        World
          .World.Claims.TryAccess(
            player.Player,
            Arg.Any<BlockPos>(),
            EnumBlockAccessFlags.BuildOrBreak
          )
          .Returns(true);
      }

      Assert.Equal(5, player.ActiveSlot.StackSize);
      Assert.Equal(Lining, At(origin, 0, 0));
      Assert.Equal(Lining, At(origin, 1, 1));
    }

    [Fact]
    // Fails when a hoop asks the claims of the bricks it changes alone, and not of one the course wears already (mutant:
    // Changed without plan.Course).
    public void A_hoop_over_a_mended_brick_asks_for_the_whole_course() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      Hoop(origin, 1);
      var player = Survivor();
      World.Accessor.BreakBlock(origin, player.Player);
      World.Accessor.SetBlock(Get(Lining).BlockId, origin);
      BlockPos far = origin.AddCopy(1, 0, 1);
      Assert.NotEqual(Lining, At(origin, 1, 1));
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(far)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      try {
        Hoop(origin, 5, user: player);
      } finally {
        World
          .World.Claims.TryAccess(
            player.Player,
            Arg.Any<BlockPos>(),
            EnumBlockAccessFlags.BuildOrBreak
          )
          .Returns(true);
      }

      Assert.Equal(Lining, At(origin, 0, 0));

      Hoop(origin, 5, user: player);

      Assert.NotEqual(Lining, At(origin, 0, 0));
      Assert.Equal(5, player.ActiveSlot.StackSize);
    }

    [Fact]
    // Fails when the crowbar asks the claim of the clicked brick alone and changes a course over a border, or
    // claims the click (mutants: MayChange dropped from Start alone; from Start and Stop).
    public void A_crowbar_leaves_a_course_that_reaches_into_a_claim() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      Hoop(origin, 1);
      (string, string) hooped = (At(origin, 0, 0), At(origin, 1, 1));
      var player = Survivor();
      BlockPos far = origin.AddCopy(1, 0, 1);
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(far)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      try {
        Assert.False(Crowbar(origin, player));
      } finally {
        World
          .World.Claims.TryAccess(
            player.Player,
            Arg.Any<BlockPos>(),
            EnumBlockAccessFlags.BuildOrBreak
          )
          .Returns(true);
      }

      Assert.Equal(hooped, (At(origin, 0, 0), At(origin, 1, 1)));
      Assert.NotEqual(Lining, hooped.Item1);
    }

    [Fact]
    // Fails when a crowbar let go turns a course back that a claim has closed since the hold began (mutant: MayChange
    // dropped from Stop alone).
    public void A_crowbar_let_go_asks_the_claims_again() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      Hoop(origin, 1);
      string hooped = At(origin, 0, 0);
      var player = Survivor();
      player.ActiveSlot.Itemstack = new ItemStack(CrowbarItem.Value);
      var aimed = new BlockSelection { Position = origin };
      Assert.True(BrickUnhoop.Start(World.World, player.Player, aimed));
      BlockPos far = origin.AddCopy(1, 0, 1);
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(far)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      try {
        World
          .GetBlock(origin)
          .OnBlockInteractStop(1f, World.World, player.Player, aimed);
      } finally {
        World
          .World.Claims.TryAccess(
            player.Player,
            Arg.Any<BlockPos>(),
            EnumBlockAccessFlags.BuildOrBreak
          )
          .Returns(true);
      }

      Assert.Equal(hooped, At(origin, 0, 0));
      Assert.NotEqual(Lining, hooped);
    }

    [Fact]
    // Fails when a hoop rings a course in a claim its holder cannot build in.
    public void A_hoop_leaves_a_course_in_anothers_claim() {
      BlockPos origin = Course(Lining, false, "XX", "XX");
      var player = World.Player();
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Any<BlockPos>(),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      int left;
      string now;
      try {
        (left, now) = Hoop(origin, 5, user: player);
      } finally {
        World
          .World.Claims.TryAccess(
            player.Player,
            Arg.Any<BlockPos>(),
            EnumBlockAccessFlags.BuildOrBreak
          )
          .Returns(true);
      }

      Assert.Equal(Lining, now);
      Assert.Equal(5, left);
    }

    private static readonly System.Lazy<Item> CrowbarItem = new(() =>
      CrowbarTool.In(World).Item
    );

    private static TestPlayer Survivor() {
      var player = World.Player();
      player.GameMode = EnumGameMode.Survival;
      return player;
    }

    private static int Held(TestPlayer player, string code) =>
      player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    private static bool Crowbar(
      BlockPos at,
      TestPlayer player,
      ItemStack? tool = null,
      float seconds = 1f
    ) =>
      player.Interact(
        at,
        tool ?? new ItemStack(CrowbarItem.Value),
        seconds: seconds
      );

    // The irons of the course codes that dropped since the count was started.
    private static int Dropped(int from, string code) =>
      World
        .Drops.Skip(from)
        .Where(d => d.Collectible.Code.ToString() == code)
        .Sum(d => d.StackSize);

    [Theory]
    [InlineData(false, "iiex:hoop")]
    [InlineData(true, "iiex:hoop-thin")]
    // Fails when breaking one brick leaves the rest hooped, so the four corners of a ring give a hoop each, or drops no hoop.
    public void Breaking_a_ring_apart_gives_back_the_one_hoop(
      bool thin,
      string hoop
    ) {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1, thin: thin);
      TestPlayer player = Survivor();
      int from = World.Drops.Count;

      foreach ((int x, int z) in new[] { (1, 0), (0, 1), (2, 1), (1, 2) })
        World.Accessor.BreakBlock(origin.AddCopy(x, 0, z), player.Player);
      foreach ((int x, int z) in new[] { (0, 0), (2, 0), (0, 2), (2, 2) })
        Crowbar(origin.AddCopy(x, 0, z), player);

      Assert.Equal(Lining, At(origin, 0, 0));
      Assert.Equal(1, Dropped(from, hoop) + Held(player, hoop));
      Assert.Equal(4, Dropped(from, Lining));
    }

    [Fact]
    // Fails when a hit a reinforcement stops bares the ring or drops its hoop.
    public void A_hit_a_reinforcement_takes_leaves_the_ring_hooped() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      BlockPos at = origin.AddCopy(1, 0, 0);
      Block brick = World.Accessor.GetBlock(at);
      string corner = At(origin, 0, 0);
      _ =
        World.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()
        ?? World.StartModSystem<ModSystemBlockReinforcement>();
      IWorldChunk chunk = World.Accessor.GetChunkAtBlockPos(at);
      chunk
        .GetModdata("reinforcements")
        .Returns(
          SerializerUtil.Serialize(
            new Dictionary<int, BlockReinforcement> {
              [(at.Y % 32 << 16) | (at.Z % 32 << 8) | (at.X % 32)] = new() {
                PlayerUID = "owner",
                Strength = 2,
              },
            }
          )
        );
      BlockBehavior[] own = brick.BlockBehaviors;
      brick.BlockBehaviors = [.. own, new BlockBehaviorReinforcable(brick)];
      brick.CollectibleBehaviors = [.. brick.BlockBehaviors];
      int from = World.Drops.Count;
      try {
        World.Accessor.BreakBlock(at, Survivor().Player);
      } finally {
        brick.BlockBehaviors = own;
        brick.CollectibleBehaviors = [.. brick.BlockBehaviors];
        chunk.GetModdata("reinforcements").Returns((byte[])null!);
      }

      Assert.Equal(brick.Id, World.Accessor.GetBlock(at).Id);
      Assert.Equal(corner, At(origin, 0, 0));
      Assert.NotEqual(Lining, corner);
      Assert.Equal(0, Dropped(from, "iiex:hoop"));
    }

    [Fact]
    // Fails when a creative player's break drops the hoop, or takes it off the bricks that stand.
    public void A_creative_break_drops_no_hoop() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      TestPlayer player = World.Player();
      player.GameMode = EnumGameMode.Creative;
      int from = World.Drops.Count;

      List<BlockPos> ring =
      [
        .. from x in Enumerable.Range(0, 3)
        from z in Enumerable.Range(0, 3)
        where (x, z) != (1, 1)
        select origin.AddCopy(x, 0, z),
      ];
      World.Accessor.BreakBlock(ring[0], player.Player);

      Assert.All(
        ring.Skip(1),
        at => Assert.IsType<BlockHoopedBrick>(World.GetBlock(at))
      );
      foreach (BlockPos at in ring.Skip(1))
        World.Accessor.BreakBlock(at, player.Player);
      Assert.All(ring, at => Assert.Equal(0, World.GetBlock(at).Id));
      Assert.Equal(0, Dropped(from, "iiex:hoop"));
    }

    [Fact]
    // Fails when a blast that parts a ring leaves a hoop on both pieces, or drops the one a piece still wears.
    public void A_blast_leaves_the_one_hoop_on_one_piece_of_the_ring() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      int from = World.Drops.Count;

      foreach (BlockPos at in new[] { origin, origin.AddCopy(2, 0, 2) }) {
        Block brick = Get("iiex:hoopedbrick-corner-tier2-n");
        brick.OnBlockExploded(
          World.World,
          at,
          at,
          EnumBlastType.RockBlast,
          null!
        );
      }
      World.World.BulkBlockAccessor.Commit();
      World.FireBlockEntityTicks(0.05f);

      Assert.Equal(0, Dropped(from, "iiex:hoop"));
      bool Hooped(int x, int z) =>
        World.GetBlock(origin.AddCopy(x, 0, z)) is BlockHoopedBrick;
      Assert.Equal(Hooped(1, 0), Hooped(2, 1));
      Assert.Equal(Hooped(0, 1), Hooped(1, 2));
      Assert.NotEqual(Hooped(1, 0), Hooped(1, 2));
    }

    [Fact]
    // Fails when a crowbar leaves a hooped ring hooped, or the hoop the ring cost is not returned.
    public void A_crowbar_turns_a_hooped_ring_plain_and_returns_the_hoop() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();

      Assert.True(Crowbar(origin.AddCopy(1, 0, 0), player));

      foreach ((int x, int z, _) in RingCodes)
        Assert.Equal(Lining, At(origin, x, z));
      Assert.Equal(1, Held(player, "iiex:hoop"));
      Assert.Equal(0, Held(player, "iiex:hoop-thin"));
    }

    [Fact]
    // Fails when the hoop returned for a thin ring is the wide hoop.
    public void A_crowbar_returns_the_thin_hoop_for_a_thin_ring() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1, thin: true);
      var player = Survivor();

      Crowbar(origin, player);

      Assert.Equal(Lining, At(origin, 0, 0));
      Assert.Equal(1, Held(player, "iiex:hoop-thin"));
      Assert.Equal(0, Held(player, "iiex:hoop"));
    }

    [Fact]
    // Fails when the crowbar wears nothing, or wears more than one durability, or a creative player pays or is paid.
    public void A_crowbar_wears_one_durability_and_a_creative_player_neither_wears_nor_gains() {
      BlockPos first = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(first, 1);
      var player = Survivor();
      ItemStack tool = new(CrowbarItem.Value);
      Crowbar(first, player, tool);
      Assert.Equal(CrowbarTool.Durability - 1, CrowbarTool.Remaining(tool));

      BlockPos second = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(second, 1);
      var creative = World.Player();
      creative.GameMode = EnumGameMode.Creative;
      ItemStack other = new(CrowbarItem.Value);
      Crowbar(second, creative, other);

      Assert.Equal(Lining, At(second, 0, 0));
      Assert.Equal(CrowbarTool.Durability, CrowbarTool.Remaining(other));
      Assert.Equal(0, Held(creative, "iiex:hoop"));
    }

    [Fact]
    // Fails when the click alone turns the course plain: a start with no hold and no release leaves it hooped.
    public void A_crowbar_click_alone_leaves_the_ring_hooped() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();

      Assert.True(Crowbar(origin, player, seconds: 0f));

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
      Assert.Equal(0, Held(player, "iiex:hoop"));
    }

    [Fact]
    // Fails when a release before half a second acts, or plays the break sound.
    public void A_crowbar_released_early_leaves_the_ring_hooped_and_silent() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      ExSounds.StopServer();

      Crowbar(origin, player, seconds: 0.3f);

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
      Assert.Empty(Plays(origin));
    }

    [Fact]
    // Fails when the unhoop plays no sound, plays it twice, or plays another sound than the iron's break.
    public void A_crowbar_hold_plays_the_iron_break_sound_once_at_the_brick() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      ExSounds.StopServer();

      Crowbar(origin, player);

      Assert.Single(Plays(origin));
    }

    [Fact]
    // Fails when the brick shows no crowbar help, or the help names another action.
    public void A_hooped_brick_shows_the_crowbar_help() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      Block block = World.GetBlock(origin);

      WorldInteraction help = Assert.Single(
        block.GetPlacedBlockInteractionHelp(
          World.World,
          new BlockSelection { Position = origin },
          player.Player
        ),
        i => i.MouseButton == EnumMouseButton.Right
      );

      Assert.Equal("iiex:blockhelp-hoopedbrick-unhoop", help.ActionLangCode);
      Assert.Contains(
        help.Itemstacks,
        s => s.Collectible.Code.ToString() == "game:crowbar-iron"
      );
    }

    private static List<object?[]> Plays(BlockPos at) =>
      [
        .. World
          .World.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
          .Select(c => c.GetArguments())
          .Where(a =>
            a[0] is AssetLocation sound
            && sound == ExSounds.MetalBreak
            && (double)a[1]! == at.X + 0.5
            && (double)a[3]! == at.Z + 0.5
          ),
      ];

    [Fact]
    // Fails when any held item, not a crowbar, turns the course plain.
    public void Another_tool_leaves_a_hooped_ring_hooped() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      ItemStack hoop = new(
        World.World.GetItem(new AssetLocation("iiex:hoop")),
        2
      );

      Crowbar(origin, player, hoop);

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
      Assert.Equal(2, Held(player, "iiex:hoop"));
    }

    [Fact]
    // Fails when a hoop that has no room in the inventory is lost instead of dropped at the brick.
    public void A_full_inventory_has_the_hoop_dropped() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      foreach (var slot in player.Hotbar)
        slot.Itemstack = new ItemStack(
          World.World.GetBlock(new AssetLocation(Stone)),
          1
        );
      int before = World.Spawns.Count;

      Crowbar(origin, player);

      Assert.Equal(before + 1, World.Spawns.Count);
      Assert.Equal(
        "iiex:hoop",
        World.Spawns[^1].Stack.Collectible.Code.ToString()
      );
    }

    [Fact]
    // Fails when the unhoop plays its sound, returns the hoop and reports a turn when no plain brick exists to exchange.
    public void A_course_with_no_plain_brick_to_exchange_is_left_silent_and_keeps_its_hoop() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Hoop(origin, 1);
      var player = Survivor();
      Block plain = Get(Lining);
      ExSounds.StopServer();
      World
        .World.GetBlock(Arg.Is<AssetLocation>(l => l.ToString() == Lining))
        .Returns((Block?)null);

      try {
        Crowbar(origin, player);
      } finally {
        World
          .World.GetBlock(Arg.Is<AssetLocation>(l => l.ToString() == Lining))
          .Returns(plain);
      }

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
      Assert.Equal(0, Held(player, "iiex:hoop"));
      Assert.Empty(Plays(origin));
    }

    private const string DoorEast = "iiex:furnace-chargedoor-e";

    private const string RingLeft = "iiex:bandedbrick-cornerleft-tier2-n";

    private const string RingRight = "iiex:bandedbrick-cornerright-tier2-s";

    private static void Filler(BlockPos at, BlockPos principal) =>
      World.Place(
        at,
        Get(ExCodes.Filler),
        new BlockEntityStructureFiller { Pos = at, Principal = principal }
      );

    /// <summary>A 3 x 3 ring of lining whose west column is the ring corners and <paramref name="middle"/> at its centre cell.</summary>
    private static BlockPos DoorCourse(string middle) {
      BlockPos origin = Course(Lining, false, Ring);
      Set(RingLeft, origin);
      Set(RingRight, origin.AddCopy(0, 0, 2));
      if (middle == "game:air")
        World.Accessor.SetBlock(0, origin.AddCopy(0, 0, 1));
      else
        Set(middle, origin.AddCopy(0, 0, 1));
      return origin;
    }

    private static readonly string[] DoorCourseKinds =
    [
      "iiex:hoopedbrick-face-tier2-n",
      "iiex:hoopedbrick-corner-tier2-n",
      "iiex:hoopedbrick-face-tier2-e",
      "iiex:hoopedbrick-corner-tier2-e",
      "iiex:hoopedbrick-face-tier2-s",
    ];

    private static string[] DoorCourseNow(BlockPos origin) =>
      [
        .. new[] { (1, 0), (2, 0), (2, 1), (2, 2), (1, 2) }.Select(c =>
          At(origin, c.Item1, c.Item2)
        ),
      ];

    [Fact]
    // Fails when a course whose west side is a charge door between two banded ring corners is refused, hooped over the door or the corners, or paid more than one hoop.
    public void A_course_holding_a_charge_door_hoops_the_rest_for_one_hoop() {
      BlockPos origin = DoorCourse(DoorEast);

      (int left, _) = Hoop(origin.AddCopy(1, 0, 0), 5);

      Assert.Equal(4, left);
      Assert.Equal(DoorCourseKinds, DoorCourseNow(origin));
      Assert.Equal(RingLeft, At(origin, 0, 0));
      Assert.Equal(DoorEast, At(origin, 0, 1));
      Assert.Equal(RingRight, At(origin, 0, 2));
    }

    [Fact]
    // Fails when the filler of a charge door is refused as a cell of the outline, so the door's ring cannot be hooped.
    public void A_course_holding_a_charge_doors_filler_hoops_the_rest() {
      BlockPos origin = DoorCourse(Lining);
      BlockPos door = Set(
        "iiex:furnace-chargedoor-e",
        origin.AddCopy(0, -1, 1)
      );
      Filler(origin.AddCopy(0, 0, 1), door);

      (int left, _) = Hoop(origin.AddCopy(1, 0, 0), 5);

      Assert.Equal(4, left);
      Assert.Equal(DoorCourseKinds, DoorCourseNow(origin));
    }

    [Theory]
    [InlineData("game:rock-granite")]
    [InlineData("iiex:bandedbrick-face-tier2-n")]
    [InlineData("filler-of-no-door")]
    [InlineData("game:air")]
    // Fails when a course with stone, a banded face brick, another structure's filler or a plain gap in its outline is hooped; each input is rejected by one rule only (the door block, the ring kinds, the filler's principal, the gap).
    public void A_course_with_a_foreign_cell_or_a_gap_in_its_outline_is_refused(
      string cell
    ) {
      BlockPos origin = DoorCourse(cell == "filler-of-no-door" ? Lining : cell);
      if (cell == "filler-of-no-door")
        Filler(origin.AddCopy(0, 0, 1), Set(Stone, origin.AddCopy(0, -1, 1)));

      (int left, _) = Hoop(origin.AddCopy(1, 0, 0), 1);

      Assert.Equal(1, left);
      Assert.Equal(Lining, At(origin, 1, 0));
    }

    [Theory]
    [InlineData("filler")]
    [InlineData("principal")]
    // Fails when a hoop clicked on a part's filler or its principal block is taken for a brick, so the click hoops the course round it (mutant: BrickAt accepts a filler cell).
    public void HoopVerb_SkipsPartCells(string cell) {
      BlockPos origin = DoorCourse(Lining);
      BlockPos door = Set(DoorEast, origin.AddCopy(0, -1, 1));
      BlockPos clicked = door;
      if (cell == "filler") {
        clicked = origin.AddCopy(0, 0, 1);
        Filler(clicked, Set(Stone, origin.AddCopy(0, -1, 2)));
      }

      (int left, string block) = Hoop(clicked, 1);

      Assert.Equal(1, left);
      Assert.Equal(Lining, At(origin, 1, 0));
      Assert.Equal(World.GetBlock(clicked).Code.ToString(), block);
    }

    private const string DoorWest = "iiex:furnace-chargedoor-w";

    /// <summary>A 3 x 3 ring of lining with each of <paramref name="fittings"/> set in place of its brick.</summary>
    private static BlockPos FittedRing(
      params (int X, int Z, string Code)[] fittings
    ) {
      BlockPos origin = Course(Lining, false, Ring);
      foreach ((int x, int z, string code) in fittings)
        Set(code, origin.AddCopy(x, 0, z));
      return origin;
    }

    /// <summary>Hoops the ring at <paramref name="origin"/> from its north-west brick with two hoops in hand, settles every hooped brick twice by a neighbour change, and returns the hoops left and each cell that differs from the closed ring's kinds; a cell that held no lining must hold what it held before.</summary>
    private static (int Left, List<string> Drift) HoopRound(
      BlockPos origin,
      bool thin = false
    ) {
      Dictionary<(int, int), string> before = RingCodes.ToDictionary(
        c => (c.X, c.Z),
        c => At(origin, c.X, c.Z)
      );
      (int left, _) = Hoop(origin, 2, thin);
      for (int pass = 0; pass < 2; pass++)
        foreach ((int x, int z, _) in RingCodes) {
          BlockPos at = origin.AddCopy(x, 0, z);
          if (World.GetBlock(at) is BlockHoopedBrick)
            World.GetBlock(at).OnNeighbourBlockChange(World.World, at, at);
        }
      List<string> drift = [];
      foreach ((int x, int z, string code) in RingCodes) {
        string want =
          before[(x, z)] != Lining ? before[(x, z)]
          : thin
            ? code.Replace("-corner-", "-thincorner-")
              .Replace("-face-", "-thin-")
          : code;
        if (At(origin, x, z) != want)
          drift.Add($"({x},{z}) is {At(origin, x, z)}, want {want}");
      }
      return (left, drift);
    }

    [Fact]
    // Fails when a charge door does not join the course it stands in, so a ring cut in two by two doors is refused or settles other kinds than a closed ring.
    public void A_ring_course_hoops_through_two_facing_doors() {
      BlockPos origin = FittedRing((0, 1, DoorEast), (2, 1, DoorWest));

      (int left, List<string> drift) = HoopRound(origin);

      Assert.Equal(1, left);
      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a door course, a charge door in one face of a ring of lining, is refused or its bricks settle other kinds than a closed ring (mutant: BlockChargeDoor dropped from the door cells).
    public void A_ring_course_hoops_round_a_charge_door_as_a_closed_ring() {
      BlockPos origin = FittedRing((2, 1, DoorWest));

      (int left, List<string> drift) = HoopRound(origin);

      Assert.Equal(1, left);
      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when the thin course over a door, the door's filler in one face of a ring of lining, is refused or its bricks settle other kinds than a closed thin ring (mutant: the door filler dropped from the door cells).
    public void A_thin_ring_course_hoops_round_the_doors_filler_as_a_closed_ring() {
      BlockPos origin = FittedRing();
      BlockPos door = Set(DoorWest, origin.AddCopy(2, -1, 1));
      Filler(origin.AddCopy(2, 0, 1), door);

      (int left, List<string> drift) = HoopRound(origin, thin: true);

      Assert.Equal(1, left);
      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    [Fact]
    // Fails when a door set against a ring's outside face is taken into the ring's course, so the ring is refused or its east face takes another kind (mutant: the door dropped from the parts left out beyond the course's rectangle).
    public void A_door_outside_a_ring_is_left_out_of_its_course() {
      BlockPos origin = FittedRing();
      Set(DoorEast, origin.AddCopy(3, 0, 1));

      (int left, List<string> drift) = HoopRound(origin);

      Assert.Equal(1, left);
      Assert.True(drift.Count == 0, string.Join("\n", drift));
      Assert.Equal(DoorEast, At(origin, 3, 1));
    }

    [Fact]
    // Fails when the crowbar turns back only the half of a two-door course on the clicked side, so the course pays back a hoop for each half (mutant: BrickUnhoop.Cells finds its course without the fittings).
    public void A_crowbar_turns_a_two_door_course_plain_whole_for_one_hoop() {
      BlockPos origin = FittedRing((0, 1, DoorEast), (2, 1, DoorWest));
      Hoop(origin, 1);
      var player = Survivor();

      Assert.True(Crowbar(origin.AddCopy(1, 0, 0), player));

      foreach ((int x, int z, _) in RingCodes.Where(c => c.Z != 1))
        Assert.Equal(Lining, At(origin, x, z));
      Assert.Equal(DoorEast, At(origin, 0, 1));
      Assert.Equal(1, Held(player, "iiex:hoop"));
    }

    [Theory]
    [InlineData("en", "Hooped")]
    [InlineData("ru", "с обручами")]
    [InlineData("uk", "з обручами")]
    // Fails when the block info of a placed hooped brick reads another block's name (mutant: BlockHoopedBrick without its GetPlacedBlockName, which then names the plain brick it hands out).
    public void A_placed_hooped_brick_reads_as_hooped_and_by_its_brick(
      string locale,
      string hooped
    ) {
      var lang = JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
        )
      );
      string Text(string shown) {
        string key = shown.Substring(shown.IndexOf(':') + 1);
        return (string)
          Assert
            .Single(
              lang.Properties(),
              p => p.Name.EndsWith('*') && key.StartsWith(p.Name.TrimEnd('*'))
            )
            .Value!;
      }
      Block[] blocks =
      [
        .. World.World.Blocks.Where(b => b is BlockHoopedBrick),
      ];
      var names = new List<(string Kind, string Brick, string Name)>();
      ITranslationService loaded = Lang.AvailableLanguages["en"];
      Lang.AvailableLanguages["en"] = TestLang.Service;
      try {
        foreach (Block block in blocks) {
          BlockPos at = Set(block.Code.ToString(), Origin());
          string shown = block.GetPlacedBlockName(World.World, at);
          Assert.Equal(new ItemStack(block).GetName(), shown);
          var hoopedBrick = (BlockHoopedBrick)block;
          names.Add((hoopedBrick.Kind, hoopedBrick.Brick, Text(shown)));
        }
      } finally {
        Lang.AvailableLanguages["en"] = loaded;
      }

      Assert.All(
        names,
        n =>
          Assert.Contains(
            hooped,
            n.Name,
            System.StringComparison.OrdinalIgnoreCase
          )
      );
      Assert.All(
        names.GroupBy(n => n.Kind),
        kind =>
          Assert.Equal(
            kind.Select(n => n.Brick).Distinct().Count(),
            kind.Select(n => n.Name).Distinct().Count()
          )
      );
      Assert.Equal(12, names.Select(n => n.Brick).Distinct().Count());
    }
  }
}
