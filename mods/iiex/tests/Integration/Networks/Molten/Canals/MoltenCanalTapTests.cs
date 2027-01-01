using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The canal tap drains the network's metal into a parked ladle or mold, or onto the floor when none is
/// parked. This covers the capacity, the connectivity, the ladle attach/detach content round trip, and
/// the per-tick drain (capacity- and type-gated).
/// </summary>
public class MoltenCanalTapTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    world.Filler.EntityClass = "StructureFiller";
    world.RegisterBlockEntityFactory(
      "StructureFiller",
      () => new BlockEntityStructureFiller()
    );
    world.Register(world.Filler);
    // The ladle block the tap resolves when detaching a parked ladle.
    world.Register(
      TestBlocks.Configure(new Block(), "iiex:molten-shankladle", 50)
    );
    return world;
  }

  private static BlockEntityMoltenCanalTap Tap(TestWorld world) {
    var be = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    return be;
  }

  // Parks a ladle holding units of code at temp under a tap whose cell stands full of arriving metal.
  private static BlockEntityMoltenCanalTap ParkedUnder(
    TestWorld world,
    string code,
    float temp,
    int units,
    string arriving,
    float arrivingTemp
  ) {
    var be = Tap(world);
    ItemStack content = Metal(world, code, temp);
    var ladleStack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    MoltenContents.Write(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      content,
      units
    );
    be.AddLadle(ladleStack, "n");
    be.PushMetalRaw(20, arriving, arrivingTemp, world.World);
    PrimeDrainSpeed(be, 10f);
    return be;
  }

  // Fails when the parked ladle takes canal metal over its cinder (mutant: MoltenBath lets slag lie on cinder).
  [Theory]
  [InlineData("game:ingot-slag")]
  [InlineData(Iron)]
  public void A_parked_cinder_ladle_takes_nothing_from_the_canal(
    string arriving
  ) {
    var world = NewWorld();
    world.RegisterItem(Slag, 720f);
    CinderMetal.Register(world);
    var be = ParkedUnder(world, CinderMetal.Code, 1500f, 40, arriving, 1600f);

    ServerTick(be);

    Assert.Equal(
      (40, 0, 20),
      (be.LadleCurrentUnits, be.LadleSlagUnits, be.CellAmount)
    );
    Assert.Equal(
      CinderMetal.Code,
      be.LadleMetalContent!.Collectible.Code.ToString()
    );
  }

  // Fails when a ladle of common slag refuses common slag.
  [Fact]
  public void A_parked_slag_ladle_takes_slag_from_the_canal() {
    var world = NewWorld();
    world.RegisterItem(Slag, 720f);
    var be = ParkedUnder(world, Slag, 1500f, 40, Slag, 1600f);

    ServerTick(be);

    Assert.Equal((50, 10), (be.LadleCurrentUnits, be.CellAmount));
  }

  // Fails when the parked ladle takes the arriving temperature (mutant: the tap's ladle takes ArrivalHeat.Incoming).
  [Fact]
  public void A_parked_ladle_takes_the_mean_heat_by_units() {
    var world = NewWorld();
    var be = ParkedUnder(world, Iron, 1400f, 90, Iron, 1600f);

    ServerTick(be);

    Assert.Equal(
      1420f,
      MoltenMetal.GetTemperature(world.World, be.LadleMetalContent!),
      0
    );
  }

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    MoltenMetal.CreateStack(world.World, code, temp)!;

  private static void ServerTick(BlockEntityMoltenCanalTap be) =>
    ReflectionHelpers.Invoke(be, "OnServerTick", 1f);

  #region Another vessel

  // Takes up to Room units, kept on the stack.
  private sealed class VesselBlock : Block, IMoltenFillable {
    public int Room = 25;

    public int FillHeld(
      IWorldAccessor world,
      ItemStack vessel,
      ItemStack metal,
      int units
    ) {
      int held = vessel.Attributes.GetInt("held");
      int taken = Math.Min(units, Room - held);
      if (taken > 0) {
        vessel.Attributes.SetInt("held", held + taken);
        vessel.Attributes.SetString("metal", metal.Collectible.Code.ToString());
      }
      return taken;
    }
  }

  private sealed class VesselItem : Item, IMoltenFillable {
    public int FillHeld(
      IWorldAccessor world,
      ItemStack vessel,
      ItemStack metal,
      int units
    ) => units;
  }

  private static VesselBlock Vessel(TestWorld world) {
    var vessel = TestBlocks.Configure(new VesselBlock(), "t:vessel", 71);
    world.Register(vessel);
    return vessel;
  }

  // A placed tap with a full cell of iron and a drain of 10 a tick.
  private static (
    BlockMoltenCanalTap Block,
    BlockEntityMoltenCanalTap Be
  ) FullTap(TestWorld world) {
    var (block, be) = PlacedTap(world);
    be.PushMetalRaw(20, Iron, 1600f, world.World);
    PrimeDrainSpeed(be, 10f);
    return (block, be);
  }

  private static void SneakClick(
    TestWorld world,
    BlockMoltenCanalTap block,
    BlockEntityMoltenCanalTap be,
    TestPlayer player
  ) {
    player.Entity.Controls.ShiftKey = true;
    Assert.True(Click(world, block, be, player));
  }

  // Fails when the click parks only ladles and molds, when the tick does not offer the vessel metal, or when the
  // saved vessel is not read back (mutant: parkedVessel unread).
  [Fact]
  public void A_parked_vessel_is_filled_saved_and_lifted_with_its_units() {
    var world = NewWorld();
    var vessel = Vessel(world);
    var (block, be) = FullTap(world);
    var player = world.Player();
    player.Hold(new ItemStack(vessel));

    Assert.True(Click(world, block, be, player));
    Assert.Null(player.ActiveSlot.Itemstack);
    ServerTick(be);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var loaded = Tap(world);
    loaded.FromTreeAttributes(tree, world.World);
    world.Place(loaded.Pos, block, loaded);
    var lifter = world.Player("lifter");
    var given = new List<ItemStack>();
    lifter
      .Player.InventoryManager.TryGiveItemstack(
        Arg.Do<ItemStack>(given.Add),
        Arg.Any<bool>()
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });
    SneakClick(world, block, loaded, lifter);

    Assert.False(loaded.HasContent);
    ItemStack lifted = Assert.Single(given);
    Assert.Same(vessel, lifted.Collectible);
    Assert.Equal(10, lifted.Attributes.GetInt("held"));
    Assert.Equal(Iron, lifted.Attributes.GetString("metal"));
  }

  // Fails when the cell is drained before the vessel is asked, or by what was offered (mutant: DrainMetal ahead of
  // FillHeld), or when no line says the metal waits.
  [Theory]
  [InlineData(0, 20)]
  [InlineData(4, 16)]
  public void The_cell_loses_only_what_the_vessel_takes(int room, int left) {
    var world = NewWorld();
    var vessel = Vessel(world);
    vessel.Room = room;
    var (_, be) = FullTap(world);
    be.AddVessel(new ItemStack(vessel), "n");

    ServerTick(be);
    ServerTick(be);

    Assert.Equal(left, be.CellAmount);
    TestLang.Service.ClearReceivedCalls();
    be.GetBlockInfo(null!, new System.Text.StringBuilder());
    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.VesselWaitsCanal,
        Arg.Is<object[]>(a => (string)a[0] == MoltenMetal.DisplayName(Iron))
      );
  }

  // Fails when the block info prints the line for a vessel with room, or fills the parked vessel by asking (mutant:
  // Offer on the parked stack itself).
  [Fact]
  public void Reading_the_info_of_a_vessel_with_room_fills_nothing() {
    var world = NewWorld();
    var (_, be) = FullTap(world);
    be.AddVessel(new ItemStack(Vessel(world)), "n");

    TestLang.Service.ClearReceivedCalls();
    be.GetBlockInfo(null!, new System.Text.StringBuilder());

    Assert.Equal(0, be.ParkedVessel!.Attributes.GetInt("held"));
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.VesselWaitsCanal, Arg.Any<object[]>());
  }

  // Fails when a tap with nothing parked saves the vessel keys, or a tree without them keeps the vessel.
  [Fact]
  public void A_tap_without_a_vessel_writes_no_keys_and_loads_empty() {
    var world = NewWorld();
    var bare = new TreeAttribute();
    Tap(world).ToTreeAttributes(bare);
    Assert.False(bare.HasAttribute("parkedVessel"));
    Assert.False(bare.HasAttribute("parkedSide"));

    var be = Tap(world);
    be.AddVessel(new ItemStack(Vessel(world)), "n");
    be.FromTreeAttributes(bare, world.World);

    Assert.Null(be.ParkedVessel);
    Assert.False(be.HasContent);
  }

  // Fails when an item that carries metal is judged by its block and passes (mutant: settingContent reads .Block).
  [Fact]
  public void A_vessel_item_is_parked_one_of_the_stack() {
    var world = NewWorld();
    var item = new VesselItem { Code = new AssetLocation("t:flaskitem") };
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(new ItemStack(item, 3));

    Assert.True(Click(world, block, be, player));

    Assert.Same(item, be.ParkedVessel!.Collectible);
    Assert.Equal(1, be.ParkedVessel.StackSize);
    Assert.Equal(2, player.ActiveSlot.Itemstack!.StackSize);
  }

  // Fails when the tap does not take a held vessel block, so the preview draws it across the face.
  [Fact]
  public void The_tap_takes_a_held_vessel_block() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(new ItemStack(Vessel(world)));

    Assert.True(block.TakesHeldBlock(world.World, player.Player, be.Pos));
  }

  // Fails when the placement help leaves out another mod's vessel.
  [Fact]
  public void The_help_lists_the_vessel() {
    var world = NewWorld();
    var vessel = Vessel(world);
    var (block, be) = PlacedTap(world);

    var help = block.GetPlacedBlockInteractionHelp(
      world.World,
      new BlockSelection { Position = be.Pos },
      world.Player().Player
    );

    Assert.Contains(
      help.Single(h =>
        h.ActionLangCode == "iiex:blockhelp-tap-placecontent"
      ).Itemstacks,
      s => s.Collectible == vessel
    );
  }

  // Fails when a broken tap loses the vessel parked in it.
  [Fact]
  public void Breaking_the_tap_drops_the_parked_vessel() {
    var world = NewWorld();
    var vessel = Vessel(world);
    var (block, be) = PlacedTap(world);
    be.AddVessel(new ItemStack(vessel), "n");
    world.Drops.Clear();

    block.OnBlockBroken(world.World, be.Pos, world.Player().Player);

    Assert.Contains(world.Drops, s => s.Collectible == vessel);
  }

  // Fails when a schematic paste stores no id for the vessel, or keeps one the destination cannot resolve.
  [Fact]
  public void A_schematic_carries_the_vessel_and_drops_an_unknown_one() {
    var world = NewWorld();
    var vessel = Vessel(world);
    var be = Tap(world);
    be.AddVessel(new ItemStack(vessel), "n");

    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    be.OnStoreCollectibleMappings(blocks, items);
    Assert.Equal(vessel.Code, blocks[vessel.Id]);

    blocks[vessel.Id] = new AssetLocation("t:gone");
    world.Log.Expect(EnumLogType.Warning, "Cannot fix itemstack mapping");
    be.OnLoadCollectibleMappings(world.World, blocks, items, 0, true);
    Assert.Null(be.ParkedVessel);
  }

  // Fails when the vessel is not drawn, or not turned by the side it was parked from (mutant: parkedSide unread).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_vessel_is_drawn_turned_to_the_side_it_was_parked_from(
    bool asItem
  ) {
    var world = NewWorld();
    var be = Tap(world);
    world.Place(be.Pos, PlacedTap(world).Block, be);
    var item = new VesselItem {
      Code = new AssetLocation("t:flaskitem"),
      ItemId = 901,
    };
    world.Register(item);
    ItemStack stack = asItem
      ? new ItemStack(item)
      : new ItemStack(Vessel(world));
    be.AddVessel(stack, "w");
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    BlockEntity twin = ClientTwin.Stand(world, be)[0].Twin;
    var drawn = (BlockEntityMoltenCanalTap)twin;
    drawn.FromTreeAttributes(tree, world.World);

    var mesh = new MeshData(1, 1) { VerticesCount = 1 };
    mesh.xyz[0] = 1f;
    mesh.xyz[2] = 0.5f;
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .When(t => t.TesselateBlock(Arg.Any<Block>(), out Arg.Any<MeshData>()))
      .Do(c => c[1] = mesh);
    tesselator
      .When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(c => c[1] = mesh);
    var pool = Substitute.For<ITerrainMeshPool>();

    drawn.OnTesselation(pool, tesselator);

    pool.Received(1).AddMeshData(mesh, Arg.Any<int>());
    Assert.Equal(0.5f, mesh.xyz[0], 3);
    Assert.Equal(0f, mesh.xyz[2], 3);
  }

  #endregion

  #region Capacity / connectivity

  [Fact]
  public void Tap_capacity_is_half_the_default_rounded_up() {
    var world = NewWorld();
    Assert.Equal(
      (int)Math.Ceiling(IiexValues.CanalDefaultUnitCapacity / 2.0),
      Tap(world).MaxUnitCapacity
    );
  }

  [Fact]
  public void A_tap_passes_the_run_on_to_its_content() {
    var world = NewWorld();

    Assert.False(Tap(world).IsConnectionBroken());
  }

  #endregion

  #region Ladle attach / detach

  [Fact]
  public void AddLadle_adopts_the_stacks_metal_and_capacity() {
    var world = NewWorld();
    var be = Tap(world);

    // A ladle item carrying 20 units of iron in its block-entity attributes.
    var ladleStack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    MoltenContents.Write(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      Metal(world, Iron, 1300f),
      20
    );

    be.AddLadle(ladleStack, "n");

    Assert.True(be.IsLadle);
    Assert.False(be.IsMold);
    Assert.True(be.HasContent);
    Assert.Equal(20, be.LadleCurrentUnits);
    // The test ladle double carries no maxUnits attribute.
    Assert.Equal(IiexValues.ShankLadleMaxUnits, be.LadleMaxUnits);
    Assert.NotNull(be.LadleMetalContent);
  }

  [Fact]
  public void RemoveLadle_returns_a_stack_carrying_the_preserved_contents() {
    var world = NewWorld();
    var be = Tap(world);
    var ladleStack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    MoltenContents.Write(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      Metal(world, Iron, 1300f),
      20
    );
    be.AddLadle(ladleStack, "n");

    var removed = be.RemoveLadle();

    Assert.False(be.IsLadle);
    Assert.Equal(0, be.LadleCurrentUnits);
    var (content, units) = MoltenContents.Read(
      removed,
      MoltenContents.BarrelUnitsKey,
      world.World
    );
    Assert.Equal(20, units);
    Assert.NotNull(content);
  }

  // Fails when the tap drops the cover on park or on take-back: the ladle returns bare and the fuel is spent.
  [Fact]
  public void A_covered_ladle_keeps_its_cover_through_parking() {
    var world = NewWorld();
    var be = Tap(world);
    var ladleStack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    MoltenContents.Write(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      Metal(world, Iron, 1300f),
      20
    );
    LadleCover.Set(ladleStack, LadleCover.Coke);

    be.AddLadle(ladleStack, "n");
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var reloaded = Tap(world);
    reloaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(LadleCover.Coke, be.LadleCoverFuel);
    Assert.Equal(LadleCover.Coke, reloaded.LadleCoverFuel);
    Assert.Equal(LadleCover.Coke, LadleCover.Of(be.RemoveLadle()));
    Assert.Null(be.LadleCoverFuel);
  }

  #endregion

  #region Parked ladle cells

  private static readonly BlockPos TapAt = new(10, 10, 10);

  // Where a ladle whose bowl faces each side token puts its shank, from the side letter's own rotation.
  public static TheoryData<string, int, int> ShankCells =>
    new()
    {
      { "n", 0, 1 },
      { "e", -1, 0 },
      { "s", 0, -1 },
      { "w", 1, 0 },
    };

  private static TestWorld ParkWorld() {
    var world = NewWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.Register(Granite(70, solid: true));
    world.Place(TapAt.DownCopy(), Granite(70, solid: true));
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    int id = 100;
    foreach (string construction in new[] { "riveted", "cast" })
      foreach (string side in new[] { "n", "e", "s", "w" })
        world.Register(
          TestBlocks.Configure(
            new BlockShankLadle {
              Attributes = new JsonObject(def["attributes"]!),
            },
            $"iiex:molten-shankladle-{construction}-dried-{side}",
            id++,
            ("construction", construction),
            ("daub", "dried"),
            ("side", side)
          )
        );
    return world;
  }

  private static Block Granite(int id, bool solid) {
    Block block = TestBlocks.Configure(new Block(), "game:rock-granite", id);
    if (solid)
      block.SideSolid = new SmallBoolArray(0x3F);
    return block;
  }

  private static (
    BlockEntityMoltenCanalTap Tap,
    BlockMoltenCanalTap Block
  ) TapAtCell(TestWorld world) {
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      "smex:moltencanaltap-ns",
      3,
      ("type", "tap"),
      ("orientation", "ns")
    );
    var be = new BlockEntityMoltenCanalTap {
      Pos = TapAt.Copy(),
      Block = block,
    };
    world.Place(TapAt, block, be);
    world.Attach(be);
    return (be, block);
  }

  private static ItemStack HeldLadle(
    TestWorld world,
    string code = "iiex:molten-shankladle-riveted-dried-n"
  ) => new(world.World.GetBlock(new AssetLocation(code)));

  // Fails when the tap's fire is not laid to who left it over the wood, or he is not saved (mutants: DoPlaceBlock or the
  // lift keeps nobody; leftOpenBy not declared; DropToFloor or HoldSpill passes "").
  [Theory]
  [InlineData(false, 1, "layer")]
  [InlineData(false, 3, "layer")]
  [InlineData(true, 1, "lifter")]
  [InlineData(true, 3, "lifter")]
  public void A_reloaded_taps_spill_burns_in_the_name_of_who_left_it_open(
    bool lifted,
    int floorDepth,
    string fire
  ) {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    var at = new BlockSelection {
      Position = TapAt.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    block.DoPlaceBlock(
      world.World,
      world.Player("layer").Player,
      at,
      new ItemStack(block)
    );
    be = (BlockEntityMoltenCanalTap)world.Accessor.GetBlockEntity(TapAt)!;
    if (lifted) {
      be.AddLadle(HeldLadle(world), "n");
      TestPlayer lifter = world.Player("lifter");
      lifter.Hold(null);
      lifter.Entity.Controls.ShiftKey = true;
      Assert.True(block.OnBlockInteractStart(world.World, lifter.Player, at));
      Assert.False(be.IsLadle);
    }
    world.Accessor.SetBlock(0, TapAt.DownCopy());
    BlockPos lands = TapAt.DownCopy(floorDepth - 1);
    SpillRig.LayPlanks(world, lands);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var (back, _) = TapAtCell(world);
    back.FromTreeAttributes(tree, world.World);
    back.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(back, 20f);

    ServerTick(back);

    Assert.Equal(fire, SpillRig.FireStarter(world, lands));
  }

  // Fails when the tap's WorksMetal lets a sneak click through to the crowbar rule.
  [Fact]
  public void A_sneak_click_with_a_crowbar_leaves_set_metal_in_the_tap() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    be.PushMetal(20, Metal(world, Iron, 1300f), world.World);
    ReflectionHelpers.SetProperty(be, nameof(be.Solidified), true);
    TestPlayer player = world.Player();
    player.Hold(CrowbarTool.In(world));
    var at = new BlockSelection { Position = TapAt.Copy() };

    player.Entity.Controls.ShiftKey = true;
    Assert.False(block.OnBlockInteractStart(world.World, player.Player, at));
    player.Entity.Controls.ShiftKey = false;
    Assert.True(block.OnBlockInteractStart(world.World, player.Player, at));
  }

  // The parker stands five cells from the tap along (dx, dz), facing it.
  private static bool Park(
    TestWorld world,
    BlockMoltenCanalTap block,
    int dx,
    int dz,
    ItemStack? ladle = null,
    TestPlayer? parker = null
  ) {
    var player = parker ?? world.Player();
    player.Entity.Pos.SetPos(
      TapAt.X + 0.5 + dx * 5,
      TapAt.Y + 0.5,
      TapAt.Z + 0.5 + dz * 5
    );
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Hold(ladle ?? HeldLadle(world));
    return block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = TapAt.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      }
    );
  }

  // Fails when a creative break of the tap loses the ladle parked in it, or drops it without its metal (mutant: the
  // creative test back on BlockMoltenCanalTap.OnBlockBroken), or drops the tap itself.
  [Fact]
  public void A_creative_break_of_the_tap_drops_the_parked_ladle_with_its_metal() {
    var world = ParkWorld();
    var (_, block) = TapAtCell(world);
    ItemStack ladle = HeldLadle(world);
    MoltenContents.Write(
      ladle,
      MoltenContents.BarrelUnitsKey,
      Metal(world, Iron, 1300f),
      20
    );
    Assert.True(Park(world, block, 0, 1, ladle));
    world.Drops.Clear();
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Creative;

    block.OnBlockBroken(world.World, TapAt, player.Player);

    ItemStack dropped = Assert.Single(world.Drops);
    Assert.Equal(
      "iiex:molten-shankladle-riveted-dried-n",
      dropped.Collectible.Code.ToString()
    );
    Assert.Equal(
      20,
      MoltenContents
        .Read(dropped, MoltenContents.BarrelUnitsKey, world.World)
        .Item2
    );
  }

  // Fails when AddLadle skips PlaceFillers, or RemoveLadle skips RemoveShankFiller (the filler left behind).
  [Fact]
  public void Parking_fills_the_shank_cell_and_taking_the_ladle_off_clears_it() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    BlockPos shank = TapAt.AddCopy(0, 0, 1);

    Assert.True(Park(world, block, 0, 1));
    Assert.True(be.IsLadle);
    Assert.IsType<BlockStructureFiller>(world.GetBlock(shank));
    Assert.Equal(
      TapAt,
      (
        (BlockEntityStructureFiller)
          world.World.BlockAccessor.GetBlockEntity(shank)
      ).Principal
    );

    ItemStack taken = be.RemoveLadle();

    Assert.Equal(0, world.GetBlock(shank).BlockId);
    Assert.Equal(
      "iiex:molten-shankladle-riveted-dried-n",
      taken.Block.Code.ToString()
    );
  }

  // Fails when OnBlockRemoved skips RemoveShankFiller.
  [Fact]
  public void Breaking_the_tap_under_a_parked_ladle_clears_the_shank_cell() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    Park(world, block, 0, 1);
    BlockPos shank = TapAt.AddCopy(0, 0, 1);
    Assert.IsType<BlockStructureFiller>(world.GetBlock(shank));

    be.OnBlockRemoved();

    Assert.Equal(0, world.GetBlock(shank).BlockId);
  }

  // Fails when the park drops the wet check: a wet ladle sits under the tap and is never filled.
  [Fact]
  public void A_wet_ladle_is_not_parked() {
    var world = ParkWorld();
    world.Register(
      TestBlocks.Configure(
        new BlockShankLadle(),
        "iiex:molten-shankladle-riveted-wet-n",
        90,
        ("construction", "riveted"),
        ("daub", "wet"),
        ("side", "n")
      )
    );
    var (be, block) = TapAtCell(world);
    TestPlayer player = world.Player();

    Assert.True(
      Park(
        world,
        block,
        0,
        1,
        HeldLadle(world, "iiex:molten-shankladle-riveted-wet-n"),
        player
      )
    );
    player
      .ServerPlayer!.Received()
      .SendIngameError("iiex-ladlewet", null, Arg.Any<object[]>());
    Assert.False(be.IsLadle);
    Assert.Equal(0, world.GetBlock(TapAt.AddCopy(0, 0, 1)).BlockId);
  }

  // Fails when the tap's saved state drops the ladle's code: the restored tap takes the cast ladle for the
  // fallback riveted one and clears the wrong shank cell.
  [Fact]
  public void A_parked_ladles_code_survives_a_reload() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    Park(
      world,
      block,
      -1,
      0,
      HeldLadle(world, "iiex:molten-shankladle-cast-dried-e")
    );
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var restored = new BlockEntityMoltenCanalTap {
      Pos = TapAt.Copy(),
      Block = be.Block,
    };
    world.Attach(restored);
    restored.FromTreeAttributes(tree, world.World);
    Assert.Equal(
      "iiex:molten-shankladle-cast-dried-e",
      restored.LadleCode!.ToString()
    );

    restored.RemoveLadle();

    Assert.Equal(0, world.GetBlock(TapAt.AddCopy(-1, 0, 0)).BlockId);
  }

  // Fails when the park skips CanParkLadle.
  [Fact]
  public void A_park_is_refused_while_the_shank_cell_is_blocked() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    TestPlayer player = world.Player();
    world.Place(TapAt.AddCopy(0, 0, 1), Granite(70, solid: true));

    Assert.True(Park(world, block, 0, 1, HeldLadle(world), player));
    player
      .ServerPlayer!.Received()
      .SendIngameError("iiex-ladlenoroom", null, Arg.Any<object[]>());
    Assert.False(be.IsLadle);
    Assert.Equal(
      "game:rock-granite",
      world.GetBlock(TapAt.AddCopy(0, 0, 1)).Code.ToString()
    );
  }

  private static void ClaimCell(TestWorld world, BlockPos cell) =>
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

  // Fails when a ladle is parked with its shank in another player's claim.
  [Fact]
  public void A_park_is_refused_while_the_shank_cell_is_claimed() {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    TestPlayer player = world.Player();
    ClaimCell(world, TapAt.AddCopy(0, 0, 1));

    Assert.True(Park(world, block, 0, 1, HeldLadle(world), player));
    player
      .ServerPlayer!.Received()
      .SendIngameError("iiex-ladlenoroom", null, Arg.Any<object[]>());
    Assert.False(be.IsLadle);
    Assert.Equal(0, world.GetBlock(TapAt.AddCopy(0, 0, 1)).BlockId);
  }

  // Fails when the shank cell is taken from a fixed side instead of the parker's side.
  [Theory]
  [InlineData(0, 1, "n")]
  [InlineData(-1, 0, "e")]
  [InlineData(0, -1, "s")]
  [InlineData(1, 0, "w")]
  public void The_shank_cell_is_on_the_parkers_side(int dx, int dz, string side) {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);

    Assert.True(Park(world, block, dx, dz));

    Assert.IsType<BlockStructureFiller>(
      world.GetBlock(TapAt.AddCopy(dx, 0, dz))
    );
    Assert.Equal(
      $"iiex:molten-shankladle-riveted-dried-{side}",
      be.LadleCode!.ToString()
    );
    Assert.Equal(
      3,
      new[] { (0, 1), (0, -1), (1, 0), (-1, 0) }.Count(c =>
        world.GetBlock(TapAt.AddCopy(c.Item1, 0, c.Item2)).BlockId == 0
      )
    );
  }

  // Fails when the ladle's footprint drops the shank cell or ignores the side.
  [Theory]
  [MemberData(nameof(ShankCells))]
  public void A_placed_ladle_is_refused_where_its_shank_cell_is_blocked(
    string side,
    int dx,
    int dz
  ) {
    var world = ParkWorld();
    Block ladle = world.World.GetBlock(
      new AssetLocation($"iiex:molten-shankladle-riveted-dried-{side}")
    );
    string failure = "";
    var sel = new BlockSelection {
      Position = TapAt.Copy(),
      Face = BlockFacing.UP,
    };

    Assert.True(ladle.CanPlaceBlock(world.World, null!, sel, ref failure));

    world.Place(TapAt.AddCopy(dx, 0, dz), Granite(70, solid: true));

    Assert.False(ladle.CanPlaceBlock(world.World, null!, sel, ref failure));
    Assert.Equal("notenoughspace", failure);
  }

  // Fails when a ladle is parked, or its ghost drawn accepted, with an entity in the shank cell.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_park_is_refused_while_an_entity_stands_in_the_shank_cell(
    bool animal
  ) {
    var world = ParkWorld();
    var (be, block) = TapAtCell(world);
    BlockPos shank = TapAt.AddCopy(0, 0, 1);
    ItemStack ladle = HeldLadle(world);
    Action leave = StandingEntity.In(world, shank, animal);

    TestPlayer player = world.Player();
    const string Locale = "x-ladlepark";
    var svc = Substitute.For<ITranslationService>();
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Locale + "|" + ci.Arg<string>());
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    Lang.AvailableLanguages[Locale] = svc;
    player.ServerPlayer!.LanguageCode.Returns(Locale);

    try {
      Assert.True(Park(world, block, 0, 1, ladle, player));
    } finally {
      Lang.AvailableLanguages.Remove(Locale);
    }

    Assert.False(be.IsLadle);
    Assert.Equal(0, world.GetBlock(shank).BlockId);
    Assert.Equal(1, ladle.StackSize);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "entityintersecting",
        Locale + "|game:placefailure-entityintersecting",
        Arg.Any<object[]>()
      );
    var aimed = new BlockSelection {
      Position = TapAt.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    player.Hold(ladle);
    Assert.Equal(
      "game:placefailure-entityintersecting",
      block.ParkedPose(world.World, player.Player, aimed)?.Refusal
    );

    leave();

    Assert.Null(block.ParkedPose(world.World, player.Player, aimed)?.Refusal);
    Assert.True(Park(world, block, 0, 1, ladle));
    Assert.True(be.IsLadle);
    Assert.IsType<BlockStructureFiller>(world.GetBlock(shank));
  }

  #endregion

  #region Server-side drain

  // The drain speed is read live from the block's "drainSpeed" attribute.
  private static void PrimeDrainSpeed(
    BlockEntityMoltenCanalTap be,
    float speed
  ) =>
    be.Block.Attributes = new JsonObject(
      new JObject { ["drainSpeed"] = speed }
    );

  [Fact]
  public void OnServerTick_drains_cell_metal_into_a_parked_ladle() {
    var world = NewWorld();
    var be = Tap(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    be.IsLadle = true;
    PrimeDrainSpeed(be, 10f);

    ServerTick(be);

    Assert.Equal(10, be.LadleCurrentUnits); // one drain step
    Assert.Equal(10, be.CellAmount); // pulled out of the cell
    Assert.NotNull(be.LadleMetalContent);
  }

  private static void FloorUnderTap(
    TestWorld world,
    int depth,
    string code = "game:rock-granite"
  ) =>
    world.Place(
      new BlockPos(0, -depth, 0),
      TestBlocks.Configure(
        new Block { BlockMaterial = EnumBlockMaterial.Stone },
        code,
        91
      )
    );

  // Fails when an open tap with nothing parked holds its metal, or lands it anywhere but the cell above the floor.
  [Fact]
  public void An_open_tap_with_nothing_parked_spills_by_the_floor_rule() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 2);
    var be = Tap(world);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);

    ServerTick(be);

    BlockEntity? puddle = world.Accessor.GetBlockEntity(new BlockPos(0, -1, 0));
    Assert.Equal(SpillRig.PuddleId, world.GetBlock(new BlockPos(0, -1, 0)).Id);
    Assert.Equal(20, puddle!.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
    Assert.Equal(30, be.CellAmount);
    Assert.True(be.Pouring);
  }

  // Fails when slag at an open tap lands as the metal puddle.
  [Fact]
  public void An_open_tap_with_nothing_parked_heaps_its_slag() {
    var world = NewWorld();
    SpillRig.Register(world);
    world.RegisterItem("game:ingot-slag", 1300f);
    FloorUnderTap(world, 2);
    var be = Tap(world);
    be.PushMetal(50, Metal(world, "game:ingot-slag", 1300f), world.World);
    PrimeDrainSpeed(be, 20f);

    ServerTick(be);

    Assert.Equal(SpillRig.HeapId, world.GetBlock(new BlockPos(0, -1, 0)).Id);
  }

  // Fails when a tap standing on a floor drops its metal into a side cell, loses it, or holds it anywhere but its own
  // spill cell.
  [Fact]
  public void An_open_tap_standing_on_a_floor_holds_the_spill_in_its_own_cell() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    foreach (int dz in new[] { -1, 1 })
      world.Place(
        new BlockPos(0, -1, dz),
        TestBlocks.Configure(
          new Block { BlockMaterial = EnumBlockMaterial.Stone },
          "game:rock-granite",
          92 + dz
        )
      );
    var be = Tap(world);
    be.Orientation = "n";
    world.Place(be.Pos, be.Block);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);

    ServerTick(be);

    Assert.Equal(20, be.Spill.CellAmount);
    Assert.Equal(Iron, be.Spill.CellMetalType);
    Assert.Equal(30, be.CellAmount);
    Assert.True(be.Pouring);
    Assert.Equal(0, world.GetBlock(new BlockPos(0, 0, 1)).Id);
    Assert.Equal(0, world.GetBlock(new BlockPos(0, 0, -1)).Id);
    Assert.True(be.SurfaceLiquid);
  }

  // Fails when the tap syncs a spill fill as MarkDirty(true): the redraw packet is a same-id exchange that removes and
  // places the hot cell's light on every tick the spill grows.
  [Fact]
  public void A_tap_filling_its_spill_syncs_the_entity_and_sends_no_redraw_packet() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    be.Orientation = "n";
    world.Place(be.Pos, be.Block);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);
    world.Accessor.ClearReceivedCalls();

    ServerTick(be);

    Assert.Equal(20, be.Spill.CellAmount);
    world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(be.Pos, Arg.Any<IPlayer>());
  }

  // Fails when the tap syncs a mold fill as MarkDirty(true): the redraw packet is a same-id exchange that removes and
  // places the hot cell's light on every tick the mold fills.
  [Fact]
  public void A_tap_filling_a_mold_syncs_the_entity_and_sends_no_redraw_packet() {
    var world = NewWorld();
    var be = Tap(world);
    PrimeDrainSpeed(be, 20f);
    var block = TestBlocks.Configure(new Block(), "smex:toolmold-anvil", 60);
    world.Register(block);
    be.AddMold(new ItemStack(block));
    be.PushMetal(40, Metal(world, Iron, 1400f), world.World);
    world.Accessor.ClearReceivedCalls();

    ServerTick(be);

    Assert.Equal(20, be.MoldCurrentUnits);
    world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(be.Pos, Arg.Any<IPlayer>());
  }

  // Fails when the spill's yield is not the floor's it landed on, or a wooden floor is not set alight at the spill.
  [Fact]
  public void The_held_spill_takes_the_yield_of_its_floor_and_a_wooden_floor_burns() {
    var world = NewWorld();
    SpillRig.Register(world);
    world.Place(
      new BlockPos(0, -1, 0),
      TestBlocks.Configure(
        new Block { BlockMaterial = EnumBlockMaterial.Wood },
        "game:planks-oak",
        93
      )
    );
    world.Place(
      new BlockPos(1, -1, 0),
      TestBlocks.Configure(
        new Block { BlockMaterial = EnumBlockMaterial.Wood },
        "game:planks-oak",
        94
      )
    );
    var be = Tap(world);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);

    ServerTick(be);

    Assert.Equal(MoltenSpill.YieldOf(SpillFloor.Burnt), be.SpillYield);
    Assert.Equal(SpillRig.FireId, world.GetBlock(new BlockPos(1, 0, 0)).Id);
  }

  // Fails when a tap standing on a floor that loses a spill drains its metal.
  [Fact]
  public void An_open_tap_standing_on_water_keeps_its_metal() {
    var world = NewWorld();
    SpillRig.Register(world);
    Block water = TestBlocks.Configure(
      new Block { BlockMaterial = EnumBlockMaterial.Water },
      "game:water-still-7",
      971
    );
    water.MatterState = EnumMatterState.Liquid;
    world.Place(new BlockPos(0, -1, 0), water);
    var be = Tap(world);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);

    ServerTick(be);

    Assert.Equal(50, be.CellAmount);
    Assert.Equal(0, be.Spill.CellAmount);
    Assert.False(be.Pouring);
  }

  // Fails when a tap over a floor with little room draws more than lands (mutant: DropToFloor drains DrainSpeed
  // before the pour), or keeps pouring over a full one.
  [Fact]
  public void A_tap_draws_only_what_lands_and_stops_at_a_full_floor() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 2);
    MoltenSpill.Land(
      world.World,
      new BlockPos(0, -1, 0),
      Iron,
      1400f,
      BlockMoltenPuddle.CellCapacity - 10
    );
    var be = Tap(world);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);

    ServerTick(be);
    Assert.Equal(40, be.CellAmount);

    ServerTick(be);
    Assert.Equal(40, be.CellAmount);
    Assert.False(be.Pouring);
  }

  // Fails when the spill takes metal past its capacity, a second metal, or metal onto set metal.
  [Fact]
  public void The_held_spill_takes_only_its_room_of_one_liquid_metal() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    be.Spill.PushMetal(95, Metal(world, Iron, 1600f), world.World);
    be.PushMetal(50, Metal(world, Iron, 1600f), world.World);
    PrimeDrainSpeed(be, 80f);

    ServerTick(be);
    ServerTick(be);

    Assert.Equal(100, be.Spill.CellAmount);
    Assert.Equal(45, be.CellAmount);
    Assert.False(be.Pouring);

    be.Spill.DrainMetal(100);
    be.Spill.PushMetal(
      10,
      Metal(world, "game:ingot-copper", 1300f),
      world.World
    );
    ServerTick(be);

    Assert.Equal(10, be.Spill.CellAmount);
    Assert.Equal(45, be.CellAmount);
  }

  // Fails when the stream's foot stays the floor under the tap and not the held spill's surface, or the tap with no
  // spill room still reads as pouring from a foot.
  [Fact]
  public void The_stream_lands_on_the_held_spills_surface() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);

    Assert.Equal(1f, be.StreamFoot);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);
    ServerTick(be);

    Assert.NotNull(be.StreamFoot);
  }

  // Fails when the held spill's cooling follows the true depth of its units and not the depth its level draws.
  [Fact]
  public void A_held_spill_cools_by_the_depth_its_shape_draws() {
    var cache = (System.Collections.Concurrent.ConcurrentDictionary<
      int,
      PuddleShapes.Entry
    >)
      typeof(PuddleShapes)
        .GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!
        .GetValue(null)!;
    var box = new Cuboidf(0f, 0f, 0f, 16f, 2f, 16f);
    cache[0] = new PuddleShapes.Entry(
      new Shape(),
      [.. Enumerable.Repeat(new[] { box }, PuddleShapes.LevelCount)],
      [.. Enumerable.Repeat(new[] { 0 }, PuddleShapes.LevelCount)]
    );
    try {
      var world = NewWorld();
      SpillRig.Register(world);
      FloorUnderTap(world, 1);
      var be = Tap(world);
      be.PushMetal(50, Metal(world, Iron, 1400f), world.World);
      PrimeDrainSpeed(be, 20f);

      ServerTick(be);
      ServerTick(be);

      Assert.True(be.Spill.CellAmount > 0);
      Assert.Equal(
        MoltenCooling.Rate(1f, CoolingContact.Sand),
        be.Spill.CooldownSpeed,
        2
      );
    } finally {
      cache.TryRemove(0, out _);
    }
  }

  // Fails when a set spill is not chipped out as the floor's share of its bits, or the cell is not left empty.
  [Fact]
  public void A_set_spill_chips_out_as_bits_by_its_floors_yield() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    world.RegisterItem("game:metalbit-iron");
    be.PushMetal(50, Metal(world, Iron, 300f), world.World);
    PrimeDrainSpeed(be, 80f);
    ServerTick(be);
    ServerTick(be);
    var chisel = (IChiselableMolten)be;
    Assert.True(be.Spill.Solidified);
    Assert.True(chisel.HasChiselableContent);
    Assert.True(chisel.CanChiselOut);
    Assert.False(be.SurfaceLiquid);

    ItemStack? drop = chisel.ChiselOut();

    Assert.Equal("game:metalbit-iron", drop!.Collectible.Code.ToString());
    Assert.Equal(7, drop.StackSize);
    Assert.Equal(0, be.Spill.CellAmount);
    Assert.False(chisel.HasChiselableContent);
  }

  // Fails when the tap's own set cell is not chipped before the spill, or a liquid spill can be chipped.
  [Fact]
  public void A_liquid_spill_is_not_chipped_and_the_tap_cell_goes_first() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    be.PushMetal(40, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);
    ServerTick(be);
    var chisel = (IChiselableMolten)be;

    Assert.False(chisel.HasChiselableContent);
    Assert.False(chisel.CanBreakOut);
  }

  // Fails when breaking the tap loses the liquid spill: it reads only the tap's own cell.
  [Fact]
  public void Breaking_the_tap_gives_the_liquid_spill_back_to_the_floor_by_its_charge() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    world.Place(be.Pos, be.Block, be);
    be.PushMetal(40, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 30f);
    ServerTick(be);

    var charges = MoltenSpill.LiquidAt(world.World, [be.Pos]);

    Assert.Equal(2, charges.Count);
    Assert.Equal(new[] { 10, 30 }, charges.Select(c => c.Charge.Units).Order());
  }

  // Fails when the spill's content or its floor yield is lost across a save.
  [Fact]
  public void The_held_spill_round_trips_through_the_tree() {
    var world = NewWorld();
    SpillRig.Register(world);
    world.Place(
      new BlockPos(0, -1, 0),
      TestBlocks.Configure(
        new Block { BlockMaterial = EnumBlockMaterial.Sand },
        "game:sand-granite",
        95
      )
    );
    var be = Tap(world);
    be.PushMetal(40, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 30f);
    ServerTick(be);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var restored = Tap(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(30, restored.Spill.CellAmount);
    Assert.Equal(Iron, restored.Spill.CellMetalType);
    Assert.Equal(MoltenSpill.YieldOf(SpillFloor.Sand), restored.SpillYield);
  }

  // Fails when the tap's surface reading leaves out the spill: a tap whose own cell is empty reads cold.
  [Fact]
  public void A_spill_alone_is_the_taps_surface() {
    var world = NewWorld();
    SpillRig.Register(world);
    FloorUnderTap(world, 1);
    var be = Tap(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 20f);
    Assert.Equal(1400f, be.SurfaceTemperature);

    ServerTick(be);

    Assert.Equal(0, be.CellAmount);
    Assert.Equal(1400f, be.SurfaceTemperature);
    Assert.True(be.SurfaceLiquid);
  }

  private static ItemStack HandTool(string code, EnumTool tool) =>
    new(
      new Item {
        Code = new AssetLocation(code),
        Tool = tool,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );

  private static BlockEntityMoltenCanalTap SetSpillOnPlacedTap(
    TestWorld world,
    float temperature,
    out BlockMoltenCanalTap block
  ) {
    SpillRig.Register(world);
    world.RegisterItem("game:metalbit-iron");
    (block, BlockEntityMoltenCanalTap be) = PlacedTap(world);
    be.PushMetal(50, Metal(world, Iron, temperature), world.World);
    PrimeDrainSpeed(be, 80f);
    ServerTick(be);
    ServerTick(be);
    return be;
  }

  // Fails when the canal block's chisel route reads only the tap's own cell: a chisel and hammer on a tap holding a
  // set spill give nothing.
  [Fact]
  public void A_chisel_and_hammer_clear_a_hard_spill_off_the_tap() {
    var world = NewWorld();
    var be = SetSpillOnPlacedTap(world, 300f, out BlockMoltenCanalTap block);
    TestPlayer player = world.Player("chiseller");
    player.GameMode = EnumGameMode.Creative;
    player.Hold(HandTool("game:chisel-iron", EnumTool.Chisel));
    player.HoldOffHand(HandTool("game:hammer-iron", EnumTool.Hammer));

    Click(world, block, be, player);

    Assert.Equal(0, be.Spill.CellAmount);
    Assert.Equal(
      7,
      Assert
        .Single(
          player
            .Hotbar.Select(s => s.Itemstack)
            .Where(s => s?.Collectible.Code.Path == "metalbit-iron")
        )!
        .StackSize
    );
  }

  // Fails when bits that only partly fit are lost (mutant: TryChisel drops on TryGiveItemstack's false only).
  [Fact]
  public void Chiselled_bits_that_partly_fit_are_given_and_the_rest_dropped() {
    var world = NewWorld();
    var be = SetSpillOnPlacedTap(world, 300f, out BlockMoltenCanalTap block);
    Item bit = world.World.GetItem(new AssetLocation("game:metalbit-iron"));
    bit.MaxStackSize = 64;
    Item stick = world.RegisterItem("game:stick");
    TestPlayer player = world.Player("chiseller");
    player.GameMode = EnumGameMode.Creative;
    player.Hold(HandTool("game:chisel-iron", EnumTool.Chisel));
    player.HoldOffHand(HandTool("game:hammer-iron", EnumTool.Hammer));
    for (int i = 1; i < TestPlayer.HotbarSlots; i++)
      player.Hotbar[i].Itemstack = new ItemStack(stick);
    var held = new ItemStack(bit, 61);
    MoltenMetal.SetTemperature(world.World, held, 300f);
    player.Hotbar[1].Itemstack = held;
    world.Drops.Clear();

    Click(world, block, be, player);

    Assert.Equal(64, player.Hotbar[1].StackSize);
    ItemStack rest = Assert.Single(world.Drops);
    Assert.Equal("game:metalbit-iron", rest.Collectible.Code.ToString());
    Assert.Equal(4, rest.StackSize);
  }

  // Fails when the crowbar cannot break a hot set spill out of the tap.
  [Fact]
  public void A_crowbar_breaks_a_hot_set_spill_off_the_tap() {
    var world = NewWorld();
    var be = SetSpillOnPlacedTap(world, 1000f, out _);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.CanBreakOut);
    Assert.False(chisel.CanChiselOut);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    Assert.True(player.Interact(be.Pos, CrowbarTool.In(world), seconds: 1f));

    (ItemStack drop, _) = Assert.Single(world.Spawns);
    Assert.Equal("game:metalbit-iron", drop.Collectible.Code.ToString());
    Assert.Equal(0, be.Spill.CellAmount);
  }

  // Fails when breaking the tap drops nothing for the set spill, or drops the whole charge and not the floor's share.
  [Fact]
  public void Breaking_a_tap_over_a_set_spill_drops_its_bits() {
    var world = NewWorld();
    var be = SetSpillOnPlacedTap(world, 300f, out BlockMoltenCanalTap block);

    ItemStack[] drops = block.GetDrops(world.World, be.Pos, null);

    ItemStack bits = Assert.Single(
      drops,
      d => d.Collectible.Code.Path == "metalbit-iron"
    );
    Assert.Equal(7, bits.StackSize);
  }

  // Fails when a stream with no floor in reach is drained anyway.
  [Fact]
  public void An_open_tap_over_no_floor_keeps_its_metal() {
    var world = NewWorld();
    SpillRig.Register(world);
    var be = Tap(world);
    be.PushMetal(50, Metal(world, Iron, 1400f), world.World);

    ServerTick(be);

    Assert.Equal(50, be.CellAmount);
    Assert.False(be.Pouring);
  }

  // Fails when the tap's drain loses its wet check: the parked wet ladle fills.
  [Fact]
  public void OnServerTick_does_not_drain_into_a_wet_parked_ladle() {
    var world = ParkWorld();
    world.Register(
      TestBlocks.Configure(
        new BlockShankLadle(),
        "iiex:molten-shankladle-riveted-wet-n",
        80,
        ("construction", "riveted"),
        ("daub", "wet"),
        ("side", "n")
      )
    );
    var (be, _) = TapAtCell(world);
    be.AddLadle(
      new ItemStack(
        world.World.GetBlock(
          new AssetLocation("iiex:molten-shankladle-riveted-wet-n")
        )
      ),
      "n"
    );
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    PrimeDrainSpeed(be, 10f);

    ServerTick(be);

    Assert.Equal(0, be.LadleCurrentUnits);
    Assert.Equal(20, be.CellAmount);
  }

  [Fact]
  public void OnServerTick_will_not_mix_a_different_metal_into_the_ladle() {
    var world = NewWorld();
    var be = Tap(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    be.IsLadle = true;
    // Ladle already holds copper - the iron in the cell must not be drained into it.
    Vessels.Fill(be, "_ladle", Metal(world, "game:ingot-copper", 1100f), 5);
    PrimeDrainSpeed(be, 10f);

    ServerTick(be);

    Assert.Equal(5, be.LadleCurrentUnits); // unchanged
    Assert.Equal(20, be.CellAmount);
  }

  #endregion

  #region Open mold

  // Fails when IsOpenMold drops the check on the one input a case breaks, counts a ladle as a mold,
  // or does not reach the network through IMoltenCell.
  [Theory]
  [InlineData("open", true)]
  [InlineData("absent", false)]
  [InlineData("ladle", false)]
  [InlineData("full", false)]
  [InlineData("hardened", false)]
  [InlineData("solidified", false)]
  public void A_parked_mold_is_open_while_it_has_room_is_liquid(
    string state,
    bool open
  ) {
    var world = NewWorld();
    var be = Tap(world);
    be.IsMold = state != "absent" && state != "ladle";
    be.IsLadle = state == "ladle";
    Vessels.Fill(
      be,
      "_mold",
      Metal(world, Iron, state == "hardened" ? 300f : 1400f),
      state == "full" ? be.MoldMaxUnits : 5
    );
    if (state == "solidified")
      ReflectionHelpers.SetProperty(be, nameof(be.Solidified), true);

    Assert.Equal(open, ((IMoltenCell)be).IsOpenMold);
  }

  #endregion

  #region Cell solidify + chisel-clear

  // The tap's own cell clogs and is chiselled clear like a canal cell.
  [Fact]
  public void A_cold_tap_cell_solidifies_severs_and_can_be_cleared() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron"); // the chiselled-out solid drop
    var be = Tap(world);
    be.PushMetal(20, Metal(world, Iron, 400f), world.World); // below the 1500 melting point

    ReflectionHelpers.Invoke(be, "UpdateThermal", world.World);

    Assert.True(be.Solidified);
    Assert.True(be.IsConnectionBroken()); // clogged -> drops off the run

    Assert.NotNull(be.ClearSolidified()); // chiselled clear
    Assert.False(be.Solidified);
  }

  #endregion

  #region Cooling

  // A large mold parked under the tap, filled at 20 units a tick.
  private static BlockEntityMoltenCanalTap TapCasting(TestWorld world) {
    var be = Tap(world);
    PrimeDrainSpeed(be, 20f);
    var block = TestBlocks.Configure(new Block(), "smex:toolmold-anvil", 60);
    world.Register(block);
    be.AddMold(new ItemStack(block));
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    ServerTick(be);
    Assert.Equal(20, be.MoldCurrentUnits);
    return be;
  }

  // Fails when the mold pool is stamped with the canal rate (CanalCooling.Rate).
  [Fact]
  public void A_tap_cast_hardens_no_later_than_vanillas_tool_mold_poured_by_hand() {
    var world = NewWorld();
    var be = TapCasting(world);
    var hand = MoldCooling.PouredByHand(world, be.MoldMetalContent!, 20);

    var (underTap, byHand) = MoldCooling.TicksToHarden(
      world,
      () => ServerTick(be),
      () => MoltenMetal.IsHardened(world.World, be.MoldMetalContent!),
      hand
    );

    Assert.InRange(byHand, 1, MoldCooling.MaxTicks);
    Assert.InRange(underTap, 1, byHand);
  }

  // Fails when the mold pool is stamped with the canal rate (CanalCooling.Rate).
  [Fact]
  public void A_mold_lifted_from_under_the_tap_keeps_vanillas_mold_rate() {
    var world = NewWorld();
    var be = TapCasting(world);

    var (cast, units) = MoltenContents.Read(
      be.RemoveMold(),
      MoltenContents.MoldUnitsKey,
      world.World
    );

    Assert.Equal(20, units);
    Assert.Equal(
      MoltenMetal.VanillaMoldCooldownSpeed
        * IiexValues.TapMoldCooldownCoefficient,
      ((ITreeAttribute)cast!.Attributes["temperature"]).GetFloat(
        "cooldownSpeed"
      )
    );
  }

  // Fails when the tap's canal pool is stamped with the mold rate.
  [Fact]
  public void The_tap_canal_pool_cools_at_the_canal_rate() {
    var world = NewWorld();
    var be = Tap(world);
    be.PushMetal(20, Metal(world, Iron, 1600f), world.World);

    var (cell, reference) = MoldCooling.CoolBeside(
      world,
      be,
      Iron,
      1600f,
      CanalCooling.Rate,
      120
    );

    Assert.True(reference < 1600f - 10f, $"{reference}");
    Assert.Equal(reference, cell, 1f);
  }

  #endregion

  #region Serialization

  [Fact]
  public void Tap_content_flags_round_trip_through_the_tree() {
    var world = NewWorld();
    var src = Tap(world);
    src.IsLadle = true;
    Vessels.Fill(src, "_ladle", null, 15);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = Tap(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.True(restored.IsLadle);
    Assert.Equal(15, restored.LadleCurrentUnits);
  }

  #endregion

  #region Hand clicks

  internal static (
    BlockMoltenCanalTap Block,
    BlockEntityMoltenCanalTap Be
  ) PlacedTap(TestWorld world) {
    var be = Tap(world);
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      "smex:moltencanaltap-ns",
      3,
      ("type", "tap"),
      ("orientation", "ns")
    );
    world.Place(be.Pos, block, be);
    var ground = TestBlocks.Configure(new Block(), "game:rock-granite", 90);
    ground.SideSolid = new SmallBoolArray(0x3F);
    world.Place(be.Pos.DownCopy(), ground);
    return (block, be);
  }

  internal static ItemStack ToolMold(TestWorld world, string toolType) {
    var block = TestBlocks.Configure(
      new BlockToolMold(),
      $"game:toolmold-{toolType}",
      70,
      ("tooltype", toolType)
    );
    world.Register(block);
    return new ItemStack(block);
  }

  private static bool Click(
    TestWorld world,
    BlockMoltenCanalTap block,
    BlockEntityMoltenCanalTap be,
    TestPlayer player
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = be.Pos }
    );

  // Fails when the tap parks a held large mold only on a sneak click.
  [Fact]
  public void A_plain_click_with_a_large_mold_in_hand_parks_it() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(ToolMold(world, "anvil"));

    Assert.True(Click(world, block, be, player));

    Assert.True(be.IsMold);
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when the size check is dropped and a small mold parks under the tap.
  [Fact]
  public void A_plain_click_with_a_small_mold_in_hand_parks_nothing() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(ToolMold(world, "ingot"));

    Assert.True(Click(world, block, be, player));
    player
      .ServerPlayer!.Received()
      .SendIngameError("iiex-moldtoosmall", null, Arg.Any<object[]>());

    Assert.False(be.HasContent);
  }

  // Fails when a sneak click with a mold in hand still parks it, where the client has placed the mold block.
  [Fact]
  public void A_sneak_click_with_a_mold_in_hand_parks_nothing() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    player.Hold(ToolMold(world, "anvil"));

    Click(world, block, be, player);

    Assert.False(be.HasContent);
  }

  // Fails when the client takes a sneak click on a tap holding nothing, which the server passes on (mutant: the
  // client is answered before the guard, or the guard drops sneak with no content).
  [Fact]
  public void The_client_passes_on_a_sneak_click_on_an_empty_tap() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    player.Hold(ToolMold(world, "anvil"));

    Assert.False(Click(world, block, be, player));
    world.World.Side.Returns(EnumAppSide.Client);
    Assert.False(Click(world, block, be, player));

    be.AddMold(ToolMold(world, "anvil"));
    Assert.True(Click(world, block, be, player));
  }

  // Fails when the client takes a mold held to a tap with nothing under it, which the server passes on (mutant: the
  // guard drops the solid support).
  [Fact]
  public void The_client_passes_on_a_mold_held_to_an_unsupported_tap() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(ToolMold(world, "anvil"));
    var gap = TestBlocks.Configure(new Block(), "game:rock-shale", 91);
    gap.SideSolid = new SmallBoolArray(0);
    world.Place(be.Pos.DownCopy(), gap);

    Assert.False(Click(world, block, be, player));
    world.World.Side.Returns(EnumAppSide.Client);
    Assert.False(Click(world, block, be, player));
  }

  // Fails when the client passes on a mold the server parks or refuses with a message (mutant: the guard passes on
  // every click).
  [Theory]
  [InlineData("anvil")]
  [InlineData("ingot")]
  public void The_client_takes_a_mold_held_to_a_supported_tap(string mold) {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    var player = world.Player();
    player.Hold(ToolMold(world, mold));
    world.World.Side.Returns(EnumAppSide.Client);

    Assert.True(Click(world, block, be, player));
  }

  // Fails when a sneak click with an empty hand stops taking the parked mold off.
  [Fact]
  public void A_sneak_click_with_an_empty_hand_takes_the_mold_off() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    be.AddMold(ToolMold(world, "anvil"));
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;

    Assert.True(Click(world, block, be, player));

    Assert.False(be.HasContent);
  }

  #endregion

  #region Slag in the mold

  internal static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static string SlagDrop =>
    MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString();

  internal static TestWorld SlagWorld() {
    TestWorld world = NewWorld();
    world.RegisterItem(Slag, 720f);
    world.RegisterItem(SlagDrop);
    world.RegisterItem("game:metalbit-iron", 1500f);
    return world;
  }

  internal static void Run(
    TestWorld world,
    BlockEntityMoltenCanalTap be,
    string code,
    int units,
    float temperature
  ) {
    be.PushMetal(units, Metal(world, code, temperature), world.World);
    for (int i = 0; i < 20 && be.CellAmount > 0; i++)
      ServerTick(be);
  }

  private static int Count(TestPlayer player, string code) =>
    player
      .Hotbar.Select(slot => slot.Itemstack)
      .OfType<ItemStack>()
      .Where(st => st.Collectible.Code.ToString() == code)
      .Sum(st => st.StackSize);

  // Fails when the tap's mold drain refuses slag over iron, or the lift leaves the slag out of its drops.
  [Fact]
  public void Iron_then_slag_fills_the_parked_mold_and_set_the_lift_gives_the_empty_mold_bits_and_lumps() {
    var world = SlagWorld();
    var (block, be) = PlacedTap(world);
    be.AddMold(ToolMold(world, "anvil"));

    Run(world, be, Iron, 20, 1400f);
    Run(world, be, Slag, 10, 1200f);

    Assert.Equal(20, be.MoldCurrentUnits);
    Assert.Equal(10, be.MoldSlagUnits);
    Assert.Equal(0, be.CellAmount);
    Assert.True(be.IsRuined);

    MoltenMetal.SetTemperature(world.World, be.MoldMetalContent!, 300f);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    Assert.True(Click(world, block, be, player));

    Assert.False(be.HasContent);
    Assert.Equal(4, Count(player, "game:metalbit-iron"));
    Assert.Equal(2, Count(player, SlagDrop));
    Assert.Equal(1, Count(player, "game:toolmold-anvil"));
  }

  // Fails when the hot-lift check is dropped: the liquid ruined mold comes off the tap.
  [Fact]
  public void A_liquid_ruined_mold_is_refused_on_the_lift_and_nothing_changes() {
    var world = SlagWorld();
    var (block, be) = PlacedTap(world);
    be.AddMold(ToolMold(world, "anvil"));
    Run(world, be, Iron, 20, 1400f);
    Run(world, be, Slag, 10, 1200f);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;

    Assert.True(Click(world, block, be, player));

    Assert.True(be.IsMold);
    Assert.Equal(20, be.MoldCurrentUnits);
    Assert.Equal(10, be.MoldSlagUnits);
    Assert.Equal(0, Count(player, "game:toolmold-anvil"));
  }

  // Fails when slag arriving first no longer ruins the mold, or the iron under it is lost.
  [Fact]
  public void Slag_first_then_iron_ruins_the_parked_mold() {
    var world = SlagWorld();
    var (_, be) = PlacedTap(world);
    be.AddMold(ToolMold(world, "anvil"));

    Run(world, be, Slag, 10, 1200f);
    Assert.True(be.IsRuined);
    Run(world, be, Iron, 20, 1400f);

    Assert.True(be.IsRuined);
    Assert.Equal(20, be.MoldCurrentUnits);
    Assert.Equal(10, be.MoldSlagUnits);
  }

  // Fails when the capacity checks of the mold drain (the held count, the room asked of the bath, the units offered)
  // are all dropped: a full mold takes slag over its iron and the cell loses it.
  [Fact]
  public void A_full_iron_mold_takes_no_slag_from_the_tap() {
    var world = SlagWorld();
    var (_, be) = PlacedTap(world);
    be.AddMold(ToolMold(world, "anvil"));
    for (int i = 0; i < 5; i++)
      Run(world, be, Iron, 20, 1400f);
    Assert.Equal(100, be.MoldCurrentUnits);

    be.PushMetal(10, Metal(world, Slag, 1200f), world.World);
    ServerTick(be);

    Assert.Equal(10, be.CellAmount);
    Assert.Equal(0, be.MoldSlagUnits);
    Assert.False(be.IsRuined);
  }

  // Fails when the tap's state does not carry the slag count, or an old save reads anything but 0.
  [Fact]
  public void The_taps_slag_count_round_trips_and_a_save_without_it_loads_as_iron() {
    var world = SlagWorld();
    var src = Tap(world);
    src.AddMold(ToolMold(world, "anvil"));
    Run(world, src, Iron, 20, 1400f);
    var old = new TreeAttribute();
    src.ToTreeAttributes(old);
    Run(world, src, Slag, 10, 1200f);
    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = Tap(world);
    restored.FromTreeAttributes(tree, world.World);
    var legacy = Tap(world);
    legacy.FromTreeAttributes(old, world.World);

    Assert.Equal(10, restored.MoldSlagUnits);
    Assert.True(restored.IsRuined);
    Assert.Equal(0, legacy.MoldSlagUnits);
    Assert.False(legacy.IsRuined);
  }

  #endregion


  #region Slag in the parked ladle

  private static BlockEntityMoltenCanalTap ParkedEmpty(TestWorld world) {
    var be = Tap(world);
    be.AddLadle(
      new ItemStack(
        world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
      ),
      "n"
    );
    PrimeDrainSpeed(be, 10f);
    return be;
  }

  private static void Drain(
    BlockEntityMoltenCanalTap be,
    TestWorld world,
    string code,
    int units
  ) {
    be.PushMetal(units, Metal(world, code, 1400f), world.World);
    for (int i = 0; i < units / 10; i++)
      ServerTick(be);
  }

  // Fails when the tap drains the slag into a ladle of iron as a second metal, or loses it on the way off the tap
  // (mutants: DrainIntoLadle by the metal alone; RemoveLadle writing no slag); units are conserved.
  [Fact]
  public void Iron_then_slag_drain_into_a_parked_ladle_and_come_off_together() {
    var world = NewWorld();
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    var be = ParkedEmpty(world);

    Drain(be, world, Iron, 20);
    Drain(be, world, slag, 20);

    Assert.Equal((20, 20), (be.LadleCurrentUnits, be.LadleSlagUnits));
    Assert.Equal(0, be.CellAmount);
    ItemStack taken = be.RemoveLadle();
    var (content, units) = MoltenContents.Read(
      taken,
      MoltenContents.BarrelUnitsKey,
      world.World
    );
    Assert.Equal(
      (Iron, 20, 20),
      (
        content!.Collectible.Code.ToString(),
        units,
        BlockShankLadle.SlagOf(taken)
      )
    );
    Assert.Equal(0, be.LadleSlagUnits);
  }

  // Fails when the parked slag is not saved or not adopted from a carried ladle (mutants: the key not written; the
  // key not read).
  [Fact]
  public void The_parked_ladle_s_slag_is_adopted_saved_and_read_out() {
    var world = NewWorld();
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    var be = Tap(world);
    var stack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    BlockShankLadle.Store(stack, Metal(world, Iron, 1400f), 30, 20, null);

    be.AddLadle(stack, "n");
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var reloaded = Tap(world);
    reloaded.FromTreeAttributes(tree, world.World);
    TestLang.Service.ClearReceivedCalls();
    reloaded.GetBlockInfo(null!, new System.Text.StringBuilder());

    Assert.Equal(20, be.LadleSlagUnits);
    Assert.Equal(20, reloaded.LadleSlagUnits);
    TestLang
      .Service.Received(1)
      .Get(
        "iiex:canal-content-slag",
        Arg.Is<object[]>(a => (int)a[1] == 50 && (int)a[5] == 20)
      );
  }

  #endregion

  #region Waiting metal

  private const string Copper = "game:ingot-copper";

  private static BlockEntityMoltenCanalTap TapOver(
    TestWorld world,
    string ladleMetal,
    int ladleUnits,
    string canalMetal
  ) {
    var be = Tap(world);
    var ladleStack = new ItemStack(
      world.World.GetBlock(new AssetLocation("iiex:molten-shankladle"))
    );
    MoltenContents.Write(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      Metal(world, ladleMetal, 1300f),
      ladleUnits
    );
    be.AddLadle(ladleStack, "n");
    be.PushMetalRaw(50, canalMetal, 1300f, world.World);
    TestLang.Service.ClearReceivedCalls();
    be.GetBlockInfo(null!, new System.Text.StringBuilder());
    return be;
  }

  // Fails when the tap names the two metals the wrong way round (mutant: the offered and the held name swapped).
  [Fact]
  public void A_ladle_holding_another_metal_is_named_against_the_canals() {
    TapOver(NewWorld(), Iron, 20, Copper);

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleWaitsCanalLadleMetal,
        Arg.Is<object[]>(a =>
          (string)a[0] == MoltenMetal.DisplayName(Copper)
          && (string)a[1] == MoltenMetal.DisplayName(Iron)
        )
      );
  }

  // Fails when a full ladle of the canal's own metal says nothing (mutant: the full branch dropped).
  [Fact]
  public void A_full_ladle_is_named_against_the_canals_metal() {
    TapOver(NewWorld(), Iron, IiexValues.ShankLadleMaxUnits, Iron);

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleWaitsCanalLadleFull,
        Arg.Is<object[]>(a => (string)a[0] == MoltenMetal.DisplayName(Iron))
      );
  }

  // Fails when a line prints for a ladle that takes the metal (mutant: the lines printed whenever the canal holds metal).
  [Fact]
  public void A_ladle_that_takes_the_canals_metal_prints_no_waiting_line() {
    TapOver(NewWorld(), Iron, 20, Iron);

    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.LadleWaitsCanalLadleMetal, Arg.Any<object[]>());
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.LadleWaitsCanalLadleFull, Arg.Any<object[]>());
  }

  #endregion

  #region Held-block preview

  private static (
    TestWorld World,
    BlockMoltenCanalTap Block,
    BlockEntityMoltenCanalTap Entity
  ) PlacedTap() {
    TestWorld world = NewWorld();
    world.Register(
      TestBlocks.Configure(
        new Block { SideSolid = new SmallBoolArray(0x3F) },
        "game:rock-granite",
        60
      )
    );
    world.Place(
      new BlockPos(0, -1, 0),
      world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    var block = (BlockMoltenCanalTap)
      TestBlocks.Configure(
        CanalShapes.Shaped(new BlockMoltenCanalTap()),
        "iiex:molten-canal-tap-ns",
        61,
        ("type", "tap"),
        ("orientation", "ns")
      );
    var be = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = block,
    };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    foreach (string side in new[] { "n", "e", "s", "w" })
      world.Register(
        TestBlocks.Configure(
          new BlockShankLadle(),
          $"iiex:molten-shankladle-riveted-dried-{side}",
          70 + side[0],
          ("construction", "riveted"),
          ("daub", "dried"),
          ("side", side)
        )
      );
    return (world, block, be);
  }

  private static TestPlayer Holding(
    TestWorld world,
    Block held,
    bool shift = false,
    bool ctrl = false
  ) {
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(held));
    player.Entity.Controls.ShiftKey = shift;
    player.Entity.Controls.CtrlKey = ctrl;
    return player;
  }

  private static Block Ladle(TestWorld world, string daub = "dried") =>
    world.World.GetBlock(
      new AssetLocation($"iiex:molten-shankladle-riveted-{daub}-n")
    );

  // Fails when the tap does not take a held ladle: the preview then draws it across the face and a click
  // parks it in the tap.
  [Fact]
  public void A_tap_takes_a_held_ladle_and_no_other_block() {
    var (world, block, be) = PlacedTap();

    Assert.True(
      block.TakesHeldBlock(
        world.World,
        Holding(world, Ladle(world)).Player,
        be.Pos
      )
    );
    Assert.False(
      block.TakesHeldBlock(
        world.World,
        Holding(
          world,
          world.World.GetBlock(new AssetLocation("game:rock-granite"))
        ).Player,
        be.Pos
      )
    );
  }

  // Fails when a tap already holding a ladle still takes one: the click is refused and the preview shows a
  // ladle that cannot park.
  [Fact]
  public void A_tap_holding_a_ladle_takes_no_second_block() {
    var (world, block, be) = PlacedTap();
    Block ladle = Ladle(world);
    be.AddLadle(new ItemStack(ladle), "n");

    Assert.False(
      block.TakesHeldBlock(world.World, Holding(world, ladle).Player, be.Pos)
    );
  }

  // Fails when Shift is not read: a sneaking click takes the content out or places the block first.
  [Fact]
  public void A_sneaking_player_is_not_taken_by_the_tap() {
    var (world, block, be) = PlacedTap();

    Assert.False(
      block.TakesHeldBlock(
        world.World,
        Holding(world, Ladle(world), shift: true).Player,
        be.Pos
      )
    );
  }

  // Fails when Ctrl is read: a Ctrl click parks the ladle like a plain one.
  [Fact]
  public void A_ctrl_click_is_taken_by_the_tap() {
    var (world, block, be) = PlacedTap();

    Assert.True(
      block.TakesHeldBlock(
        world.World,
        Holding(world, Ladle(world), ctrl: true).Player,
        be.Pos
      )
    );
  }

  // Fails when the support below is not read: the click refuses a tap on air and the preview shows the park.
  [Fact]
  public void A_tap_over_no_support_takes_no_block() {
    var (world, block, be) = PlacedTap();
    world.Place(
      new BlockPos(0, -1, 0),
      TestBlocks.Configure(
        new Block { SideSolid = new SmallBoolArray(0) },
        "game:soil-none",
        62
      )
    );

    Assert.False(
      block.TakesHeldBlock(
        world.World,
        Holding(world, Ladle(world)).Player,
        be.Pos
      )
    );
  }

  private static BlockSelection LookedFromEast(
    BlockEntityMoltenCanalTap be,
    TestPlayer player
  ) {
    player.Entity.Pos.SetPos(be.Pos.X + 5.5, be.Pos.Y + 0.5, be.Pos.Z + 0.5);
    player.Entity.LocalEyePos = new Vec3d(0, 0, 0);
    return new BlockSelection {
      Position = be.Pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };
  }

  // Fails when the pose is the ladle as held, or its side is not the one a click parks it with: the held
  // ladle is the -n variant and the player stands east, so it turns west.
  [Fact]
  public void A_held_ladle_previews_parked_in_the_tap_cell_turned_toward_the_player() {
    var (world, block, be) = PlacedTap();
    TestPlayer player = Holding(world, Ladle(world));
    LookedFromEast(be, player);
    var aimed = new BlockSelection {
      Position = be.Pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

    var pose = block.ParkedPose(world.World, player.Player, aimed);

    Assert.Equal(be.Pos, pose!.Value.Cell);
    Assert.Equal("w", BlockShankLadle.SideOf(pose.Value.Placed));
    Assert.Null(pose.Value.Refusal);
  }

  // Fails when the refusal is dropped: the ghost fits where the click says the ladle is wet.
  [Fact]
  public void A_wet_ladle_previews_refused() {
    var (world, block, be) = PlacedTap();
    foreach (string side in new[] { "n", "e", "s", "w" })
      world.Register(
        TestBlocks.Configure(
          new BlockShankLadle(),
          $"iiex:molten-shankladle-riveted-wet-{side}",
          90 + side[0],
          ("construction", "riveted"),
          ("daub", "wet"),
          ("side", side)
        )
      );
    TestPlayer player = Holding(world, Ladle(world, "wet"));
    BlockSelection aimed = LookedFromEast(be, player);

    var pose = block.ParkedPose(world.World, player.Player, aimed);

    Assert.Equal("game:ingameerror-iiex-ladlewet", pose!.Value.Refusal);
  }

  // Fails when the shank cell is not asked: the ghost fits where the click says the cell behind is taken.
  [Fact]
  public void A_ladle_whose_shank_cell_is_blocked_previews_refused() {
    var (world, block, be) = PlacedTap();
    TestPlayer player = Holding(world, Ladle(world));
    BlockSelection aimed = LookedFromEast(be, player);
    Assert.Null(
      block.ParkedPose(world.World, player.Player, aimed)!.Value.Refusal
    );
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      world.Place(
        be.Pos.AddCopy(face),
        world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );

    var pose = block.ParkedPose(world.World, player.Player, aimed);

    Assert.Equal("game:ingameerror-iiex-ladlenoroom", pose!.Value.Refusal);
  }

  // Fails when the ghost fits where the click says the shank's cell is another player's.
  [Fact]
  public void A_ladle_whose_shank_cell_is_claimed_previews_refused() {
    var (world, block, be) = PlacedTap();
    TestPlayer player = Holding(world, Ladle(world));
    BlockSelection aimed = LookedFromEast(be, player);
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      ClaimCell(world, be.Pos.AddCopy(face));

    var pose = block.ParkedPose(world.World, player.Player, aimed);

    Assert.Equal("game:ingameerror-iiex-ladlenoroom", pose!.Value.Refusal);
  }

  #endregion

  #region Client side

  // Fails when a Ctrl click with an empty hand does anything on the tap, as the removed pour toggle did.
  [Fact]
  public void A_ctrl_click_with_an_empty_hand_does_nothing() {
    var world = NewWorld();
    var (block, be) = PlacedTap(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    var player = world.Player();
    player.Entity.Controls.CtrlKey = true;

    Assert.False(Click(world, block, be, player));

    Assert.Equal(20, be.CellAmount);
    Assert.False(be.IsConnectionBroken());
  }

  // Fails when the spill line under a tap prints a figure for cold metal (mutant: the temperature back to ExMeasure).
  [Fact]
  public void A_cold_spill_reads_cold_and_no_figure() {
    TestLang.Init();
    var world = NewWorld();
    var be = Tap(world);
    be.Spill.PushMetalRaw(10, Iron, 15f, world.World);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(null!, new System.Text.StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        "iiex:canal-content2",
        Arg.Is<object[]>(a => (string)a[4] == "exlib:metalstate-cold")
      );
  }

  #endregion
}
