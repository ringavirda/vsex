using System.Linq;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.KilnRoastTests;

namespace IronIndustryExpanded.Tests;

/// <summary>The kiln's flint charge: the bedding floor's kiln bed takes flint as its ore, and the roast gives a
/// flint band calcined flint at the calcining line, flint again below it, and never clinker.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class KilnFlintTests {
  private const string Flint = "game:flint";
  private const string Calcined = "game:calcined-flint";

  private static readonly Vec3d Here = new(64.5, 111, 64.5);

  private static Item Flints(BeddingFloorRig rig) =>
    rig.World.RegisterItem(Flint);

  private static Item Coal(BeddingFloorRig rig) =>
    rig.World.RegisterItem("game:ore-bituminouscoal");

  // Fails when flint is not read as bedding: the lay is then refused as not bedding and no flint layer stands.
  [Fact]
  public void Kiln_bed_takes_flint() {
    var rig = new BeddingFloorRig();
    Item flint = Flints(rig);

    Assert.Equal(
      LayResult.Laid,
      rig.Be.TryLay(new DummySlot(new ItemStack(flint, 40)), wholeStack: true)
    );
    rig.Lay(Coal(rig), 5);

    Assert.Equal(
      [BedRole.Flint, BedRole.KilnFuel],
      rig.Be.Bed.Layers.Select(l => l.Role)
    );
    Assert.Equal(BedKind.Kiln, rig.Be.Bed.Kind);
    Assert.Equal(40, rig.Be.Bed.Ore);
  }

  // Fails when a bed dug from flint stamps no ore or another: the kiln then returns the wrong item from a lean band.
  [Fact]
  public void Flint_bed_digs_charge_stamped_flint() {
    var rig = new BeddingFloorRig();
    rig.World.RegisterItem("iiex:kilncharge");
    rig.Lay(Flints(rig), 40);
    rig.Lay(Coal(rig), 5);

    Assert.True(rig.Be.TryDig(Here));

    ItemStack stack = Assert.Single(rig.World.Spawns).Stack;
    Assert.Equal(Flint, KilnCharge.OreCode(stack));
  }

  // Fails when a burden bed takes flint: lime laid first then leaves the bed with a flint layer.
  [Fact]
  public void Burden_bed_refuses_flint() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 5);
    var flint = new DummySlot(new ItemStack(Flints(rig), 8));

    Assert.Equal(LayResult.Kind, rig.Be.TryLay(flint, wholeStack: true));
    Assert.Equal(8, flint.Itemstack.StackSize);
    Assert.DoesNotContain(rig.Be.Bed.Layers, l => l.Role == BedRole.Flint);
  }

  // Fails when either kind check is removed: flint over ore, which only the ore-laid check refuses, or ore over
  // flint, which only the flint-laid check refuses, is then taken.
  [Fact]
  public void Flint_on_an_ore_bed_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    var flint = new DummySlot(new ItemStack(Flints(rig), 8));
    Assert.Equal(LayResult.Kind, rig.Be.TryLay(flint, wholeStack: true));

    var flintFirst = new BeddingFloorRig();
    flintFirst.Lay(Flints(flintFirst), 40);
    var ore = new DummySlot(new ItemStack(flintFirst.Ore, 8));
    Assert.Equal(LayResult.Kind, flintFirst.Be.TryLay(ore, wholeStack: true));
    Assert.Equal(8, ore.Itemstack.StackSize);
  }

  // Fails when the calcining line is above the heat a 1000 C band reaches (KilnClinkerC): it then returns flint.
  [Fact]
  public void Flint_band_at_1000_calcines() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnCalcineC), Flint);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnCalcineC)));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Calcined, band.Material);
    Assert.Equal(IiexValues.KilnCalcineC, band.Temperature, 0.5f);
  }

  // Fails when a spent band below the line comes out calcined.
  [Fact]
  public void Flint_band_below_1000_returns_flint() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnCalcineC - 100f), Flint);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnCalcineC)));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Flint, band.Material);
    Assert.Equal(default, band.Mix);
  }

  // Fails when the clinker check applies to flint: a band over KilnClinkerC then becomes ore clinker.
  [Fact]
  public void Flint_never_clinkers() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 2, Fuel(IiexValues.KilnClinkerC) * 1.2f, Flint);

    Lit(kiln, Column);
    Fire(kiln, Seconds(2 * Fuel(IiexValues.KilnClinkerC) * 1.2f));

    ChargeSegment band = Assert.Single(Bands(kiln, Column));
    Assert.Equal(Calcined, band.Material);
    Assert.Equal(IiexValues.KilnClinkerC, band.Temperature);
  }

  // Fails when a flint band gives more or fewer units than went in: two calcined for a flint doubles the band.
  [Fact]
  public void One_calcined_a_flint() {
    var (kiln, eyes) = Stood();
    eyes[Column].ToggleMain();
    Lay(kiln, Column, 5, Fuel(IiexValues.KilnCalcineC), Flint);

    Lit(kiln, Column);
    Fire(kiln, Seconds(5 * Fuel(IiexValues.KilnCalcineC)));

    Assert.All(
      Bands(kiln, Column),
      band => Assert.Equal(Calcined, band.Material)
    );
    Assert.Equal(5, Bands(kiln, Column).Sum(band => band.Units));
  }
}
