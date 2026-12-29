using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Compat;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The kiln's roast: each open column burns the fuel stamped in its kiln charge from its lowest band
/// up, and a band comes out roasted, as its ore, or fused, by the heat it reached.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class KilnRoastTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  internal const string Charge = "iiex:kilncharge";
  internal const string Roasted = "iiex:roasted-ironstone";
  internal const string Clinker = "iiex:oreclinker";
  internal const string Crushed = "game:crushed-iron";
  internal const string Oolite = "iiex:crushed-ironstone";

  /// <summary>The column the roast tests work in: the front-left of the ring.</summary>
  internal static readonly (int X, int Z) Column = (-1, 1);

  /// <summary>The column of the first test beside it, to show a shut eye holds only its own.</summary>
  internal static readonly (int X, int Z) Other = (1, 1);

  /// <summary>The draw eyes, in the drawing's own frame: three on each long face, one on each end.</summary>
  private static readonly Vec3i[] EyeCells =
  [
    new(-1, 1, 2),
    new(0, 1, 2),
    new(1, 1, 2),
    new(-1, 1, -2),
    new(0, 1, -2),
    new(1, 1, -2),
    new(-2, 1, 0),
    new(2, 1, 0),
  ];

  internal static (
    BlockEntityCalciningKiln Kiln,
    Dictionary<(int X, int Z), BlockEntityKilnEye> Eyes
  ) Stood() {
    var (kiln, eyes, _) = StoodIn();
    return (kiln, eyes);
  }

  internal static (
    BlockEntityCalciningKiln Kiln,
    Dictionary<(int X, int Z), BlockEntityKilnEye> Eyes,
    StructureRig Rig
  ) StoodIn() {
    var kiln = new BlockEntityCalciningKiln();
    StructureRig rig = Stand(
      kiln,
      BlockKilnCore
        .Definitions("iiex")
        .Single(d =>
          (string)d.ToJson()["variantgroups"]![1]!["states"]![0]! == "fire"
        ),
      Anchor,
      "iiex:furnace-kilncore-fire",
      "north"
    );
    rig.World.World.Side.Returns(EnumAppSide.Server);

    var eyes = new Dictionary<(int X, int Z), BlockEntityKilnEye>();
    for (int i = 0; i < EyeCells.Length; i++) {
      BlockPos cell = rig.Cell(EyeCells[i].X, EyeCells[i].Y, EyeCells[i].Z);
      Block block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-kilneye-left-n",
        700 + i
      );
      var eye = new BlockEntityKilnEye { Pos = cell.Copy(), Block = block };
      rig.World.Place(cell, block, eye);
      rig.World.Attach(eye);
      eyes[kiln.ColumnOfEye(cell)] = eye;
    }
    return (kiln, eyes, rig);
  }

  internal static float Fuel(float heatC) =>
    heatC / IiexValues.KilnHeatPerFuelUnit;

  internal static void Lay(
    BlockEntityCalciningKiln kiln,
    (int X, int Z) column,
    int units,
    float fuelPerOreUnit,
    string ore = Crushed,
    float temperature = 0f
  ) =>
    kiln.ChargeColumnAt(column.X, column.Z)!
      .Push(
        Charge,
        units,
        temperature,
        new BurdenMix(1f, 0f, fuelPerOreUnit),
        0,
        ore
      );

  /// <summary>Marks <paramref name="column"/> lit without a flame, so a test can set a column alight whatever its bottom band is.</summary>
  internal static void Lit(
    BlockEntityCalciningKiln kiln,
    (int X, int Z) column
  ) =>
    ((HashSet<(int X, int Z)>)ReflectionHelpers.GetField(kiln, "_lit")!).Add(
      column
    );

  /// <summary>Runs the cycle for <paramref name="seconds"/> machine seconds, as one step.</summary>
  internal static void Fire(BlockEntityCalciningKiln kiln, float seconds) =>
    ReflectionHelpers.Invoke(
      kiln,
      "SmeltCycle",
      [new object(), seconds / GameTime.MachineSecondsPerHour]
    );

  /// <summary>Seconds that burn <paramref name="fuel"/> of fuel heat value, with room to spare.</summary>
  internal static float Seconds(float fuel) =>
    fuel / IiexValues.KilnFuelBurnPerSecond * 1.5f;

  internal static IReadOnlyList<ChargeSegment> Bands(
    BlockEntityCalciningKiln kiln,
    (int X, int Z) column
  ) => kiln.ChargeColumnAt(column.X, column.Z)!.Segments;

  #endregion

  #region The roast

  // Fails when the roast line is `>` for `>=`: a band that reaches exactly KilnRoastC then returns its ore.
  [Fact]
  public void Right_mix_roasts_at_700() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnRoastC)));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Roasted, band.Material);
    Assert.Equal(2, band.Units);
    Assert.Equal(IiexValues.KilnRoastC, band.Temperature);
  }

  // Fails when the clinker check is removed: a band that reaches KilnClinkerC then comes out roasted.
  [Fact]
  public void Rich_mix_clinkers_at_1050() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnClinkerC) * 1.2f);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnClinkerC) * 1.2f));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Clinker, band.Material);
    Assert.Equal(IiexValues.KilnClinkerC, band.Temperature);
  }

  // Fails when a lean band is rewritten roasted, or to the shared crushed iron in place of its stamp's ore.
  [Fact]
  public void Lean_mix_returns_its_ore() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC) * 0.8f, Oolite);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnRoastC)));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Oolite, band.Material);
    Assert.Equal(default, band.Mix);
  }

  // Fails when the burn takes the top band of the zone first: the bottom band is then left unburnt.
  [Fact]
  public void Burns_lowest_fuelled_band_first() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    float fuel = Fuel(900f);
    Lay(kiln, Column, 4, fuel);

    Lit(kiln, Column);
    // One band's fuel and no more.
    Fire(kiln, 2 * fuel / IiexValues.KilnFuelBurnPerSecond);

    Assert.Equal(Roasted, Bands(kiln, Column)[0].Material);
    Assert.Equal(2, Bands(kiln, Column)[0].Units);
    Assert.Equal(Charge, Bands(kiln, Column)[1].Material);
    Assert.Equal(fuel, Bands(kiln, Column)[1].Mix.Fuel, 1e-5f);
  }

  // Fails when the fire zone is the whole column: a fuelled band above the lowest KilnFireBlocks then burns.
  [Fact]
  public void Fire_zone_is_two_blocks() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    int zone = IiexValues.KilnFireBlocks * kiln.ChargeUnitsPerBlock;
    kiln.ChargeColumnAt(Column.X, Column.Z)!.Push(Roasted, zone, 20f, default);
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC), temperature: 20f);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnRoastC)));

    ChargeSegment top = Bands(kiln, Column)[^1];
    Assert.Equal(Charge, top.Material);
    Assert.Equal(Fuel(IiexValues.KilnRoastC), top.Mix.Fuel);
    Assert.Equal(20f, top.Temperature);
  }

  // Fails when the burn's heat is not divided by the band's ore units: a band of two then gains double its share.
  [Fact]
  public void A_band_heats_by_fuel_burned_per_ore_unit() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    float fuel = Fuel(500f);
    Lay(kiln, Column, 2, fuel);

    // Half the band's fuel burns: one unit's worth of fuel heat value over two ore units.
    Lit(kiln, Column);
    Fire(kiln, fuel / IiexValues.KilnFuelBurnPerSecond);

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Charge, band.Material);
    Assert.Equal(250f, band.Temperature, 0.01f);
  }

  // Fails when the burn reads real seconds: the band then spends in a fraction of the game time it takes.
  [Fact]
  public void Burn_counts_game_time() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, Column, 2, fuel);

    // Half the band's fuel, in game seconds.
    Lit(kiln, Column);
    Fire(kiln, fuel / IiexValues.KilnFuelBurnPerSecond);

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Charge, band.Material);
    Assert.Equal(fuel / 2f, band.Mix.Fuel, 1e-5f);
  }

  // Fails when the eye's air is ignored: a column with door and register shut then burns.
  [Fact]
  public void Shut_column_does_not_burn() {
    var (kiln, eyes) = Stood();
    eyes[Other].ToggleMain();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(kiln, Column, 2, fuel, temperature: 600f);
    Lay(kiln, Other, 2, fuel);
    Lit(kiln, Column);
    Lit(kiln, Other);

    Fire(kiln, 10f);

    ChargeSegment shut = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Charge, shut.Material);
    Assert.Equal(fuel, shut.Mix.Fuel);
    Assert.Equal(
      600f - (10f * IiexValues.KilnCoolPerSecond),
      shut.Temperature,
      0.01f
    );
    Assert.True(Bands(kiln, Other)[0].Mix.Fuel < fuel);
  }

  // Fails when spent bands do not cool: a roasted band then keeps its heat however long the column burns.
  [Fact]
  public void Spent_band_cools() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    kiln.ChargeColumnAt(Column.X, Column.Z)!.Push(Roasted, 2, 700f, default);

    Lit(kiln, Column);
    Fire(kiln, 10f);

    Assert.Equal(
      700f - (10f * IiexValues.KilnCoolPerSecond),
      Bands(kiln, Column)[0].Temperature,
      0.01f
    );
  }

  #endregion

  #region What the kiln holds

  // Fails when the kiln rejects what it makes: ReadChargeMix then counts the roasted band as rejected and
  // ConversionBlocked stalls the cycle.
  [Fact]
  public void Own_products_never_block() {
    var (kiln, _) = Stood();
    kiln.ChargeColumnAt(Column.X, Column.Z)!.Push(Roasted, 4, 700f, default);
    kiln.ChargeColumnAt(Other.X, Other.Z)!.Push(Clinker, 4, 1050f, default);
    var args = new object?[]
    {
      kiln.ShaftColumns,
      false,
      default(BurdenMix),
      -1,
    };

    typeof(BlockEntityCalciningKiln)
      .GetMethod(
        "ReadChargeMix",
        System.Reflection.BindingFlags.Instance
          | System.Reflection.BindingFlags.NonPublic
      )!
      .Invoke(kiln, args);

    Assert.Equal(0, args[3]);
    Assert.True(kiln.IsChargeCode(Roasted));
    Assert.True(kiln.IsChargeCode(Clinker));
  }

  // Fails when the persisted burning flags are left out of the tree: a reloaded kiln forgets which columns burned.
  [Fact]
  public void Burning_columns_survive_a_save() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC));
    Lit(kiln, Column);
    Fire(kiln, 10f);
    Assert.Equal(1, kiln.BurningColumns);

    var tree = new TreeAttribute();
    kiln.ToTreeAttributes(tree);
    var (restored, _, rig) = StoodIn();
    rig.World.RegisterItem(Charge);
    restored.FromTreeAttributes(tree, restored.Api.World);

    Assert.Equal(1, restored.BurningColumns);
  }

  // Fails when the kiln stops counting the ore a lean band returns as charge once that ore is no longer
  // taken: a saved column of it beside Expanded Matter or Industrial Story.
  [Theory]
  [InlineData("em")]
  [InlineData("industrialstory")]
  public void A_saved_band_of_crushed_iron_stays_charge_beside_an_ore_mod(
    string mod
  ) {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnRoastC) * 0.8f);
    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnRoastC)));
    var tree = new TreeAttribute();
    kiln.ToTreeAttributes(tree);
    try {
      OtherModIronTests.LoadShippedRoles(mod);
      var (restored, _, rig) = StoodIn();
      rig.World.RegisterItem(Charge);
      rig.World.RegisterItem(Crushed);
      restored.FromTreeAttributes(tree, restored.Api.World);
      Fire(restored, 10f);

      Assert.False(IronOreCompat.IsCrushedIronOre(Crushed));
      Assert.True(restored.IsChargeCode(Crushed));
      ChargeSegment band = Assert.Single(Bands(restored, Column));
      Assert.Equal(Crushed, band.Material);
      Assert.Equal(2, band.Units);
    } finally {
      OtherModIronTests.RestoreRoles();
    }
  }

  #endregion
}
