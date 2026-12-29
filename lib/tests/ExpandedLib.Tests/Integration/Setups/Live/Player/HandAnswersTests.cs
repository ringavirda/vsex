using System;
using System.Linq;
using ExpandedLib.DevTools;
using ExpandedLib.Events;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>What a client's hand reads beside the acts: the server's answer to a click, and what a placing
/// click would leave.</summary>
public sealed class HandAnswersTests : IDisposable {
  private static readonly BlockPos At = ExOrientableRig.Pos;

  private class Clicked : Block {
    public bool Answer;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => Answer;
  }

  private sealed class Inheriting : Clicked { }

  private sealed class SelfTurning : Block, IFillerHost, IMegablockPlacement {
    public Block? Turned;

    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => Turned;
  }

  private sealed class Used : Item {
    public EnumHandHandling Answer;

    public override void OnHeldUseStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      EnumHandInteract useType,
      bool firstEvent,
      ref EnumHandHandling handling
    ) => handling = Answer;
  }

  private class Pressable : BlockEntity {
    public override void OnReceivedClientPacket(
      IPlayer fromPlayer,
      int packetid,
      byte[] data
    ) { }
  }

  private sealed class Forwarding : Pressable {
    public override void OnReceivedClientPacket(
      IPlayer fromPlayer,
      int packetid,
      byte[] data
    ) => base.OnReceivedClientPacket(fromPlayer, packetid, data);
  }

  private readonly TestWorld _world = new();

  public void Dispose() => HandAnswers.Stop();

  private static BlockSelection Selection(BlockFacing face) =>
    new() {
      Position = At.Copy(),
      Face = face,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  /// <summary>Fails when the postfix misses an inherited start, hears another player, or outlives
  /// <see cref="HandAnswers.Stop"/>.</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_blocks_answer_to_the_listened_player_is_read(bool answer) {
    var block = new Inheriting { Answer = answer };
    TestPlayer player = _world.Player("hand");
    TestPlayer other = _world.Player("other");
    HandAnswers.Listen("hand", block, null);
    Assert.Null(HandAnswers.Block);

    block.OnBlockInteractStart(
      _world.World,
      other.Player,
      Selection(BlockFacing.UP)
    );
    Assert.Null(HandAnswers.Block);

    block.OnBlockInteractStart(
      _world.World,
      player.Player,
      Selection(BlockFacing.UP)
    );
    Assert.Equal(answer, HandAnswers.Block);

    HandAnswers.Listen("hand", block, null);
    Assert.Null(HandAnswers.Block);

    HandAnswers.Stop();
    Assert.False(Harmony.HasAnyPatches("exlibdev.hand"));
    block.OnBlockInteractStart(
      _world.World,
      player.Player,
      Selection(BlockFacing.UP)
    );
    Assert.Null(HandAnswers.Block);
  }

  /// <summary>Fails when a refused use reads as taken, or another player's use is heard.</summary>
  [Theory]
  [InlineData(EnumHandHandling.NotHandled, false)]
  [InlineData(EnumHandHandling.Handled, true)]
  [InlineData(EnumHandHandling.PreventDefault, true)]
  public void The_held_items_answer_is_whether_it_took_the_use(
    EnumHandHandling handling,
    bool taken
  ) {
    var item = new Used { Answer = handling };
    TestPlayer player = _world.Player("hand");
    TestPlayer other = _world.Player("other");
    HandAnswers.Listen("hand", new Clicked(), item);

    Use(item, other);
    Assert.Null(HandAnswers.Item);
    Use(item, player);
    Assert.Equal(taken, HandAnswers.Item);
  }

  /// <summary>Fails when a packet an override hands to its base is recorded twice, or the next packet is
  /// not heard after it.</summary>
  [Fact]
  public void A_packet_through_a_patched_base_is_recorded_once() {
    var block = new Clicked();
    var derived = new Forwarding();
    TestPlayer player = _world.Player("hand");
    HandAnswers.Listen("hand", block, null, new Pressable());
    HandAnswers.Listen("hand", block, null, derived);

    derived.OnReceivedClientPacket(player.Player, 1002, [8]);
    Assert.Equal([1002], HandAnswers.Pressed.Select(p => p.Id));

    derived.OnReceivedClientPacket(player.Player, 1003, [9]);
    Assert.Equal([1002, 1003], HandAnswers.Pressed.Select(p => p.Id));
  }

  /// <summary>Fails when a packet at another block entity of the listened one's type is recorded.</summary>
  [Fact]
  public void A_packet_at_another_block_entity_is_not_recorded() {
    var listened = new Pressable();
    TestPlayer player = _world.Player("hand");
    HandAnswers.Listen("hand", new Clicked(), null, listened);

    new Pressable().OnReceivedClientPacket(player.Player, 1002, [8]);
    Assert.Empty(HandAnswers.Pressed);

    listened.OnReceivedClientPacket(player.Player, 1003, [9]);
    Assert.Equal([1003], HandAnswers.Pressed.Select(p => p.Id));
  }

  private static void Use(Item item, TestPlayer player) {
    var handling = EnumHandHandling.NotHandled;
    item.OnHeldUseStart(
      player.ActiveSlot,
      player.Entity,
      Selection(BlockFacing.UP),
      null,
      EnumHandInteract.HeldItemInteract,
      true,
      ref handling
    );
  }

  /// <summary>Fails when a machine is named by the held variant and not by the one the player's yaw
  /// picks.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_machine_would_be_placed_in_the_turn_the_click_places(
    string look
  ) {
    var rig = ExOrientableRig.Megablock("""[{ "x": 1, "y": 0, "z": 0 }]""");
    TestPlayer player = rig.World.Player();
    Vec3i normal = BlockFacing.FromCode(look)!.Normali;
    player.Entity.Pos.SetPos(
      At.X + 0.5 - (normal.X * 5),
      At.Y + 0.5,
      At.Z + 0.5 - (normal.Z * 5)
    );
    player.Entity.LocalEyePos = new Vec3d(0, 0, 0);
    player.Hold(new ItemStack(rig.Held));

    (string Code, BlockPos At)? would = ScenarioHands.WouldPlace(
      rig.World.World,
      player.Player,
      Selection(BlockFacing.UP)
    );

    Assert.True(rig.PlaceLooking(look));
    Assert.Equal(rig.PlacedCode, would?.Code);
    Assert.Equal(At, would?.At);
  }

  /// <summary>Fails when a machine that names its own variant is named by the held one because its footprint
  /// is a behaviour's.</summary>
  [Fact]
  public void A_machine_that_turns_itself_would_be_placed_as_it_names() {
    var held = new SelfTurning {
      BlockId = 40,
      Code = new AssetLocation("game:mill-n"),
      Attributes = new JsonObject(
        Newtonsoft.Json.Linq.JToken.Parse("""{"fillerOffsets":[]}""")
      ),
    };
    var behaviour = new BlockBehaviorMegablock(held);
    held.BlockBehaviors = [behaviour];
    held.CollectibleBehaviors = [behaviour];
    _world.Register(held);
    held.Turned = Variant(41, "mill-w", "side", "w");

    Assert.Equal("game:mill-w", Would(held, BlockFacing.UP));
  }

  /// <summary>Fails when a block that turns by the player's look is named by the held variant.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_turning_block_would_be_placed_in_the_side_the_look_picks(
    string look
  ) {
    var sides = new System.Collections.Generic.Dictionary<string, Block>();
    foreach (
      (BlockFacing facing, int i) in BlockFacing.HORIZONTALS.Select(
        (facing, i) => (facing, i)
      )
    ) {
      var block = new Block {
        BlockId = 20 + i,
        Code = new AssetLocation($"game:bellows-{facing.Code}"),
        Variant = Of("side", facing.Code),
      };
      var turn = new BlockBehaviorHorizontalOrientable(block);
      turn.Initialize(JsonObject.FromJson("{}"));
      block.BlockBehaviors = [turn];
      block.CollectibleBehaviors = [turn];
      _world.Register(block);
      sides[facing.Code] = block;
    }
    TestPlayer player = _world.Player();
    Vec3i normal = BlockFacing.FromCode(look)!.Normali;
    player.Entity.Pos.SetPos(
      At.X + 0.5 - (normal.X * 5),
      At.Y + 0.5,
      At.Z + 0.5 - (normal.Z * 5)
    );
    player.Entity.LocalEyePos = new Vec3d(0, 0, 0);
    string held = look == "east" ? "west" : "east";
    player.Hold(new ItemStack(sides[held]));

    (string Code, BlockPos At)? would = ScenarioHands.WouldPlace(
      _world.World,
      player.Player,
      Selection(BlockFacing.UP)
    );

    Assert.Equal($"game:bellows-{look}", would?.Code);
  }

  /// <summary>Fails when a block turned by <c>ExOrientable</c> is named by the held variant.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void An_exorientable_block_would_be_placed_in_the_side_the_look_picks(
    string look
  ) {
    var rig = ExOrientableRig.WithVariants(
      "exlib:flask",
      "side",
      ["n", "e", "s", "w"]
    );
    TestPlayer player = rig.World.Player();
    Vec3i normal = BlockFacing.FromCode(look)!.Normali;
    player.Entity.Pos.SetPos(
      At.X + 0.5 - (normal.X * 5),
      At.Y + 0.5,
      At.Z + 0.5 - (normal.Z * 5)
    );
    player.Entity.LocalEyePos = new Vec3d(0, 0, 0);
    player.Hold(new ItemStack(rig.Held));

    (string Code, BlockPos At)? would = ScenarioHands.WouldPlace(
      rig.World.World,
      player.Player,
      Selection(BlockFacing.UP)
    );

    Assert.True(rig.PlaceLooking(look));
    Assert.Equal(rig.PlacedCode, would?.Code);
  }

  /// <summary>Fails when a network block, which goes down as the stack carries it, is turned by the
  /// look.</summary>
  [Fact]
  public void A_network_oriented_block_would_be_placed_as_held() {
    var rig = ExOrientableRig.WithVariants(
      "exlib:pipe",
      "orientation",
      ["ns", "we"],
      mode: "network"
    );
    TestPlayer player = rig.World.Player();
    player.Hold(new ItemStack(rig.Held));

    Assert.Equal(
      rig.Held.Code.ToString(),
      ScenarioHands
        .WouldPlace(rig.World.World, player.Player, Selection(BlockFacing.UP))
        ?.Code
    );
  }

  private static RelaxedReadOnlyDictionary<string, string> Of(
    string key,
    string value
  ) =>
    new(
      new Vintagestory.API.Datastructures.OrderedDictionary<string, string> {
        [key] = value,
      }
    );

  private Block Variant(int id, string path, string key, string value) {
    var block = new Block {
      BlockId = id,
      Code = new AssetLocation($"game:{path}"),
      Variant = Of(key, value),
    };
    _world.Register(block);
    return block;
  }

  private string? Would(Block held, BlockFacing face) {
    TestPlayer player = _world.Player();
    player.Hold(new ItemStack(held));
    return ScenarioHands
      .WouldPlace(_world.World, player.Player, Selection(face))
      ?.Code;
  }

  /// <summary>Fails when an attaching block is named as held, or by the aimed face with nothing to hang on
  /// there.</summary>
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_attaching_block_would_hang_on_the_side_that_holds(bool omni) {
    Block held = Variant(30, "torch-up", "orientation", "up");
    Variant(31, "torch-east", "orientation", "east");
    Variant(32, "torch-west", "orientation", "west");
    BlockBehavior attach = omni
      ? new BlockBehaviorOmniAttachable(held)
      : new BlockBehaviorHorizontalAttachable(held);
    held.BlockBehaviors = [attach];
    held.CollectibleBehaviors = [attach];
    var wall = new Block {
      BlockId = 33,
      Code = new AssetLocation("game:wall"),
      SideSolid = new SmallBoolArray(63),
    };
    _world.Register(wall);
    Assert.Null(Would(held, BlockFacing.UP));

    _world.World.BlockAccessor.SetBlock(wall.Id, At.EastCopy());

    Assert.Equal(
      omni ? "game:torch-west" : "game:torch-east",
      Would(held, BlockFacing.UP)
    );
  }

  /// <summary>Fails when a slab is named as held whatever face is aimed at.</summary>
  [Theory]
  [InlineData("up", "game:slab-down")]
  [InlineData("down", "game:slab-up")]
  public void A_slab_would_take_the_half_the_face_picks(
    string face,
    string code
  ) {
    Block down = Variant(40, "slab-down", "rot", "down");
    Block up = Variant(41, "slab-up", "rot", "up");
    Block held = face == "up" ? up : down;
    var slab = new BlockBehaviorSlab(held);
    held.BlockBehaviors = [slab];
    held.CollectibleBehaviors = [slab];

    Assert.Equal(code, Would(held, BlockFacing.FromCode(face)));
  }

  private BlockAxle Axle(int id, string rotation) {
    var axle = new BlockAxle {
      BlockId = id,
      Code = new AssetLocation($"game:woodenaxle-{rotation}"),
      Variant = Of("rotation", rotation),
    };
    _world.Register(axle);
    return axle;
  }

  /// <summary>Fails when an axle beside a connector is named as held, when the variant is not looked up in
  /// both letter orders, or when a neighbour with no connector toward the cell turns it.</summary>
  [Theory]
  [InlineData("ns", "north", "game:woodenaxle-ns")]
  [InlineData("ns", "south", "game:woodenaxle-ns")]
  [InlineData("we", "north", "game:woodenaxle-ud")]
  public void An_axle_would_join_the_connector_beside_it(
    string beside,
    string face,
    string code
  ) {
    Block held = Axle(40, "ud");
    Block ns = Axle(41, "ns");
    Block we = Axle(42, "we");
    _world.World.BlockAccessor.SetBlock((beside == "ns" ? ns : we).Id, At);

    Assert.Equal(code, Would(held, BlockFacing.FromCode(face)));
  }

  private BlockWaterWheel Wheel(int id, string side) {
    var wheel = new BlockWaterWheel {
      BlockId = id,
      Code = new AssetLocation($"game:waterwheel-{side}"),
      Variant = Of("side", side),
    };
    _world.Register(wheel);
    return wheel;
  }

  /// <summary>Fails when a wheel beside a connector is named as held, or when a neighbour with no connector
  /// toward the cell turns it.</summary>
  [Theory]
  [InlineData("ns", "north", "game:waterwheel-north")]
  [InlineData("ns", "south", "game:waterwheel-south")]
  [InlineData("we", "north", "game:waterwheel-east")]
  public void A_wheel_would_face_the_connector_beside_it(
    string beside,
    string face,
    string code
  ) {
    Block held = Wheel(40, "east");
    Wheel(43, "north");
    Wheel(44, "south");
    Block ns = Axle(41, "ns");
    Block we = Axle(42, "we");
    _world.World.BlockAccessor.SetBlock((beside == "ns" ? ns : we).Id, At);

    Assert.Equal(code, Would(held, BlockFacing.FromCode(face)));
  }

  /// <summary>Fails when the cell across the aimed face is not taken for a standing block, or a hand with no
  /// block names one.</summary>
  [Fact]
  public void A_plain_block_would_stand_across_the_aimed_face() {
    var stone = new Block {
      BlockId = 5,
      Code = new AssetLocation("game:stone"),
    };
    _world.Register(stone);
    _world.World.BlockAccessor.SetBlock(stone.Id, At);
    TestPlayer player = _world.Player();
    Assert.Null(
      ScenarioHands.WouldPlace(
        _world.World,
        player.Player,
        Selection(BlockFacing.EAST)
      )
    );

    player.Hold(new ItemStack(stone));
    Assert.Equal(
      ("game:stone", At.EastCopy()),
      ScenarioHands.WouldPlace(
        _world.World,
        player.Player,
        Selection(BlockFacing.EAST)
      )
    );
  }

  // The hollow fire's mouth cell: the cell's own post, then the shelf that runs half a block out to the north.
  private static readonly Cuboidf[] MouthBoxes =
  [
    new(0.75f, 0f, 0f, 1f, 1f, 1f),
    new(-0.1875f, 0.125f, -0.5f, 0.75f, 0.3125f, 0.8125f),
  ];

  private static string Points(Vec3d named, BlockFacing face) =>
    string.Join(
      " | ",
      ScenarioHands
        .HitPoints(MouthBoxes, named, face)
        .Select(p => FormattableString.Invariant($"{p.X} {p.Y} {p.Z}"))
    );

  /// <summary>Fails when a point leaves the two axes the face does not name, when the farther surface comes
  /// first, or when a box beside the point gives one.</summary>
  [Fact]
  public void A_named_point_inside_a_box_is_met_along_the_face_alone() =>
    Assert.Equal(
      "0.25 0.25 -0.25 | 0.25 0.3125 -0.25 | 0.25 0.125 -0.25",
      Points(new Vec3d(0.25, 0.25, -0.25), BlockFacing.UP)
    );

  /// <summary>Fails when the free axis is not the named face's.</summary>
  [Theory]
  [InlineData("south", "0.25 0.25 -0.25 | 0.25 0.25 -0.5 | 0.25 0.25 0.8125")]
  [InlineData("west", "0.25 0.25 -0.25 | -0.1875 0.25 -0.25 | 0.75 0.25 -0.25")]
  public void The_face_names_the_axis_a_point_may_move_along(
    string face,
    string expected
  ) =>
    Assert.Equal(
      expected,
      Points(new Vec3d(0.25, 0.25, -0.25), BlockFacing.FromCode(face))
    );

  /// <summary>Fails when a point on a surface is listed twice, or a point no box covers gets another.</summary>
  [Theory]
  [InlineData(0.3125, "0.25 0.3125 -0.25 | 0.25 0.125 -0.25")]
  [InlineData(0.9, "0.25 0.9 -0.25 | 0.25 0.3125 -0.25 | 0.25 0.125 -0.25")]
  public void A_named_point_on_a_surface_is_listed_once(
    double height,
    string expected
  ) =>
    Assert.Equal(
      expected,
      Points(new Vec3d(0.25, height, -0.25), BlockFacing.UP)
    );

  private sealed class Shown(JObject? drawn) : IPlacingProjection {
    public JObject? Drawn() => drawn;
  }

  /// <summary>Fails when another projection's cells or a course's refused cells count, or when one of two
  /// courses is dropped.</summary>
  [Fact]
  public void The_cells_a_click_would_change_are_those_of_the_courses() {
    var capi = Substitute.For<ICoreClientAPI>();
    foreach (
      string? drawn in new[]
      {
        "{projection:'course',cells:[[1,2,3],[4,5,6]],refusedCells:[[9,9,9]]}",
        "{projection:'assembly',cells:[[7,7,7]]}",
        null,
        "{projection:'course',cells:[[8,2,3]],refusedCells:[]}",
      }
    )
      PlacingProjections.Register(
        capi,
        new Shown(drawn == null ? null : JObject.Parse(drawn))
      );

    Assert.Equal(
      [new BlockPos(1, 2, 3), new BlockPos(4, 5, 6), new BlockPos(8, 2, 3)],
      ScenarioHands.Changing(capi)
    );
  }
}
