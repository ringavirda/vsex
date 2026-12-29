using System.Collections.Generic;
using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="BEBehaviorMultiblockLayout"/> on a block entity that is no
/// <see cref="BlockEntityMultiblockStructure"/>. The block faces east, so the layout's eastern cell
/// stands south of the anchor.</summary>
public class MultiblockPlainHostTests {
  private sealed class Process(BlockEntity be) : BEBehaviorProductionMachine(be) {
    public int Ticks;

    protected override FastForwardMode FastForwardMode => FastForwardMode.Off;

    protected override void OnProductionTick(float dt) => Ticks++;
  }

  private static (
    TestWorld World,
    TestPlainBlockEntity Host,
    Process Process,
    Block Core,
    BlockPos Wall,
    Block Brick
  ) Stand(BlockPos anchor) {
    var world = new TestWorld();
    var host = new TestPlainBlockEntity { Pos = anchor };
    Block core = TestBlocks.Configure(
      new Block(),
      "exlib:testplain-e",
      1,
      ("side", "e")
    );
    core.Attributes = new JsonObject(
      JToken.Parse(
        """
        { "multiblockStructure": {
          "blockNumbers": { "exlib:testplain*": 1, "exlib:testbrick*": 2 },
          "offsets": [ { "x": 0, "y": 0, "z": 0, "w": 1 }, { "x": 1, "y": 0, "z": 0, "w": 2 } ] } }
        """
      )
    );
    host.Block = core;
    var process = new Process(host);
    host.Behaviors.Add(process);
    host.Behaviors.Add(new BEBehaviorMultiblockLayout(host));
    Block brick = TestBlocks.Configure(new Block(), "exlib:testbrick-a", 2);
    world.Place(anchor, core, host);
    host.Initialize(world.Api);
    return (world, host, process, core, anchor.AddCopy(0, 0, 1), brick);
  }

  private static bool SavedComplete(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree.GetBool("structureComplete");
  }

  private static TestPlayer Gesturer(TestWorld world) {
    TestPlayer player = world.Player();
    player.CtrlHeld = true;
    player.Entity.Controls.ShiftKey = true;
    return player;
  }

  private static int HelpLines(TestWorld world, Block core, BlockPos at) {
    var handling = EnumHandling.PassThrough;
    return new BlockBehaviorMultiblockStructure(core)
      .GetPlacedBlockInteractionHelp(
        world.World,
        new BlockSelection { Position = at },
        world.Player().Player,
        ref handling
      )
      .Length;
  }

  // Fails when the check reads no angle from the block's variant, publishes no readiness, or starts
  // no monitor tick without an owner.
  [Fact]
  public void It_completes_loses_a_cell_and_stops_being_ready() {
    var (world, host, process, _, wall, brick) = Stand(new(13000, 10, 0));
    world.FireBlockEntityTicks();
    Assert.False(ProductionReadiness.IsReady(host));
    Assert.Equal(0, process.Ticks);

    world.Place(wall, brick);
    world.FireBlockEntityTicks(times: 2);

    Assert.True(SavedComplete(host));
    Assert.True(ProductionReadiness.IsReady(host));
    int made = process.Ticks;
    Assert.True(made > 0);

    world.Accessor.SetBlock(0, wall);
    // Production was registered first, so it runs once more before the check sees the loss.
    world.FireBlockEntityTicks();
    made = process.Ticks;
    world.FireBlockEntityTicks(times: 2);

    Assert.False(SavedComplete(host));
    Assert.False(ProductionReadiness.IsReady(host));
    Assert.Equal(made, process.Ticks);
  }

  // Fails when the gesture or the help line finds only a BlockEntityMultiblockStructure.
  [Fact]
  public void The_gesture_reports_the_missing_cell_and_outlines_it() {
    var (world, host, _, core, wall, _) = Stand(new(13100, 10, 0));
    world.FireBlockEntityTicks();
    Assert.Equal(1, HelpLines(world, core, host.Pos));
    host.Api = world.ClientApi;

    bool consumed = BlockBehaviorMultiblockStructure.TryToggleProjection(
      world.World,
      Gesturer(world).Player,
      host.Pos
    );

    Assert.True(consumed);
    world
      .ClientApi.Received(1)
      .TriggerIngameError(
        host,
        "incomplete",
        Arg.Is<string>(s =>
          s.Contains("multiblock") && s.Contains("incomplete")
        )
      );
    var outlined = world
      .ClientApi.World.ReceivedCalls()
      .Single(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
        && (int)c.GetArguments()[1]! == MultiblockStructure.HighlightSlotId
      );
    Assert.Equal([wall], (List<BlockPos>)outlined.GetArguments()[2]!);
  }

  // Fails when the layout check is not looked for through a filler's principal.
  [Fact]
  public void A_filler_cell_reaches_its_check() {
    var (world, host, _, _, _, _) = Stand(new(13200, 10, 0));
    BlockPos cell = host.Pos.AddCopy(0, 1, 0);
    world.Place(
      cell,
      TestBlocks.Configure(new Block(), "exlib:structurefiller", 3),
      new BlockEntityStructureFiller { Principal = host.Pos.Copy() }
    );

    Assert.True(
      BlockBehaviorMultiblockStructure.TryToggleProjection(
        world.World,
        Gesturer(world).Player,
        cell
      )
    );
  }

  // Fails when a gesture that finds it complete says nothing.
  [Fact]
  public void The_gesture_that_finds_it_complete_says_so() {
    var (world, host, _, _, wall, brick) = Stand(new(13500, 10, 0));
    world.FireBlockEntityTicks();
    var notices = new ExNoticeModSystem();
    world.Mods.Register(notices);
    world.ClientApi.ModLoader.Returns(world.Mods);
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(world.Mods);
    world.Place(wall, brick);
    host.Api = world.ClientApi;

    BlockBehaviorMultiblockStructure.TryToggleProjection(
      world.World,
      Gesturer(world).Player,
      host.Pos
    );

    Assert.Equal("complete", notices.Line.Code);
    Assert.Contains("complete", notices.Line.TextAt(0));
  }

  // Fails when a complete check still takes the gesture or offers the help line.
  [Fact]
  public void A_complete_one_leaves_the_gesture_alone() {
    var (world, host, _, core, wall, brick) = Stand(new(13300, 10, 0));
    world.Place(wall, brick);
    world.FireBlockEntityTicks();

    Assert.False(
      BlockBehaviorMultiblockStructure.TryToggleProjection(
        world.World,
        Gesturer(world).Player,
        host.Pos
      )
    );
    Assert.Equal(0, HelpLines(world, core, host.Pos));
  }

  // Fails when the fast-forward couplings are read only from a BlockEntityMultiblockStructure.
  [Fact]
  public void Its_layout_cells_couple_its_production() {
    var (_, host, process, _, wall, _) = Stand(new(13400, 10, 0));

    var cells =
      (IEnumerable<BlockPos>)
        ReflectionHelpers.Invoke(process, "LayoutCouplings")!;

    Assert.Equal([host.Pos, wall], cells);
  }
}
