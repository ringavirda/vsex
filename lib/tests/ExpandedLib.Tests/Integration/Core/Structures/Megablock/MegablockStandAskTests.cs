using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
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

[CollectionDefinition(
  MegablockStandAskTests.Collection,
  DisableParallelization = true
)]
public sealed class MegablockStandsCollection;

/// <summary>The stand a client asks for: what the server takes of it, and the placement it decides.</summary>
[Collection(Collection)]
public class MegablockStandAskTests {
  // Classes that hold asks or choices, which MegablockStands.ResetForWorld empties for every world.
  internal const string Collection = "megablock stands";

  private const string Offsets = """[{"x":1,"y":0,"z":0}]""";

  private static readonly BlockPos Cell = ExOrientableRig.Pos;

  private static BlockSelection At(
    BlockPos pos,
    BlockFacing? face = null,
    bool offset = false
  ) =>
    new() {
      Position = pos.Copy(),
      Face = face ?? BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
      DidOffset = offset,
    };

  private static BlockPos West => Cell.AddCopy(-1, 0, 0);

  private sealed class Megablock : BlockFilledMegastructure { }

  private sealed class Sited : BlockFilledMegastructure, IMegablockPlacement {
    public string? SiteRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => Variant["side"] == "s" ? "needpit" : null;

    // Forbidding the same stands puts the site's line ahead of CanPlaceBlock, which asks the site again.
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => stand.Variant["side"] == "n";
  }

  private sealed class NorthOnly : BlockFilledMegastructure {
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => stand.Variant["side"] == "n";
  }

  private class Node : BlockNetworkNode, IFillerHost, IMegablockPlacement {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];

    public override string NetworkType => "test";

