using System.Linq;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's kiln bed: the kind a first layer sets, the refusals, the kiln charge it digs and
/// the ore codes it takes.</summary>
public class BeddingFloorKilnTests {
  private static readonly Vec3d Here = new(64.5, 111, 64.5);

  private static Item Kilncharge(BeddingFloorRig rig) =>
    rig.World.RegisterItem("iiex:kilncharge");

  private static Item Coal(BeddingFloorRig rig) =>
    rig.World.RegisterItem("game:ore-bituminouscoal");

  private static Item Charcoal(BeddingFloorRig rig) =>
    rig.World.RegisterItem("game:charcoal");

  // Fails when the kind is read from anything but the first layer that is not ore: ore alone leaves it open, fuel
  // makes a kiln bed and lime a burden bed.
  [Fact]
  public void Fuel_course_makes_a_kiln_bed() {
    var rig = new BeddingFloorRig();
    Item coal = Coal(rig);
    rig.Lay(rig.Ore, 100);
    Assert.Equal(BedKind.Open, rig.Be.Bed.Kind);

    rig.Lay(coal, 5);

    Assert.Equal(BedKind.Kiln, rig.Be.Bed.Kind);
    Assert.Equal(
      [BedRole.Ore, BedRole.KilnFuel],
      rig.Be.Bed.Layers.Select(l => l.Role)
    );

    var burden = new BeddingFloorRig();
    burden.Lay(burden.Ore, 100);
    burden.Lay(burden.Lime, 5);
    Assert.Equal(BedKind.Burden, burden.Be.Bed.Kind);
  }

  // Fails when a kiln bed takes lime, or the refusal moves the stack.
  [Fact]
  public void Flux_on_a_kiln_bed_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(Coal(rig), 5);
    var lime = new DummySlot(new ItemStack(rig.Lime, 8));

    Assert.Equal(LayResult.Kind, rig.Be.TryLay(lime, wholeStack: true));

