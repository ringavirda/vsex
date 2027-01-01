using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Pipes.Fittings;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A padlock on a block that answers clicks itself keeps a stranger's click off it, and leaves the owner's
/// alone.</summary>
[Collection(HarmonyCollection.Name)]
public class BlockLockTests {
  private const string Owner = "owner";

  private static readonly BlockPos At = FittingControlTests.At;

  private static TestWorld NewWorld(bool lockable = true, bool industry = false) {
    TestLang.Init();
    PipeTestWorld.SeedTiers();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    if (industry) {
      world.RegisterClasses(typeof(IndustryModule).Assembly);
      IndustryModule.RegisterNetworkTypes(world.Networks);
    } else
      world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    if (lockable)
      world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    else
      world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    world.StartModSystem<ModSystemBlockReinforcement>();
    return world;
  }

  internal static void Padlock(
    TestWorld world,
    BlockPos pos,
    bool locked = true,
    int group = 0
  ) {
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32)] = new() {
          PlayerUID = world.Player(Owner).Player.PlayerUID,
          GroupUid = group,
          Strength = 1,
          Locked = locked,
        },
      }
    );
    foreach (
      IBlockAccessor blocks in new[]
      {
        world.Accessor,
        world.ClientApi.World.BlockAccessor,
      }
    )
      blocks.GetChunkAtBlockPos(pos).GetModdata("reinforcements").Returns(data);
  }

  internal static TestPlayer Player(TestWorld world, string name) {
    TestPlayer player = world.Player(name);
    player.GameMode = EnumGameMode.Survival;
    // The substitute would otherwise answer a membership, and with it the owner's group.
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return player;
  }

  private static BlockEntityPipe Fitting(TestWorld world, string type) =>
    FittingControlTests.Stand(
      world,
      type switch {
        "valve" => BlockValve.Definitions("iiex").Single(),
        "pressurevalve" => BlockPressureValve.Definitions("iiex").Single(),
        _ => PipeIndicatorDefinitions
          .Definitions("iiex")
          .Single(d =>
            d.VariantGroups.Single(g => g.Name == "tier").States[0] == "cast"
          ),
      },
      "cast",
      type,
      "ns"
    );

  private static object Setting(BlockEntityPipe be) =>
    be switch {
      BlockEntityValve valve => valve.IsOpen(),
      BlockEntityPressureValve pressure => pressure.GatePressure,
      _ => be.Block.Code.ToString(),
    };

  private static object Now(TestWorld world, BlockEntityPipe be) =>
    be is BlockEntityIndicator
      ? world.Accessor.GetBlock(At).Code.ToString()
      : Setting(be);

  // Fails when the click pipeline asks its controls before the padlock.
  [Theory]
  [InlineData("valve", "handwheel")]
  [InlineData("pressurevalve", "lever")]
  [InlineData("indicator", "cock")]
  public void A_stranger_does_not_work_a_locked_fitting(
    string type,
    string control
  ) {
    using var world = NewWorld();
    if (type == "indicator")
      world.Log.Expect(EnumLogType.Warning, "Block entity behavior");
    var be = Fitting(world, type);
    Padlock(world, At);
    object before = Now(world, be);

    Assert.False(Player(world, "stranger").UseControl(At, control));

    Assert.Equal(before, Now(world, be));
  }

  // Fails when a refused client is shown no line, or its click is taken.
  [Fact]
  public void A_locked_valve_refuses_the_stranger_on_the_client_with_the_games_line() {
    using var world = NewWorld();
    var be = Fitting(world, "valve");
    ClientTwin.Stand(world, be);
    Padlock(world, At);
    TestPlayer stranger = Player(world, "stranger");
    stranger.LookAt(At, "handwheel");

    Assert.False(
      be.Block.OnBlockInteractStart(
        world.ClientApi.World,
        stranger.Player,
        stranger.Player.CurrentBlockSelection
      )
    );

    world
      .ClientApi.Received(1)
      .TriggerIngameError(be.Block, "locked", Arg.Any<string>());
  }

  // Fails when the lock is read off the reinforcement alone: the owner of a locked valve, and anyone at an
  // unlocked one, would be refused.
  [Theory]
  [InlineData(Owner, true)]
  [InlineData("stranger", false)]
  public void The_owner_and_an_unlocked_valve_turn_it(string who, bool locked) {
    using var world = NewWorld();
    var valve = (BlockEntityValve)Fitting(world, "valve");
    Padlock(world, At, locked);
    bool open = valve.IsOpen();

    Assert.True(Player(world, who).UseControl(At, "handwheel"));

    Assert.NotEqual(open, valve.IsOpen());
  }

  // Fails when the padlock is asked of a block that does not carry Lockable.
  [Fact]
  public void A_valve_without_the_behavior_takes_no_notice_of_a_padlock() {
    using var world = NewWorld(lockable: false);
    var valve = (BlockEntityValve)Fitting(world, "valve");
    Padlock(world, At);
    bool open = valve.IsOpen();

    Assert.True(Player(world, "stranger").UseControl(At, "handwheel"));

    Assert.NotEqual(open, valve.IsOpen());
  }

  private static (TestWorld World, Block Block, BlockEntity Entity) Canal(
    IEnumerable<ExBlockDef> defs,
    string code
  ) {
    TestWorld world = NewWorld(industry: true);
    Block? block = null;
    foreach (ExBlockDef def in defs)
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code == code)
          block = world.DefineBlock(def, variant);
    Assert.NotNull(block);
    world.Accessor.SetBlock(block.Id, At);
    BlockEntity be = world.GetBlockEntity(At)!;
    world.Initialize(be);
    return (world, block, be);
  }

  private static ItemStack ToolMold(TestWorld world, string toolType) {
    Block mold = TestBlocks.Configure(
      new BlockToolMold(),
      $"game:toolmold-{toolType}",
      70,
      ("tooltype", toolType)
    );
    world.Register(mold);
    return new ItemStack(mold);
  }

  private static void Ground(TestWorld world) {
    Block ground = TestBlocks.Configure(new Block(), "game:rock-granite", 90);
    ground.SideSolid = new SmallBoolArray(0x3F);
    world.Place(At.DownCopy(), ground);
  }

  private static bool Click(TestWorld world, Block block, TestPlayer player) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = At.Copy(),
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );

  // Fails when the tap sets a held mold without asking the padlock.
  [Theory]
  [InlineData(Owner, true)]
  [InlineData("stranger", false)]
  public void Only_the_owner_sets_a_mold_under_a_locked_tap(
    string who,
    bool sets
  ) {
    var (world, block, be) = Canal(
      BlockMoltenCanalTap.Definitions("iiex"),
      "iiex:molten-canal-tap-red-n"
    );
    using var _ = world;
    Ground(world);
    Padlock(world, At);
    TestPlayer player = Player(world, who);
    player.Hold(ToolMold(world, "anvil"));

    Assert.Equal(sets, Click(world, block, player));

    Assert.Equal(sets, ((BlockEntityMoltenCanalTap)be).IsMold);
  }

  // Fails when a crucible's or a ladle's pour asks no padlock (mutants: CrucibleLockPatch.StepPrefix answers true; the
  // padlock dropped from BlockShankLadle.TryAim, or compared with another code).
  [Theory]
  [InlineData("crucible", Owner, false, true)]
  [InlineData("crucible", Owner, true, true)]
  [InlineData("crucible", "member", false, true)]
  [InlineData("crucible", "member", true, true)]
  [InlineData("crucible", "stranger", false, false)]
  [InlineData("crucible", "stranger", true, false)]
  [InlineData("ladle", Owner, false, true)]
  [InlineData("ladle", Owner, true, true)]
  [InlineData("ladle", "member", false, true)]
  [InlineData("ladle", "member", true, true)]
  [InlineData("ladle", "stranger", false, false)]
  [InlineData("ladle", "stranger", true, false)]
  public void A_locked_canal_start_takes_metal_from_its_owner_and_group_only(
    string vessel,
    string who,
    bool sneak,
    bool pours
  ) {
    using var patches = new HarmonyFixture(
      "iiextest.pourlock",
      typeof(IndustryModule).Assembly
    );
    var (world, block, be) = Canal(
      BlockMoltenCanalStart.Definitions("iiex"),
      "iiex:molten-canal-start-red-s"
    );
    using var _ = world;
    Padlock(world, At, group: 7);
    TestPlayer player = Player(world, who);
    if (who == "member")
      player.Player.GetGroup(7).Returns(new PlayerGroupMembership());
    ItemStack held = Vessel(world, vessel);
    player.Hold(held);
    var aim = new BlockSelection {
      Position = At.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    player.Entity.Controls.ShiftKey = sneak;

    if (!sneak)
      Assert.False(Click(world, block, player));
    var slot = new DummySlot(held);
    var handling = EnumHandHandling.NotHandled;
    held.Collectible.OnHeldInteractStart(
      slot,
      player.Entity,
      aim,
      null,
      true,
      ref handling
    );
    held.Collectible.OnHeldInteractStep(1f, slot, player.Entity, aim, null);

    Assert.Equal(pours, ((BlockEntityMoltenCanalStart)be).CellAmount > 0);
  }

  // Fails when reinforcement alone bars a pour, which the game's own mold takes from anyone (mutant: CrucibleLockPatch
  // asks BlockLock.Bars as for an act that takes work away).
  [Theory]
  [InlineData(Owner)]
  [InlineData("stranger")]
  public void A_reinforced_shank_ladle_takes_a_crucible_from_anyone(string who) {
    using var patches = new HarmonyFixture(
      "iiextest.ladlepour",
      typeof(IndustryModule).Assembly
    );
    var (world, block, be) = Canal(
      BlockShankLadle.Definitions("iiex"),
      "iiex:molten-shankladle-riveted-dried-n"
    );
    using var _ = world;
    block.BlockBehaviors =
    [
      .. block.BlockBehaviors,
      new BlockBehaviorReinforcable(block),
    ];
    Padlock(world, At, locked: false);
    TestPlayer player = Player(world, who);
    Item tongs = world.RegisterItem("game:tongs");
    tongs.StorageFlags |= EnumItemStorageFlags.Offhand;
    tongs.Attributes = new JsonObject(
      JToken.Parse("""{ "heatResistant": true }""")
    );
    player.HoldOffHand(new ItemStack(tongs));

    player.UseHeld(
      At,
      Vessel(world, "crucible"),
      new Vec3d(0.5, 0.5, 0.5),
      BlockFacing.UP,
      false,
      false,
      1f
    );

    int poured = ((BlockEntityShankLadle)be).CurrentUnitAmount;
    Assert.True(poured > 0, "the ladle took nothing");
    Assert.Equal(
      100 - poured,
      player.ActiveSlot.Itemstack!.Attributes.GetInt("units")
    );
  }

  // Fails when a refused ladle says nothing, or says again what the canal's own click has said (mutants: told always
  // false; its cell term dropped, so a filler cell stays silent).
  [Theory]
  [InlineData(0, true, 1)]
  [InlineData(0, false, 0)]
  [InlineData(1, false, 1)]
  public void A_ladle_refused_by_a_padlock_tells_what_the_canals_click_has_not(
    int east,
    bool sneak,
    int told
  ) {
    var (world, _, _) = Canal(
      BlockMoltenCanalStart.Definitions("iiex"),
      "iiex:molten-canal-start-red-s"
    );
    using var disposed = world;
    Padlock(world, At);
    TestPlayer player = Player(world, "stranger");
    world.Place(
      At.EastCopy(),
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        162
      ),
      new BlockEntityStructureFiller { Principal = At.Copy() }
    );

    player.UseHeld(
      At.AddCopy(east, 0, 0),
      Vessel(world, "ladle"),
      null,
      BlockFacing.UP,
      sneak,
      false,
      2f
    );

    ((IServerPlayer)player.Player).Received(told).SendIngameError("locked");
  }

  private static ItemStack Vessel(TestWorld world, string vessel) {
    const string iron = "game:ingot-iron";
    if (world.World.GetItem(new AssetLocation(iron)) == null)
      world.RegisterItem(iron, 1500f);
    ItemStack metal = MoltenMetal.CreateStack(world.World, iron, 1700f)!;
    if (vessel == "ladle") {
      var ladle = new ItemStack(
        TestBlocks.Configure(
          new BlockShankLadle(),
          "iiex:molten-shankladle-riveted-dried-n",
          160,
          ("construction", "riveted"),
          ("daub", "dried"),
          ("side", "n")
        )
      );
      MoltenContents.Write(ladle, MoltenContents.BarrelUnitsKey, metal, 100);
      return ladle;
    }
    var crucible = TestBlocks.Configure(
      new BlockSmeltedContainer(),
      "game:crucible-blue-smelted",
      161
    );
    var stack = new ItemStack(crucible);
    crucible.SetContents(stack, metal, 100);
    crucible.SetTemperature(world.World, stack, 1700f);
    return stack;
  }

  // Fails when the canal draws a plate without asking the padlock.
  [Theory]
  [InlineData(Owner, false)]
  [InlineData("stranger", true)]
  public void Only_the_owner_draws_a_locked_canals_plate(string who, bool stays) {
    var (world, block, be) = Canal(
      BlockMoltenCanal.Definitions("iiex"),
      "iiex:molten-canal-straight-red-ns"
    );
    using var _ = world;
    var canal = (BlockEntityMoltenCanal)be;
    world.RegisterItem("iiex:canalplate");
    canal.SetPlate(BlockFacing.NORTH, true);
    Padlock(world, At);
    TestPlayer player = Player(world, who);
    player.Hold(
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:tongs"),
          Tool = EnumTool.Tongs,
          Durability = 100,
        }
      )
    );
    int box = block.GetSelectionBoxes(world.Accessor, At).Length - 1;

    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = At.Copy(),
        HitPosition = new Vec3d(0.5, 0.5, 0.1),
        SelectionBoxIndex = box,
      }
    );

    Assert.Equal(stays, canal.HasPlate);
  }

  private const string Iron = "game:ingot-iron";

  private static readonly BlockPos Next = At.SouthCopy();

  // Straight canal cells running south from At, each holding 40 units, set or liquid.
  private static (TestWorld World, BlockEntityMoltenCanal[] Cells) Run(
    int count,
    bool set
  ) {
    TestWorld world = NewWorld(industry: true);
    world.RegisterItem(Iron, 1500f);
    Block? block = null;
    foreach (ExBlockDef def in BlockMoltenCanal.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code == "iiex:molten-canal-straight-red-ns")
          block = world.DefineBlock(def, variant);
    var cells = new BlockEntityMoltenCanal[count];
    BlockPos pos = At.Copy();
    for (int i = 0; i < count; i++, pos = pos.SouthCopy()) {
      world.Accessor.SetBlock(block!.Id, pos);
      cells[i] = (BlockEntityMoltenCanal)world.GetBlockEntity(pos)!;
      world.Initialize(cells[i]);
    }
    foreach (BlockEntityMoltenCanal cell in cells)
      Fill(world, cell, 40, set);
    return (world, cells);
  }

  private static void Fill(
    TestWorld world,
    BlockEntityMoltenCanal cell,
    int amount,
    bool set
  ) {
    var tree = new TreeAttribute();
    cell.ToTreeAttributes(tree);
    tree.SetInt("cellAmount", amount);
    tree.SetString("cellMetalType", Iron);
    tree.SetFloat("cellTemperature", set ? 300f : 1500f);
    tree.SetBool("solidified", set);
    cell.FromTreeAttributes(tree, world.World);
  }

  // Fails when the crowbar breaks out a padlocked cell beside the struck one.
  [Theory]
  [InlineData(Owner, 2)]
  [InlineData("stranger", 1)]
  public void Only_the_owner_bars_metal_out_of_a_locked_cell_from_the_next_one(
    string who,
    int cleared
  ) {
    var (world, cells) = Run(2, set: true);
    using var _ = world;
    Padlock(world, Next);
    TestPlayer player = Player(world, who);
    player.Hold(CrowbarTool.In(world));

    Assert.Equal(
      cleared,
      MoltenBar.BreakOut(world.World, player.ServerPlayer!, At)
    );

    Assert.True(cells[0].IsCellEmpty);
    Assert.Equal(cleared == 2, cells[1].IsCellEmpty);
  }

  // Fails when the padlock is asked of the neighbours only: a hold whose aim moved ends on a locked cell.
  [Fact]
  public void A_crowbar_hold_that_ends_on_a_locked_cell_leaves_it() {
    var (world, cells) = Run(1, set: true);
    using var _ = world;
    Padlock(world, At);
    TestPlayer player = Player(world, "stranger");
    player.Hold(CrowbarTool.In(world));

    Assert.Equal(0, MoltenBar.BreakOut(world.World, player.ServerPlayer!, At));

    Assert.False(cells[0].IsCellEmpty);
  }

  // Fails when the canal starts the crowbar hold before it asks the padlock.
  [Theory]
  [InlineData(Owner, true)]
  [InlineData("stranger", false)]
  public void Only_the_owner_starts_the_crowbar_on_a_locked_canal(
    string who,
    bool taken
  ) {
    var (world, _) = Run(1, set: true);
    using var owned = world;
    Padlock(world, At);
    TestPlayer player = Player(world, who);
    player.Hold(CrowbarTool.In(world));

    Assert.Equal(taken, Click(world, world.Accessor.GetBlock(At), player));
  }

  private static ItemStack Paddle(TestWorld world) =>
    new(world.RegisterItem("iiex:tool-paddle", 0f));

  private static void FaceSouth(TestPlayer player) =>
    player.Entity.Pos.Yaw = new[] { 0f, 90f, 180f, 270f }
      .Select(d => d * GameMath.DEG2RAD)
      .First(y => BlockFacing.HorizontalFromYaw(y) == BlockFacing.SOUTH);

  // Fails when the paddle pushes into a padlocked cell ahead.
  [Theory]
  [InlineData(Owner, 0)]
  [InlineData("stranger", 40)]
  public void Only_the_owner_paddles_into_a_locked_cell(string who, int left) {
    var (world, cells) = Run(2, set: false);
    using var _ = world;
    Fill(world, cells[1], 10, set: false);
    Padlock(world, Next);
    TestPlayer player = Player(world, who);
    FaceSouth(player);

    player.Interact(At, Paddle(world));

    Assert.Equal(left, cells[0].CellAmount);
    Assert.Equal(50, cells[0].CellAmount + cells[1].CellAmount);
  }

  // Fails when a held stroke leaves the struck cell's padlock unasked: the aim moved onto the locked cell.
  [Theory]
  [InlineData(Owner, 0)]
  [InlineData("stranger", 40)]
  public void A_held_paddle_does_not_stroke_a_locked_cell(string who, int left) {
    var (world, cells) = Run(3, set: false);
    using var _ = world;
    Padlock(world, Next);
    TestPlayer player = Player(world, who);
    FaceSouth(player);
    player.Hold(Paddle(world));
    Block block = world.Accessor.GetBlock(At);
    var press = new BlockSelection { Position = At.Copy() };
    Fill(world, cells[0], 0, set: false);
    block.OnBlockInteractStart(world.World, player.ServerPlayer!, press);

    block.OnBlockInteractStep(
      0.5f,
      world.World,
      player.ServerPlayer!,
      new BlockSelection { Position = Next.Copy() }
    );

    Assert.Equal(left, cells[1].CellAmount);
  }

  // Fails when the tongs draw a plate that stands against a padlocked cell.
  [Theory]
  [InlineData(Owner, false)]
  [InlineData("stranger", true)]
  public void Only_the_owner_draws_the_plate_against_a_locked_cell(
    string who,
    bool stays
  ) {
    var (world, cells) = Run(2, set: false);
    using var _ = world;
    world.RegisterItem("iiex:canalplate");
    cells[0].SetPlate(BlockFacing.SOUTH, true);
    Padlock(world, Next);
    TestPlayer player = Player(world, who);
    player.Hold(
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:tongs"),
          Tool = EnumTool.Tongs,
          Durability = 100,
        }
      )
    );
    Block block = world.Accessor.GetBlock(At);

    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = At.Copy(),
        HitPosition = new Vec3d(0.5, 0.5, 0.9),
        SelectionBoxIndex =
          block.GetSelectionBoxes(world.Accessor, At).Length - 1,
      }
    );

    Assert.Equal(stays, cells[0].HasPlate);
  }

  // Fails when a plate is driven without asking the padlock of the struck cell (the first pair) or of the cell
  // across the joint (the second).
  [Theory]
  [InlineData(Owner, 0, null)]
  [InlineData("stranger", 0, "exlib-handassembly-locked")]
  [InlineData(Owner, 1, null)]
  [InlineData("stranger", 1, "exlib-handassembly-locked")]
  public void Only_the_owner_drives_a_plate_at_a_locked_cell(
    string who,
    int locked,
    string? refusal
  ) {
    var (world, cells) = Run(2, set: false);
    using var _ = world;
    Padlock(world, locked == 0 ? At : Next);
    TestPlayer player = Player(world, who);
    var held = new ItemSlot(null!) {
      Itemstack = new ItemStack(world.RegisterItem("iiex:canalplate")),
    };
    string failure = "";

    bool fitted = ((IHandFitCellTarget)world.Accessor.GetBlock(At)).Fit(
      world.World,
      At,
      new HandFitPoint(At, new Vec3d(0.5, 0.5, 0.9)),
      player.Player,
      held,
      ref failure
    );

    Assert.Equal(refusal == null, fitted);
    Assert.Equal(refusal ?? "", failure);
    Assert.Equal(refusal == null, cells[0].HasPlate);
  }

  // Fails when the bare anvil gives its plate without asking the padlock (mutant: KeepsParts dropped before
  // TakeBack).
  [Theory]
  [InlineData(Owner, false)]
  [InlineData("stranger", true)]
  public void Only_the_owner_takes_the_plate_off_a_locked_anvil(
    string who,
    bool stays
  ) {
    using var shared = new IiexWorld();
    using var rig = new CastAnvilVerbTests(shared);
    TestWorld world = shared.World;
    BlockEntityCastAnvil anvil = rig.Place("bare");
    BlockPos at = anvil.Pos;
    Assert.True(world.Player().Interact(at, rig.Plate(), sneak: true));
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = world.Accessor.GetBlock(at);
    block.BlockBehaviors = [new BlockBehaviorLockable(block)];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    Padlock(world, at);

    Player(world, who).Interact(at);

    Assert.Equal(stays, anvil.Plate != null);
  }
}
