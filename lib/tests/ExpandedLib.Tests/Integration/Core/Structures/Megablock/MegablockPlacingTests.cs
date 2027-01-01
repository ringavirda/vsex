using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The order a megablock is placed and refused in: gate, lift, variant, site rule, room, creatures, and
/// the answer of <c>DoPlaceBlock</c>.</summary>
public class MegablockPlacingTests {
  private static readonly BlockPos At = new(10, 10, 10);

  private const string Column =
    """{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }] }""";

  private class Mega : BlockFilledMegastructure {
    public Block? Turned;
    public bool Missing;
    public int Lift;
    public bool Stays = true;
    public BlockPos? Asked;

    public override Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      Asked = blockSel.Position.Copy();
      return Missing ? null : Turned ?? this;
    }

    public override int PlacingLift(IWorldAccessor world, BlockPos placing) =>
      Lift;

    public override bool DoPlaceBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ItemStack byItemStack
    ) => Stays && base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
  }

  private sealed class Sited : Mega, IMegablockPlacement {
    public string? SiteRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => "needpit";
  }

  private sealed class Eastward : Mega {
    public required Block East;

    public override Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => blockSel.Position.Equals(At.UpCopy(1)) ? East : this;
  }

  private sealed class Host : Block, IFillerHost, IMegablockPlacement {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];

    public bool Stays = true;

    public string? Site;

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => this;

    public string? SiteRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => Site;

    public override bool DoPlaceBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ItemStack byItemStack
    ) => Stays && base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
  }

  private sealed class Answering : BlockBehavior {
    public EnumHandling Handling;
    public bool Answer;
    public int Asked;

    public Answering(Block block)
      : base(block) { }

    public override bool TryPlaceBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      ItemStack itemstack,
      BlockSelection blockSel,
      ref EnumHandling handling,
      ref string failureCode
    ) {
      Asked++;
      handling = Handling;
      return Answer;
    }
  }

  private static TestWorld Stand(Block block, string attributes = Column) {
    var world = new TestWorld();
    block.Attributes = new JsonObject(JToken.Parse(attributes));
    world.Register(
      TestBlocks.Configure(block, "exlib:mega-n", 1, ("side", "n"))
    );
    world.Register(world.Filler);
    return world;
  }

  private static (bool Placed, string Code) Place(
    TestWorld world,
    Block block,
    TestPlayer? player = null,
    ItemStack? stack = null
  ) {
    string code = "";
    bool placed = block.TryPlaceBlock(
      world.World,
      (player ?? world.Player()).Player,
      stack ?? new ItemStack(block),
      new BlockSelection {
        Position = At.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      ref code
    );
    return (placed, code);
  }

  private static void Wall(TestWorld world, BlockPos pos) =>
    world.Place(pos, TestBlocks.Configure(new Block(), "game:granite", 3));

  private static void Creature(TestWorld world, BlockPos pos) =>
    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call =>
        call.ArgAt<BlockPos>(0).Equals(pos) ? new Entity[1] : []
      );

  // Another player's claim over one cell, which gives everybody the access named and no other.
  private static void ClaimCell(
    TestWorld world,
    BlockPos cell,
    EnumBlockAccessFlags given = EnumBlockAccessFlags.None
  ) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(call =>
        call.ArgAt<EnumBlockAccessFlags>(2) == given
          ? EnumWorldAccessResponse.Granted
          : EnumWorldAccessResponse.LandClaimed
      );

  // Fails when a filler cell's claim is not asked, by the class or by the behaviour, or the owner goes unnamed.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_claimed_filler_cell_refuses_and_names_the_owner(bool orientable) {
    Block block = orientable ? new Host() : new Mega();
    var world = Stand(block);
    if (orientable)
      Orient(block, new BlockBehaviorMegablock(block));
    TestPlayer player = world.Player();
    BlockPos cell = At.UpCopy(1);
    ClaimCell(world, cell);

    Assert.Equal((false, "claimed"), Place(world, block, player));

    Assert.Same(world.Air, world.GetBlock(At));
    Assert.Same(world.Air, world.GetBlock(cell));
    world
      .World.Claims.Received()
      .TryAccess(
        player.Player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  // Fails when use of the claim is enough to place, or building is not.
  [Theory]
  [InlineData(EnumBlockAccessFlags.Use, false)]
  [InlineData(EnumBlockAccessFlags.BuildOrBreak, true)]
  public void Only_a_player_who_may_build_in_the_claim_places(
    EnumBlockAccessFlags given,
    bool places
  ) {
    var block = new Mega();
    var world = Stand(block);
    ClaimCell(world, At.UpCopy(1), given);

    Assert.Equal((places, places ? "" : "claimed"), Place(world, block));
    Assert.Same(
      places ? world.Filler : world.Air,
      world.GetBlock(At.UpCopy(1))
    );
  }

  // Fails when a placement without a player asks the claim.
  [Fact]
  public void The_server_places_in_a_claim() {
    var block = new Mega();
    var world = Stand(block);
    ClaimCell(world, At.UpCopy(1));
    string code = "";

    Assert.True(
      block.CanPlaceBlock(
        world.World,
        null!,
        new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP },
        ref code
      )
    );
  }

  // Fails when a taken cell is named before the claim.
  [Fact]
  public void A_claimed_cell_is_named_before_a_taken_one() {
    var block = new Mega();
    var world = Stand(
      block,
      """{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }, { "x": 0, "y": 2, "z": 0 }] }"""
    );
    Wall(world, At.UpCopy(1));
    Assert.Equal((false, "notenoughspace"), Place(world, block));
    ClaimCell(world, At.UpCopy(2));

    Assert.Equal((false, "claimed"), Place(world, block));
  }

  // Fails when the entity check runs before the room check, or is dropped.
  [Fact]
  public void A_taken_cell_is_named_before_a_creature_in_another() {
    var block = new Mega();
    var world = Stand(
      block,
      """{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }, { "x": 0, "y": 2, "z": 0 }] }"""
    );
    Creature(world, At.UpCopy(1));
    Wall(world, At.UpCopy(2));

    Assert.Equal((false, "notenoughspace"), Place(world, block));

    world.Free(At.UpCopy(2), 0);
    Assert.Equal((false, "entityintersecting"), Place(world, block));
  }

  private static void Orient(Block block, params BlockBehavior[] behind) {
    var turn = new BlockBehaviorExOrientable(block);
    turn.Initialize(new JsonObject(new JObject()));
    block.BlockBehaviors = [turn, .. behind];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
  }

  // Fails when the footprint is checked, or the block placed, at the placing cell instead of the lifted one, or
  // the class asks its ExOrientable behaviour, which places again from the lifted cell.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_lifted_block_is_checked_and_placed_at_its_principal(
    bool orientable
  ) {
    var block = new Mega { Lift = 1 };
    var world = Stand(block);
    if (orientable)
      Orient(block);
    Wall(world, At.UpCopy(2));
    Assert.Equal((false, "notenoughspace"), Place(world, block));
    Assert.Same(world.Air, world.GetBlock(At.UpCopy(1)));

    world.Free(At.UpCopy(2), 0);

    Assert.Equal((true, ""), Place(world, block));
    Assert.Same(block, world.GetBlock(At.UpCopy(1)));
    Assert.Same(world.Filler, world.GetBlock(At.UpCopy(2)));
  }

  // Fails when a DoPlaceBlock that returns false is answered as placed, by the class or by ExOrientable.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void What_DoPlaceBlock_returns_is_the_answer(bool orientable) {
    Block block = orientable
      ? new Host { Stays = false }
      : new Mega { Stays = false };
    var world = Stand(block);
    if (orientable)
      Orient(block, new BlockBehaviorMegablock(block));

    Assert.False(Place(world, block).Placed);
  }

  // Fails when the block placed, or one of its behaviours, is read from the stack instead of the block asked.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_block_asked_goes_down_whatever_the_stack_holds(
    bool orientable
  ) {
    Block block = orientable ? new Host() : new Mega();
    var world = Stand(block);
    if (orientable)
      Orient(block, new BlockBehaviorMegablock(block));

    Assert.Equal(
      (true, ""),
      Place(world, block, stack: new ItemStack(new Item()))
    );
    Assert.Same(block, world.GetBlock(At));
  }

  // Fails when PlacedBlock is handed the cell before the lift.
  [Fact]
  public void The_variant_is_picked_for_the_lifted_cell() {
    var turned = new Mega { Attributes = new JsonObject(JToken.Parse(Column)) };
    var block = new Eastward { East = turned, Lift = 1 };
    var world = Stand(block);
    world.Register(TestBlocks.Configure(turned, "exlib:mega-e", 4));

    Assert.Equal((true, ""), Place(world, block));
    Assert.Same(turned, world.GetBlock(At.UpCopy(1)));
  }

  // Fails when the variant's site rule is asked only by its CanPlaceBlock, which for a behaviour megablock
  // answers notreplaceable first.
  [Fact]
  public void A_site_rule_refuses_ahead_of_a_taken_cell_under_ExOrientable() {
    var block = new Host { Site = "needpit" };
    var world = Stand(block);
    Orient(block, new BlockBehaviorMegablock(block));
    Wall(world, At);

    Assert.Equal((false, "needpit"), Place(world, block));

    block.Site = null;
    Assert.Equal((false, "notreplaceable"), Place(world, block));
  }

  // Fails when the class's CanPlaceBlock asks the site rule after the base check.
  [Fact]
  public void The_class_refuses_its_site_ahead_of_a_taken_cell() {
    var block = new Sited();
    var world = Stand(block);
    Wall(world, At);
    string code = "";

    Assert.False(
      block.CanPlaceBlock(
        world.World,
        world.Player().Player,
        new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP },
        ref code
      )
    );
    Assert.Equal("needpit", code);
    Assert.Equal((false, "needpit"), Place(world, block));
  }

  private sealed class Turnless : Mega {
    public override Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => null;
  }

  // Fails when a null from the block's own PlacedBlock is reported as a missing state, in player mode with the
  // variant there or in network mode.
  [Theory]
  [InlineData("{}", "side", "n")]
  [InlineData(
    """{ "mode": "network", "scheme": "Axis" }""",
    "orientation",
    "q"
  )]
  public void A_variant_that_is_there_is_not_reported_missing(
    string mode,
    string key,
    string token
  ) {
    var block = new Turnless();
    var world = Stand(block);
    world.Register(
      TestBlocks.Configure(block, "exlib:mega-" + token, 1, (key, token))
    );
    foreach (string side in new[] { "e", "s", "w" })
      world.Register(
        TestBlocks.Configure(new Block(), "exlib:mega-" + side, 5)
      );
    var turn = new BlockBehaviorExOrientable(block);
    turn.Initialize(new JsonObject(JToken.Parse(mode)));
    block.BlockBehaviors = [turn];
    block.CollectibleBehaviors = [turn];

    Assert.Equal((false, "cantplace"), Place(world, block));
    Assert.Empty(world.Log.Errors);
  }

  // Fails when TryPlaceBlock places itself instead of what PlacedBlock names, places a null variant, or does not
  // report an ExOrientable block's missing variant.
  [Fact]
  public void The_variant_PlacedBlock_names_goes_down() {
    var block = new Mega();
    var world = Stand(block);
    var turned = new Mega { Attributes = new JsonObject(JToken.Parse(Column)) };
    world.Register(TestBlocks.Configure(turned, "exlib:mega-e", 4));
    block.Turned = turned;

    Assert.Equal((true, ""), Place(world, block));
    Assert.Same(turned, world.GetBlock(At));

    block.Missing = true;
    Assert.Equal((false, "cantplace"), Place(world, block));
    Assert.Empty(world.Log.Errors);

    var lone = new Mega {
      Missing = true,
      Attributes = new JsonObject(JToken.Parse(Column)),
    };
    world.Register(
      TestBlocks.Configure(lone, "exlib:lone-q", 5, ("side", "q"))
    );
    Orient(lone);
    world.Log.Expect(EnumLogType.Error, "ExOrientable");
    Assert.Equal((false, "cantplace"), Place(world, lone));
    Assert.Single(world.Log.Errors);
  }

  // Fails when CanPlaceBlock of the class or of the behaviour skips the site rule or asks it after the room.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_site_rule_refuses_ahead_of_the_room(bool behaviour) {
    Block block = behaviour ? new Host { Site = "needpit" } : new Sited();
    var world = Stand(block);
    if (behaviour)
      block.BlockBehaviors = [new BlockBehaviorMegablock(block)];
    Wall(world, At.UpCopy(1));

    Assert.Equal((false, "needpit"), Place(world, block));
  }

  // Fails when the class's placement skips the hand-assembly gate, or in creative goes on past the gate's own
  // placement, where the missing variant would refuse it.
  [Theory]
  [InlineData(EnumGameMode.Survival, false, "__ignore__")]
  [InlineData(EnumGameMode.Creative, true, "")]
  public void A_block_assembled_by_hand_is_gated(
    EnumGameMode mode,
    bool placed,
    string code
  ) {
    var block = new Mega { Missing = true };
    var world = Stand(
      block,
      """{ "handAssembly": { "tool": "game:wrench-*", "laid": true } }"""
    );
    TestPlayer player = world.Player();
    player.GameMode = mode;

    Assert.Equal((placed, code), Place(world, block, player));
    Assert.Equal(placed, world.GetBlock(At) == block);
  }

  // Fails when the class's placement drops the other behaviours, ignores their answer, or goes on after
  // PreventSubsequent.
  [Theory]
  [InlineData(EnumHandling.PassThrough, false, true, true, 1)]
  [InlineData(EnumHandling.PreventDefault, false, false, false, 1)]
  [InlineData(EnumHandling.PreventDefault, true, true, false, 1)]
  [InlineData(EnumHandling.PreventSubsequent, true, true, false, 0)]
  public void Other_behaviours_decide_as_on_any_block(
    EnumHandling handling,
    bool answer,
    bool placed,
    bool stands,
    int asked
  ) {
    var block = new Mega();
    var world = Stand(block);
    var first = new Answering(block) { Handling = handling, Answer = answer };
    var second = new Answering(block);
    block.BlockBehaviors = [first, second];

    Assert.Equal(placed, Place(world, block).Placed);
    Assert.Equal(stands, world.GetBlock(At) == block);
    Assert.Equal(asked, second.Asked);
  }

  // Fails when a refused placement leaves the clients its lifted principal or a filler of it, or a client marks
  // cells of its own (mutants: GiveBack dropped from Try, GiveBack marks the principal alone, its side check dropped).
  [Theory]
  [InlineData(EnumAppSide.Server, false)]
  [InlineData(EnumAppSide.Server, true)]
  [InlineData(EnumAppSide.Client, false)]
  public void A_refused_footprint_is_given_back_by_the_server(
    EnumAppSide side,
    bool orientable
  ) {
    Block block = orientable
      ? new Host { Site = "needpit" }
      : new Mega { Lift = 1 };
    var world = Stand(block);
    if (orientable)
      Orient(block, new BlockBehaviorMegablock(block));
    BlockPos principal = orientable ? At : At.UpCopy(1);
    if (!orientable)
      Wall(world, principal.UpCopy());
    world.World.Side.Returns(side);
    world.Accessor.ClearReceivedCalls();

    Assert.False(Place(world, block).Placed);

    int sent = side == EnumAppSide.Server ? 1 : 0;
    world.Accessor.Received(sent).MarkBlockDirty(principal);
    world.Accessor.Received(sent).MarkBlockDirty(principal.UpCopy());
  }
}
