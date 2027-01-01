using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Each way a player can go wrong with the blower: what they are told, and that nothing is lost.</summary>
public class MistakeTests : LoadedTest {
  private static BuildingTests.Stage[] Stages => BuildingTests.Stages;

  [Fact]
  public void A_stage_one_item_short_takes_nothing_and_says_so() {
    var (player, pos) = BuildingTests.Place(World);

    for (int i = 0; i < Stages.Length; i++) {
      for (int line = 0; line < Stages[i].Bill.Length; line++) {
        var (code, quantity) = Stages[i].Bill[line];
        Hold(player, Stages[i]);
        player.Hotbar[line + 1].Itemstack =
          quantity == 1 ? null : BuildingTests.Stack(World, code, quantity - 1);

        Refused(player, pos, null, Stages[i].Tool, i, "missingstack");
        Named(1, code);
      }
      Clear(player);
      BuildingTests.Pay(World, player, pos, Stages[i]);
    }
  }

  [Theory]
  [InlineData(0, "game:burnedbrick-fire", "game:burnedbrick-black")]
  [InlineData(4, "bbm:blower-throw", "bbm:cast-blower-throw")]
  [InlineData(4, "bbm:blower-throw", "bbm:blower-throw-turned")]
  [InlineData(6, "bbm:blower-crankwheel", "bbm:cast-blower-crankwheel")]
  [InlineData(6, "bbm:blower-crankwheel", "bbm:blower-crankwheel-bored")]
  [InlineData(7, "bbm:blower-guide", "bbm:cast-blower-guide")]
  [InlineData(8, "bbm:blower-rod", "bbm:blower-rod-bored")]
  [InlineData(8, "bbm:blower-crosshead", "bbm:blower-crosshead-planed")]
  [InlineData(10, "bbm:blower-piston", "bbm:cast-blower-piston")]
  [InlineData(11, "bbm:blower-barrel", "bbm:cast-blower-barrel")]
  public void A_wrong_item_at_a_stage_is_refused_and_kept(
    int stage,
    string asked,
    string offered
  ) {
    var (player, pos) = BuildingTests.Place(World);
    foreach (var paid in Stages[..stage])
      BuildingTests.Pay(World, player, pos, paid);
    Hold(player, Stages[stage]);
    int line = System.Array.FindIndex(Stages[stage].Bill, b => b.Code == asked);
    int quantity = Stages[stage].Bill[line].Quantity;
    player.Hotbar[line + 1].Itemstack = BuildingTests.Stack(
      World,
      offered,
      quantity
    );

    Refused(player, pos, null, Stages[stage].Tool, stage, "missingstack");
    Named(quantity, asked);
  }

  [Fact]
  public void The_wrong_tool_builds_nothing() {
    var (player, pos) = BuildingTests.Place(World);
    ClientTwin twin = Twin(pos);

    for (int i = 0; i < Stages.Length; i++) {
      Hold(player, Stages[i]);
      string wrong =
        Stages[i].Tool == "game:wrench-iron"
          ? "game:hammer-iron"
          : "game:wrench-iron";

      Refused(player, pos, twin, wrong, i, "missingtool");

      Clear(player);
      BuildingTests.Pay(World, player, pos, Stages[i]);
      twin.Sync();
    }
  }

  [Fact]
  public void A_blower_with_any_of_its_cells_taken_is_not_placed() {
    var (player, pos) = BuildingTests.Place(World);
    BlockPos[] cells = [.. FillersAbout(pos)];
    Assert.Equal(65, cells.Length);
    World.Accessor.BreakBlock(pos, player.Player);
    Block rock = World.World.GetBlock(new AssetLocation("game:rock-granite"))!;
    ItemStack held = BuildingTests.Stack(World, "bbm:blower-fire-n", 1);

    Assert.All(
      cells,
      cell => {
        World.Accessor.SetBlock(rock.Id, cell);
        string failure = "";

        bool placed = held.Block.TryPlaceBlock(
          World.World,
          player.Player,
          held,
          new BlockSelection {
            Position = pos.Copy(),
            Face = BlockFacing.UP,
            HitPosition = new Vec3d(0.5, 1, 0.5),
          },
          ref failure
        );

        Assert.False(placed);
        Assert.Equal("notenoughspace", failure);
        Assert.Equal(0, World.GetBlock(pos).Id);
        Assert.Empty(FillersAbout(pos));
        Assert.Equal(rock.Id, World.GetBlock(cell).Id);
        World.Accessor.SetBlock(0, cell);
      }
    );
  }

