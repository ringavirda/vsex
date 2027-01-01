using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.CastIron;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The grating and the stanchion, the railings and the stairs' rail: their castings, blocks, recipes and the rules that place and break them.</summary>
public class StructuralGratingAndRailingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static IReadOnlyList<JObject> Grids(string code) =>
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == code)
            .ToJson()
      ).Cast<JObject>(),
    ];

  private static JObject Block(string code) =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Single(d => d.Code == code)
        .ToJson();

  private static MoldSpec FloorFlaskMold(string type) {
    Assert.True(
      CastingJobSeeds.TryFor(
        type,
        "floorflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  private static JArray Boxes(string block, string wildcard) =>
    (JArray)Block(block)["collisionSelectionBoxesByType"]![wildcard]!;

  #region Castings

  [Fact]
  // Fails when the grating row's outputType is item: the pour then names an item no definition declares.
  public void A_grating_pour_yields_one_grating_block() {
    MoldSpec spec = FloorFlaskMold("castgrating");

    Assert.Equal(EnumItemClass.Block, spec.Output.Type);
    Assert.Equal("iiex:castiron-grating", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(StructuralCastItemDefinitions.GratingUnits, spec.Capacity);
  }

  [Fact]
  // Fails when the stanchion row's capacity is a piece short of three stanchions of 120.
  public void The_stanchion_row_capacity_is_three_pieces_of_120() {
    MoldSpec spec = FloorFlaskMold("caststanchions");

    Assert.Equal(3, spec.Pieces);
    Assert.Equal(3 * 120, spec.Capacity);
    Assert.Equal(3, spec.Cavity.Length);
    Assert.Equal("iiex:caststanchion", spec.Output.Code.ToString());
    Assert.Equal("iiex:floorflask", spec.Station);
  }

  #endregion

  #region Blocks

  [Fact]
  // Fails when a face other than the top is solid, or the grating turns opaque.
  public void The_grating_is_solid_on_top_only_and_not_opaque() {
    JObject block = Block("castiron-grating");

    Assert.True((bool)block["sidesolid"]!["up"]!);
    Assert.False((bool)block["sidesolid"]!["all"]!);
    Assert.Null(block["sidesolid"]!["down"]);
    Assert.False((bool)block["sideopaque"]!["all"]!);
    Assert.Equal(780, (int)block["attributes"]!["materialUnits"]!);
  }

  [Fact]
  // Fails when a railing declares a solid face.
  public void A_railing_declares_no_solid_face() {
    JObject block = Block("castiron-railing");

    Assert.False((bool)block["sidesolid"]!["all"]!);
    Assert.False((bool)block["sideopaque"]!["all"]!);
    Assert.Null(block["variantgroups"]);
    Assert.Null(block["creativeinventory"]);
  }

  [Fact]
  // Fails when the standing raking railing declares a solid or opaque face, a creative tab or a handbook page, or loses a variant of its hands or facings.
  public void A_standing_raking_railing_is_non_solid_and_hidden() {
    JObject block = Block("castiron-rakingrailing");

    Assert.False((bool)block["sidesolid"]!["all"]!);
    Assert.False((bool)block["sideopaque"]!["all"]!);
    Assert.Equal(0, (int)block["lightAbsorption"]!);
    Assert.Null(block["creativeinventory"]);
    Assert.True((bool)block["attributes"]!["handbook"]!["exclude"]!);
    Assert.Equal(
      ["left", "right", "both"],
      ((JArray)block["variantgroups"]!).Single(g =>
        (string)g["code"]! == "hand"
      )["states"]!.Select(s => (string)s!)
    );
    Assert.Contains(
      ((JArray)block["variantgroups"]!),
      g =>
        (string?)g["loadFromProperties"]
        == "game:abstract/horizontalorientation"
    );
  }

  [Fact]
  // Fails when the grating's collision or selection is the full cell: it is drawn 2 vx thick at y 14..16.
  public void The_gratings_collision_and_selection_are_its_two_drawn_voxels() {
    JObject block = Block("castiron-grating");

    foreach (string key in new[] { "collisionbox", "selectionbox" }) {
      Assert.Equal(0.875, (double)block[key]!["y1"]!, 4);
      Assert.Equal(1.0, (double)block[key]!["y2"]!, 4);
    }
  }

  [Fact]
  // Fails when the railing leaves the server's replaceable test to refuse a second railing in an occupied cell.
  public void The_railing_skips_the_servers_replaceable_test() {
    JObject block = Block("castiron-railing");

    Assert.True((bool)block["attributes"]!["ignoreServerReplaceableTest"]!);
  }

  #endregion

  #region Joins and splits

  [Fact]
  // Fails when the straight railing takes other than one rod, or a corner railing is made again.
  public void The_straight_railing_takes_one_rod_and_no_corner_railing_is_made() {
    IReadOnlyList<JObject> grids = Grids("castironrailing");

    JObject straight = grids.Single(g =>
      (string)g["output"]!["code"]! == "iiex:castiron-railing-straight"
    );
    Assert.Equal(1, (int)straight["ingredients"]!["R"]!["quantity"]!);
    Assert.DoesNotContain(
      grids,
      g => ((string?)g["output"]!["code"])!.Contains("corner")
    );
    foreach (JObject grid in grids) {
      Assert.Equal(
        "iiex:caststanchion",
        (string)grid["ingredients"]!["S"]!["code"]!
      );
      Assert.Equal(1, (int)grid["ingredients"]!["S"]!["quantity"]!);
      Assert.Equal(
        "game:hammer-*",
        (string)grid["ingredients"]!["H"]!["code"]!
      );
    }
  }

  [Fact]
  // Fails when the raking railing takes one rod, or the straight railing makes it: it is an item, joined in a 2 x 2 grid.
  public void The_raking_railing_is_an_item_of_a_stanchion_and_two_rods() {
    JObject raking = Grids("castironrailing")
      .Single(g => (string)g["output"]!["code"]! == "iiex:castrailing-raking");

    Assert.Equal("item", (string)raking["output"]!["type"]!);
    Assert.Equal(2, (int)raking["ingredients"]!["R"]!["quantity"]!);
    Assert.Equal(
      "iiex:caststanchion",
      (string)raking["ingredients"]!["S"]!["code"]!
    );
  }

  [Fact]
  // Fails when a railing's split loses its returnedStack or gives other than the stanchion.
  public void A_railing_split_gives_the_stanchion_and_returns_the_rods() {
    foreach (
      (string code, int rods) in new[]
      {
        ("iiex:castiron-railing-straight", 1),
        ("iiex:castrailing-raking", 2),
      }
    ) {
      JObject split = Grids("castironrailingsplit")
        .Single(g => (string)g["ingredients"]!["B"]!["code"]! == code);

      Assert.Equal("iiex:caststanchion", (string)split["output"]!["code"]!);
      Assert.Equal(1, (int)split["output"]!["quantity"]!);
      JToken returned = split["ingredients"]!["B"]!["returnedStack"]!;
      Assert.Equal("game:rod-iron", (string)returned["code"]!);
      Assert.Equal(rods, (int)returned["quantity"]!);
    }
  }

  #endregion

  #region The stairs' rail side

  [Theory]
  [InlineData("north", 0.1, 0.5, "left")]
  [InlineData("north", 0.9, 0.5, "right")]
  [InlineData("east", 0.5, 0.1, "left")]
  [InlineData("east", 0.5, 0.9, "right")]
  [InlineData("south", 0.9, 0.5, "left")]
  [InlineData("south", 0.1, 0.5, "right")]
  [InlineData("west", 0.5, 0.9, "left")]
  [InlineData("west", 0.5, 0.1, "right")]
  // Fails when a facing reads the wrong axis or the wrong half: left is the hand on that side looking up the flight.
  public void A_hit_is_on_the_side_seen_looking_up_the_flight(
    string facing,
    double x,
    double z,
    string side
  ) =>
    Assert.Equal(
      side,
      BlockCastIronStairs.RailSideAt(facing, new Vec3d(x, 0.5, z))
    );

  [Theory]
  [InlineData("none", "left", "left")]
  [InlineData("none", "right", "right")]
  [InlineData("left", "right", "both")]
  [InlineData("right", "left", "both")]
  [InlineData("left", "left", null)]
  [InlineData("both", "right", null)]
  // Fails when a second railing on the other side leaves one rail, or a side already railed takes another.
  public void A_railing_takes_the_side_aimed_at_and_joins_the_other(
    string rail,
    string side,
    string? next
  ) => Assert.Equal(next, BlockCastIronStairs.RailAfter(rail, side));

  #endregion

  #region Placement and breaking

  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = Load();

      private static TestWorld Load() {
        TestWorld world = ItemViewsCollection.LoadIiex();
        foreach (
          Block block in world.World.Blocks.Where(b =>
            b?.Code?.Path.StartsWith("castiron-stairs") == true
            || b?.Code?.Path.StartsWith("castiron-gratestairs") == true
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

    private static int _row;

    private static BlockPos Origin() {
      int row = System.Threading.Interlocked.Increment(ref _row);
      return new BlockPos(300 + row * 8, 100, 300);
    }

    private static Block Get(string code) =>
      World.World.GetBlock(new AssetLocation(code));

    private static BlockPos Set(string code, BlockPos pos) {
      World.Accessor.SetBlock(Get(code).BlockId, pos);
      return pos;
    }

    private static bool Place(
      string code,
      BlockPos target,
      BlockFacing face,
      Vec3d hit,
      out string failure,
      BlockFacing? from = null
    ) {
      var player = World.Player();
      Vec3i side = (from ?? BlockFacing.SOUTH).Normali;
      player.Entity.LocalEyePos.Returns(new Vec3d());
      player.Entity.Pos.SetPos(
        target.X + 0.5 + 8 * side.X,
        target.Y,
        target.Z + 0.5 + 8 * side.Z
      );
      Block held = Get(code);
      failure = "";
      return held.TryPlaceBlock(
        World.World,
        player.Player,
        new ItemStack(held),
        new BlockSelection {
          Position = target.Copy(),
          Face = face,
          HitPosition = hit,
          DidOffset = true,
        },
        ref failure
      );
    }

    private static BlockSelection Aimed(BlockPos stair, double x) =>
      new() {
        Position = stair.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(x, 1, 0.5),
      };

    private static int Rail(
      BlockPos stair,
      double x,
      TestPlayer? user = null
    ) => Rail(stair, new Vec3d(x, 1, 0.5), user);

    private static int Rail(BlockPos target, Vec3d hit, TestPlayer? user = null) {
      var player = user ?? World.Player();
      ItemStack stack = new(
        World.World.GetItem(new AssetLocation(BlockCastIronStairs.RailingCode)),
        3
      );
      player.ActiveSlot.Itemstack = stack;
      var handling = EnumHandHandling.NotHandled;
      stack.Collectible.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        new BlockSelection {
          Position = target.Copy(),
          Face = BlockFacing.UP,
          HitPosition = hit,
        },
        null,
        true,
        ref handling
      );
      return player.ActiveSlot.StackSize;
    }

    private static int Mask(string rail) =>
      rail switch {
        "left" => 1,
        "right" => 2,
        "both" => 3,
        _ => 0,
      };

    private static BlockEntityCastIronStair Store(BlockPos pos) =>
      World.Accessor.GetBlockEntity<BlockEntityCastIronStair>(pos)!;

    private static int RailsAt(BlockPos pos) => Store(pos).Held.Rails;

    private static BlockPos Railed(string code, int rails) {
      BlockPos pos = Set(code, Origin());
      Store(pos).Set(new StairRails(rails, 0, 0));
      return pos;
    }

    [Fact]
    // Fails when a raking railing sets the left rail whatever side is aimed at, is not spent, or a taken side gives no refusal code.
    public void A_raking_railing_rails_the_side_aimed_at_then_the_other() {
      BlockPos stair = Set("iiex:castiron-stairs-fire-up-north-free", Origin());

      Assert.Equal(2, Rail(stair, 0.9));
      Assert.Equal(0b10, RailsAt(stair));
      Assert.False(
        ItemCastIronRakingRailing.TrySetRail(
          World.World,
          Aimed(stair, 0.9),
          out string failure
        )
      );
      Assert.Equal(BlockCastIronStairs.RailTakenCode, failure);

      Assert.Equal(2, Rail(stair, 0.1));
      Assert.Equal(0b11, RailsAt(stair));
    }

    [Fact]
    // Fails when a raking railing rails a stair in a claim its user cannot build in.
    public void A_raking_railing_leaves_a_stair_in_anothers_claim() {
      BlockPos stair = Set("iiex:castiron-stairs-fire-up-north-free", Origin());
      var player = World.Player();
      World
        .World.Claims.TestAccess(
          player.Player,
          Arg.Any<BlockPos>(),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(EnumWorldAccessResponse.LandClaimed);

      int left = Rail(stair, 0.9, player);

      Assert.Equal(3, left);
      Assert.Equal(0, RailsAt(stair));
    }

    // Presses an item on a taken place: a repeat is taken without a word, where the press says why.
    private static void AssertHeldSaysNothing(
      string code,
      BlockPos stair,
      Vec3d hit
    ) {
      Item item = World.World.GetItem(new AssetLocation(code));
      TestPlayer player = World.Player();
      player.ActiveSlot.Itemstack = new ItemStack(item, 3);
      using var ear = new HeldPressEar(World, player);
      EnumHandHandling Press(bool firstEvent) {
        var handling = EnumHandHandling.NotHandled;
        item.OnHeldInteractStart(
          player.ActiveSlot,
          player.Entity,
          new BlockSelection {
            Position = stair.Copy(),
            Face = BlockFacing.UP,
            HitPosition = hit,
          },
          null,
          firstEvent,
          ref handling
        );
        return handling;
      }
      Press(true);
      Assert.Equal(1, ear.Lines);

      Assert.Equal(EnumHandHandling.PreventDefault, Press(false));
      Assert.Equal(1, ear.Lines);
    }

    [Fact]
    // Fails when a held button rails a second side or says its refusal again (mutant: no HeldPress.Repeats in
    // ItemCastIronRakingRailing).
    public void A_held_button_rails_nothing_and_says_no_second_line() {
      BlockPos stair = Set("iiex:castiron-stairs-fire-up-north-free", Origin());
      var player = World.Player();
      ItemStack stack = new(
        World.World.GetItem(new AssetLocation(BlockCastIronStairs.RailingCode)),
        3
      );
      player.ActiveSlot.Itemstack = stack;
      var handling = EnumHandHandling.NotHandled;
      stack.Collectible.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Aimed(stair, 0.9),
        null,
        false,
        ref handling
      );
      Assert.Equal(EnumHandHandling.PreventDefault, handling);
      Assert.Equal(3, player.ActiveSlot.StackSize);
      Assert.Equal(0, RailsAt(stair));

      Rail(stair, 0.9);
      AssertHeldSaysNothing(
        BlockCastIronStairs.RailingCode,
        stair,
        new Vec3d(0.9, 1, 0.5)
      );
    }

    [Fact]
    // Fails when a held button stands a newel or says its refusal again (mutant: no HeldPress.Repeats in
    // ItemRailingPart).
    public void A_held_button_stands_no_newel_and_says_no_second_line() {
      BlockPos stair = Set(StairCode("tread", "north"), Origin());
      var player = World.Player();
      ItemStack stack = new(
        World.World.GetItem(new AssetLocation(BlockCastIronStairs.NewelCode)),
        3
      );
      player.ActiveSlot.Itemstack = stack;
      var handling = EnumHandHandling.NotHandled;
      stack.Collectible.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Selection(stair, Aim("north", 0, true)),
        null,
        false,
        ref handling
      );
      Assert.Equal(EnumHandHandling.PreventDefault, handling);
      Assert.Equal(3, player.ActiveSlot.StackSize);
      Assert.True(Store(stair).Held.IsEmpty);

      Newel(stair, Aim("north", 0, true));
      AssertHeldSaysNothing(
        BlockCastIronStairs.NewelCode,
        stair,
        Aim("north", 0, true)
      );
    }

    private static string CodeAt(BlockPos pos) =>
      World.GetBlock(pos).Code.ToString();

    private static string Refusal(BlockPos target, Vec3d hit) {
      ItemCastIronRakingRailing.TrySetRail(
        World.World,
        new BlockSelection {
          Position = target.Copy(),
          Face = BlockFacing.UP,
          HitPosition = hit,
        },
        out string failure
      );
      return failure;
    }

    [Theory]
    [InlineData("north", 0.1, 0.5, "left")]
    [InlineData("north", 0.9, 0.5, "right")]
    [InlineData("east", 0.5, 0.1, "left")]
    [InlineData("east", 0.5, 0.9, "right")]
    [InlineData("south", 0.9, 0.5, "left")]
    [InlineData("south", 0.1, 0.5, "right")]
    [InlineData("west", 0.5, 0.9, "left")]
    [InlineData("west", 0.5, 0.1, "right")]
    // Fails when a raking railing on a vanilla stair stands in the wrong cell, takes the side not aimed at, or faces other than the way the stair climbs.
    public void A_raking_railing_stands_above_a_vanilla_stair_on_the_side_aimed_at(
      string facing,
      double x,
      double z,
      string hand
    ) {
      string brick = $"game:brickstairs-fire-up-{facing}-free";
      BlockPos stair = Set(brick, Origin());

      Assert.Equal(2, Rail(stair, new Vec3d(x, 1, z)));

      Assert.Equal(
        $"iiex:castiron-rakingrailing-{hand}-{facing}",
        CodeAt(stair.UpCopy())
      );
      Assert.Equal(brick, CodeAt(stair));
    }

    [Fact]
    // Fails when our slag brick stairs, whose up-down group is not the game's verticalorientation, are refused as no upright stair.
    public void A_raking_railing_stands_above_a_slag_brick_stair() {
      BlockPos stair = Set("iiex:slag-brickstairs-up-east-free", Origin());

      Assert.Equal(2, Rail(stair, new Vec3d(0.5, 1, 0.1)));

      Assert.Equal(
        "iiex:castiron-rakingrailing-left-east",
        CodeAt(stair.UpCopy())
      );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    // Fails when a second raking railing, aimed at the stair or at the railing standing on it, leaves one rail or is refused for the occupied cell.
    public void A_second_raking_railing_on_the_other_side_makes_both(
      bool atRailing
    ) {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();
      Rail(stair, 0.9);

      Assert.Equal(2, Rail(atRailing ? above : stair, 0.1));

      Assert.Equal("iiex:castiron-rakingrailing-both-north", CodeAt(above));
    }

    [Theory]
    [InlineData(false, "right")]
    [InlineData(true, "right")]
    [InlineData(false, "both")]
    [InlineData(true, "both")]
    // Fails when a side already railed takes another railing, spends it, or gives no refusal code.
    public void A_taken_side_refuses_a_raking_railing(
      bool atRailing,
      string hand
    ) {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();
      Rail(stair, 0.9);
      if (hand == "both")
        Rail(stair, 0.1);
      BlockPos target = atRailing ? above : stair;

      Assert.Equal(3, Rail(target, 0.9));
      Assert.Equal(
        BlockCastIronStairs.RailTakenCode,
        Refusal(target, new Vec3d(0.9, 1, 0.5))
      );
      Assert.Equal($"iiex:castiron-rakingrailing-{hand}-north", CodeAt(above));
    }

    [Fact]
    // Fails when the railing replaces a block standing in the cell above the stair, or gives no refusal for it.
    public void An_occupied_cell_above_refuses_a_raking_railing() {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      Set("iiex:castiron-floor-fire", stair.UpCopy());

      Assert.Equal(3, Rail(stair, 0.9));

      Assert.Equal("iiex:castiron-floor-fire", CodeAt(stair.UpCopy()));
      Assert.Equal("notreplaceable", Refusal(stair, new Vec3d(0.9, 1, 0.5)));
    }

    [Fact]
    // Fails when an upside-down stair takes a raking railing or refuses it without the refusal code.
    public void An_upside_down_stair_refuses_a_raking_railing() {
      BlockPos stair = Set("game:brickstairs-fire-down-north-free", Origin());

      Assert.Equal(3, Rail(stair, 0.9));

      Assert.Equal("game:air", CodeAt(stair.UpCopy()));
      Assert.Equal(
        BlockCastIronRakingRailing.NotStairCode,
        Refusal(stair, new Vec3d(0.9, 1, 0.5))
      );
    }

    [Fact]
    // Fails when a block that is no stair takes a raking railing in the cell above it or is refused without the code that says stairs only.
    public void A_block_that_is_no_stair_refuses_a_raking_railing() {
      BlockPos floor = Set("iiex:castiron-floor-fire", Origin());

      Assert.Equal(3, Rail(floor, 0.9));

      Assert.Equal("game:air", CodeAt(floor.UpCopy()));
      Assert.Equal(
        BlockCastIronRakingRailing.NotStairCode,
        Refusal(floor, new Vec3d(0.9, 1, 0.5))
      );
    }

    [Fact]
    // Fails when the cell above is checked for a claim only through the stair's own cell: a claim edge between the two lets a railing into another player's claim.
    public void A_raking_railing_stays_out_of_a_claim_over_the_cell_above() {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();
      var player = World.Player();
      World
        .World.Claims.TestAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Y == above.Y),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(EnumWorldAccessResponse.LandClaimed);

      Assert.Equal(3, Rail(stair, 0.9, player));

      Assert.Equal("game:air", CodeAt(above));
    }

    [Theory]
    [InlineData("game:brickstairs-fire-up-north-free", true)]
    [InlineData("game:brickstairs-fire-up-east-free", false)]
    [InlineData("game:brickstairs-fire-down-north-free", false)]
    [InlineData("game:air", false)]
    // Fails when the railing stays after its stair is gone, turned or upside down, or breaks while the stair stands as drawn for.
    public void A_raking_railing_breaks_when_its_stair_goes_or_turns(
      string stairNow,
      bool stays
    ) {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();
      Rail(stair, 0.9);
      World.Accessor.SetBlock(
        stairNow == "game:air" ? 0 : Get(stairNow).BlockId,
        stair
      );

      World.GetBlock(above).OnNeighbourBlockChange(World.World, above, stair);

      Assert.Equal(
        stays ? "iiex:castiron-rakingrailing-right-north" : "game:air",
        CodeAt(above)
      );
    }

    [Theory]
    [InlineData("left", 1)]
    [InlineData("right", 1)]
    [InlineData("both", 2)]
    // Fails when a broken raking railing drops the block itself or one railing a hand short, or middle click gives other than one railing item.
    public void A_raking_railing_drops_an_item_a_rail(string hand, int rails) {
      BlockPos pos = Set($"iiex:castiron-rakingrailing-{hand}-west", Origin());
      Block block = World.GetBlock(pos);

      ItemStack[] drops = block.GetDrops(
        World.World,
        pos,
        World.Player().Player
      );

      Assert.All(
        drops,
        d =>
          Assert.Equal(
            BlockCastIronStairs.RailingCode,
            d.Collectible.Code.ToString()
          )
      );
      Assert.Equal(rails, drops.Sum(d => d.StackSize));
      ItemStack picked = block.OnPickBlock(World.World, pos);
      Assert.Equal(
        BlockCastIronStairs.RailingCode,
        picked.Collectible.Code.ToString()
      );
      Assert.Equal(1, picked.StackSize);
    }

    [Fact]
    // Fails when middle click hands out other than the raking railing item, so the block info names the standing railing as something else.
    public void A_standing_raking_railing_is_named_as_its_item() {
      BlockPos pos = Set("iiex:castiron-rakingrailing-both-south", Origin());
      ItemStack item = new(
        World.World.GetItem(new AssetLocation(BlockCastIronStairs.RailingCode))
      );

      string name = World.GetBlock(pos).GetPlacedBlockName(World.World, pos);

      Assert.Equal(item.GetName(), name);
    }

    [Theory]
    [InlineData(
      "none",
      new string[] { "iiex:castiron-stairs-fire-up-north-free" }
    )]
    [InlineData(
      "left",
      new[]
      {
        "iiex:castiron-stairs-fire-up-north-free",
        "iiex:castrailing-raking",
      }
    )]
    [InlineData(
      "both",
      new[]
      {
        "iiex:castiron-stairs-fire-up-north-free",
        "iiex:castrailing-raking",
        "iiex:castrailing-raking",
      }
    )]
    // Fails when a broken railed stair keeps its rail in the drop or returns no railing.
    public void A_broken_railed_stair_returns_the_bare_stair_and_its_railings(
      string rail,
      string[] returned
    ) {
      BlockPos pos = Railed(
        "iiex:castiron-stairs-fire-up-west-snow",
        Mask(rail)
      );

      ItemStack[] drops = World
        .GetBlock(pos)
        .GetDrops(World.World, pos, World.Player().Player);

      Assert.Equal(
        returned.OrderBy(c => c),
        drops
          .SelectMany(d =>
            Enumerable.Repeat(d.Collectible.Code.ToString(), d.StackSize)
          )
          .OrderBy(c => c)
      );
    }

    [Theory]
    [InlineData("north")]
    [InlineData("east")]
    [InlineData("south")]
    [InlineData("west")]
    // Fails when the grating stairs climb any way but away from the player, or a click on the upper half of a side face is refused (mutant: the facing group holds north alone).
    public void Grating_stairs_climb_away_from_the_player_who_sets_them(
      string facing
    ) {
      BlockFacing up = BlockFacing.FromCode(facing);
      foreach (
        (BlockFacing face, double y) in new[]
        {
          (BlockFacing.UP, 1.0),
          (up.Opposite, 0.9),
        }
      ) {
        BlockPos target = Origin();

        bool placed = Place(
          "iiex:castiron-gratestairs-north",
          target,
          face,
          new Vec3d(0.5, y, 0.5),
          out string failure,
          up.Opposite
        );

        Assert.True(placed, failure);
        Assert.Equal(
          $"iiex:castiron-gratestairs-{facing}",
          World.GetBlock(target).Code.ToString()
        );
      }
    }

    [Fact]
    // Fails when the raking railing does not know the grating stairs, or rails the side not aimed at.
    public void A_raking_railing_rails_the_grating_stairs_on_both_sides() {
      BlockPos stair = Set("iiex:castiron-gratestairs-north", Origin());

      Assert.Equal(2, Rail(stair, 0.9));
      Assert.Equal(0b10, RailsAt(stair));
      Assert.Equal(3, Rail(stair, 0.9));
      Assert.Equal(2, Rail(stair, 0.1));
      Assert.Equal(0b11, RailsAt(stair));
    }

    [Theory]
    [InlineData("none", 0)]
    [InlineData("left", 1)]
    [InlineData("right", 1)]
    [InlineData("both", 2)]
    // Fails when broken grating stairs keep their facing or their rail in the drop, or return other than one railing a side.
    public void Broken_grating_stairs_return_the_bare_stair_and_their_railings(
      string rail,
      int railings
    ) {
      BlockPos pos = Railed("iiex:castiron-gratestairs-west", Mask(rail));

      ItemStack[] drops = World
        .GetBlock(pos)
        .GetDrops(World.World, pos, World.Player().Player);

      ItemStack stair = Assert.Single(
        drops,
        d => d.Collectible.Code.ToString() == "iiex:castiron-gratestairs-north"
      );
      Assert.Equal(1, stair.StackSize);
      Assert.Equal(1 + railings, drops.Length);
      Assert.Equal(
        railings,
        drops
          .Where(d =>
            d.Collectible.Code.ToString() == BlockCastIronStairs.RailingCode
          )
          .Sum(d => d.StackSize)
      );
    }

    [Fact]
    // Fails when the join names a block or an item the loaded game does not hold (mutant: the join takes iiex:castiron-gratingx).
    public void The_grating_stairs_join_names_only_loaded_blocks_and_items() {
      JObject join = Grids("castirongratestairs").Single();
      List<JToken> stacks =
      [
        .. ((JObject)join["ingredients"]!).Properties().Select(p => p.Value),
        join["output"]!,
      ];

      Assert.Equal(5, stacks.Count);
      Assert.All(
        stacks,
        s => {
          var code = new AssetLocation((string)s["code"]!);
          Assert.NotEmpty(
            (string)s["type"]! == "block"
              ? World.World.SearchBlocks(code).Cast<CollectibleObject>()
              : World.World.SearchItems(code)
          );
        }
      );
    }

    [Fact]
    // Fails when the grating stairs refuse the chisel.
    public void Grating_stairs_take_the_chisel() =>
      Assert.True(
        ItemChisel.IsValidChiselingMaterial(
          World.Api,
          Origin(),
          Get("iiex:castiron-gratestairs-north"),
          World.Player().Player
        )
      );

    [Theory]
    [InlineData("iiex:castiron-stairs-fire-up-north-free")]
    [InlineData("iiex:castiron-gratestairs-north")]
    // Fails when a stair that holds a railing or a newel post takes the chisel, which would swallow the parts, or when the refusal reads the rails alone.
    public void A_stair_holding_a_part_refuses_the_chisel(string code) {
      foreach (
        StairRails held in new StairRails[]
        {
          new(1, 0, 0),
          new(0, 1, 0),
          new(0, 0, 2),
        }
      ) {
        BlockPos pos = Set(code, Origin());
        Store(pos).Set(held);

        Assert.False(Chiselable(pos));
        Assert.False(
          Store(pos)
            .CanChisel(
              World.World,
              pos,
              World.Player().Player,
              out string error
            )
        );
        Assert.Equal(BlockEntityCastIronStair.ChiselRefusedCode, error);
      }
    }

    [Fact]
    // Fails when the grating stairs lose the chisel once bare, or the iron-tread stairs gain it.
    public void A_bare_grating_stair_takes_the_chisel_and_a_bare_iron_tread_stair_does_not() {
      Assert.True(Chiselable(Set("iiex:castiron-gratestairs-east", Origin())));
      Assert.False(
        Chiselable(Set("iiex:castiron-stairs-fire-up-east-free", Origin()))
      );
    }

    private static bool Chiselable(BlockPos pos) =>
      ItemChisel.IsValidChiselingMaterial(
        World.Api,
        pos,
        World.GetBlock(pos),
        World.Player().Player
      );

    #region Newel posts

    // The hit that aims at a side and a half of the climb of a stair facing a way.
    private static Vec3d Aim(string facing, int side, bool front) =>
      facing switch {
        "north" => new Vec3d(side == 0 ? 0.1 : 0.9, 1, front ? 0.9 : 0.1),
        "south" => new Vec3d(side == 0 ? 0.9 : 0.1, 1, front ? 0.1 : 0.9),
        "east" => new Vec3d(front ? 0.1 : 0.9, 1, side == 0 ? 0.1 : 0.9),
        _ => new Vec3d(front ? 0.9 : 0.1, 1, side == 0 ? 0.9 : 0.1),
      };

    private static BlockSelection Selection(BlockPos pos, Vec3d hit) =>
      new() {
        Position = pos.Copy(),
        Face = BlockFacing.UP,
        HitPosition = hit,
      };

    // Uses a newel on a block and returns the newels left in the stack of three.
    private static int Newel(BlockPos target, Vec3d hit) {
      TestPlayer player = World.Player();
      ItemStack stack = new(
        World.World.GetItem(new AssetLocation(BlockCastIronStairs.NewelCode)),
        3
      );
      player.ActiveSlot.Itemstack = stack;
      var handling = EnumHandHandling.NotHandled;
      stack.Collectible.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        Selection(target, hit),
        null,
        true,
        ref handling
      );
      return player.ActiveSlot.StackSize;
    }

    private static string? PlaceNewel(BlockPos target, Vec3d hit) =>
      StairNewelPlacement.Place(
        World.World,
        World.Player().Player,
        Selection(target, hit),
        true
      );

    public static IEnumerable<object[]> Corners() =>
      from kind in new[] { "tread", "grating" }
      from facing in new[] { "north", "east", "south", "west" }
      from side in new[] { 0, 1 }
      from front in new[] { true, false }
      select new object[] { kind, facing, side, front };

    [Theory]
    [MemberData(nameof(Corners))]
    // Fails when a newel goes to the side or the half of the climb not aimed at, is not spent, or lands in the rails.
    public void A_newel_on_a_stair_takes_the_side_and_the_half_aimed_at(
      string kind,
      string facing,
      int side,
      bool front
    ) {
      BlockPos stair = Set(StairCode(kind, facing), Origin());

      Assert.Equal(2, Newel(stair, Aim(facing, side, front)));

      Assert.Equal(
        front
          ? new StairRails(0, 1 << side, 0)
          : new StairRails(0, 0, 1 << side),
        Store(stair).Held
      );
    }

    [Fact]
    // Fails when a second newel on the corner is let in or spent, or the other corner of the side is refused.
    public void A_corner_that_holds_a_newel_refuses_another_and_the_other_corner_takes_one() {
      BlockPos stair = Set(StairCode("tread", "north"), Origin());
      Assert.Equal(2, Newel(stair, Aim("north", 0, true)));

      Assert.Equal(3, Newel(stair, Aim("north", 0, true)));
      Assert.Equal(
        RailingCell.TakenCode,
        PlaceNewel(stair, Aim("north", 0, true))
      );
      Assert.Equal(2, Newel(stair, Aim("north", 0, false)));
      Assert.Equal(new StairRails(0, 1, 1), Store(stair).Held);
    }

    [Theory]
    [InlineData("tread", 0, 0)]
    [InlineData("tread", 0, 1)]
    [InlineData("grating", 1, 1)]
    [InlineData("grating", 1, 0)]
    // Fails when a newel at the back of a stair whose flight goes on above on that side is let in, or the refusal looks at the other side's railing, or the refusal spends the newel.
    public void A_back_newel_is_refused_where_a_railed_stair_continues_above(
      string kind,
      int side,
      int railedAhead
    ) {
      BlockPos stair = Set(StairCode(kind, "north"), Origin());
      BlockPos next = Set(StairCode(kind, "north"), stair.AddCopy(0, 1, -1));
      Store(next).Set(new StairRails(1 << railedAhead, 0, 0));

      if (railedAhead == side) {
        Assert.Equal(
          StairRails.MidflightCode,
          PlaceNewel(stair, Aim("north", side, false))
        );
        Assert.Equal(3, Newel(stair, Aim("north", side, false)));
        Assert.True(Store(stair).Held.IsEmpty);
      } else {
        Assert.Null(PlaceNewel(stair, Aim("north", side, false)));
        Assert.Equal(new StairRails(0, 0, 1 << side), Store(stair).Held);
      }
    }

    [Fact]
    // Fails when the head of a flight refuses its back newel, or the front newel is refused for a stair ahead.
    public void The_head_of_a_flight_takes_a_back_newel_and_the_foot_a_front_one_below_a_railed_stair() {
      BlockPos head = Set(StairCode("tread", "north"), Origin());
      BlockPos above = Set(StairCode("tread", "north"), head.AddCopy(0, 1, -1));
      Store(above).Set(new StairRails(3, 0, 0));

      Assert.Null(PlaceNewel(above, Aim("north", 0, false)));
      Assert.Null(PlaceNewel(head, Aim("north", 1, true)));
    }

    [Fact]
    // Fails when a newel is let onto a game stair side that holds no railing, a newel there is not kept by the standing railing, or a railing on the other side lets it in.
    public void A_newel_on_a_game_stair_needs_a_railing_on_its_side() {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();

      Assert.Equal(
        StairRails.NeedsRailCode,
        PlaceNewel(stair, Aim("north", 0, true))
      );
      Assert.Equal(3, Newel(stair, Aim("north", 0, true)));
      Assert.Equal("game:air", CodeAt(above));

      Rail(stair, new Vec3d(0.9, 1, 0.5));
      Assert.Equal(
        StairRails.NeedsRailCode,
        PlaceNewel(stair, Aim("north", 0, true))
      );

      Rail(stair, new Vec3d(0.1, 1, 0.5));
      Assert.Equal(2, Newel(stair, Aim("north", 0, true)));
      Assert.Equal(2, Newel(stair, Aim("north", 1, false)));
      Assert.Equal(new StairRails(3, 1, 2), Store(above).Held);
    }

    [Fact]
    // Fails when the block entity of a standing railing is lost as the other hand joins it, taking the newels set before.
    public void The_newels_of_a_standing_railing_stay_when_its_other_hand_joins() {
      BlockPos stair = Set("game:brickstairs-fire-up-north-free", Origin());
      BlockPos above = stair.UpCopy();
      Rail(stair, new Vec3d(0.1, 1, 0.5));
      Assert.Equal(2, Newel(stair, Aim("north", 0, true)));

      Rail(stair, new Vec3d(0.9, 1, 0.5));

      Assert.Equal("iiex:castiron-rakingrailing-both-north", CodeAt(above));
      Assert.Equal(new StairRails(3, 1, 0), Store(above).Held);
    }

    [Theory]
    [InlineData("tread")]
    [InlineData("grating")]
    // Fails when a broken stair keeps a railing or a newel, gives a part twice, or returns other than the items the parts were placed from.
    public void A_broken_stair_returns_every_part_it_holds(string kind) {
      BlockPos stair = Railed(StairCode(kind, "west"), 3);
      Store(stair).Set(new StairRails(3, 1, 2));

      ItemStack[] drops = World
        .GetBlock(stair)
        .GetDrops(World.World, stair, World.Player().Player);

      Assert.Equal(2, Held(drops, BlockCastIronStairs.RailingCode));
      Assert.Equal(2, Held(drops, BlockCastIronStairs.NewelCode));
      Assert.Single(
        drops,
        d => d.Collectible.Code.Path.StartsWith("castiron-")
      );
      Assert.Equal(5, drops.Length);
    }

    private static int Held(IEnumerable<ItemStack> stacks, string code) =>
      stacks
        .Where(d => d.Collectible.Code.ToString() == code)
        .Sum(d => d.StackSize);

    [Fact]
    // Fails when a click on the stair's own box takes a part off, or a click without sneak does.
    public void The_wrench_takes_nothing_off_aimed_at_the_stair_or_without_sneak() {
      BlockPos stair = Railed(StairCode("tread", "north"), 3);
      Store(stair).Set(new StairRails(3, 1, 0));
      TestPlayer player = Wrenching();

      Click(player, stair, 0);
      Click(player, stair, 1);
      Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, 0), false);

      Assert.Equal(new StairRails(3, 1, 0), Store(stair).Held);
      Assert.Equal(0, Railings(player));
    }

    #endregion

    #region Taking a part off

    private static readonly string[] Facings =
    [
      "north",
      "east",
      "south",
      "west",
    ];

    private static string StairCode(string kind, string facing) =>
      kind == "grating"
        ? $"iiex:castiron-gratestairs-{facing}"
        : $"iiex:castiron-stairs-fire-up-{facing}-free";

    private static BlockPos RailedStair(
      string kind,
      string facing,
      string rail
    ) => Railed(StairCode(kind, facing), Mask(rail));

    // The selection box index of a part of the stair or railing at a position.
    private static int BoxOf(BlockPos pos, StairRails.PartKind kind, int side) {
      BlockEntityCastIronStair be = Store(pos);
      int own = World.GetBlock(pos) is BlockCastIronStairs ? 2 : 0;
      return own
        + be.Held.Parts().FindIndex(p => p.Kind == kind && p.Side == side);
    }

    private static ItemStack Wrench() =>
      new(World.World.GetItem(new AssetLocation("game:wrench-iron")));

    private static TestPlayer Wrenching(
      EnumGameMode mode = EnumGameMode.Survival
    ) {
      TestPlayer player = World.Player();
      player.GameMode = mode;
      player.Hold(Wrench());
      return player;
    }

    private static bool Click(
      TestPlayer player,
      BlockPos pos,
      int box,
      bool sneak = true,
      float seconds = 0f
    ) =>
      player.Click(
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
          SelectionBoxIndex = box,
        },
        sneak,
        false,
        false,
        seconds,
        null
      );

    private static int Held(TestPlayer player, string code) =>
      player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    private static int Railings(TestPlayer player) =>
      Held(player, BlockCastIronStairs.RailingCode);

    private static List<ItemStack> Spilled() {
      var spilled = new List<ItemStack>();
      World
        .World.When(w =>
          w.SpawnItemEntity(
            Arg.Any<ItemStack>(),
            Arg.Any<Vec3d>(),
            Arg.Any<Vec3d>()
          )
        )
        .Do(ci => spilled.Add(ci.Arg<ItemStack>()));
      return spilled;
    }

    [Theory]
    [InlineData("tread", "both", 0, 0b10)]
    [InlineData("tread", "both", 1, 0b01)]
    [InlineData("tread", "left", 0, 0)]
    [InlineData("tread", "right", 1, 0)]
    [InlineData("grating", "both", 0, 0b10)]
    [InlineData("grating", "both", 1, 0b01)]
    [InlineData("grating", "right", 1, 0)]
    [InlineData("grating", "left", 0, 0)]
    // Fails when the wrench takes the side not aimed at, takes both of a pair, or hands back other than one railing.
    public void The_wrench_takes_the_railing_aimed_at_off_a_stair(
      string kind,
      string rail,
      int aimed,
      int left
    ) {
      BlockPos stair = RailedStair(kind, "north", rail);
      TestPlayer player = Wrenching();

      Assert.True(
        Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, aimed))
      );

      Assert.Equal(left, RailsAt(stair));
      Assert.Equal(1, Railings(player));
    }

    [Theory]
    [InlineData("both", 0, "right")]
    [InlineData("both", 1, "left")]
    [InlineData("left", 0, "air")]
    [InlineData("right", 1, "air")]
    // Fails when the standing railing keeps the aimed side, keeps a block with no rail, or gives back other than one railing.
    public void The_wrench_takes_a_standing_railing_off_a_side_at_a_time(
      string hand,
      int aimed,
      string left
    ) {
      BlockPos pos = Set($"iiex:castiron-rakingrailing-{hand}-east", Origin());
      TestPlayer player = Wrenching();

      Assert.True(
        Click(player, pos, BoxOf(pos, StairRails.PartKind.Rail, aimed))
      );

      Assert.Equal(
        left == "air" ? "game:air" : $"iiex:castiron-rakingrailing-{left}-east",
        CodeAt(pos)
      );
      Assert.Equal(1, Railings(player));
    }

    [Theory]
    [InlineData("tread", StairRails.PartKind.FrontNewel)]
    [InlineData("tread", StairRails.PartKind.BackNewel)]
    [InlineData("grating", StairRails.PartKind.FrontNewel)]
    // Fails when the wrench takes the railing of a stair whose newel it aimed at, or hands back other than the newel item.
    public void The_wrench_takes_a_newel_off_a_stair_and_leaves_its_railing(
      string kind,
      StairRails.PartKind newel
    ) {
      BlockPos stair = RailedStair(kind, "north", "right");
      StairRails held = Store(stair).Held.With(newel, 1);
      Store(stair).Set(held);
      TestPlayer player = Wrenching();

      Assert.True(Click(player, stair, BoxOf(stair, newel, 1)));

      Assert.Equal(new StairRails(0b10, 0, 0), Store(stair).Held);
      Assert.Equal(1, Held(player, BlockCastIronStairs.NewelCode));
      Assert.Equal(0, Railings(player));
    }

    [Fact]
    // Fails when taking the railing off a standing railing leaves the newels of its hand, which then stand on nothing, or loses them.
    public void Taking_the_last_railing_off_a_standing_railing_returns_its_newels() {
      BlockPos pos = Set("iiex:castiron-rakingrailing-left-north", Origin());
      Store(pos).Set(new StairRails(0, 1, 1));
      TestPlayer player = Wrenching();

      Assert.True(Click(player, pos, BoxOf(pos, StairRails.PartKind.Rail, 0)));

      Assert.Equal("game:air", CodeAt(pos));
      Assert.Equal(1, Railings(player));
      Assert.Equal(2, Held(player, BlockCastIronStairs.NewelCode));
    }

    [Fact]
    // Fails when the wrench takes the cell whole, or takes the part away from the box aimed at, or hands back other than the item the part was placed from.
    public void The_wrench_takes_the_aimed_part_off_a_railing_cell() {
      BlockPos pos = Set("iiex:castiron-railing", Origin());
      World
        .Accessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)!
        .Set(new RailingCell(0b0101, 0));
      TestPlayer player = Wrenching();
      int south = new RailingCell(0b0101, 0)
        .Parts()
        .FindIndex(p =>
          p.Kind == RailingCell.PartKind.Straight && p.Index == 2
        );

      Assert.True(
        player.Click(
          new BlockSelection {
            Position = pos.Copy(),
            Face = BlockFacing.UP,
            HitPosition = new Vec3d(0.5, 1, 0.9),
            SelectionBoxIndex = south,
          },
          true,
          false,
          false,
          0f,
          null
        )
      );

      Assert.Equal(
        0b0001,
        World
          .Accessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)!
          .Cell.Straight
      );
      Assert.Equal(1, Held(player, "iiex:castiron-railing-straight"));
    }

    [Fact]
    // Fails when creative play is handed a railing or wears the wrench, or the creative take-off is not made.
    public void In_creative_the_take_off_gives_nothing_and_wears_nothing() {
      BlockPos stair = RailedStair("tread", "north", "left");
      TestPlayer player = Wrenching(EnumGameMode.Creative);
      ItemStack wrench = player.ActiveSlot.Itemstack;
      int before = wrench.Collectible.GetRemainingDurability(wrench);

      Assert.True(
        Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, 0))
      );

      Assert.Equal(0, RailsAt(stair));
      Assert.Equal(0, Railings(player));
      Assert.Equal(before, wrench.Collectible.GetRemainingDurability(wrench));
    }

    [Fact]
    // Fails when the wrench is not worn by a take-off.
    public void A_take_off_wears_the_wrench() {
      BlockPos stair = RailedStair("tread", "north", "left");
      TestPlayer player = Wrenching();
      ItemStack wrench = player.ActiveSlot.Itemstack;
      int before = wrench.Collectible.GetRemainingDurability(wrench);

      Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, 0));

      Assert.True(wrench.Collectible.GetRemainingDurability(wrench) < before);
    }

    [Fact]
    // Fails when a railing that has no room in a full inventory is lost, or lands away from the stair.
    public void With_a_full_inventory_the_railing_drops_at_the_spot() {
      BlockPos stair = RailedStair("grating", "north", "right");
      TestPlayer player = Wrenching();
      Item filler = World.World.GetItem(new AssetLocation("game:stick"));
      foreach (
        ItemSlot slot in player.Hotbar.Where(s => s != player.ActiveSlot)
      )
        slot.Itemstack = new ItemStack(filler, filler.MaxStackSize);
      List<ItemStack> spilled = Spilled();

      Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, 1));

      ItemStack dropped = Assert.Single(spilled);
      Assert.Equal(
        BlockCastIronStairs.RailingCode,
        dropped.Collectible.Code.ToString()
      );
      Assert.Equal(0, Railings(player));
    }

    [Fact]
    // Fails when a button held down keeps taking: both rails go from one press.
    public void A_held_button_takes_one_railing_only() {
      BlockPos stair = RailedStair("tread", "north", "both");
      TestPlayer player = Wrenching();

      Click(
        player,
        stair,
        BoxOf(stair, StairRails.PartKind.Rail, 0),
        seconds: 3f
      );

      Assert.Equal(0b10, RailsAt(stair));
      Assert.Equal(1, Railings(player));
    }

    [Theory]
    [InlineData("noshift")]
    [InlineData("nowrench")]
    [InlineData("hammer")]
    // Fails when a take-off is made without the wrench in the main hand or without shift.
    public void Without_the_wrench_and_shift_nothing_comes_off(string case_) {
      BlockPos stair = RailedStair("tread", "north", "both");
      TestPlayer player = Wrenching();
      if (case_ == "nowrench")
        player.Hold(null);
      if (case_ == "hammer")
        player.Hold(
          new ItemStack(
            World.World.GetItem(new AssetLocation("game:hammer-iron"))
          )
        );

      Click(
        player,
        stair,
        BoxOf(stair, StairRails.PartKind.Rail, 0),
        sneak: case_ != "noshift"
      );

      Assert.Equal(0b11, RailsAt(stair));
      Assert.Equal(0, Railings(player));
    }

    [Fact]
    // Fails when a plain right click with the wrench no longer turns a railed stair, or turns the rail off with it.
    public void A_plain_right_click_with_the_wrench_still_turns_the_stair_and_keeps_the_rail() {
      BlockPos stair = RailedStair("tread", "north", "both");
      TestPlayer player = Wrenching();

      Click(
        player,
        stair,
        BoxOf(stair, StairRails.PartKind.Rail, 0),
        sneak: false
      );

      Assert.NotEqual(StairCode("tread", "north"), CodeAt(stair));
      Assert.Equal(0b11, RailsAt(stair));
      Assert.Equal(0, Railings(player));
    }

    [Fact]
    // Fails when shift and the wrench on a stair with no rail is claimed by the take-off instead of reaching the wrench's own use.
    public void Shift_and_the_wrench_on_a_bare_stair_is_left_to_the_game() {
      BlockPos stair = RailedStair("tread", "north", "none");
      TestPlayer player = Wrenching();

      Click(player, stair, 0);
      string sneaked = CodeAt(stair);
      Set(StairCode("tread", "north"), stair);
      Click(player, stair, 0, sneak: false);

      Assert.Equal(CodeAt(stair), sneaked);
      Assert.Equal(0, Railings(player));
    }

    [Fact]
    // Fails when another player's claim does not stop the take-off.
    public void A_claim_stops_the_take_off() {
      BlockPos stair = RailedStair("tread", "north", "left");
      TestPlayer player = Wrenching();
      World
        .World.Claims.TestAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(stair)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(EnumWorldAccessResponse.LandClaimed);

      Click(player, stair, BoxOf(stair, StairRails.PartKind.Rail, 0));

      Assert.Equal(1, RailsAt(stair));
      Assert.Equal(0, Railings(player));
    }

    [Theory]
    [InlineData("iiex:castiron-stairs-fire-up-north-free", 1, true)]
    [InlineData("iiex:castiron-stairs-fire-up-north-free", 0, false)]
    [InlineData("iiex:castiron-gratestairs-north", 3, true)]
    [InlineData("iiex:castiron-rakingrailing-left-north", 1, true)]
    [InlineData("iiex:castiron-railing", 0, true)]
    // Fails when a railed block shows no take-off line, a bare stair shows one, or the line misses the wrench stacks.
    public void The_help_shows_the_take_off_where_a_railing_can_come_off(
      string code,
      int rails,
      bool shown
    ) {
      BlockPos pos = Set(code, Origin());
      if (code.Contains("stairs"))
        Store(pos).Set(new StairRails(rails, 0, 0));
      TestPlayer player = Wrenching();

      WorldInteraction[] help = World
        .GetBlock(pos)
        .GetPlacedBlockInteractionHelp(
          World.World,
          new BlockSelection { Position = pos, Face = BlockFacing.UP },
          player.Player
        );

      WorldInteraction? line = help.FirstOrDefault(h =>
        h.ActionLangCode == ExpandedLib.ExlibLang.BlockhelpHandassemblyTakeoff
      );
      Assert.Equal(shown, line != null);
      if (shown) {
        Assert.Equal("shift", line!.HotKeyCode);
        Assert.NotEmpty(line.Itemstacks);
      }
    }

    #endregion

    #region Drawing the held parts

    [Theory]
    [InlineData("iiex:castiron-stairs-fire-up-north-free")]
    [InlineData("iiex:castiron-stairs-fire-up-east-snow")]
    [InlineData("iiex:castiron-gratestairs-south")]
    [InlineData("iiex:castiron-rakingrailing-both-north")]
    // Fails when a stair holding every rail and newel draws no more than the bare stair, or draws a vertex outside its cell and its declared reach (the draw law places a stair with an empty store).
    public void A_stair_holding_every_part_draws_them_inside_its_reach(
      string code
    ) {
      World.ClientTesselates = true;
      BlockPos bare = Set(code, Origin());
      BlockPos full = Railed(code, 3);
      Store(full).Set(new StairRails(3, 3, 3));

      DrawnCell empty = DrawnCell.Of(World, bare);
      DrawnCell held = DrawnCell.Of(World, full);

      Assert.True(
        held.Vertices > empty.Vertices,
        $"{held.Vertices} vertices held, {empty.Vertices} bare"
      );
      Assert.Equal(0, held.VerticesOutside);
    }

    #endregion
  }

  #endregion
}
