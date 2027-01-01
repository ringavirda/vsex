using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What breaking a molten holder gives: liquid metal never turns into bits (a ladle drops
/// none, a break spills it), and a set casting gives what its shake-out gives.</summary>
public class MoltenHolderBreakTests {
  private const string Iron = "game:ingot-iron";
  private static readonly BlockPos Spot = new(16, 16, 16, 0);

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:metalbit-iron");
    RegisterFiller(world);
    return world;
  }

  private static void RegisterFiller(TestWorld world) {
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      81
    );
    ReflectionHelpers.SetField(filler, "api", world.Api);
    world.Register(filler);
  }

  private static BlockEntityShankLadle FilledLadle(
    TestWorld world,
    float temp,
    out BlockShankLadle block
  ) {
    block = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      50,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    var be = new BlockEntityShankLadle { Pos = Spot, Block = block };
    world.Place(Spot, block, be);
    world.Attach(be);
    int amount = 40;
    be.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    be.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, Iron, temp)!,
      ref amount,
      temp
    );
    return be;
  }

  // Fails when GetMetalDrops drops bits for a charge that has not set.
  [Fact]
  public void ShankLadle_LiquidBreakDropsNoBits() {
    var world = NewWorld();
    BlockEntityShankLadle liquid = FilledLadle(world, 1600f, out _);
    Assert.Empty(liquid.GetMetalDrops());

    BlockEntityShankLadle set = FilledLadle(world, 300f, out _);
    Assert.NotEmpty(set.GetMetalDrops());
  }

  // Fails when the ladle's SurfaceLiquid is back on !IsHardened: iron at half its melting point spills instead of dropping bits.
  [Fact]
  public void ShankLadle_BreakBelowTheMeltingPointDropsBitsAndSpillsNothing() {
    var world = NewWorld();
    BlockEntityShankLadle be = FilledLadle(
      world,
      750f,
      out BlockShankLadle block
    );
    Assert.False(be.SurfaceLiquid);
    Assert.False(be.IsHardened);
    ItemStack[] drops = be.GetMetalDrops();
    Assert.Single(drops);
    Assert.Equal(40 / 5, drops[0].StackSize);
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.DoesNotContain(
      BlockMoltenPuddle.PuddleCode.ToString(),
      world.GetBlock(Spot).Code.ToString()
    );
  }

  // Fails when the ladle's break does not land the liquid it held.
  [Fact]
  public void ShankLadle_LiquidBreakSpillsOnAnIronFloor() {
    var world = NewWorld();
    world.RegisterBlockEntityFactory(
      "iiex.BlockEntityMoltenPuddle",
      () => PuddleEntity()
    );
    Block puddle = TestBlocks.Configure(
      new BlockMoltenPuddle(),
      BlockMoltenPuddle.PuddleCode.ToString(),
      960
    );
    puddle.EntityClass = "iiex.BlockEntityMoltenPuddle";
    world.Register(puddle);
    world.Place(Spot.DownCopy(), SpillRig.CastFloor(961));
    BlockEntityShankLadle be = FilledLadle(
      world,
      1600f,
      out BlockShankLadle block
    );
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Equal(
      BlockMoltenPuddle.PuddleCode.ToString(),
      world.GetBlock(Spot).Code.ToString()
    );
    Assert.Equal(
      be.CurrentUnitAmount,
      world
        .GetBlockEntity(Spot)!
        .GetBehavior<BEBehaviorMoltenCell>()!
        .CellAmount
    );
  }

  // Fails when a refused break sizzles or takes the charge (mutant: the sizzle ahead of the base call, or the
  // BlockBreak.Stands line of BlockShankLadle out).
  [Fact]
  public void ShankLadle_RefusedBreakKeepsTheLiquid() {
    var world = NewWorld();
    SpillRig.Register(world);
    world.Place(Spot.DownCopy(), SpillRig.CastFloor(961));
    BlockEntityShankLadle be = FilledLadle(
      world,
      1600f,
      out BlockShankLadle block
    );
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    var refusal = new BreakRefusal(block);
    block.BlockBehaviors = [refusal];
    block.CollectibleBehaviors = [refusal];
    int Sounds() =>
      world
        .World.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");
    int before = Sounds();

    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(before, Sounds());
    Assert.Equal(40, be.CurrentUnitAmount);
    Assert.Empty(world.Drops);
    Assert.Same(block, world.GetBlock(Spot));

    block.BlockBehaviors = [];
    block.CollectibleBehaviors = [];
    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.True(Sounds() > before);
    Assert.IsType<BlockMoltenPuddle>(world.GetBlock(Spot));
  }

  // Fails when a liquid ladle breaks and the slag floating on its metal is not landed (mutant: the slag spill dropped).
  [Fact]
  public void ShankLadle_LiquidBreakLandsTheSlagBesideTheMetal() {
    var world = NewWorld();
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    foreach (
      Block kind in new[]
      {
        BlockMoltenPuddle.PuddleCode,
        BlockMoltenPuddle.HeapCode,
      }.Select(
        (code, i) =>
          TestBlocks.Configure(
            new BlockMoltenPuddle(),
            code.ToString(),
            960 + i
          )
      )
    ) {
      kind.EntityClass = "iiex.BlockEntityMoltenPuddle";
      world.Register(kind);
    }
    world.RegisterBlockEntityFactory(
      "iiex.BlockEntityMoltenPuddle",
      () => PuddleEntity()
    );
    Block floor = SpillRig.CastFloor(970);
    world.Place(Spot.DownCopy(), floor);
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      world.Place(Spot.AddCopy(face).DownCopy(), floor);
    BlockEntityShankLadle be = FilledLadle(
      world,
      1600f,
      out BlockShankLadle block
    );
    int amount = 20;
    be.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    be.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, slag, 1600f)!,
      ref amount,
      1600f
    );
    Assert.Equal(20, be.SlagUnits);
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    block.OnBlockBroken(world.World, Spot, player.Player);

    int Cell(BlockPos pos) =>
      world.GetBlockEntity(pos)?.GetBehavior<BEBehaviorMoltenCell>() is { } cell
        ? cell.CellAmount + cell.SlagAmount
        : 0;
    Assert.Equal(40, Cell(Spot));
    Assert.Equal(
      20,
      BlockFacing.HORIZONTALS.Sum(face =>
        world.GetBlock(Spot.AddCopy(face)).Code.ToString()
        == BlockMoltenPuddle.HeapCode.ToString()
          ? Cell(Spot.AddCopy(face))
          : 0
      )
    );
  }

  private static BlockEntityMoltenPuddle PuddleEntity() {
    var be = new BlockEntityMoltenPuddle();
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(
      null,
      null,
      new JsonObject(
        JToken.Parse($$"""{ "capacity": {{BlockMoltenPuddle.CellCapacity}} }""")
      )
    );
    return be;
  }

  private static BEBehaviorMoltenCell AddCell(BlockEntity be, string key) {
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(
      null,
      null,
      new JsonObject(
        JToken.Parse($$"""{ "key": "{{key}}", "solidifies": true }""")
      )
    );
    return cell;
  }

  // Fails when SurfaceLiquid of the tap ignores what is parked under it, or counts set metal liquid.
  [Theory]
  [InlineData("tap-ladle", 1600f, true)]
  [InlineData("tap-ladle", 750f, false)]
  [InlineData("tap-ladle", 300f, false)]
  [InlineData("tap-mold", 1600f, true)]
  [InlineData("tap-mold", 300f, false)]
  public void Holder_SurfaceLiquidFollowsWhatIsParked(
    string kind,
    float temp,
    bool liquid
  ) {
    var world = NewWorld();
    var be = new BlockEntityMoltenCanalTap { Pos = Spot };
    be.Block = TestBlocks.Configure(
      new Block(),
      "iiex:moltencanal-parked",
      3,
      ("type", "tap")
    );
    world.Attach(be);
    Assert.False(be.SurfaceLiquid);

    ItemStack metal = MoltenMetal.CreateStack(world.World, Iron, temp)!;
    if (kind == "tap-ladle") {
      be.IsLadle = true;
      Vessels.Fill(be, "_ladle", metal, 20);
    } else {
      be.IsMold = true;
      Vessels.Fill(be, "_mold", metal, 20);
    }

    Assert.Equal(liquid, be.SurfaceLiquid);
  }

  // Fails when the tap's SurfaceLiquid reads a parked ladle as liquid below its melting point (back on !IsHardened).
  [Fact]
  public void ParkedLadle_BelowTheMeltingPointIsNotHeldBackByTheBreakGuard() {
    var world = NewWorld();
    var tap = new BlockEntityMoltenCanalTap { Pos = Spot };
    tap.Block = TestBlocks.Configure(
      new Block(),
      "iiex:moltencanal-parked",
      3,
      ("type", "tap")
    );
    world.Attach(tap);
    tap.IsLadle = true;
    Vessels.Fill(
      tap,
      "_ladle",
      MoltenMetal.CreateStack(world.World, Iron, 750f)!,
      20
    );

    Assert.False(MoltenBreakGuard.HoldsLiquid(tap));
    Assert.False(tap.SurfaceLiquid);
  }

  // Fails when BreakHarvest of a flask does not give the part of a set casting, or gives it while liquid.
  [Theory]
  [InlineData("small")]
  [InlineData("floor")]
  [InlineData("long")]
  public void Cell_SetCastingBreakGivesItsShakeOut(string flask) {
    string size = flask + "flask";
    CastingCellScenes Rig() =>
      flask switch {
        "floor" => CastingCellScenes.RammedFullFloorFlask(),
        "long" => CastingCellScenes.RammedFullLongFlask(),
        _ => CastingCellScenes.RammedFull(),
      };
    CastingCellScenes Poured(CastingCellScenes rig) {
      RegisterFiller(rig.World);
      rig.Interact(
        rig.PatternStack("castgearblankpinion", size: size, capacity: 100)
      );
      return rig.Pour(100, 1200f);
    }
    var set = Poured(Rig());
    set.CoolToHardened();
    set.Cell.Block.OnBlockBroken(set.World.World, set.Cell.Pos, set.Player);
    Assert.Equal(
      1,
      set.Harvested.Where(s =>
          s.Collectible.Code.ToString() == "iiex:cast-castgearblankpinion"
        )
        .Sum(s => s.StackSize)
    );

    var liquid = Poured(Rig());
    liquid.Cell.Block.OnBlockBroken(
      liquid.World.World,
      liquid.Cell.Pos,
      liquid.Player
    );
    Assert.Empty(liquid.Harvested);
  }

  // Fails when BreakHarvest of the bed gives nothing for a set cell.
  [Fact]
  public void Bed_SetCellBreakGivesBits() {
    var world = NewWorld();
    var block = TestBlocks.Configure(
      new BlockSandCastingBed { Attributes = ShippedAttributes.SandBed },
      "iiex:casting-bed-fire-n",
      54,
      ("side", "n")
    );
    var bed = new BlockEntitySandCastingBed();
    world.Place(Spot, block, bed);
    world.Attach(bed);
    BEBehaviorMoltenCell cell = AddCell(bed, "bed_");
    cell.PushMetalRaw(100, Iron, 20f, world.World);
    cell.UpdateThermal(world.World);
    Assert.True(cell.Solidified);

    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Equal(20, world.Drops.Single().StackSize);
    Assert.Equal(0, world.GetBlock(Spot).Id);
  }

  // Fails when BreakHarvest loops only the principal cell, or reads every mould as sand: the pig mould on a
  // footprint cell then gives no pig.
  [Fact]
  public void Bed_FootprintMouldBreakGivesPigs() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.RegisterItem(BlockEntitySandCastingBed.PigIronCode, 1500f);
    world.RegisterItem("iiex:pig");
    world.RegisterItem("iiex:metalchunk-pigiron");
    world.RegisterItem("iiex:metalbit-pigiron");
    world.RegisterItem("game:burnedbrick-black");
    world.RegisterItem("iiex:greensand");
    world.RegisterItem("game:metalbit-iron");
    world.Register(
      TestBlocks.Configure(
        new Block(),
        "game:sand-andesite",
        9091,
        ("rock", "andesite")
      )
    );
    BlockSandCastingBed block = SandBedBoxesTests.PlaceBed(world, 0, 3);
    BlockPos origin = SandBedBoxesTests.Origin;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          world
            .GetBlockEntity(origin)!
            .GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).StoredWildCards["rock"] = "andesite";
    var bed = (BlockEntitySandCastingBed)world.GetBlockEntity(origin)!;
    (BlockPos mouldPos, BedSlot slot) = block
      .SlotCells(origin)
      .First(c => c.Value.IsMold);
    Assert.NotEqual(origin, mouldPos);
    Assert.True(bed.Carve(slot, BedSlotState.Mold));
    BEBehaviorMoltenCell cell = world
      .GetBlockEntity(mouldPos)!
      .GetBehavior<BEBehaviorMoltenCell>()!;
    cell.PushMetalRaw(
      ItemPig.PigUnits,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      world.World
    );
    cell.UpdateThermal(world.World);
    Assert.True(cell.Solidified);

    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    block.OnBlockBroken(world.World, origin, player.Player);

    ItemStack chunks = Assert.Single(
      world.Drops,
      d => d.Collectible.Code.ToString() == "iiex:metalchunk-pigiron"
    );
    Assert.Equal(ItemPig.PigUnits / ItemPig.ChunkUnits, chunks.StackSize);
    Assert.Equal(0, world.GetBlock(origin).Id);
  }
}