  // The shaft's port is on the east face of its cell.
  [Theory]
  [InlineData("north", "ns")]
  [InlineData("south", "ns")]
  [InlineData("up", "ud")]
  public void A_shaft_at_a_wrong_face_is_not_placed(string face, string run) {
    var rig = new DriveTests.Rig(World, main: DriveTests.Main.None);
    BlockPos pos = rig.ShaftCell.AddCopy(BlockFacing.FromCode(face));
    ItemStack shaft = BuildingTests.Stack(
      World,
      $"iiex:mpenergy-shaft-main-{run}",
      1
    );
    string failure = "";
    // Creative goes through the placements a hand assembly offers, without the tool gesture.
    rig.Player.GameMode = EnumGameMode.Creative;

    bool placed = shaft.Block.TryPlaceBlock(
      World.World,
      rig.Player.Player,
      shaft,
      new BlockSelection {
        Position = pos.Copy(),
        Face = BlockFacing.FromCode(face),
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      ref failure
    );

    Assert.False(placed);
    Assert.Equal("exlib-handassembly-notoffered", failure);
    Assert.Equal(0, World.GetBlock(pos).Id);
    Assert.Equal(1, shaft.StackSize);
  }

  // The air port is on the west face of its cell.
  [Theory]
  [InlineData("north")]
  [InlineData("up")]
  public void A_pipe_at_a_wrong_face_gets_no_air_and_loads_nothing(string face) {
    var rig = new DriveTests.Rig(World, pipeAt: BlockFacing.FromCode(face));
    rig.Turn();

    Assert.Equal(
      0.0,
      (
        World.NetworkAt(rig.PipePos!) as ExpandedLib.Industry.Pipes.PipeNetwork
      )!.OfferedTotalLitres
    );
    Assert.Equal(0f, rig.LoadNm);

    World.Drops.Clear();
    World.Accessor.BreakBlock(rig.PipePos!, rig.Player.Player);
    Assert.Equal([1], World.Drops.Select(d => d.StackSize));
  }

  [Theory]
  [InlineData(4)]
  [InlineData(13)]
  public void An_unfinished_blower_turned_says_what_it_lacks_and_returns_it_all(
    int stages
  ) {
    var rig = new DriveTests.Rig(World, stages: stages);
    rig.Turn();

    Assert.Equal(0.0, rig.Blown());
    TestLang.Service.ClearReceivedCalls();
    World
      .GetBlock(rig.Pos)
      .GetPlacedBlockInfo(World.World, rig.Pos, rig.Player.Player);
    TestLang
      .Service.Received()
      .Get("exlib:construction-info-next", Arg.Any<object[]>());
    foreach (var (code, quantity) in Stages[stages].Bill)
      TestLang
        .Service.Received()
        .Get(
          "exlib:construction-info-stack",
          Arg.Is<object[]>(args =>
            (int)args[0] == quantity && (string)args[1] == NameOf(code)
          )
        );

    var paid = new Dictionary<string, int> { ["bbm:blower-fire-n"] = 1 };
    foreach (var (code, quantity) in Stages[..stages].SelectMany(s => s.Bill))
      paid[code] = paid.GetValueOrDefault(code) + quantity;
    World.Drops.Clear();
    World.Accessor.BreakBlock(rig.Pos, rig.Player.Player);
    Assert.Equal(
      paid.OrderBy(p => p.Key),
      World
        .Drops.GroupBy(s => s.Collectible.Code.ToString())
        .Select(g => KeyValuePair.Create(g.Key, g.Sum(s => s.StackSize)))
        .OrderBy(p => p.Key)
    );
  }

  // A key's line names the shaft key and the small square half, either of which pays it.
  private string NameOf(string code) =>
    code == "iiex:shaftkey"
      ? "iiex:rcc-ingredient-shaftkey"
      : BuildingTests.Stack(World, code, 1).GetName();

  // The line the player reads: how many of which item is wanting.
  private void Named(int quantity, string code) {
    object[] args = Assert.Single(
      TestLang
        .Service.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "Get")
        .Select(c => c.GetArguments())
        .Where(a => a[0] as string == "ingameerror-missingstack")
        .Select(a => (object[])a[1]!)
    );
    Assert.Equal((quantity, NameOf(code)), ((int)args[0], (string)args[1]));
  }

