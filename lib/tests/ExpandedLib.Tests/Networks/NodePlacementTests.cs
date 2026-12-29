using System;
using System.Collections.Generic;
using ExpandedLib.Networks;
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

/// <summary>What a network node is refused by, and in what order, at its own cell, at a taken filler cell and over
/// its footprint.</summary>
public class NodePlacementTests {
  private static readonly BlockPos At = new(10, 10, 10);

  private class Node : BlockNetworkNode {
    public override string NetworkType => "test";

    public override Dictionary<string, string[]> AllowedOrientations { get; } =
      new() { { "straight", ["ns", "we"] } };
  }

  private sealed class Barred : Node {
    protected override string? CellRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => "nowater";
  }

  private sealed class Mega : Node, IFillerHost, IMegablockPlacement {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];

    public string? Site;
    public Block? Turned;
    public bool Stays = true;
    public int Placings;

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => Turned ?? this;

    public string? SiteRefusal(
      IWorldAccessor world,
      BlockSelection selection
    ) => Site;

    public override bool DoPlaceBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ItemStack byItemStack
    ) {
      Placings++;
      return Stays && base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
    }
  }

  private sealed class Refusing(BlockNetworkModSystem system)
    : BlockNetwork(system),
      INetworkPlacementCheck {
    public override string NetworkType => "test";

    public bool AcceptsMember(
      IBlockAccessor world,
      BlockPos pos,
      Block block,
      out string failureCode
    ) {
      failureCode = "test-refused";
      return false;
    }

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

  private sealed class Taking : Block, IFillerReplaceTarget {
    public bool TakesReplacement(
      IBlockAccessor accessor,
      BlockPos principalPos,
      BlockPos cell,
      Block block
    ) => true;
  }

  private static TestWorld Stand(Func<Node> make) {
    var world = new TestWorld();
    int id = 1;
    foreach (string orientation in new[] { "ns", "we" }) {
      Node block = make();
      block.Attributes = new JsonObject(
        JToken.Parse("""{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }] }""")
      );
      block.CollisionBoxes = [new Cuboidf(0, 0, 0, 1, 1, 1)];
      block.BlockBehaviors =
        block is IFillerHost ? [new BlockBehaviorMegablock(block)] : [];
      block.CollectibleBehaviors = [.. block.BlockBehaviors];
      block.SetNetworkTypeForTest("straight");
      world.Register(
        TestBlocks.Configure(
          block,
          "exlib:node-" + orientation,
          id++,
          ("orientation", orientation)
        )
      );
    }
    world.Register(world.Filler);
    return world;
  }

  private static Mega Variant(TestWorld world, string orientation) =>
    (Mega)world.World.GetBlock(new AssetLocation("exlib:node-" + orientation))!;

  private static BlockSelection Selection() =>
    new() {
      Position = At.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static (bool Placed, string Code) Place(
    TestWorld world,
    TestPlayer? player = null
  ) {
    var held = world.World.GetBlock(new AssetLocation("exlib:node-ns"))!;
    string code = "";
    bool placed = held.TryPlaceBlock(
      world.World,
      (player ?? world.Player()).Player,
      new ItemStack(held),
      Selection(),
      ref code
    );
    return (placed, code);
  }

  private static void Wall(TestWorld world, BlockPos pos) =>
    world.Place(pos, TestBlocks.Configure(new Block(), "game:granite", 8));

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

  private static void Claim(TestWorld world) =>
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

  private static void TakenFillerCell(TestWorld world) {
    BlockPos owner = At.EastCopy();
    world.Place(owner, TestBlocks.Configure(new Taking(), "exlib:taking", 9));
    world.Place(
      At,
      world.Filler,
      new BlockEntityStructureFiller { Principal = owner }
    );
  }

  // Fails when a node's own cell or a taken filler cell asks the claim before the creature in the cell.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_creature_is_named_before_a_claim(bool filler) {
    var world = Stand(() => new Node());
    if (filler)
      TakenFillerCell(world);
    Claim(world);
    Creature(world, At);

    Assert.Equal((false, "entityintersecting"), Place(world));

    Creature(world, At.UpCopy(5));
    Assert.Equal((false, "claimed"), Place(world));
  }

  // Fails when a node megablock names its footprint's creature before its own cell's claim.
  [Fact]
  public void The_cell_is_named_before_the_footprint() {
    var world = Stand(() => new Mega());
    Creature(world, At.UpCopy(1));
    Assert.Equal((false, "entityintersecting"), Place(world));

    Claim(world);
    Assert.Equal((false, "claimed"), Place(world));
  }

  // Fails when TryPlaceBlock or CanPlaceBlock leaves a node's site rule to its behaviour, which is asked only
  // once the cell's own checks have passed.
  [Fact]
  public void A_site_rule_refuses_ahead_of_a_taken_cell() {
    var world = Stand(() => new Mega { Site = "needpit" });
    Wall(world, At);
    var held = world.World.GetBlock(new AssetLocation("exlib:node-ns"))!;
    string code = "";

    Assert.Equal((false, "needpit"), Place(world));
    Assert.False(
      held.CanPlaceBlock(
        world.World,
        world.Player().Player,
        Selection(),
        ref code
      )
    );
    Assert.Equal("needpit", code);
  }

  // Fails when the site rule is asked of the held block and not of the turned variant.
  [Theory]
  [InlineData("we", "needpit")]
  [InlineData("ns", "notreplaceable")]
  public void A_site_rule_is_the_turned_variants(string sited, string code) {
    var world = Stand(() => new Mega());
    Variant(world, "ns").Turned = Variant(world, "we");
    Variant(world, sited).Site = "needpit";
    Wall(world, At);

    Assert.Equal((false, code), Place(world));
  }

  // Fails when CellRefusal is not asked, or asked after the taken cell or the hand-assembly gate.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_cell_rule_refuses_ahead_of_everything(bool handAssembled) {
    var world = Stand(() => new Barred());
    if (handAssembled)
      world.World.GetBlock(new AssetLocation("exlib:node-ns"))!.Attributes =
        new JsonObject(
          JToken.Parse(
            """{ "handAssembly": { "tool": "game:wrench-*", "laid": true } }"""
          )
        );
    Wall(world, At);

    Assert.Equal((false, "nowater"), Place(world));
  }

  // Fails when the variant's refusal by CanPlaceBlock or by DoPlaceBlock leaves the stored choices behind.
  [Theory]
  [InlineData(true, "entityintersecting", 0)]
  [InlineData(false, "", 1)]
  public void A_refused_placement_keeps_no_choices(
    bool creature,
    string code,
    int placings
  ) {
    var world = Stand(() => new Mega());
    if (creature)
      Creature(world, At.UpCopy(1));
    else
      Variant(world, "ns").Stays = Variant(world, "we").Stays = false;

    Assert.Equal((false, code), Place(world));
    Assert.Equal(
      placings,
      Variant(world, "ns").Placings + Variant(world, "we").Placings
    );
    Assert.False(BlockNetworkNode.HasChoicesForTest(world.World, At));
  }

  // Fails when a bordering network's refusal leaves the stored choices behind.
  [Fact]
  public void A_network_refusal_keeps_no_choices() {
    var world = Stand(() => new Mega());
    // The bordering node allows the "we" stand only.
    Variant(world, "ns").Turned = Variant(world, "we");
    world.RegisterNetwork("test", system => new Refusing(system));
    world.PlaceNode(At.EastCopy(), "test", "we", 20);

    Assert.Equal((false, "test-refused"), Place(world));
    Assert.False(BlockNetworkNode.HasChoicesForTest(world.World, At));
  }
}
