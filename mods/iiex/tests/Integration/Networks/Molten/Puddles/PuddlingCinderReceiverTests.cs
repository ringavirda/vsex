using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What each molten receiver does with puddling cinder: kept apart from common slag, and given back as one
/// tap cinder to every 75 units a holder has.</summary>
[Collection(LangCollection.Name)] // one test clears the process-wide metal registry
public class PuddlingCinderReceiverTests {
  private const string Iron = "game:ingot-iron";
  private const string Cinder = CinderMetal.Code;

  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    CinderMetal.Register(world);
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(Slag, 720f);
    return world;
  }

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    MoltenMetal.CreateStack(world.World, code, temp)!;

  private static string CodeOf(ItemStack stack) =>
    stack.Collectible.Code.ToString();

  private static (string Code, int Count)[] Of(IEnumerable<ItemStack> stacks) =>
    stacks.Select(s => (CodeOf(s), s.StackSize)).ToArray();

  #region Canal and moulds

  private static BlockEntityMoltenCanalStart Start(TestWorld world) {
    var be = new BlockEntityMoltenCanalStart {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-canal-start-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    return be;
  }

  private static int Pour(
    TestWorld world,
    BlockEntityMoltenCanalStart start,
    string code,
    int units,
    float temp
  ) {
    int left = units;
    start.ReceiveLiquidMetal(Metal(world, code, temp), ref left, temp);
    return units - left;
  }

  [Fact]
  public void A_canal_start_keeps_cinder_apart_from_slag_and_gives_it_back_by_the_heat() {
    var world = NewWorld();
    var cinder = Start(world);
    var slag = Start(world);
    Assert.Equal(150, Pour(world, cinder, Cinder, 150, 300f));
    Assert.Equal(20, Pour(world, slag, Slag, 20, 1300f));

    Assert.False(cinder.CanReceive(Metal(world, Slag, 1300f)));
    Assert.False(slag.CanReceive(Metal(world, Cinder, 1300f)));

    cinder.UpdateThermal(world.World);
    ItemStack back = cinder.GetSolidifiedDrop(world.World)!;
    Assert.Equal((Cinder, 2), (CodeOf(back), back.StackSize));
  }

  [Theory]
  [InlineData(150, 2)]
  [InlineData(74, 0)]
  public void A_sand_bed_gives_cinder_back_as_cinder_and_no_slag_brick(
    int units,
    int count
  ) {
    var world = NewWorld();
    world.RegisterItem("iiex:slagbrick");
    var bed = new BlockEntitySandCastingBed { Api = world.Api };

    var harvest = bed.BuildHarvest(units, BedSlotState.Mold, Cinder, 900f);

    (string, int)[] expected = count == 0 ? [] : [(Cinder, count)];
    Assert.Equal(expected, Of(harvest));
  }

  [Fact]
  public void A_sand_station_shakes_cinder_out_as_tap_cinder() {
    var scene = CastingCellScenes.RammedFull();
    CinderMetal.Register(scene.World);
    scene.Interact(scene.ShippedPatternStack("castcanalplate"));
    scene.PourUntilFull(1500f, Cinder);
    Assert.Equal(
      120,
      scene.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount
    );

    scene.CoolToHardened();
    scene.InteractEmptyHanded();

    Assert.Equal([(Cinder, 1)], Of(scene.Harvested));
  }

  private static BlockEntityMoltenCanalTap PlacedTap(
    TestWorld world,
    out BlockMoltenCanalTap block
  ) {
    block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      "iiex:molten-canal-tap-ns",
      4,
      ("type", "tap"),
      ("orientation", "ns")
    );
    var be = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = block,
    };
    world.Attach(be);
    world.Place(be.Pos, block, be);
    world.Place(
      be.Pos.DownCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 5)
    );
    return be;
  }

  [Fact]
  public void A_tap_mould_of_cinder_is_ruined_and_lifts_as_tap_cinder() {
    var world = NewWorld();
    var be = PlacedTap(world, out var block);
    var mould = TestBlocks.Configure(new Block(), "game:toolmold-anvil", 60);
    world.Register(mould);
    var stack = new ItemStack(mould);
    MoltenContents.Write(
      stack,
      MoltenContents.MoldUnitsKey,
      Metal(world, Cinder, 1300f),
      80
    );
    be.AddMold(stack);
    Assert.True(be.IsRuined);

    MoltenMetal.SetTemperature(world.World, be.MoldMetalContent!, 300f);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    Assert.True(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = be.Pos }
      )
    );

    Assert.False(be.IsMold);
    Assert.Equal(
      [(Cinder, 1), ("game:toolmold-anvil", 1)],
      Of(player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>())
        .OrderBy(s => s.Code == Cinder ? 0 : 1)
    );
  }

  [Fact]
  public void A_cast_mould_takes_iron_and_refuses_cinder() {
    var world = NewWorld();
    BlockCastMold block = TestBlocks.Configure(
      new BlockCastMold(),
      "iiex:casting-mold-ingot",
      920
    );
    block.Attributes = ShippedAttributes.IngotMold;
    var mould = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = block,
    };
    world.Place(mould.Pos, block, mould);
    world.Attach(mould);

    Assert.True(mould.CanReceive(Metal(world, Iron, 1500f)));
    Assert.False(mould.CanReceive(Metal(world, Cinder, 1300f)));
  }

  #endregion

  #region Floor spill

  [Fact]
  public void Spilt_cinder_lies_as_a_heap_and_gives_back_the_whole_amount() {
    var world = NewWorld();
    SpillRig.Register(world);
    var spot = new BlockPos(16, 16, 16, 0);
    world.Place(spot.DownCopy(), SpillRig.CastFloor(70));

    MoltenSpill.Land(world.World, spot, Cinder, 1300f, 80);

    Assert.Equal(SpillRig.HeapId, world.Accessor.GetBlock(spot).Id);
    var cell = world
      .Accessor.GetBlockEntity(spot)!
      .GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.Equal(80, cell.CellAmount);
    ItemStack drop = cell.GetSpillRecoveryDrop(world.World, 0.75f)!;
    Assert.Equal((Cinder, 1), (CodeOf(drop), drop.StackSize));
  }

  #endregion

  #region Ladles

  private static BlockEntityLadle StaticLadle(TestWorld world) {
    var be = new BlockEntityLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:molten-ladle-n", 60),
    };
    world.Attach(be);
    RccFake.Complete(be);
    return be;
  }

  [Fact]
  public void A_static_ladle_of_slag_names_cinder_as_another_metal() {
    var world = NewWorld();
    var be = StaticLadle(world);
    be.Receive(Metal(world, Slag, 1300f), 100, 1300f);

    Assert.Equal(IiexLang.LadleWaitsLaunderMetal, be.RefusalKey(Cinder));
    Assert.Equal(0, be.Receive(Metal(world, Cinder, 1300f), 10, 1300f));
  }

  [Fact]
  public void A_broken_static_ladle_gives_its_cinder_by_the_heat() {
    var world = NewWorld();
    var be = StaticLadle(world);
    be.Receive(Metal(world, Cinder, 1300f), 150, 1300f);

    Assert.Equal([(Cinder, 2)], Of(be.BreakRecovery()));
  }

  private static BlockShankLadle HeldBlock() =>
    TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      61,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );

  [Theory]
  [InlineData("slag")]
  [InlineData("iron")]
  [InlineData("cinder")]
  public void A_ladle_in_the_hand_never_mixes_cinder(string held) {
    var world = NewWorld();
    var block = HeldBlock();
    var vessel = new ItemStack(block);
    string first = held switch {
      "slag" => Slag,
      "iron" => Iron,
      _ => Cinder,
    };
    string second = first == Cinder ? Slag : Cinder;
    Assert.Equal(
      100,
      block.FillHeld(world.World, vessel, Metal(world, first, 1600f), 100)
    );

    int taken = block.FillHeld(
      world.World,
      vessel,
      Metal(world, second, 1600f),
      50
    );

    Assert.Equal(0, taken);
    var (content, units) = MoltenContents.Read(
      vessel,
      MoltenContents.BarrelUnitsKey,
      world.World
    );
    Assert.Equal((first, 100), (CodeOf(content!), units));
  }

  private static BlockEntityShankLadle ShankLadle(TestWorld world) {
    var be = new BlockEntityShankLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = HeldBlock(),
    };
    world.Attach(be);
    be.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    return be;
  }

  private static int Offer(
    TestWorld world,
    BlockEntityShankLadle ladle,
    ItemStack metal,
    int units
  ) {
    int left = units;
    ladle.ReceiveLiquidMetal(metal, ref left, 1300f);
    return units - left;
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_placed_shank_ladle_never_mixes_cinder_and_slag(bool cinderHeld) {
    var world = NewWorld();
    var ladle = ShankLadle(world);
    string first = cinderHeld ? Cinder : Slag;
    string second = cinderHeld ? Slag : Cinder;
    Offer(world, ladle, Metal(world, first, 1300f), 100);

    Assert.False(ladle.CanReceive(Metal(world, second, 1300f)));
    Assert.Equal(0, Offer(world, ladle, Metal(world, second, 1300f), 50));
    Assert.Equal(100, ladle.CurrentUnitAmount);
  }

  [Fact]
  public void A_parked_slag_ladle_under_a_cinder_canal_is_named_as_another_metal() {
    var world = NewWorld();
    var parked = TestBlocks.Configure(
      new Block(),
      "iiex:molten-shankladle",
      50
    );
    world.Register(parked);
    world.Filler.EntityClass = "StructureFiller";
    world.RegisterBlockEntityFactory(
      "StructureFiller",
      () => new BlockEntityStructureFiller()
    );
    world.Register(world.Filler);
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-canal-tap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(tap);
    var ladle = new ItemStack(parked);
    MoltenContents.Write(
      ladle,
      MoltenContents.BarrelUnitsKey,
      Metal(world, Slag, 1300f),
      20
    );
    tap.AddLadle(ladle, "n");
    tap.PushMetalRaw(50, Cinder, 1300f, world.World);
    TestLang.Service.ClearReceivedCalls();

    tap.GetBlockInfo(null!, new System.Text.StringBuilder());

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleWaitsCanalLadleMetal,
        Arg.Is<object[]>(a =>
          (string)a[0] == MoltenMetal.DisplayName(Cinder)
          && (string)a[1] == MoltenMetal.DisplayName(Slag)
        )
      );
  }

  #endregion

  #region Old saves and reloads

  private static ItemStack MarkedSlag(TestWorld world) {
    ItemStack stack = Metal(world, Slag, 1300f);
    stack.Attributes.SetBool("cinder", true);
    return stack;
  }

  [Fact]
  public void A_carried_ladle_of_marked_slag_reads_as_cinder() {
    var world = NewWorld();
    var vessel = new ItemStack(HeldBlock());
    MoltenContents.Write(
      vessel,
      MoltenContents.BarrelUnitsKey,
      MarkedSlag(world),
      150
    );

    var (content, units) = MoltenContents.Read(
      vessel,
      MoltenContents.BarrelUnitsKey,
      world.World
    );

    Assert.Equal((Cinder, 150), (CodeOf(content!), units));
    Assert.False(content!.Attributes.HasAttribute("cinder"));
  }

  [Fact]
  public void A_placed_ladle_of_marked_slag_loads_as_cinder() {
    var world = NewWorld();
    var saved = ShankLadle(world);
    Offer(world, saved, MarkedSlag(world), 100);
    var tree = new TreeAttribute();
    saved.ToTreeAttributes(tree);

    var loaded = ShankLadle(world);
    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(Cinder, CodeOf(loaded.MetalContent!));
    Assert.Equal(100, loaded.CurrentUnitAmount);
    Assert.False(loaded.MetalContent!.Attributes.HasAttribute("cinder"));
  }

  [Fact]
  public void The_cinder_rate_outlives_a_catalogue_reload() {
    var world = NewWorld();
    List<MetalDef> catalogue = [.. MetalRegistry.All];
    MetalRegistry.Clear();
    // A method group would register them under the runtime's assembly, and the next registration would warn.
    foreach (MetalDef def in catalogue)
      MetalRegistry.Register(def);

    ItemStack back = MoltenChisel.BuildRecovery(
      world.World,
      new AssetLocation(Cinder),
      300f,
      150
    )!;

    Assert.Equal((Cinder, 2), (CodeOf(back), back.StackSize));
  }

  #endregion
}