    Assert.Equal(8, lime.StackSize);
    Assert.Equal(0, rig.Be.Bed.Flux);
  }

  // Fails when a burden bed takes kiln fuel, or the refusal moves the stack.
  [Fact]
  public void Kiln_fuel_on_a_burden_bed_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(rig.Lime, 5);
    var coal = new DummySlot(new ItemStack(Coal(rig), 8));

    Assert.Equal(LayResult.Kind, rig.Be.TryLay(coal, wholeStack: true));

    Assert.Equal(8, coal.StackSize);
    Assert.Equal(0, rig.Be.Bed.Fuel);
  }

  // Fails when the refusal of the other kind sends any line but the kiln bed's own (mutant: the code is the open
  // bed's).
  [Fact]
  public void The_kind_refusal_sends_the_kiln_bed_line() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(Coal(rig), 5);
    BeddingFloorRig.Hands hands = rig.Player(rig.Lime, 5, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.Equal(
      "iiex-beddingfloor-takes-kiln",
      Assert.Single(hands.Errors).Code
    );
    Assert.Equal(5, hands.Held.StackSize);
  }

  // Fails when a kiln bed digs burden, or digs at six laid items an item rather than one kiln charge item per ore
  // item, or stamps the wrong ore.
  [Fact]
  public void Kiln_bed_digs_kilncharge_one_an_ore_item() {
    var rig = new BeddingFloorRig();
    Kilncharge(rig);
    rig.Lay(rig.Ore, 200);
    rig.Lay(Coal(rig), 10);

    while (rig.Be.TryDig(Here)) { }

    Assert.All(
      rig.World.Drops,
      d => Assert.Equal("iiex:kilncharge", d.Collectible.Code.ToString())
    );
    Assert.Equal(200, rig.World.Drops.Sum(d => d.StackSize));
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal("game:crushed-iron", KilnCharge.OreCode(d))
    );
    Assert.True(rig.Be.Bed.IsEmpty);
  }

  // Fails when a kiln bed with no ore cuts, or digs into the layer below: its top layer comes back as laid, 96 laid
  // items at most.
  [Fact]
  public void Fuel_only_bed_digs_its_top_layer_back_as_laid() {
    var rig = new BeddingFloorRig();
    Kilncharge(rig);
    rig.Lay(Charcoal(rig), 100);
    rig.Lay(Coal(rig), 130);
    Assert.Equal(BedKind.Kiln, rig.Be.Bed.Kind);

    Assert.True(rig.Be.TryDig(Here));

    Assert.False(rig.Be.Bed.IsCut);
    Assert.All(
      rig.World.Drops,
      d =>
        Assert.Equal("game:ore-bituminouscoal", d.Collectible.Code.ToString())
    );
    Assert.Equal(96, rig.World.Drops.Sum(d => d.StackSize));
    Assert.Equal(34, rig.Be.Bed.Layers[^1].Count);

    rig.World.Drops.Clear();
    Assert.True(rig.Be.TryDig(Here));
    Assert.Equal(34, rig.World.Drops.Sum(d => d.StackSize));
    Assert.Equal(100, Assert.Single(rig.Be.Bed.Layers).Count);
  }

  // Fails when every fuel counts at 1.0 rather than its kilnfuel value: 40 charcoal at 0.75 and 10 coal at 1.0 over
  // 100 ore is 0.4 a unit.
  [Fact]
  public void Stamp_weights_fuel_by_kilnfuel() {
    var rig = new BeddingFloorRig();
    Kilncharge(rig);
    rig.Lay(rig.Ore, 100);
    rig.Lay(Charcoal(rig), 40);
    rig.Lay(Coal(rig), 10);

    rig.Be.TryDig(Here);

    Assert.All(
      rig.World.Drops,
      d => Assert.Equal(0.4f, KilnCharge.FuelPerOreUnit(d), 3)
    );
  }

  // Fails when a cut kiln bed breaks into burden, or loses the stamp on the stacks it drops.
  [Fact]
  public void A_broken_cut_kiln_bed_drops_the_stamped_charge() {
    var rig = new BeddingFloorRig();
    Kilncharge(rig);
    rig.Lay(rig.Ore, 200);
    rig.Lay(Coal(rig), 10);
    rig.Be.TryDig(Here);
    rig.World.Drops.Clear();

    rig.Be.OnBlockBroken();

    Assert.Equal(104, rig.World.Drops.Sum(d => d.StackSize));
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal("iiex:kilncharge", d.Collectible.Code.ToString())
    );
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal(0.05f, KilnCharge.FuelPerOreUnit(d), 3)
    );
  }

  // Fails when the layer's kiln fuel value is not saved, so a reloaded bed stamps at 1.0.
  [Fact]
  public void The_fuel_value_survives_a_save() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(Charcoal(rig), 40);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    rig.Be.Bed.ToTree(tree);
    var back = new BeddingBed();

    back.FromTree(tree, rig.World.World);

    Assert.Equal(30f, back.FuelHeat, 3);
  }

  // Fails when IsOre looks the registry up by path alone, which reads an iiex: entry as a game: code.
  [Fact]
  public void Iiex_ore_accepted() {
    var rig = new BeddingFloorRig();

    foreach (
      string code in new[]
      {
        "iiex:hematite-massive-crushed",
        "iiex:roasted-ironstone",
      }
    ) {
      var held = new DummySlot(new ItemStack(rig.World.RegisterItem(code), 5));
      Assert.Equal(LayResult.Laid, rig.Be.TryLay(held, wholeStack: true));
    }

    Assert.Equal(10, rig.Be.Bed.Ore);
  }

  // Fails when roasted ore reads the raw ore's iron share: 120 roasted ore over 6 is 55.2 u of iron a burden item.
  [Fact]
  public void Roasted_ore_digs_at_9_2() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.World.RegisterItem("iiex:roasted-ironstone"), 120);

    Assert.Equal(9.2f, rig.Be.Bed.IronPerOreUnit, 3);

    rig.Lay(rig.Ore, 120);
    Assert.Equal((9.2f + 8.5f) / 2f, rig.Be.Bed.IronPerOreUnit, 3);
  }
}
