using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddler's paddle on canal cells: one stroke pushes the liquid of the struck cell into the next
/// cell the player faces, and the emptied cell stays empty while the neighbour holds no more than the stroke left.</summary>
public class CanalPaddleTests {
  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";
  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();
  private const string Held = "paddle";

  private sealed class LowCell : BlockEntityMoltenCanal {
    public override int Fall => 2;
  }

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterNetwork(
      "molten",
      sys => new ExpandedLib.Industry.Molten.MoltenNetwork(sys)
    );
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(Copper, 1084f);
    world.RegisterItem(Slag, 1000f);
    world.RegisterItem("game:stick", 0f);
    world.RegisterItem("iiex:tool-paddle", 0f);
    world.RegisterItem("iiex:tool-rabble", 0f);
    return world;
  }

  private static BlockPos At(int z) => new(0, 0, z);

  private static BlockEntityMoltenCanal Place(
    TestWorld world,
    BlockPos pos,
    Block block,
    BlockEntityMoltenCanal be
  ) {
    be.Pos = pos.Copy();
    be.Block = block;
    world.Place(pos, block, be);
    world.Attach(be);
    world.AddNode(pos, "molten");
    return be;
  }

  private static BlockMoltenCanal Configured(
    BlockMoltenCanal fresh,
    string code,
    int id,
    string type,
    string orientation
  ) {
    var block = TestBlocks.Configure(
      fresh,
      code,
      id,
      ("type", type),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest(type);
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  private static BlockEntityMoltenCanal Straight(
    TestWorld world,
    int z,
    string orientation = "ns"
  ) =>
    Place(
      world,
      At(z),
      Configured(
        CanalShapes.Shaped(new BlockMoltenCanal()),
        "iiex:moltencanal-straight-brick-" + orientation,
        1,
        "straight",
        orientation
      ),
      new BlockEntityMoltenCanal()
    );

  private static BlockEntityMoltenCanalTap TapAt(TestWorld world, int z) =>
    (BlockEntityMoltenCanalTap)Place(
      world,
      At(z),
      Configured(
        CanalShapes.Shaped(new BlockMoltenCanalTap()),
        "iiex:moltencanaltap-ns",
        3,
        "tap",
        "ns"
      ),
      new BlockEntityMoltenCanalTap()
    );

  private static BlockEntityMoltenCanalStart StartAt(TestWorld world, int z) =>
    (BlockEntityMoltenCanalStart)Place(
      world,
      At(z),
      Configured(
        CanalShapes.Shaped(new BlockMoltenCanalStart()),
        "iiex:moltencanalstart-ns",
        2,
        "start",
        "ns"
      ),
      new BlockEntityMoltenCanalStart()
    );

  private static void Fill(
    TestWorld world,
    BlockEntityMoltenCanal be,
    int amount,
    string metal = Iron
  ) => be.PushMetalRaw(amount, metal, 1500f, world.World);

  private static void Set(BlockEntityMoltenCanal be, TestWorld world) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    tree.SetBool("solidified", true);
    be.FromTreeAttributes(tree, world.World);
  }

  private static TestPlayer Stand(TestWorld world, BlockFacing facing) {
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    float yaw = new[] { 0f, 90f, 180f, 270f }
      .Select(d => d * GameMath.DEG2RAD)
      .First(y => BlockFacing.HorizontalFromYaw(y) == facing);
    player.Entity.Pos.Yaw = yaw;
    return player;
  }

  private static ItemStack Paddle(TestWorld world) =>
    new(world.World.GetItem(new AssetLocation("iiex:tool-paddle")));

  private static bool Stroke(
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    float seconds = 0f
  ) => player.Interact(pos, Paddle(world), seconds: seconds);

  private static string[] Errors(TestPlayer player) =>
    player
      .ServerPlayer!.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "SendIngameError")
      .Select(c => (string)c.GetArguments()[0]!)
      .ToArray();

  private static object?[] Swings(TestPlayer player) =>
    player
      .Entity.AnimManager.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "StartAnimation")
      .Select(c => c.GetArguments()[0])
      .ToArray();

  private static void Ticks(TestWorld world, int count) {
    for (int i = 0; i < count; i++)
      world.Tick();
  }

  // Fails when the emptied cell lets the neighbour level back into it (HoldsBack always false).
  [Fact]
  public void A_stroke_empties_the_cell_into_the_next_and_it_stays_empty_for_ten_ticks() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);
    Fill(world, a, 40);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);

    Assert.True(Stroke(world, player, a.Pos));

    Assert.Equal(0, a.CellAmount);
    Assert.Equal(40, b.CellAmount);
    Ticks(world, 10);
    Assert.Equal(0, a.CellAmount);
    Assert.Equal(40, b.CellAmount);
  }

  // Fails when the hold outlives a neighbour that gained more than the stroke left in it.
  [Fact]
  public void More_metal_in_the_neighbour_ends_the_hold_and_the_run_levels_again() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);
    Fill(world, a, 20);
    Stroke(world, Stand(world, BlockFacing.SOUTH), a.Pos);
    Fill(world, b, 30);

    Ticks(world, 10);

    Assert.True(a.CellAmount > 0);
    Assert.Equal(50, a.CellAmount + b.CellAmount);
  }

  // Fails when metal entering the emptied cell does not end the hold, so it cannot pass its metal on.
  [Fact]
  public void Metal_from_another_arm_runs_on_past_the_emptied_cell() {
    var world = NewWorld();
    var feed = Straight(world, 0);
    var mid = Straight(world, 1);
    var far = Straight(world, 2);
    Fill(world, mid, 20);
    Stroke(world, Stand(world, BlockFacing.SOUTH), mid.Pos);
    Assert.Equal(20, far.CellAmount);
    Fill(world, feed, 60);

    Ticks(world, 10);

    Assert.True(far.CellAmount > 20, $"far held {far.CellAmount}");
    Assert.Equal(80, feed.CellAmount + mid.CellAmount + far.CellAmount);
  }

  public enum Refusal {
    Wall,
    PlateHere,
    PlateAhead,
    Full,
    SetAhead,
    SlagAhead,
    MetalAhead,
    Uphill,
    NoTarget,
    StruckSet,
  }

  // Each case fails when its own check is dropped: the stroke would move metal or send another message.
  [Theory]
  [InlineData(Refusal.Wall, "iiex-paddle-nojoint")]
  [InlineData(Refusal.PlateHere, "iiex-paddle-plated")]
  [InlineData(Refusal.PlateAhead, "iiex-paddle-plated")]
  [InlineData(Refusal.Full, "iiex-paddle-full")]
  [InlineData(Refusal.SetAhead, "iiex-paddle-setahead")]
  [InlineData(Refusal.SlagAhead, "iiex-paddle-slagahead")]
  [InlineData(Refusal.MetalAhead, "iiex-paddle-metalahead")]
  [InlineData(Refusal.Uphill, "iiex-paddle-uphill")]
  [InlineData(Refusal.NoTarget, "iiex-paddle-notarget")]
  [InlineData(Refusal.StruckSet, "iiex-paddle-struckset")]
  public void A_refused_stroke_names_its_reason_and_moves_nothing(
    Refusal refusal,
    string error
  ) {
    var world = NewWorld();
    BlockEntityMoltenCanal a =
      refusal == Refusal.Uphill
        ? Place(
          world,
          At(0),
          Configured(
            CanalShapes.Shaped(new BlockMoltenCanal()),
            "iiex:moltencanal-straight-brick-ns",
            1,
            "straight",
            "ns"
          ),
          new LowCell()
        )
        : Straight(world, 0);
    BlockEntityMoltenCanal? b = refusal switch {
      Refusal.NoTarget => null,
      _ => Straight(world, 1),
    };
    if (refusal == Refusal.NoTarget) {
      var bed = Configured(
        CanalShapes.Shaped(new BlockMoltenCanal()),
        "iiex:moltencanal-bare-ns",
        7,
        "straight",
        "ns"
      );
      world.Place(At(1), bed, null);
    }
    Fill(world, a, 40);
    int before = 40;
    BlockFacing facing = BlockFacing.SOUTH;
    switch (refusal) {
      case Refusal.Wall:
        Place(
          world,
          new BlockPos(1, 0, 0),
          Configured(
            CanalShapes.Shaped(new BlockMoltenCanal()),
            "iiex:moltencanal-straight-brick-we",
            5,
            "straight",
            "we"
          ),
          new BlockEntityMoltenCanal()
        );
        facing = BlockFacing.EAST;
        break;
      case Refusal.PlateHere:
        a.SetPlate(BlockFacing.SOUTH, true);
        break;
      case Refusal.PlateAhead:
        b!.SetPlate(BlockFacing.NORTH, true);
        break;
      case Refusal.Full:
        Fill(world, b!, b!.MaxUnitCapacity);
        break;
      case Refusal.SetAhead:
        Fill(world, b!, 30);
        Set(b, world);
        break;
      case Refusal.SlagAhead:
        Fill(world, b!, 30, Slag);
        break;
      case Refusal.MetalAhead:
        Fill(world, b!, 30, Copper);
        break;
      case Refusal.StruckSet:
        Set(a, world);
        break;
    }
    int ahead = b?.CellAmount ?? 0;
    TestPlayer player = Stand(world, facing);

    Stroke(world, player, a.Pos);

    Assert.Equal([error], Errors(player));
    Assert.Equal(before, a.CellAmount);
    Assert.Equal(ahead, b?.CellAmount ?? 0);
  }

  // Fails when a junction gives to an arm other than the one faced.
  [Fact]
  public void A_junction_gives_only_to_the_arm_faced() {
    var world = NewWorld();
    var cross = Place(
      world,
      At(1),
      Configured(
        CanalShapes.Shaped(new BlockMoltenCanal()),
        "iiex:moltencanal-xjunction-brick-nesw",
        4,
        "xjunction",
        "nesw"
      ),
      new BlockEntityMoltenCanal()
    );
    var north = Straight(world, 0);
    var south = Straight(world, 2);
    var east = Place(
      world,
      new BlockPos(1, 0, 1),
      Configured(
        CanalShapes.Shaped(new BlockMoltenCanal()),
        "iiex:moltencanal-straight-brick-we",
        1,
        "straight",
        "we"
      ),
      new BlockEntityMoltenCanal()
    );
    Fill(world, cross, 60);

    Stroke(world, Stand(world, BlockFacing.SOUTH), cross.Pos);

    Assert.Equal(0, cross.CellAmount);
    Assert.Equal(60, south.CellAmount);
    Assert.Equal(0, north.CellAmount);
    Assert.Equal(0, east.CellAmount);
  }

  // Fails when the stroke drains what was offered to the tap and not what it took.
  [Fact]
  public void A_tap_takes_its_room_and_the_rest_stays_in_the_cell() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var tap = TapAt(world, 1);
    Fill(world, a, a.MaxUnitCapacity);

    Stroke(world, Stand(world, BlockFacing.SOUTH), a.Pos);

    Assert.Equal(tap.MaxUnitCapacity, tap.CellAmount);
    Assert.Equal(a.MaxUnitCapacity - tap.MaxUnitCapacity, a.CellAmount);
  }

  // Fails when a stroke leaves the 10 u skin behind.
  [Fact]
  public void Walking_a_run_from_the_start_leaves_no_metal_in_it_once_the_tap_has_drained() {
    var world = NewWorld();
    const int Cells = 9;
    var start = StartAt(world, 0);
    var run = Enumerable
      .Range(1, Cells)
      .Select(z => Straight(world, z))
      .ToList();
    var tap = TapAt(world, Cells + 1);
    Fill(world, start, 100);
    int poured = 100;
    int drained = 0;
    TestPlayer player = Stand(world, BlockFacing.SOUTH);

    foreach (BlockPos pos in Enumerable.Range(0, Cells + 1).Select(At)) {
      Stroke(world, player, pos);
      for (int i = 0; i < 4; i++) {
        world.Tick();
        drained += tap.DrainMetal(tap.CellAmount);
      }
    }

    Assert.Equal(0, start.CellAmount);
    Assert.All(run, c => Assert.Equal(0, c.CellAmount));
    Assert.Equal(poured, drained);
  }

  // Fails when the stroke waits for the end of the hold instead of the press.
  [Fact]
  public void The_press_strokes_at_once_in_survival_and_in_creative() {
    foreach (
      EnumGameMode mode in new[]
      {
        EnumGameMode.Survival,
        EnumGameMode.Creative,
      }
    ) {
      var world = NewWorld();
      var a = Straight(world, 0);
      var b = Straight(world, 1);
      Fill(world, a, 40);
      TestPlayer player = Stand(world, BlockFacing.SOUTH);
      player.GameMode = mode;

      Stroke(world, player, a.Pos, seconds: 0f);

      Assert.Equal(0, a.CellAmount);
      Assert.Equal(40, b.CellAmount);
    }
  }

  // Fails when another held item strokes.
  [Fact]
  public void Another_item_does_not_stroke() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);
    Fill(world, a, 40);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);

    player.Interact(
      a.Pos,
      new ItemStack(world.World.GetItem(new AssetLocation("game:stick"))),
      seconds: 0.6f
    );

    Assert.Equal(40, a.CellAmount);
    Assert.Equal(0, b.CellAmount);
    Assert.Empty(Errors(player));
  }

  // Fails when the start no longer leaves a click to the held item: the tongs then work its plate.
  [Fact]
  public void The_start_leaves_a_tongs_click_on_its_plate_to_the_held_item() {
    var world = NewWorld();
    var start = StartAt(world, 0);
    start.SetPlate(BlockFacing.SOUTH, true);
    var block = (BlockMoltenCanal)start.Block;
    world.RegisterItem("game:tongs", 0f);
    Item tongs = world.World.GetItem(new AssetLocation("game:tongs"));
    tongs.Tool = EnumTool.Tongs;
    TestPlayer player = Stand(world, BlockFacing.SOUTH);
    player.Hold(new ItemStack(tongs));

    bool taken = block.OnBlockInteractStart(
      world.World,
      player.ServerPlayer!,
      new BlockSelection {
        Position = start.Pos.Copy(),
        SelectionBoxIndex =
          block.GetSelectionBoxes(world.Accessor, start.Pos).Length - 1,
      }
    );

    Assert.False(taken);
    Assert.True(start.HasPlate);
  }

  // Fails when the hold does not stroke again each half second, or strokes before it, or on the cell of the press.
  [Fact]
  public void A_held_press_strokes_again_each_half_second_on_the_cell_looked_at() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);
    var c = Straight(world, 2);
    var d = Straight(world, 3);
    Fill(world, a, 40);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);
    player.Hold(Paddle(world));
    var press = new BlockSelection { Position = a.Pos.Copy() };
    var next = new BlockSelection { Position = c.Pos.Copy() };
    ((BlockMoltenCanal)a.Block).OnBlockInteractStart(
      world.World,
      player.ServerPlayer!,
      press
    );
    Assert.Equal(40, b.CellAmount);
    Fill(world, c, 30);

    ((BlockMoltenCanal)a.Block).OnBlockInteractStep(
      0.4f,
      world.World,
      player.ServerPlayer!,
      next
    );
    Assert.Equal(30, c.CellAmount);
    Assert.Equal(0, d.CellAmount);

    ((BlockMoltenCanal)a.Block).OnBlockInteractStep(
      0.5f,
      world.World,
      player.ServerPlayer!,
      next
    );
    Assert.Equal(0, c.CellAmount);
    Assert.Equal(30, d.CellAmount);

    Fill(world, c, 10);
    ((BlockMoltenCanal)a.Block).OnBlockInteractStep(
      0.9f,
      world.World,
      player.ServerPlayer!,
      next
    );
    Assert.Equal(10, c.CellAmount);
    ((BlockMoltenCanal)a.Block).OnBlockInteractStep(
      1.0f,
      world.World,
      player.ServerPlayer!,
      next
    );
    Assert.Equal(0, c.CellAmount);
  }

  // Fails when the press that can move nothing goes silent, or the player swings for it.
  [Fact]
  public void A_refused_stroke_says_why_and_does_not_swing_and_a_pushed_one_swings() {
    var world = NewWorld();
    var a = Straight(world, 0);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);
    Fill(world, a, 40);

    Stroke(world, player, a.Pos);

    Assert.Equal(["iiex-paddle-nojoint"], Errors(player));
    Assert.Empty(Swings(player));

    var b = Straight(world, 1);
    Stroke(world, player, a.Pos);

    Assert.Single(Swings(player));
  }

  private static IServerNetworkChannel ServeSwings(TestWorld world) {
    var system = new PaddleSwingSystem();
    world.Mods.Register(system);
    var channel = Substitute.For<IServerNetworkChannel>();
    system.Serve(channel);
    return channel;
  }

  private static int Notices(IServerNetworkChannel channel) =>
    channel.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "SendPacket");

  // Fails when a pushed stroke sends the striking player's client no swing, or a refused stroke sends one.
  [Fact]
  public void A_pushed_stroke_tells_the_strikers_own_client_to_swing_and_a_refused_one_does_not() {
    var world = NewWorld();
    var a = Straight(world, 0);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);
    Fill(world, a, 40);
    IServerNetworkChannel channel = ServeSwings(world);

    Stroke(world, player, a.Pos);
    Assert.Equal(0, Notices(channel));

    Straight(world, 1);
    Stroke(world, player, a.Pos);
    Assert.Equal(1, Notices(channel));
  }

  // Fails when the client does not swing on the notice.
  [Fact]
  public void The_strikers_client_swings_on_the_notice() {
    NetworkServerMessageHandler<PaddleSwingPacket>? handler = null;
    var end = Substitute.For<IClientNetworkChannel>();
    end.When(c =>
        c.SetMessageHandler(
          Arg.Any<NetworkServerMessageHandler<PaddleSwingPacket>>()
        )
      )
      .Do(ci =>
        handler = ci.Arg<NetworkServerMessageHandler<PaddleSwingPacket>>()
      );
    int swings = 0;
    PaddleSwingSystem.Listen(end, () => swings++);

    handler!(new PaddleSwingPacket());

    Assert.Equal(1, swings);
  }

  // Fails when an empty cell takes the click.
  [Fact]
  public void An_empty_cell_does_not_take_the_click() {
    var world = NewWorld();
    var a = Straight(world, 0);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);

    Assert.False(Stroke(world, player, a.Pos));
    Assert.Empty(Errors(player));
  }

  // Fails when PushOn moves metal out of a set cell or from an empty one.
  [Fact]
  public void PushOn_reports_a_set_cell_and_an_empty_cell_and_moves_nothing() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);

    Assert.Equal(PaddleOutcome.Empty, a.PushOn(BlockFacing.SOUTH));
    Fill(world, a, 40);
    Set(a, world);
    Assert.Equal(PaddleOutcome.Set, a.PushOn(BlockFacing.SOUTH));
    Assert.Equal(40, a.CellAmount);
    Assert.Equal(0, b.CellAmount);
  }

  // Fails when the hint shows over an empty cell, or not over liquid.
  [Fact]
  public void The_help_line_shows_only_over_liquid() {
    var world = NewWorld();
    var a = Straight(world, 0);
    TestPlayer player = Stand(world, BlockFacing.SOUTH);
    var block = (BlockMoltenCanal)world.World.BlockAccessor.GetBlock(a.Pos);
    var selection = new BlockSelection { Position = a.Pos.Copy() };

    bool Shown() =>
      block
        .GetPlacedBlockInteractionHelp(world.World, selection, player.Player)
        .Any(i => i.ActionLangCode == "iiex:blockhelp-canal-paddle");

    Assert.False(Shown());
    Fill(world, a, 20);
    Assert.True(Shown());
  }

  // Fails when the hold is not written to the save.
  [Fact]
  public void The_hold_survives_a_save_and_a_save_without_it_holds_nothing() {
    var world = NewWorld();
    var a = Straight(world, 0);
    var b = Straight(world, 1);
    Fill(world, a, 25);
    Stroke(world, Stand(world, BlockFacing.SOUTH), a.Pos);
    var tree = new TreeAttribute();
    a.ToTreeAttributes(tree);

    var reloaded = Straight(world, 5);
    reloaded.FromTreeAttributes(tree, world.World);
    var fresh = Straight(world, 6);
    fresh.FromTreeAttributes(new TreeAttribute(), world.World);

    Assert.True(reloaded.HoldsBack(BlockFacing.SOUTH, 25));
    Assert.False(reloaded.HoldsBack(BlockFacing.NORTH, 25));
    Assert.False(fresh.HoldsBack(BlockFacing.SOUTH, 25));
  }
}
