using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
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

/// <summary><see cref="BlockBehaviorMegablock"/> on a plain block and on a network node: refusal, fill, removal,
/// preview and what <see cref="MegablockFootprint.Of"/> answers.</summary>
public class MegablockBehaviorTests {
  private static readonly BlockPos At = new(10, 10, 10);
  private static readonly BlockPos Cell = At.UpCopy(1);

  private const string Column =
    """{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }] }""";

  private class PlainHost : Block, IFillerHost {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];
  }

  private sealed class NodeHost : BlockNetworkNode, IFillerHost {
    public override string NetworkType => "test";

    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];
  }

  private sealed class Turning : PlainHost, IMegablockPlacement {
    public Block? Turned;

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => Turned;
  }

  private static Block Make(bool node) =>
    node ? new NodeHost() : new PlainHost();

  private static void Give(Block block, params BlockBehavior[] behaviours) {
    block.BlockBehaviors = behaviours;
    block.CollectibleBehaviors = [.. behaviours];
  }

  private static (TestWorld World, Block Filler) Stand(
    Block block,
    string offsets = Column
  ) {
    var world = new TestWorld();
    block.Attributes = new JsonObject(JToken.Parse(offsets));
    Give(block, new BlockBehaviorMegablock(block));
    world.Register(
      TestBlocks.Configure(block, "exlib:mega-n", 1, ("side", "n"))
    );
    Block filler = world.Filler;
    world.Register(filler);
    return (world, filler);
  }

  private static BlockSelection Selection() =>
    new() { Position = At.Copy(), Face = BlockFacing.UP };

  private static (bool Placed, string Code) Ask(TestWorld world, Block block) {
    string code = "";
    bool placed = block.CanPlaceBlock(
      world.World,
      null!,
      Selection(),
      ref code
    );
    return (placed, code);
  }

  // Fails when CanPlaceBlock skips the room check or the entity check.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_taken_or_occupied_footprint_refuses(bool node) {
    Block block = Make(node);
    var (world, _) = Stand(block);
    Assert.True(Ask(world, block).Placed);

    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call =>
        call.ArgAt<BlockPos>(0).Equals(Cell) ? new Entity[1] : []
      );
    Assert.Equal((false, "entityintersecting"), Ask(world, block));

    world.Place(Cell, TestBlocks.Configure(new Block(), "game:granite", 3));
    Assert.Equal((false, "notenoughspace"), Ask(world, block));
  }

  // Fails when OnBlockPlaced or OnBlockRemoved does nothing.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Placing_fills_the_footprint_and_removal_clears_it(bool node) {
    Block block = Make(node);
    var (world, filler) = Stand(block);
    var cell = new BlockEntityStructureFiller();
    world.Place(Cell, filler, cell);

    world.Accessor.SetBlock(block.BlockId, At);
    block.OnBlockPlaced(world.World, At);
    Assert.Equal(At, cell.Principal);

    world.Accessor.SetBlock(0, At);
    Assert.Same(world.Air, world.GetBlock(Cell));
  }

  // Fails when OnBlockPlaced stops calling CellSplitBlocks.Restand (a client fills no cell, so nothing else
  // indexes the reach) or OnBlockRemoved stops calling FreeCellReach.Forget.
  [Fact]
  public void A_client_indexes_the_reach_on_placing_and_drops_it_on_removal() {
    var block = new PlainHost();
    var (world, _) = Stand(
      block,
      """{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0, "reach": [{ "x": 1, "y": 0, "z": 0, "selectionBoxes": [{ "x1": 0, "y1": 0, "z1": 0, "x2": 0.5, "y2": 0.5, "z2": 0.5 }] }] }] }"""
    );
    BlockPos reached = At.AddCopy(1, 1, 0);
    world.Accessor.SetBlock(block.BlockId, At);
    world.Api.Side.Returns(EnumAppSide.Client);
    world.World.Side.Returns(EnumAppSide.Client);

    block.OnBlockPlaced(world.World, At);
    Assert.NotEmpty(FreeCellReach.OwnersOf(reached));

    block.OnBlockRemoved(world.World, At);
    Assert.Empty(FreeCellReach.OwnersOf(reached));
  }

  // Fails when a port cell filled inside Block.OnBlockPlaced stays off the run, on placing or on loading.
  [Fact]
  public void A_hosted_port_cell_joins_the_run_on_placing_and_on_loading() {
    var block = new NodeHost();
    var cells = new JObject {
      ["fillerOffsets"] = new JArray(
        new JObject {
          ["x"] = 1,
          ["y"] = 0,
          ["z"] = 0,
          ["behaviors"] = new JArray(
            new JObject {
              ["code"] = TestWorld.NetworkMemberClass,
              ["face"] = "east",
              ["properties"] = new JObject { ["networkType"] = "test" },
            }
          ),
        }
      ),
    };
    var (world, _) = Stand(block, cells.ToString());
    world.RegisterNetwork("test", sys => new StubNetwork(sys));
    world.RegisterBlockEntityBehaviorFactory(
      TestWorld.NetworkMemberClass,
      be => new BEBehaviorNetworkMember(be)
    );
    BlockPos port = At.AddCopy(1, 0, 0);
    BlockPos run = At.AddCopy(2, 0, 0);
    world.PlaceNode(run, "test", "we", id: 50);
    var filled = new BlockEntityStructureFiller();
    world.Place(port, world.Filler, filled);
    world.Initialize(filled);

    world.Accessor.SetBlock(block.BlockId, At);
    block.OnBlockPlaced(world.World, At);

    Assert.Same(world.NetworkAt(run), world.NetworkAt(port));
    Assert.Equal(2, world.NetworkAt(run)!.Nodes.Count);
    world.Reload(port);
    Assert.Same(world.NetworkAt(run), world.NetworkAt(port));
  }

  // Fails when Of prefers the behaviour, or ignores it.
  [Fact]
  public void Of_answers_the_block_that_implements_it_else_its_behaviour() {
    var plain = new PlainHost();
    Assert.Null(MegablockFootprint.Of(plain));
    var behaviour = new BlockBehaviorMegablock(plain);
    Give(plain, behaviour);
    Assert.Same(behaviour, MegablockFootprint.Of(plain));

    var filled = new BlockFilledMegastructure();
    Give(filled, new BlockBehaviorMegablock(filled));
    Assert.Same(filled, MegablockFootprint.Of(filled));
  }

  // Fails when PlacedBlock skips IMegablockPlacement or ExOrientable asks the block's type instead of
  // MegablockFootprint.Of.
  [Fact]
  public void A_block_that_turns_itself_places_the_variant_it_names() {
    var block = new Turning();
    var (world, _) = Stand(block);
    var turned = TestBlocks.Configure(new PlainHost(), "exlib:mega-e", 4);
    world.Register(turned);
    block.Turned = turned;
    var orientable = new BlockBehaviorExOrientable(block);
    orientable.Initialize(new JsonObject(new JObject()));
    Give(block, [.. block.BlockBehaviors, orientable]);

    Assert.Same(
      turned,
      MegablockFootprint
        .Of(block)!
        .PlacedBlock(world.World, world.Player().Player, Selection())
    );
    string code = "";
    var handling = EnumHandling.PassThrough;
    Assert.True(
      orientable.TryPlaceBlock(
        world.World,
        world.Player().Player,
        new ItemStack(block),
        Selection(),
        ref handling,
        ref code
      )
    );
    Assert.Same(turned, world.GetBlock(At));
  }

  // Fails when PlacedBlock returns null or the wrong block for a block that names no variant of its own.
  [Fact]
  public void A_block_without_a_turn_places_itself() {
    var block = new PlainHost();
    var (world, _) = Stand(block);

    Assert.Same(
      block,
      MegablockFootprint
        .Of(block)!
        .PlacedBlock(world.World, world.Player().Player, Selection())
    );
  }

  // Fails when the preview's Footprint or its standing-structure refusal reads the block's type.
  [Fact]
  public void The_preview_tints_the_cells_and_refuses_an_aim_at_a_standing_one() {
    var block = new PlainHost();
    var (world, _) = Stand(block);
    var player = world.Player().Player;
    var ground = new BlockSelection {
      Position = At.DownCopy(1),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    world.Place(At.DownCopy(1), TestBlocks.Configure(new Block(), "game:g", 3));

    var open = CollectibleBehaviorMegablockPreview.Footprint(
      world.World,
      block,
      player,
      ground
    );
    Assert.Contains(Cell, open.Clear);

    world.Place(At, block);
    var standing = CollectibleBehaviorMegablockPreview.Footprint(
      world.World,
      block,
      player,
      new BlockSelection {
        Position = At.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      }
    );
    Assert.Empty(standing.Clear);
    Assert.NotEmpty(standing.Refuse);
  }

  // Fails when OnLoaded attaches nothing, attaches beside a block's own preview, or Attach reads the block's
  // type for the shape renderer.
  [Fact]
  public void Loading_on_a_client_attaches_one_preview() {
    var world = new TestWorld();
    var block = new PlainHost();
    var behaviour = new BlockBehaviorMegablock(block);
    Give(block, behaviour);
    var filled = new BlockFilledMegastructure();
    int ticks = world.ClientTickCount;
    int renderers = world.ClientRendererCount;

    new BlockBehaviorMegablock(filled).OnLoaded(world.ClientApi);
    Assert.Equal(ticks, world.ClientTickCount);

    behaviour.OnLoaded(world.ClientApi);
    Assert.Equal(ticks + 1, world.ClientTickCount);
    Assert.Equal(renderers + 1, world.ClientRendererCount);
  }
}
