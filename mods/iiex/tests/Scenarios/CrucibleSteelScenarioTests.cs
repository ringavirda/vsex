using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Bituminous coal to a crucible-steel ingot, through every machine in the chain, on their own real footprints and ticks.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CrucibleSteelScenarioTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private const string Bituminous = "game:ore-bituminouscoal";
  private const string Coke = "game:coke";
  private const string CrucibleIngot = "iiex:ingot-cruciblesteel";

  /// <summary>Walked courses, 1 m each over the drawn stack, from which the stack draws the crucible's need.</summary>
  private const int WalkedCoursesToMelt = 8;

  /// <summary>
  /// A crucible furnace stood facing north, with a real hearth, a shut vanilla damper door, and
  /// <paramref name="courses"/> of chimney built over its drawn stack base.
  /// </summary>
  private sealed class Scene {
    public readonly BlockEntityCrucibleFurnace Furnace;
    public readonly BlockEntityCrucibleHearth Hearth;
    public readonly BlockPos Damper;
    public readonly StructureRig Rig;

    public Scene(int courses) {
      Furnace = new BlockEntityCrucibleFurnace();
      Rig = Stand(
        Furnace,
        BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
        Anchor,
        "iiex:furnace-cruciblecore-tier1",
        "north"
      );
      SeatCrucibleHearth(Rig, Furnace, unitsPerCell: 0);
      Hearth = Furnace.Hearth!;

      Rig.World.RegisterItem(Coke);
      Rig.World.RegisterItem(BlisterBreaking.ChunkCode);
      Rig.World.RegisterItem(BlisterBreaking.BitCode);
      Rig.World.RegisterItem(CrucibleIngot, 1600f);
      Rig.World.Register(
        TestBlocks.Configure(
          new BlockSteelCrucible(),
          "iiex:steelcrucible-burned",
          910,
          ("type", "burned")
        )
      );
      Rig.World.Register(
        TestBlocks.Configure(
          new BlockSteelCruciblePour(),
          "iiex:steelcrucible-smelted",
          911,
          ("type", "smelted")
        )
      );

      Damper = HangDamperDoor(Rig, Furnace, open: false);

      Build(courses);
    }

    /// <summary>Lays <paramref name="courses"/> brick rings over the drawn stack base.</summary>
    public void Build(int courses) {
      var brick = TestBlocks.Configure(
        new Block(),
        "game:brickcourse-four-running-black",
        907
      );
      BlockPos above = Furnace
        .CellsWithRole(FurnaceCellRoles.Flue)
        .Aggregate((a, b) => b.Y > a.Y ? b : a)
        .UpCopy();

      for (int i = 0; i < courses; i++) {
        foreach (BlockFacing side in BlockFacing.HORIZONTALS)
          Rig.World.Place(above.AddCopy(side), brick);
        above = above.UpCopy();
      }
    }

    /// <summary>Charges the hearth's bed with <paramref name="units"/> of fuel per cell and holds a flame to it.</summary>
    public void Fuel(int units) {
      Item coke = Rig.World.World.GetItem(new AssetLocation(Coke))!;
      foreach (BlockPos cell in Furnace.FireboxCells)
        if (
          Rig.World.GetBlockEntity(cell) is BlockEntityCrucibleHearth bed
          && bed.Bed is { } fire
        )
          CokeLaid += fire.TryAdd(new ItemStack(coke, units), units);
      Furnace.TryIgnite();
    }

    /// <summary>Seats one pot and fills it, in the denominations the crush pays out in.</summary>
    public void LoadPot(int chunks, int bits) {
      Hearth.Seat(
        new ItemStack(
          Rig.World.World.GetBlock(
            new AssetLocation("iiex:steelcrucible-burned")
          )
        )
      );
      Hearth.Charge(
        new ItemStack(
          Rig.World.World.GetItem(new AssetLocation(BlisterBreaking.ChunkCode)),
          chunks
        )
      );
      Hearth.Charge(
        new ItemStack(
          Rig.World.World.GetItem(new AssetLocation(BlisterBreaking.BitCode)),
          bits
        )
      );
    }

    /// <summary>Coke the player has put into the bed, in units, from the first charge on.</summary>
    public int CokeLaid { get; private set; }

    /// <summary>
    /// What a player does when the bed runs low: right-clicks the hearth with coke, which charges every
    /// firebox cell through the block entity's own <see cref="BlockEntityFirebox.Charge"/>. Does nothing
    /// while the beds still hold more than one course.
    /// </summary>
    private void TopUp() {
      var beds = Furnace
        .FireboxCells.Select(c => Rig.World.GetBlockEntity(c))
        .OfType<BlockEntityCrucibleHearth>()
        .ToList();
      if (beds.Any(b => b.Bed is not { } bed || bed.Units > bed.UnitsPerLayer))
        return;
      Item coke = Rig.World.World.GetItem(new AssetLocation(Coke))!;
      int free = beds.Sum(b => b.Bed!.Free);
      CokeLaid += ((BlockEntityFirebox)beds[0]).Charge(
        new ItemStack(coke, free),
        fill: true
      );
    }

    /// <summary>Runs <paramref name="seconds"/> of game time, topping the bed up as a player would when it runs low.</summary>
    public void Tick(int seconds) {
      for (int t = 0; t < seconds; t++) {
        FurnaceClock.RunHours(Furnace, FurnaceClock.Second);
        TopUp();
      }
    }

    /// <summary>Ticks until <paramref name="until"/> holds, up to <paramref name="ceiling"/> seconds, topping the bed up on the way.</summary>
    public int RunUntil(System.Func<bool> until, int ceiling) {
      for (int t = 1; t <= ceiling; t++) {
        FurnaceClock.RunHours(Furnace, FurnaceClock.Second);
        TopUp();
        if (until())
          return t;
      }
      return 0;
    }

    public float Temp =>
      (float)ReflectionHelpers.GetProperty(Furnace, "_internalTemp")!;
  }

  #endregion

  #region The whole chain

  /// <summary>
  /// Coal in, a crucible-steel ingot out. Every step is the machine's own code doing it.
  /// </summary>
  [Fact]
  public void Coal_becomes_coke_becomes_a_crucible_steel_ingot() {
    Assert.True(BakeCoke() > 0, "the oven should have made coke");

    // Arithmetic, not live: the harness has no anvil to crush against.
    float remainder = 0f;
    int chunks = 0;
    for (int i = 0; i < BlisterBreaking.ShedVoxels; i++)
      chunks += BlisterBreaking.Emit(1, ref remainder);
    const int BitsFromTheShape = 5;
    Assert.Equal(3, chunks);
    Assert.Equal(
      BlisterBreaking.IngotUnits,
      chunks * BlisterBreaking.ChunkUnits
        + BitsFromTheShape * BlisterBreaking.BitUnits
    );

    var scene = new Scene(courses: WalkedCoursesToMelt);
    Assert.True(
      scene.Furnace.StructureComplete,
      "the furnace should have completed its own footprint"
    );

    // 110 u exceeds one crush's yield: two ingots' worth with change.
    scene.LoadPot(chunks: 4, bits: 2);
    Assert.True(scene.Hearth.Holes[0].Charged);

    // Nothing forces the state; the tick's own derive does it once the flame has caught.
    scene.Fuel(IiexValues.FireboxMixPerCell);
    Assert.True(
      scene.RunUntil(() => scene.Furnace.State != FurnaceState.Idle, 30) > 0,
      "a lit hearth of coke should fire"
    );

    Assert.Equal(
      "closed",
      scene.Rig.World.GetBlock(scene.Damper).Variant["state"]
    );
    scene.Tick(FurnaceClock.Seconds(IiexValues.CruciblePreheatHours));
    Assert.True(
      scene.Hearth.Holes[0].Preheated,
      "a shut damper should bring the pot up"
    );
    Assert.True(
      scene.Temp < IiexValues.CrucibleMeltingPointC,
      "and hold the fire below the melt line while it does"
    );

    SwingDoor(scene.Rig, scene.Damper);
    Assert.True(
      scene.RunUntil(() => scene.Hearth.Holes[0].Molten, MeltCeilingSeconds)
        > 0,
      $"the pot should melt on an 8-course "
        + $"chimney; the furnace reached {scene.Temp} C"
    );
    Assert.True(scene.Furnace.StructureComplete);
    Assert.True(
      scene.CokeLaid > IiexValues.FireboxMixPerCell,
      "one bed of coke should not carry the pot from lighting to molten"
    );

    ItemStack? pot = scene.Hearth.Pull();
    Assert.NotNull(pot);
    Assert.Equal(1, CrucibleFiring.Of(pot));

    // Pours two units at a time, as vanilla's own pour does.
    BlockEntityCastMold mold = Mold(scene);
    ItemStack metal = Contents(scene, pot!);
    int units = pot!.Attributes.GetInt(CruciblePot.UnitsKey);
    Assert.Equal(IiexValues.CruciblePotYieldUnits, units);

    while (units > 0 && mold.CanReceiveAny) {
      int amount = System.Math.Min(2, units);
      mold.ReceiveLiquidMetal(
        metal,
        ref amount,
        IiexValues.CrucibleMeltingPointC
      );
      units -= 2 - amount;
    }

    Assert.True(mold.IsFull, "one pot should fill a one-ingot mould exactly");
    Assert.Equal(
      CrucibleIngot,
      mold.GetMoldedStacks(metal).Single().Collectible.Code.ToString()
    );
  }

  #endregion

  #region The chimney is outside the structure

  /// <summary>A furnace with no chimney completes its structure and runs, but stays too cold to melt.</summary>
  [Fact]
  public void The_furnace_completes_and_runs_cold_with_no_chimney() {
    var scene = new Scene(courses: 0);

    Assert.True(scene.Furnace.StructureComplete);

    scene.LoadPot(chunks: 4, bits: 2);
    scene.Fuel(IiexValues.FireboxMixPerCell);
    SwingDoor(scene.Rig, scene.Damper);
    Assert.True(
      scene.RunUntil(() => scene.Furnace.State != FurnaceState.Idle, 30) > 0,
      "it should light with no chimney"
    );

    scene.Tick(120);

    Assert.True(
      scene.Temp < IiexValues.CrucibleMeltingPointC,
      $"a stackless furnace should run cold, was {scene.Temp} C"
    );
    Assert.False(scene.Hearth.Holes[0].Molten);
  }

  /// <summary>
  /// And every course the player lays makes it hotter, up to the peak. This is the trade the machine is
  /// built on: buy operating capability with build complexity.
  /// </summary>
  [Fact]
  public void Every_course_the_player_lays_makes_the_furnace_hotter() {
    var scene = new Scene(courses: 0);
    scene.Fuel(IiexValues.FireboxMixPerCell);
    SwingDoor(scene.Rig, scene.Damper);
    scene.RunUntil(() => scene.Furnace.State != FurnaceState.Idle, 30);

    var reached = new List<float>();
    foreach (int _ in Enumerable.Range(0, 4)) {
      scene.Tick(120);
      reached.Add(scene.Temp);
      scene.Build(courses: 1);
    }

    Assert.Equal(reached.OrderBy(t => t), reached);
    Assert.True(
      reached[^1] > reached[0],
      $"four courses should be hotter than none: {reached[0]} -> {reached[^1]} C"
    );
  }

  #endregion

  #region Fixtures

  /// <summary>Ceiling in seconds for one pot's melt, with slack; waited for, never sampled at a fixed offset.</summary>
  private const int MeltCeilingSeconds = 2400;

  /// <summary>Runs a real coke oven on bituminous coal and returns the coke it made, in units.</summary>
  private static int BakeCoke() {
    var oven = new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      new BlockPos(64, 16, 64),
      "iiex:furnace-cokeovencore",
      "north",
      complete: false
    );
    CloseCokeOven(rig);
    rig.Complete();
    rig.World.RegisterItem(Coke);
    LoadColumns(oven, ChargeColumn.BandsPerBlock, Bituminous);

    for (float t = 0; t < IiexValues.CokeOvenBakeHours + 1f; t += 1f)
      ReflectionHelpers.Invoke(oven, "SmeltCycle", [new object(), 1f]);

    return oven
      .ChargeableCells.Select(c => oven.LocalOf(c))
      .Select(local => oven.ChargeColumnAt(local.X, local.Z))
      .Where(column => column?.TopMaterial == Coke)
      .Sum(column => column!.TotalUnits);
  }

  /// <summary>A placed cast-iron ingot mould, carrying its own shipped attributes.</summary>
  private static BlockEntityCastMold Mold(Scene scene) {
    TestMetals.Register(CrucibleSteel());

    JToken attributes = BlockCastMold.Definitions("iiex").Single().ToJson()[
      "attributesByType"
    ]!["casting-mold-ingot"]!;
    Block block = TestBlocks.Configure(
      new BlockCastMold(),
      "iiex:casting-mold-ingot",
      920,
      ("tooltype", "ingot")
    );
    block.Attributes = new JsonObject(attributes);

    var pos = Anchor.AddCopy(8, 0, 0);
    var mold = new BlockEntityCastMold { Pos = pos };
    scene.Rig.World.Place(pos, block, mold);
    scene.Rig.World.Attach(mold);
    // Capacity comes from the block's own attributes; an uninitialised mold reads as full at zero.
    mold.Initialize(scene.Rig.World.Api);
    Assert.True(mold.MaxUnitAmount > 0);
    return mold;
  }

  /// <summary>The metal a pourable pot says it is carrying.</summary>
  private static ItemStack Contents(Scene scene, ItemStack pot) {
    ItemStack? metal = pot.Attributes.GetItemstack(CruciblePot.ContentsKey);
    Assert.NotNull(metal);
    metal!.ResolveBlockOrItem(scene.Rig.World.World);
    return metal;
  }

  /// <summary>The shipped crucible-steel descriptor, in its own cast domain (<c>iiex</c>).</summary>
  private static MetalDef CrucibleSteel() =>
    Newtonsoft.Json.JsonConvert.DeserializeObject<MetalDef>(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "metals",
          "cruciblesteel.json"
        )
      )
    )!;

  #endregion
}