  private IEnumerable<BlockPos> FillersAbout(BlockPos pos) {
    for (int x = -6; x <= 6; x++)
      for (int y = 0; y <= 6; y++)
        for (int z = -6; z <= 6; z++)
          if (World.GetBlock(pos.AddCopy(x, y, z)) is BlockStructureFiller)
            yield return pos.AddCopy(x, y, z);
  }

  private ClientTwin Twin(BlockPos pos) =>
    ClientTwin.Stand(World, World.GetBlockEntity(pos)!)[0];

  private static void Clear(TestPlayer player) {
    for (int slot = 0; slot < TestPlayer.HotbarSlots; slot++)
      player.Hotbar[slot].Itemstack = null;
  }

  private void Hold(TestPlayer player, BuildingTests.Stage stage) {
    Clear(player);
    for (int line = 0; line < stage.Bill.Length; line++) {
      var (code, quantity) = stage.Bill[line];
      player.Hotbar[line + 1].Itemstack = BuildingTests.Stack(
        World,
        code,
        quantity
      );
    }
  }

  // Clicks the blower as the player's client is told of it. A tool is refused by the client's own blower, the twin;
  // a short bill is read off the player's entity, so the server's blower tells it with the entity on the client.
  private void Refused(
    TestPlayer player,
    BlockPos pos,
    ClientTwin? twin,
    string tool,
    int stage,
    string code
  ) {
    player.Hold(BuildingTests.Stack(World, tool, 1));
    string held = Hotbar(player);
    // Read before the client is set up: a substitute read inside Returns takes the set up from its caller.
    IPlayerInventoryManager inventory = player.Player.InventoryManager;
    IWorldPlayerData data = player.Player.WorldData;
    var client = Substitute.For<IClientPlayer>();
    client.PlayerUID.Returns("test");
    client.Entity.Returns(player.Entity);
    client.InventoryManager.Returns(inventory);
    client.WorldData.Returns(data);
    World.AddPlayer("test", client);
    player.Entity.Api = World.ClientApi;
    World.ClientApi.ClearReceivedCalls();
    TestLang.Service.ClearReceivedCalls();

    if (twin == null)
      player.Interact(pos);
    else {
      var handling = EnumHandling.PassThrough;
      twin.Twin.GetBehavior<ExRightClickConstructable>()!
        .OnBlockInteractStart(
          World.ClientApi.World,
          client,
          new BlockSelection { Position = pos.Copy(), Face = BlockFacing.UP },
          ref handling
        );
    }

    player.Entity.Api = World.Api;
    World.AddPlayer("test", player.Player);
    Assert.Equal(stage, Built(World.GetBlockEntity(pos)!));
    Assert.Equal(held, Hotbar(player));
    object?[] told = Assert
      .Single(
        World.ClientApi.ReceivedCalls(),
        c => c.GetMethodInfo().Name == "TriggerIngameError"
      )
      .GetArguments();
    Assert.Equal(code, told[1]);
  }

  private static string Hotbar(TestPlayer player) =>
    string.Join(
      ",",
      Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(i => player.StackInSlot(i))
        .Select(s => s == null ? "-" : $"{s.StackSize} {s.Collectible.Code}")
    );

  private static int Built(BlockEntity entity) =>
    entity.GetBehavior<ExRightClickConstructable>()!.CurrentCompletedStage;
}