    public override Dictionary<string, string[]> AllowedOrientations { get; } =
      new() { { "end", ["n", "e", "s", "w"] } };

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => MegablockStands.Free(world, byPlayer, this, blockSel);
  }

  private sealed class SitedNode : Node, IMegablockPlacement {
    public string? SiteRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => Variant["orientation"] == "w" ? "needpit" : null;
  }

  private sealed class NoSouth : Node {
    protected override string[] ComputeValidOrientations(
      IBlockAccessor blockAccessor,
      BlockPos pos,
      string type,
      string? currentOrientation
    ) => ["n", "e", "w"];
  }

  private sealed class QuietNetwork(BlockNetworkModSystem system)
    : BlockNetwork(system) {
    public override string NetworkType => "test";

    public override void OnMerge(BlockNetwork other, IBlockAccessor world) { }

    public override void OnSplitFragment(
      BlockNetwork original,
      IBlockAccessor world
    ) { }

    public override void OnTick(
      IBlockAccessor world,
      float dt,
      BlockNetworkModSystem manager
    ) { }
  }

  private static JsonObject Attributes() =>
    new(JToken.Parse($$"""{"fillerOffsets":{{Offsets}}}"""));

  private static ExOrientableRig TwoHanded(
    System.Func<BlockFilledMegastructure>? make = null,
    bool choice = true
  ) =>
    ExOrientableRig
      .TwoHanded(
        () => {
          BlockFilledMegastructure block = make?.Invoke() ?? new Megablock();
          block.Attributes = Attributes();
          return block;
        },
        choice: choice
      )
      .ByBlock();

  private static ExOrientableRig Nodes(
    System.Func<Node> make,
    params string[] states
  ) {
    ExOrientableRig rig = ExOrientableRig
      .WithVariants(
        "exlib:end",
        "orientation",
        states.Length > 0 ? states : ["n", "e", "s", "w"],
        newBlock: () => {
          Node node = make();
          node.Attributes = Attributes();
          node.EntityClass = "OrientableNode";
          node.SetNetworkTypeForTest("end");
          return node;
        }
      )
      .WithBehaviour(block => new BlockBehaviorMegablock(block));
    rig.World.RegisterNetwork("test", system => new QuietNetwork(system));
    rig.World.RegisterBlockEntityFactory(
      "OrientableNode",
      () => new OrientableNode()
    );
    rig.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );
    return rig;
  }

  // Five cells south of the cell, so looking north, with the rig's block in hand.
  private static TestPlayer Placer(ExOrientableRig rig, string uid = "test") {
    TestPlayer player = rig.World.Player(uid);
    player.Entity.Pos.SetPos(Cell.X + 0.5, Cell.Y + 0.5, Cell.Z + 5.5);
    player.Entity.LocalEyePos = new Vec3d();
    player.Hold(new ItemStack(rig.Held));
    return player;
  }

  private static MegablockStandAsk Asked(
    BlockPos cell,
    string stand,
    string held
  ) =>
    new() {
      X = cell.X,
      Y = cell.Y,
      Z = cell.Z,
      Dimension = cell.dimension,
      Held = held,
      Stand = stand,
    };

  private static void Ask(
    ExOrientableRig rig,
    TestPlayer player,
    string stand,
    BlockPos? cell = null,
    string? held = null
  ) =>
    MegablockStands.Ask(
      rig.World.World,
      player.Player,
      Asked(cell ?? Cell, stand, held ?? rig.Held.Code.ToString())
    );

  private static (bool Placed, string Code) Place(
    ExOrientableRig rig,
    TestPlayer player,
    BlockSelection? selection = null
  ) {
    string code = "";
    bool placed = rig.Held.TryPlaceBlock(
      rig.World.World,
      player.Player,
      player.ActiveSlot.Itemstack,
      selection ?? At(Cell),
      ref code
    );
    return (placed, code);
  }

  private static string? Landed(ExOrientableRig rig, BlockPos? pos = null) {
    Block at = rig.World.GetBlock(pos ?? Cell);
    return at.BlockId == 0 ? null : at.Code.ToString();
  }

  // Fails when the placement ignores the ask.
  [Theory]
  [InlineData("exlib:two-press-w")]
  [InlineData("exlib:two-pressmirror-e")]
  public void The_asked_stand_lands_whatever_the_look(string stand) {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    Ask(rig, player, stand);

    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal(stand, Landed(rig));
  }

  // Fails when the asked code is placed without being one of the held block's stands.
  [Theory]
  [InlineData("exlib:other-w", true)]
  [InlineData("exlib:two-pressmirror-e", false)]
  [InlineData("exlib:nothing-n", true)]
  public void An_ask_for_no_stand_of_the_held_block_places_the_free_one(
    string stand,
    bool choice
  ) {
    var rig = TwoHanded(choice: choice);
    rig.World.Register(
      TestBlocks.Configure(
        new Megablock { Attributes = Attributes() },
        "exlib:other-w",
        70,
        ("side", "w")
      )
    );
    TestPlayer player = Placer(rig);
    Ask(rig, player, stand);

    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal("exlib:two-press-n", Landed(rig));
  }

  // Fails when the cell check is dropped, or an ask for another cell is kept.
  [Fact]
  public void An_ask_for_another_cell_is_spent_by_the_placement() {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    BlockPos other = Cell.AddCopy(0, 0, -3);
    Ask(rig, player, "exlib:two-press-w");

    Assert.Equal((true, ""), Place(rig, player, At(other)));
    Assert.Equal("exlib:two-press-n", Landed(rig, other));

    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal("exlib:two-press-n", Landed(rig));
  }

  // Fails when Take leaves one coordinate out of the comparison.
  [Theory]
  [InlineData(1, 0, 0, 0)]
  [InlineData(0, 1, 0, 0)]
  [InlineData(0, 0, 1, 0)]
  [InlineData(0, 0, 0, 1)]
  public void An_ask_is_taken_for_its_own_cell_alone(
    int x,
    int y,
    int z,
    int dimension
  ) {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    Ask(rig, player, "exlib:two-press-w");

    Assert.Null(
      MegablockStands.Take(
        rig.World.World,
        player.Player,
        new BlockPos(
          Cell.X + x,
          Cell.Y + y,
          Cell.Z + z,
          Cell.dimension + dimension
        )
      )
    );
  }

  // Fails when the Held code is not compared with the active slot's.
  [Fact]
  public void An_ask_made_with_another_item_places_the_free_stand() {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    Ask(rig, player, "exlib:two-press-w", held: "exlib:two-pressmirror-n");

    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal("exlib:two-press-n", Landed(rig));
  }

  // Fails when a second ask does not replace the first, or the ask held is another player's or another world's.
  [Fact]
  public void An_ask_is_the_last_one_of_its_player_in_its_world() {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    TestPlayer other = rig.World.Player("other");
    var elsewhere = new TestWorld();
    Ask(rig, player, "exlib:two-press-e");
    Ask(rig, player, "exlib:two-press-w");

    Assert.Null(
      MegablockStands.Take(rig.World.World, other.Player, Cell.Copy())
    );
    Assert.Null(
      MegablockStands.Take(elsewhere.World, player.Player, Cell.Copy())
    );
    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal("exlib:two-press-w", Landed(rig));
  }

  // Fails when the world's reset keeps the asks.
  [Fact]
  public void A_loading_world_drops_the_asks() {
    var rig = TwoHanded();
    TestPlayer player = Placer(rig);
    Ask(rig, player, "exlib:two-press-w");

    ExWorldState.ResetPlaced();

    Assert.Null(
      MegablockStands.Take(rig.World.World, player.Player, Cell.Copy())
    );
  }

  // Fails when the held block is asked for the site, the room, the creatures or the stands it allows.
  [Theory]
  [InlineData("site", "s", "needpit")]
  [InlineData("room", "s", "notenoughspace")]
  [InlineData("creature", "s", "entityintersecting")]
  [InlineData("allowed", "s", "exlib-noorientation")]
  public void The_asked_stand_is_the_one_refused(
    string rule,
    string side,
    string refusal
  ) {
    var rig = TwoHanded(
      rule switch {
        "site" => () => new Sited(),
        "allowed" => () => new NorthOnly(),
        _ => null,
      }
    );
    if (rule == "room")
      rig.Occupy(West);
    if (rule == "creature")
      rig.World.World.GetIntersectingEntities(
          Arg.Any<BlockPos>(),
          Arg.Any<Cuboidf[]>(),
          Arg.Any<ActionConsumable<Entity>>()
        )
        .Returns(call =>
          call.ArgAt<BlockPos>(0).Equals(West) ? new Entity[1] : []
        );
    TestPlayer player = Placer(rig);
    Ask(rig, player, "exlib:two-press-" + side);

    Assert.Equal((false, refusal), Place(rig, player));
    Assert.Null(Landed(rig));
    Assert.Equal((true, ""), Place(rig, player));
    Assert.Equal("exlib:two-press-n", Landed(rig));
  }

  // Fails when a node places a stand its neighbours forbid, or one whose variant is missing.
  [Theory]
  [InlineData("exlib:end-s", true)]
  [InlineData(null, false)]
  public void A_node_refuses_a_stand_with_no_orientation(
    string? stand,
    bool allFour
  ) {
    var rig = allFour
      ? Nodes(() => new NoSouth())
      : Nodes(() => new Node(), "n", "e");
    TestPlayer player = Placer(rig);
    if (stand != null)
      Ask(rig, player, stand);

    Assert.Equal((false, "exlib-noorientation"), Place(rig, player));
    Assert.Null(Landed(rig));
  }

  // Fails when the stored list is left as computed, or the node takes the aimed face.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("up")]
  public void A_node_lands_the_asked_stand_and_stores_its_token_first(
    string face
  ) {
    var rig = Nodes(() => new Node());
    TestPlayer player = Placer(rig);
    Ask(rig, player, "exlib:end-w");

    Assert.Equal(
      (true, ""),
      Place(rig, player, At(Cell, BlockFacing.FromCode(face)))
    );
    Assert.Equal("exlib:end-w", Landed(rig));
    var entity = Assert.IsType<OrientableNode>(
      rig.World.World.BlockAccessor.GetBlockEntity(Cell)
    );
    Assert.Equal(["w", "n", "e", "s"], entity.PossibleOrientations!);
  }

  // Fails when a node's free stand follows the aimed face.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  [InlineData("up")]
  public void A_nodes_free_stand_is_the_same_on_every_face(string face) {
    var rig = Nodes(() => new Node());

    Assert.Equal(
      (true, ""),
      Place(rig, Placer(rig), At(Cell, BlockFacing.FromCode(face)))
    );
    Assert.Equal("exlib:end-s", Landed(rig));
  }

  private static void Anchor(
    ExOrientableRig rig,
    BlockPos pos,
    BlockPos? filler = null
  ) {
    rig.World.Place(
      pos,
      TestBlocks.Configure(new Block(), "exlib:testmega-n", 71),
      new TestMegablock()
    );
    if (filler != null)
      rig.World.Place(
        filler,
        TestBlocks.Configure(new Block(), "exlib:testfiller", 72),
        new BlockEntityStructureFiller { Principal = pos.Copy() }
      );
  }

  // Fails when the guard is dropped, is not bound to an unfinished multiblock, reads the placing cell of an
  // offset selection, or takes one of the two keys alone.
  [Theory]
  [InlineData(false, "anchor", true, true, false)]
  [InlineData(false, "filler", true, true, false)]
  [InlineData(false, "ground", true, true, true)]
  [InlineData(false, "anchor", true, false, true)]
  [InlineData(false, "anchor", false, true, true)]
  [InlineData(true, "anchor", true, true, false)]
  [InlineData(true, "filler", true, true, false)]
  [InlineData(true, "ground", true, true, true)]
  public void Both_keys_leave_an_unfinished_multiblock_to_its_outline(
    bool node,
    string aimed,
    bool ctrl,
    bool shift,
    bool places
  ) {
    var rig = node ? Nodes(() => new Node()) : TwoHanded();
    BlockPos under = Cell.DownCopy();
    if (aimed == "anchor")
      Anchor(rig, under);
    if (aimed == "filler")
      Anchor(rig, under.AddCopy(0, 0, -1), under);
    TestPlayer player = Placer(rig);
    player.Entity.Controls.CtrlKey = ctrl;
    player.Entity.Controls.ShiftKey = shift;

    Assert.Equal(
      (places, places ? "" : "__ignore__"),
      Place(rig, player, At(Cell, offset: true))
    );
    Assert.Equal(places, Landed(rig) != null);
  }

  private sealed class ClickedPrincipal : Block {
    public int Clicks;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      Clicks++;
      return true;
    }
  }

  // Fails when a filler cell keeps the click from its principal, or passes it on with one key, with a block
  // that is not turned or for a principal that is no unfinished multiblock.
  [Theory]
  [InlineData(true, true, true, true, 1)]
  [InlineData(true, true, false, true, 0)]
  [InlineData(true, true, true, false, 0)]
  [InlineData(false, true, true, true, 0)]
  [InlineData(true, false, true, true, 0)]
  public void A_filler_passes_both_keys_on_with_a_machine_in_hand(
    bool turned,
    bool unfinished,
    bool ctrl,
    bool shift,
    int clicks
  ) {
    var rig = TwoHanded();
    Block held = turned
      ? rig.Held
      : TestBlocks.Configure(
        new Megablock(),
        "exlib:lone-n",
        73,
        ("side", "n")
      );
    var principal = TestBlocks.Configure(
      new ClickedPrincipal(),
      "exlib:testmega-n",
      71
    );
    BlockPos filler = Cell.AddCopy(0, 0, -1);
    rig.World.Place(Cell, principal, unfinished ? new TestMegablock() : null);
    rig.World.Place(
      filler,
      TestBlocks.Configure(new Block(), "exlib:testfiller", 72),
      new BlockEntityStructureFiller { Principal = Cell.Copy() }
    );
    TestPlayer player = Placer(rig);
    player.Hold(new ItemStack(held));
    player.Entity.Controls.CtrlKey = ctrl;
    player.Entity.Controls.ShiftKey = shift;

    new BlockStructureFiller().OnBlockInteractStart(
      rig.World.World,
      player.Player,
      At(filler)
    );

    Assert.Equal(clicks, principal.Clicks);
  }

  // Fails when a block that is not turned is left to the outline too.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_block_that_is_not_turned_is_placed_with_both_keys(bool node) {
    var rig = node
      ? Nodes(() => new Node(), "n")
      : ExOrientableRig.Megablock(Offsets).ByBlock();
    Block held = node
      ? rig.Held
      : TestBlocks.Configure(
        new Megablock { Attributes = Attributes() },
        "exlib:lone-n",
        73,
        ("side", "n")
      );
    if (!node)
      rig.World.Register(held);
    Anchor(rig, Cell.DownCopy());
    TestPlayer player = Placer(rig);
    player.Entity.Controls.CtrlKey = true;
    player.Entity.Controls.ShiftKey = true;
    if (node)
      player.Entity.Pos.SetPos(Cell.X + 0.5, Cell.Y + 0.5, Cell.Z - 4.5);

    string code = "";
    Assert.True(
      held.TryPlaceBlock(
        rig.World.World,
        player.Player,
        new ItemStack(held),
        At(Cell, offset: true),
        ref code
      ),
      code
    );
    Assert.Same(held, rig.World.GetBlock(Cell));
  }

  // Fails when the server keeps no received ask, or files it under no player.
  [Fact]
  public void The_server_holds_what_the_channel_brings() {
    var world = new TestWorld();
    new MegablockStandModSystem().StartServerSide(world.Api);
    TestChannels channel = world.Channels("exlib:stands");

    channel.Client.SendPacket(
      Asked(new BlockPos(1, 2, 3, 4), "exlib:a-e", "exlib:a-n")
    );

    MegablockStandAsk? held = MegablockStands.Take(
      world.World,
      channel.Sender,
      new BlockPos(1, 2, 3, 4)
    );
    Assert.Equal(("exlib:a-e", "exlib:a-n"), (held?.Stand, held?.Held));
  }

  // Fails when the client side does not register the message.
  [Fact]
  public void A_client_can_send_the_ask() {
    var world = new TestWorld();
    new MegablockStandModSystem().StartClientSide(world.ClientApi);
    TestChannels channel = world.Channels("exlib:stands");

    channel.Client.SendPacket(Asked(Cell, "exlib:a-e", "exlib:a-n"));

    Assert.Single(channel.SentToServer);
  }

  // Fails when a node asks the site of the held block and not of the stand asked for.
  [Fact]
  public void A_node_refuses_the_asked_stand_its_site_forbids() {
    var rig = Nodes(() => new SitedNode());
    TestPlayer player = Placer(rig);
    rig.World.Place(Cell, TestBlocks.Configure(new Block(), "exlib:rock", 71));
    Ask(rig, player, "exlib:end-w");

    Assert.Equal((false, "needpit"), Place(rig, player));
  }
}
