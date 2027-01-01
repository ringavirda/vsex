using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The banded brick: the kind each neighbourhood picks, what a band pays, and what a broken one drops.</summary>
public class BandedBrickTests {
  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = Load();

      private static TestWorld Load() {
        TestWorld world = ItemViewsCollection.LoadIiex();
        foreach (
          Block block in world.World.Blocks.Where(b =>
            b?.Code?.Path.StartsWith("bandedbrick") == true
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
      return new BlockPos(600 + row * 12, 100, 600);
    }

    private static Block Get(string code) =>
      World.World.GetBlock(new AssetLocation(code));

    private static BlockPos Set(string code, BlockPos pos) {
      World.Accessor.SetBlock(Get(code).BlockId, pos);
      return pos;
    }

    /// <summary>A brick at a fresh origin with a vanilla brick on each of <paramref name="solid"/>.</summary>
    private static BlockPos Wall(string brick, params BlockFacing[] solid) {
      BlockPos at = Set(brick, Origin());
      foreach (BlockFacing face in solid)
        Set(Lining, at.AddCopy(face));
      return at;
    }

    private static string Settled(params BlockFacing[] solid) {
      BlockPos at = Wall("iiex:bandedbrick-face-tier2-n", solid);
      ((BlockBandedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);
      return World.GetBlock(at).Code.ToString();
    }

    [Theory]
    [InlineData("iiex:bandedbrick-face-tier2-n", "S", "E", "W")]
    [InlineData("iiex:bandedbrick-face-tier2-e", "N", "S", "W")]
    [InlineData("iiex:bandedbrick-face-tier2-s", "N", "E", "W")]
    [InlineData("iiex:bandedbrick-face-tier2-w", "N", "E", "S")]
    // Fails when a cell with one open face does not pick the face kind on that side, or the face rule reads another side.
    public void A_brick_with_one_open_face_picks_the_face_kind(
      string expected,
      params string[] closed
    ) => Assert.Equal(expected, Settled(Faces(closed)));

    [Theory]
    [InlineData("iiex:bandedbrick-corner-tier2-n", "S", "W")]
    [InlineData("iiex:bandedbrick-corner-tier2-w", "S", "E")]
    [InlineData("iiex:bandedbrick-corner-tier2-s", "N", "E")]
    [InlineData("iiex:bandedbrick-corner-tier2-e", "N", "W")]
    // Fails when two adjacent open faces do not pick the corner kind turned to them.
    public void A_brick_with_two_adjacent_open_faces_picks_the_corner_kind(
      string expected,
      params string[] closed
    ) => Assert.Equal(expected, Settled(Faces(closed)));

    [Theory]
    [InlineData("iiex:bandedbrick-end-tier2-n", "S")]
    [InlineData("iiex:bandedbrick-end-tier2-w", "E")]
    [InlineData("iiex:bandedbrick-end-tier2-s", "N")]
    [InlineData("iiex:bandedbrick-end-tier2-e", "W")]
    // Fails when three open faces do not pick the end kind, closed side behind it.
    public void A_brick_with_three_open_faces_picks_the_end_kind(
      string expected,
      params string[] closed
    ) => Assert.Equal(expected, Settled(Faces(closed)));

    [Theory]
    [InlineData("N", "E", "S", "W")]
    [InlineData("N", "S")]
    [InlineData("E", "W")]
    [InlineData]
    // Fails when a brick walled in, a wall open on opposite faces, or a free-standing brick picks a banded kind.
    public void A_brick_with_no_shape_to_band_picks_the_plain_kind(
      params string[] closed
    ) => Assert.Equal("iiex:bandedbrick-plain-tier2", Settled(Faces(closed)));

    private static BlockFacing[] Faces(string[] letters) =>
      [.. letters.Select(l => BlockFacing.FromFirstLetter(l)!)];

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    // Fails when a block beyond the touching cell closes the face, as the pipe ring and the blower of the walk did.
    public void A_block_beyond_the_touching_cell_leaves_the_face_open(
      int distance
    ) {
      BlockPos at = Wall(
        "iiex:bandedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      Set(Lining, at.AddCopy(BlockFacing.NORTH, distance));

      ((BlockBandedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);

      Assert.Equal(
        "iiex:bandedbrick-face-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Theory]
    [InlineData("iiex:pipe-riveted-straight-ns")]
    [InlineData("iiex:pipe-riveted-straight-we")]
    [InlineData("iiex:pipe-riveted-straight-ud")]
    // Fails when a pipe touching the only outer face closes it for its collision box (mutant: IsClear reads GetCollisionBoxes).
    public void A_pipe_on_the_only_outer_face_leaves_the_strap(string pipe) {
      BlockPos at = Wall(
        "iiex:bandedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      Set(pipe, at.AddCopy(BlockFacing.NORTH));

      ((BlockBandedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);

      Assert.Equal(
        "iiex:bandedbrick-face-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Fact]
    // Fails when pipes along the west of a banded ring turn its west bricks plain on a neighbour change (mutant: IsClear reads GetCollisionBoxes).
    public void Pipes_along_a_banded_ring_leave_every_brick_banded() {
      BlockPos origin = BandedRing(Origin(), LayingOrders[0]);
      for (int z = 0; z < 3; z++)
        Set(
          z % 2 == 0
            ? "iiex:pipe-riveted-straight-ns"
            : "iiex:pipe-riveted-straight-we",
          origin.AddCopy(-1, 0, z)
        );

      foreach ((int x, int z, _) in RingCodes) {
        BlockPos at = origin.AddCopy(x, 0, z);
        ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
          World.World,
          at,
          at.DownCopy()
        );
      }

      Assert.Empty(Drift(origin, "pipes west"));
    }

    [Fact]
    // Fails when a neighbour change re-picks a banded brick plain for a block beyond its touching cell.
    public void A_neighbour_change_keeps_the_strap_of_a_brick_with_a_block_further_out() {
      BlockPos at = Wall(
        "iiex:bandedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      Set(Lining, at.AddCopy(BlockFacing.NORTH, 3));

      ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
        World.World,
        at,
        at.AddCopy(BlockFacing.SOUTH)
      );

      Assert.Equal(
        "iiex:bandedbrick-face-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Fact]
    // Fails when a block touching the face stops closing it, or a block placed or removed there does not re-pick the brick.
    public void A_block_touching_the_face_closes_it_and_removing_it_opens_it_again() {
      BlockPos at = Wall(
        "iiex:bandedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      // The strap of the brick beside it keeps the band of the course.
      Set("iiex:bandedbrick-face-tier2-n", at.AddCopy(BlockFacing.EAST));
      BlockPos touching = Set(Lining, at.AddCopy(BlockFacing.NORTH));
      ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
        World.World,
        at,
        touching
      );
      Assert.Equal(
        "iiex:bandedbrick-plain-tier2",
        World.GetBlock(at).Code.ToString()
      );

      World.Accessor.SetBlock(0, touching);
      ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
        World.World,
        at,
        touching
      );

      Assert.Equal(
        "iiex:bandedbrick-face-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Fact]
    // Fails when a neighbour's change does not re-pick the brick.
    public void A_neighbour_change_re_picks_the_look() {
      BlockPos at = Wall(
        "iiex:bandedbrick-face-tier2-n",
        BlockFacing.SOUTH,
        BlockFacing.EAST,
        BlockFacing.WEST
      );
      BlockBandedBrick brick = (BlockBandedBrick)World.GetBlock(at);
      brick.OnBlockPlaced(World.World, at);
      Assert.Equal(
        "iiex:bandedbrick-face-tier2-n",
        World.GetBlock(at).Code.ToString()
      );

      World.Accessor.SetBlock(0, at.AddCopy(BlockFacing.EAST));
      ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
        World.World,
        at,
        at.AddCopy(BlockFacing.EAST)
      );

      Assert.Equal(
        "iiex:bandedbrick-corner-tier2-n",
        World.GetBlock(at).Code.ToString()
      );
    }

    [Fact]
    // Fails when a settled wall of bricks still exchanges blocks on the next sweep, so neighbours re-pick one another without end.
    public void A_wall_of_bricks_settles_in_one_sweep() {
      BlockPos origin = Origin();
      BlockPos[] cells =
      [
        .. from x in Enumerable.Range(0, 5)
        from y in Enumerable.Range(0, 4)
        select Set(
          "iiex:bandedbrick-face-tier2-n",
          new BlockPos(origin.X + x, origin.Y + y, origin.Z)
        ),
      ];

      int Sweep() {
        int changed = 0;
        foreach (BlockPos at in cells) {
          int before = World.GetBlock(at).BlockId;
          ((BlockBandedBrick)World.GetBlock(at)).OnNeighbourBlockChange(
            World.World,
            at,
            at
          );
          if (World.GetBlock(at).BlockId != before)
            changed++;
        }
        return changed;
      }

      Assert.True(Sweep() > 0);
      Assert.Equal(0, Sweep());
      Assert.Equal(
        "iiex:bandedbrick-plain-tier2",
        World
          .GetBlock(new BlockPos(origin.X + 2, origin.Y + 1, origin.Z))
          .Code.ToString()
      );
    }

    [Fact]
    // Fails when a door corner is re-picked into a face, so the cell loses what was placed.
    public void The_door_corners_stay_as_placed() {
      foreach (
        string code in new[]
        {
          "iiex:bandedbrick-cornerleft-tier2-n",
          "iiex:bandedbrick-cornerright-tier2-e",
        }
      ) {
        BlockPos at = Set(code, Origin());
        ((BlockBandedBrick)World.GetBlock(at)).OnBlockPlaced(World.World, at);
        Assert.Equal(code, World.GetBlock(at).Code.ToString());
      }
    }

    [Theory]
    [InlineData("iiex:bandedbrick-corner-black-e")]
    [InlineData("iiex:bandedbrick-end-clinkerrough-w")]
    [InlineData("iiex:bandedbrick-plain-tier3")]
    [InlineData("iiex:bandedbrick-face-fire-s")]
    // Fails when a picked banded brick drops or picks as any banded brick instead of the plain brick it is made of.
    public void Banded_brick_drops_and_picks_as_its_plain_brick(string code) {
      Block block = Get(code);
      string brick = code.Split('-')[code.Contains("plain") ? 2 : 2];

      ItemStack[] drops = block.GetDrops(
        World.World,
        new BlockPos(0, 0, 0),
        World.Player().Player
      );

      Assert.Equal(
        BandedBrick.PlacedCode(brick),
        Assert.Single(drops).Block.Code.ToString()
      );
      Assert.Equal(
        BandedBrick.PlacedCode(brick),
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

    /// <summary>Lays <paramref name="brick"/> at each <c>X</c> of <paramref name="rows"/> from a fresh origin, rows running south, and stone under each south side that holds no brick when <paramref name="stoneSouth"/>.</summary>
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
          bool bricked =
            z + 1 < rows.Length
            && x < rows[z + 1].Length
            && rows[z + 1][x] == 'X';
          if (stoneSouth && !bricked)
            Set(Stone, origin.AddCopy(x, 0, z + 1));
        }
      return origin;
    }

    private static string At(BlockPos origin, int x, int z) =>
      World.GetBlock(origin.AddCopy(x, 0, z)).Code.ToString();

    private static readonly (int X, int Z, string Code)[] RingCodes =
    [
      (0, 0, "iiex:bandedbrick-corner-tier2-w"),
      (1, 0, "iiex:bandedbrick-face-tier2-n"),
      (2, 0, "iiex:bandedbrick-corner-tier2-n"),
      (0, 1, "iiex:bandedbrick-face-tier2-w"),
      (2, 1, "iiex:bandedbrick-face-tier2-e"),
      (0, 2, "iiex:bandedbrick-corner-tier2-s"),
      (1, 2, "iiex:bandedbrick-face-tier2-s"),
      (2, 2, "iiex:bandedbrick-corner-tier2-e"),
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

    private static BlockPos BandedRing(BlockPos origin, int[] order) {
      foreach (int i in order)
        Set(Lining, origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z));
      Band(origin, 1);
      return origin;
    }

    [Fact]
    // Fails when a 3 x 3 ring banded from any of its cells, laid in any order, at any offset comes out in other kinds or turns than the rounded ring.
    public void A_ring_bands_the_same_from_every_cell_order_and_offset() {
      List<string> drift = [];
      foreach (int[] order in LayingOrders)
        foreach (int shift in new[] { 0, 7, 20 })
          for (int from = 0; from < RingCodes.Length; from++) {
            BlockPos origin = Origin().AddCopy(0, 0, shift);
            foreach (int i in order)
              Set(Lining, origin.AddCopy(RingCodes[i].X, 0, RingCodes[i].Z));
            Band(origin.AddCopy(RingCodes[from].X, 0, RingCodes[from].Z), 1);
            drift.AddRange(
              Drift(
                origin,
                $"order {order[0]}-{order[1]} shift {shift} from {from}"
              )
            );
          }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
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
      return $"iiex:bandedbrick-{kind}-tier2-{side}";
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    // Fails when a brick laid against a big banded ring joins its course, so the course reads as no rectangle and the inward faces of the other bricks turn open.
    public void A_brick_laid_against_a_big_banded_ring_leaves_the_rest_of_it(
      int size
    ) {
      BlockPos origin = Course(Lining, false, BigRing(size));
      Band(origin, 1);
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
            && !(i is 0 && j == size / 2)
          )
            drift.Add(
              $"({j},{i}) is {At(origin, j, i)}, want {BigRingCode(size, j, i)}"
            );
      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    private static IEnumerable<(
      string Label,
      int X,
      int Y,
      int Z
    )> Neighbourhood() {
      foreach (
        (int x, int z) in new[] { (1, 1), (-1, -1), (3, -1), (-1, 3), (3, 3) }
      )
        yield return ("hole or diagonal", x, 0, z);
      for (int x = 0; x <= 2; x++)
        for (int z = 0; z <= 2; z++) {
          yield return ("above", x, 1, z);
          yield return ("below", x, -1, z);
        }
    }

    [Theory]
    [InlineData(Lining)]
    [InlineData(Stone)]
    // Fails when a block laid above or below a banded ring, in its hole or at a diagonal of a corner re-picks any of its bricks.
    public void A_block_laid_off_the_faces_of_a_banded_ring_leaves_its_kinds(
      string block
    ) {
      List<string> drift = [];
      foreach ((string label, int x, int y, int z) in Neighbourhood()) {
        BlockPos origin = BandedRing(Origin(), LayingOrders[0]);
        BlockPos at = origin.AddCopy(x, y, z);
        Set(block, at);
        World.NotifyNeighbours(at);
        drift.AddRange(Drift(origin, $"{label} ({x},{y},{z})"));
      }

      Assert.True(drift.Count == 0, string.Join("\n", drift));
    }

    private static void HoldHammer(TestPlayer player) {
      Item hammer = World.World.GetItem(new AssetLocation("game:hammer-iron"));
      hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(hammer));
    }

    private static (int Left, string Block) Band(
      BlockPos at,
      int bands,
      TestPlayer? user = null,
      bool hammer = true,
      string code = "iiex:band"
    ) {
      var player = user ?? World.Player();
      if (hammer)
        HoldHammer(player);
      ItemStack stack = new(
        World.World.GetItem(new AssetLocation(code)),
        bands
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
    // Fails when the band keeps its cached preview after a click that banded the course, so the next tick still tints the cells just banded.
    public void A_tick_after_a_click_tints_against_the_banded_course() {
      BlockPos origin = Course(Lining, true, "XXXX");
      BlockPos aim = origin.AddCopy(2, 0, 0);
      var item = new ItemBand {
        Code = new AssetLocation("iiex:band-clicktest"),
      };
      item.OnLoaded(World.ClientApi);
      int slotId = ExHighlightSlots.Reserve("iiex:band-preview-band-clicktest");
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

    private sealed class HearsTheClick(CollectibleObject item)
      : CollectibleBehavior(item) {
      public bool Heard { get; private set; }

      public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handHandling,
        ref EnumHandling handling
      ) {
        Heard = true;
        handling = EnumHandling.PreventSubsequent;
      }
    }

    [Fact]
    // Fails when the small band straps a wall that is no ring, is taken for it, or says nothing (mutant: Plot reads a
    // small band as a wide one).
    public void The_small_band_is_refused_off_a_ring() {
      BlockPos origin = Course(Lining, true, "XXXX");
      BlockPos aim = origin.AddCopy(2, 0, 0);
      string before = World.Accessor.GetBlock(aim).Code.ToString();
      var item = new ItemBand {
        Code = new AssetLocation($"iiex:{BandItemDefinitions.SmallCode}"),
      };
      item.OnLoaded(World.ClientApi);
      var heard = new HearsTheClick(item);
      item.CollectibleBehaviors = [heard];
      var player = World.Player();
      HoldHammer(player);
      player.ActiveSlot.Itemstack = new ItemStack(item, 2);
      Assert.Equal([aim], ItemBand.Preview(World.World, aim, true).Refuse);
      var handling = EnumHandHandling.NotHandled;
      item.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Aimed(aim),
        null,
        true,
        ref handling
      );

      Assert.False(heard.Heard);
      Assert.Equal(EnumHandHandling.PreventDefault, handling);
      Assert.Equal(2, player.ActiveSlot.StackSize);
      Assert.Equal(before, World.Accessor.GetBlock(aim).Code.ToString());
    }

    [Fact]
    // Fails when a held button bands again or says its refusal again (mutant: no HeldPress.Repeats in ItemBand).
    public void A_held_button_bands_nothing_and_says_no_second_line() {
      BlockPos aim = Course(Lining, true, "XXXX").AddCopy(2, 0, 0);
      string before = World.GetBlock(aim).Code.ToString();
      Item item = World.World.GetItem(new AssetLocation("iiex:band"));
      EnumHandHandling Press(TestPlayer player, bool firstEvent) {
        var handling = EnumHandHandling.NotHandled;
        item.OnHeldInteractStart(
          player.ActiveSlot,
          player.Entity,
          Aimed(aim),
          null,
          firstEvent,
          ref handling
        );
        return handling;
      }
      var player = World.Player();
      HoldHammer(player);
      player.ActiveSlot.Itemstack = new ItemStack(item, 2);

      Assert.Equal(EnumHandHandling.PreventDefault, Press(player, false));
      Assert.Equal(2, player.ActiveSlot.StackSize);
      Assert.Equal(before, World.GetBlock(aim).Code.ToString());

      // No hammer: the press is refused aloud.
      var bare = World.Player();
      bare.ActiveSlot.Itemstack = new ItemStack(item, 2);
      using var ear = new HeldPressEar(World, bare);
      Press(bare, true);
      Assert.Equal(1, ear.Lines);

      Assert.Equal(EnumHandHandling.PreventDefault, Press(bare, false));
      Assert.Equal(1, ear.Lines);
    }

    [Fact]
    // Fails when a course with no unbanded brick left lists its bricks as refused.
    public void A_fully_banded_course_previews_no_cells() {
      BlockPos origin = Course(Lining, true, "XXXX");
      Band(origin.AddCopy(2, 0, 0), 1);

      var (change, refuse) = ItemBand.Preview(
        World.World,
        origin.AddCopy(2, 0, 0)
      );

      Assert.Empty(change);
      Assert.Empty(refuse);
    }

    [Fact]
    // Fails when a course banded outside with its refractory lining inside lists the lining as refused (mutant: the banded-brick early return removed from Preview).
    public void A_banded_course_with_an_inner_lining_previews_no_cells() {
      BlockPos origin = Course(Lining, false, "XXXX", "XXXX", "XXXX");
      Band(origin, 1);

      var (change, refuse) = ItemBand.Preview(World.World, origin);

      Assert.Empty(change);
      Assert.Empty(refuse);
    }

    [Fact]
    // Fails when a band on a row of four is spent a brick at a time, or a brick of the row takes another kind or turn than its neighbours give it.
    public void A_band_straps_a_whole_row_for_one_band() {
      BlockPos origin = Course(Lining, true, "XXXX");

      (int left, _) = Band(origin.AddCopy(2, 0, 0), 5);

      Assert.Equal(4, left);
      Assert.Equal(
        [
          "iiex:bandedbrick-corner-tier2-w",
          "iiex:bandedbrick-face-tier2-n",
          "iiex:bandedbrick-face-tier2-n",
          "iiex:bandedbrick-corner-tier2-n",
        ],
        Enumerable.Range(0, 4).Select(x => At(origin, x, 0))
      );
    }

    [Fact]
    // Fails when a 7 x 7 course with a door corner laid in its north row is banded a brick at a time, leaves the door corner other than as laid, or is not banded past it.
    public void A_course_with_a_door_corner_bands_whole_for_one_band() {
      string[] rows = [.. Enumerable.Repeat("XXXXXXX", 7)];
      BlockPos origin = Course(Lining, false, rows);
      Set("iiex:bandedbrick-cornerleft-tier2-n", origin.AddCopy(3, 0, 0));

      (int left, _) = Band(origin.AddCopy(0, 0, 0), 5);

      Assert.Equal(4, left);
      Assert.Equal("iiex:bandedbrick-cornerleft-tier2-n", At(origin, 3, 0));
      Assert.Equal("iiex:bandedbrick-corner-tier2-w", At(origin, 0, 0));
      Assert.Equal("iiex:bandedbrick-face-tier2-n", At(origin, 2, 0));
      Assert.Equal("iiex:bandedbrick-face-tier2-n", At(origin, 4, 0));
      Assert.Equal("iiex:bandedbrick-corner-tier2-e", At(origin, 6, 6));
      Assert.Equal(Lining, At(origin, 3, 3));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    // Fails when a big ring's outline brick reads its hole as outside, so its inward face is banded and it falls back to plain.
    public void A_big_ring_bands_only_its_outward_faces(int size) {
      string[] rows =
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
      BlockPos origin = Course(Lining, false, rows);

      Band(origin, 5);

      for (int i = 0; i < size; i++)
        for (int j = 0; j < size; j++) {
          if (i is not 0 && j is not 0 && i != size - 1 && j != size - 1)
            continue;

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
          Assert.Equal($"iiex:bandedbrick-{kind}-tier2-{side}", At(origin, j, i));
        }
    }

    [Fact]
    // Fails when a band on a lone brick standing against a wall, which would pick a face, is not refused: the size check alone refuses it.
    public void A_lone_brick_refuses_a_band() {
      BlockPos at = Set(Lining, Origin());
      foreach (
        BlockFacing face in new[]
        {
          BlockFacing.SOUTH,
          BlockFacing.EAST,
          BlockFacing.WEST,
        }
      )
        Set(Stone, at.AddCopy(face));

      (int left, string now) = Band(at, 3);

      Assert.Equal(Lining, now);
      Assert.Equal(3, left);
    }

    [Theory]
    [InlineData("game:claybricks-good-fire", "iiex:bandedbrick-corner-fire-w")]
    [InlineData(
      "game:brickcourse-four-running-red",
      "iiex:bandedbrick-corner-red-w"
    )]
    [InlineData(
      "game:brickcourse-four-running-clinker",
      "iiex:bandedbrick-corner-clinker-w"
    )]
    [InlineData(
      "game:claybricks-clinkerrough",
      "iiex:bandedbrick-corner-clinkerrough-w"
    )]
    // Fails when the brick a band turns is read from the wrong vanilla block, so another colour or tier comes out.
    public void A_band_keeps_the_brick_it_straps(string placed, string expected) {
      BlockPos origin = Course(placed, true, "XX");

      Assert.Equal(expected, Band(origin, 1).Block);
    }

    [Fact]
    // Fails when an empty stack straps the course anyway.
    public void An_empty_stack_leaves_the_course_unbanded() {
      BlockPos origin = Course(Lining, true, "XX");

      (int left, string now) = Band(origin, 0);

      Assert.Equal(Lining, now);
      Assert.Equal(0, left);
    }

    [Fact]
    // Fails when a course with no face outside is strapped, which would hand out free banded bricks.
    public void A_buried_course_is_not_banded() {
      BlockPos origin = Course(Lining, false, "XX");
      foreach (int i in new[] { -1, 0, 1, 2 })
        foreach ((int x, int z) in new[] { (i, -1), (i, 1), (-1, 0), (2, 0) })
          if (World.GetBlock(origin.AddCopy(x, 0, z)).BlockId == 0)
            Set(Stone, origin.AddCopy(x, 0, z));

      (int left, string now) = Band(origin, 3);

      Assert.Equal(Lining, now);
      Assert.Equal(3, left);
    }

    [Fact]
    // Fails when a band strikes a block that is no brick of the group: a damaged refractory brick is one.
    public void A_band_leaves_other_blocks_alone() {
      BlockPos origin = Course(
        "game:refractorybricks-damaged-tier1",
        true,
        "XX"
      );

      (int left, string now) = Band(origin, 3);

      Assert.Equal("game:refractorybricks-damaged-tier1", now);
      Assert.Equal(3, left);
    }

    [Fact]
    // Fails when a band lays a course with no hammer in the off hand or a tool that is no hammer there, or a hammer
    // there stops banding (mutant: the hammer test in ItemBand.TryBand is removed, or OffHandHammer.Held reads the main hand).
    public void A_course_is_banded_only_with_a_hammer_in_the_off_hand() {
      BlockPos origin = Course(Lining, true, "XX");

      (int left, string block) = Band(origin, 5, hammer: false);
      Assert.Equal(5, left);
      Assert.Equal(Lining, block);

      TestPlayer player = World.Player();
      Item wrench = World.World.GetItem(new AssetLocation("game:wrench-iron"));
      wrench.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(wrench));
      (left, block) = Band(origin, 5, player, hammer: false);
      Assert.Equal(5, left);
      Assert.Equal(Lining, block);

      (left, block) = Band(origin, 5);
      Assert.Equal(4, left);
      Assert.NotEqual(Lining, block);
    }

    [Fact]
    // Fails when a creative player bands without Ctrl and with no hammer, or is refused with Ctrl held, or a survival
    // player holding Ctrl bands with no hammer (mutant: OffHandHammer.Held drops the creative test, or the Ctrl test).
    public void A_creative_band_takes_the_hammer_as_a_hoop_does() {
      BlockPos lone = Set(Lining, Origin());
      (int left, string block) = Band(lone, 3, hammer: false);
      Assert.Equal(3, left);
      Assert.Equal(Lining, block);

      BlockPos origin = Course(Lining, true, "XX");
      TestPlayer survivor = World.Player();
      survivor.CtrlHeld = true;
      (left, block) = Band(origin, 3, survivor, hammer: false);
      Assert.Equal(3, left);
      Assert.Equal(Lining, block);

      TestPlayer creative = World.Player();
      creative.GameMode = EnumGameMode.Creative;
      (left, block) = Band(origin, 3, creative, hammer: false);
      Assert.Equal(3, left);
      Assert.Equal(Lining, block);

      creative.CtrlHeld = true;
      (left, block) = Band(origin, 3, creative, hammer: false);
      Assert.Equal(3, left);
      Assert.NotEqual(Lining, block);
    }

    [Fact]
    // Fails when a band strikes a course in a claim its holder cannot build in.
    public void A_band_leaves_a_course_in_anothers_claim() {
      BlockPos origin = Course(Lining, true, "XX");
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
        (left, now) = Band(origin, 3, player);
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
      Assert.Equal(3, left);
    }

    [Fact]
    // Fails when a band asks the claim of the clicked brick alone (mutant: Changed returns the clicked cell only), or asks it
    // without the game's word to the player (mutant: TestAccess for TryAccess in MayChange).
    public void A_band_leaves_a_course_that_reaches_into_a_claim() {
      BlockPos origin = Course(Lining, true, "XX");
      var player = World.Player();
      BlockPos far = origin.AddCopy(1, 0, 0);
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(far)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      int left;
      string now;
      try {
        (left, now) = Band(origin, 3, player);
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
      Assert.Equal(Lining, At(origin, 1, 0));
      Assert.Equal(3, left);

      (left, now) = Band(origin, 3, player);

      Assert.NotEqual(Lining, now);
      Assert.NotEqual(Lining, At(origin, 1, 0));
    }

    [Fact]
    // Fails when a band asks the claims of the bricks it straps alone (mutant: Changed without the course).
    public void A_band_asks_for_the_inner_brick_of_its_course() {
      BlockPos origin = Course(Lining, false, "XXX", "XXX", "XXX");
      var player = World.Player();
      BlockPos inner = origin.AddCopy(1, 0, 1);
      World
        .World.Claims.TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(inner)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(false);

      int left;
      string now;
      try {
        (left, now) = Band(origin, 3, player);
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
      Assert.Equal(3, left);

      (_, now) = Band(origin, 3, player);

      Assert.NotEqual(Lining, now);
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
    [InlineData("iiex:band")]
    [InlineData("iiex:band-thin")]
    // Fails when breaking one brick leaves the rest banded, so the parts of a split ring give a band each, or drops no band.
    public void Breaking_a_ring_apart_gives_back_the_one_band(string band) {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Assert.Equal(0, Band(origin, 1, code: band).Left);
      TestPlayer player = Survivor();
      int from = World.Drops.Count;

      foreach ((int x, int z) in new[] { (1, 0), (0, 1), (2, 1), (1, 2) })
        World.Accessor.BreakBlock(origin.AddCopy(x, 0, z), player.Player);
      foreach ((int x, int z) in new[] { (0, 0), (2, 0), (0, 2), (2, 2) })
        Crowbar(origin.AddCopy(x, 0, z), player);

      Assert.Equal(Lining, At(origin, 0, 0));
      Assert.Equal(1, Dropped(from, band) + Held(player, band));
    }

    [Fact]
    // Fails when a crowbar leaves a banded ring banded, or the band the ring cost is not returned.
    public void A_crowbar_turns_a_banded_ring_plain_and_returns_the_band() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
      var player = Survivor();

      Assert.True(Crowbar(origin.AddCopy(1, 0, 0), player));

      foreach ((int x, int z, _) in RingCodes)
        Assert.Equal(Lining, At(origin, x, z));
      Assert.Equal(1, Held(player, "iiex:band"));
    }

    [Fact]
    // Fails when a crowbar on a banded brick also turns the hooped bricks of its course plain.
    public void A_crowbar_on_a_banded_brick_leaves_the_hooped_bricks_of_the_course() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
      BlockPos hooped = Set(
        "iiex:hoopedbrick-plain-tier2-n",
        origin.AddCopy(3, 0, 1)
      );
      var player = Survivor();

      Crowbar(origin, player);

      Assert.Equal(Lining, At(origin, 0, 0));
      Assert.Equal(
        "iiex:hoopedbrick-plain-tier2-n",
        World.GetBlock(hooped).Code.ToString()
      );
    }

    [Fact]
    // Fails when the click alone turns the course plain: a start with no hold and no release leaves it banded.
    public void A_crowbar_click_alone_leaves_the_ring_banded() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
      var player = Survivor();

      Assert.True(Crowbar(origin, player, seconds: 0f));

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
      Assert.Equal(0, Held(player, "iiex:band"));
    }

    [Fact]
    // Fails when a release before half a second acts, or plays the break sound.
    public void A_crowbar_released_early_leaves_the_ring_banded_and_silent() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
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
      Band(origin, 1);
      var player = Survivor();
      ExSounds.StopServer();

      Crowbar(origin, player);

      Assert.Single(Plays(origin));
    }

    [Fact]
    // Fails when the brick shows no crowbar help, or the help names another action.
    public void A_banded_brick_shows_the_crowbar_help() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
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

      Assert.Equal("iiex:blockhelp-bandedbrick-unband", help.ActionLangCode);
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
    // Fails when any held item, not a crowbar, turns the banded course plain.
    public void Another_tool_leaves_a_banded_ring_banded() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
      var player = Survivor();
      ItemStack band = new(
        World.World.GetItem(new AssetLocation("iiex:band")),
        2
      );

      Crowbar(origin, player, band);

      foreach ((int x, int z, string code) in RingCodes)
        Assert.Equal(code, At(origin, x, z));
    }

    [Fact]
    // Fails when a crowbar on a banded brick with no picked cells is claimed, or its hold goes on: a full hold, sound-free, with no help and no effect.
    public void A_crowbar_on_a_banded_brick_with_nothing_to_turn_back_is_not_claimed() {
      BlockPos at = Set("iiex:bandedbrick-cornerleft-tier2-n", Origin());
      var player = Survivor();
      ExSounds.StopServer();

      Assert.False(Crowbar(at, player));

      Assert.False(
        BrickUnhoop.Step(0.1f, World.World, player.Player, Aimed(at))
      );
      Assert.Empty(Plays(at));
    }

    [Fact]
    // Fails when the hold on a banded ring that can be turned back ends at once.
    public void A_crowbar_hold_on_a_banded_ring_goes_on() {
      BlockPos origin = Course(Lining, false, "XXX", "X.X", "XXX");
      Band(origin, 1);
      var player = Survivor();

      Assert.True(
        BrickUnhoop.Step(0.1f, World.World, player.Player, Aimed(origin))
      );
    }
  }
}
