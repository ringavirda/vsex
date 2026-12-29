using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's bed state: layers, capacity, the cut and the digs.</summary>
public class BeddingBedTests {
  private const string Ore = "iiex:crushed-iron";
  private const string Lime = "iiex:crushed-limestone";

  private static BeddingBed Laid(int ore, int lime) {
    var bed = new BeddingBed();
    bed.Lay(Lime, BedRole.Flux, lime);
    bed.Lay(Ore, BedRole.Ore, ore);
    return bed;
  }

  // Fails when a lay on the matching top layer pushes a new layer instead of thickening it.
  [Fact]
  public void A_matching_code_thickens_the_top_layer() {
    var bed = new BeddingBed();
    bed.Lay(Ore, BedRole.Ore, 40);
    bed.Lay(Ore, BedRole.Ore, 25);

    Assert.Equal([new BedLayer(Ore, 65, BedRole.Ore)], bed.Layers);
  }

  // Fails when a lay of another code thickens the top layer instead of starting a new one.
  [Fact]
  public void Another_code_starts_a_layer_on_top() {
    var bed = Laid(ore: 40, lime: 10);

    Assert.Equal(
      [
        new BedLayer(Lime, 10, BedRole.Flux),
        new BedLayer(Ore, 40, BedRole.Ore),
      ],
      bed.Layers
    );
  }

  // Fails when only the top layer is compared, so a code seen lower in the bed thickens that layer.
  [Fact]
  public void A_code_laid_again_after_another_is_a_third_layer() {
    var bed = Laid(ore: 40, lime: 10);
    bed.Lay(Lime, BedRole.Flux, 5);

    Assert.Equal(3, bed.Layers.Count);
  }

  // Fails when the capacity constant is off by one.
  [Fact]
  public void Capacity_binds_at_1125() {
    var bed = new BeddingBed();

    Assert.Equal(1100, bed.Lay(Ore, BedRole.Ore, 1100));
    Assert.Equal(25, bed.Lay(Lime, BedRole.Flux, 64));
    Assert.Equal(1125, bed.Total);
    Assert.True(bed.IsFull);
    Assert.Equal(0, bed.Lay(Ore, BedRole.Ore, 1));
  }

  // Fails when a lay of zero or fewer items starts an empty layer.
  [Fact]
  public void A_lay_of_nothing_changes_nothing() {
    var bed = new BeddingBed();

    Assert.Equal(0, bed.Lay(Ore, BedRole.Ore, 0));
    Assert.Equal(0, bed.Lay(Ore, BedRole.Ore, -3));
    Assert.True(bed.IsEmpty);
  }

  // Fails when the take-back reads the bottom layer instead of the top one.
  [Fact]
  public void Take_back_takes_from_the_top_layer() {
    var bed = Laid(ore: 40, lime: 10);

    BedLayer? taken = bed.TakeBack(25);

    Assert.Equal(new BedLayer(Ore, 25, BedRole.Ore), taken);
    Assert.Equal(15, bed.Layers[1].Count);
    Assert.Equal(10, bed.Layers[0].Count);
  }

  // Fails when a take-back that empties the top layer leaves a zero-count layer behind.
  [Fact]
  public void Take_back_of_a_whole_layer_removes_it() {
    var bed = Laid(ore: 40, lime: 10);

    BedLayer? taken = bed.TakeBack(64);

    Assert.Equal(40, taken?.Count);
    Assert.Equal([new BedLayer(Lime, 10, BedRole.Flux)], bed.Layers);
  }

  // Fails when a take-back on an empty bed or of nothing returns a layer.
  [Fact]
  public void Take_back_from_an_empty_bed_or_of_nothing_is_null() {
    var bed = new BeddingBed();
    Assert.Null(bed.TakeBack(10));

    bed.Lay(Ore, BedRole.Ore, 40);
    Assert.Null(bed.TakeBack(0));
    Assert.Equal(40, bed.Total);
  }

  // Fails when the cut does not freeze the ore and flux less the 3 laid items under the last burden item, or does not
  // set Left.
  [Fact]
  public void The_cut_freezes_the_counts_and_sets_left() {
    var bed = Laid(ore: 1069, lime: 56);

    Assert.True(bed.Cut());

    Assert.True(bed.IsCut);
    Assert.Equal(1066, bed.OreAtCut);
    Assert.Equal(56, bed.FluxAtCut);
    Assert.Equal(1122, bed.TotalAtCut);
    Assert.Equal(187, bed.BurdenAtCut);
    Assert.Equal(187, bed.Left);
  }

  // Fails when a second cut, or a cut of an empty bed, succeeds.
  [Fact]
  public void An_empty_or_cut_bed_cannot_be_cut() {
    var bed = new BeddingBed();
    Assert.False(bed.Cut());

    bed.Lay(Ore, BedRole.Ore, 40);
    Assert.True(bed.Cut());
    Assert.False(bed.Cut());
  }

  // Fails when the lay guard on the cut flag is dropped.
  [Fact]
  public void A_cut_bed_refuses_a_lay() {
    var bed = Laid(ore: 40, lime: 10);
    bed.Cut();

    Assert.Equal(0, bed.Lay(Ore, BedRole.Ore, 5));
    Assert.Equal(50, bed.Total);
  }

  // Fails when the take-back guard on the cut flag is dropped.
  [Fact]
  public void A_cut_bed_refuses_a_take_back() {
    var bed = Laid(ore: 40, lime: 10);
    bed.Cut();

    Assert.Null(bed.TakeBack(5));
    Assert.Equal(50, bed.Total);
  }

  // Fails when a dig takes more than 16 or does not take the rest on the last one.
  [Fact]
  public void A_dig_takes_sixteen_then_the_remainder() {
    var bed = Laid(ore: 200, lime: 28);

    var digs = new[] { bed.Dig(), bed.Dig(), bed.Dig() };

    Assert.Equal([16, 16, 6], digs.Select(d => d!.Value.Units));
    Assert.Null(bed.Dig());
  }

  // Fails when the dig does not cut an uncut bed itself.
  [Fact]
  public void The_first_dig_cuts_the_bed() {
    var bed = Laid(ore: 100, lime: 12);

    bed.Dig();

    Assert.True(bed.IsCut);
    Assert.Equal(2, bed.Left);
  }

  // Fails when a dig stamps from the counts left, not the counts frozen at the cut.
  [Fact]
  public void Every_dig_of_a_bed_carries_the_same_stamp() {
    var bed = Laid(ore: 200, lime: 28);
    var digs = new[] { bed.Dig()!.Value, bed.Dig()!.Value, bed.Dig()!.Value };

    Assert.All(digs, d => Assert.Equal(digs[0].Mix, d.Mix));
    Assert.Equal(200f / 228f, digs[0].Mix.Iron, 5);
    Assert.Equal(28f / 228f, digs[0].Mix.Flux, 5);
    Assert.Equal(0f, digs[0].Mix.Fuel);
  }

  // Fails when the dig count follows laid items, not burden items (1125 laid is 12 digs, not 71).
  [Fact]
  public void A_full_bed_digs_out_in_twelve_digs_and_returns_three_laid_items() {
    var bed = Laid(ore: 1069, lime: 56);

    var digs = Enumerable.Range(0, 12).Select(_ => bed.Dig()!.Value).ToList();

    Assert.Equal(187, digs.Sum(d => d.Units));
    Assert.Equal(11, digs[11].Units);
    Assert.All(digs.Take(11), d => Assert.Null(d.Returned));
    Assert.Equal([new BedLayer(Ore, 3, BedRole.Ore)], digs[11].Returned);
    Assert.Null(bed.Dig());
  }

  // Fails when the returned items are not split in the frozen ratio, or one role loses its code.
  [Fact]
  public void The_returned_items_keep_the_frozen_ratio() {
    var bed = Laid(ore: 3, lime: 2);
    bed.Lay(Ore, BedRole.Ore, 0);
    bed.Cut();

    Assert.Equal(
      [new BedLayer(Ore, 3, BedRole.Ore), new BedLayer(Lime, 2, BedRole.Flux)],
      bed.Returned()
    );
    Assert.Equal(0, bed.BurdenAtCut);
  }

  // Fails when a cut bed that divides whole, or an uncut bed, returns items.
  [Fact]
  public void A_bed_that_divides_whole_or_is_uncut_returns_nothing() {
    var whole = Laid(ore: 200, lime: 28);
    Assert.Empty(whole.Returned());
    whole.Cut();
    Assert.Empty(whole.Returned());

    var rest = Laid(ore: 200, lime: 29);
    Assert.Empty(rest.Returned());
  }

  // Fails when digging the last item leaves the layers, the cut flag or the frozen counts behind.
  [Fact]
  public void A_dug_out_bed_is_empty_and_takes_the_next_bed() {
    var bed = Laid(ore: 14, lime: 2);

    bed.Dig();

    Assert.True(bed.IsEmpty);
    Assert.False(bed.IsCut);
    Assert.Equal(0, bed.TotalAtCut);
    Assert.Equal(0, bed.Left);
    Assert.Equal(7, bed.Lay(Ore, BedRole.Ore, 7));
  }

  // Fails when the readout counts a role by the wrong layers.
  [Fact]
  public void Ore_and_flux_count_by_role() {
    var bed = Laid(ore: 70, lime: 9);

    Assert.Equal(70, bed.Ore);
    Assert.Equal(9, bed.Flux);
    Assert.Equal(79, bed.Total);
  }

  // Fails when a field of the bed is left out of ToTree or FromTree.
  [Fact]
  public void A_cut_bed_survives_a_round_trip() {
    var bed = Laid(ore: 560, lime: 64);
    bed.Dig();
    var tree = new TreeAttribute();
    bed.ToTree(tree);

    var back = new BeddingBed();
    back.Lay("stale", BedRole.Ore, 3);
    back.FromTree(tree, null!);

    Assert.Equal(bed.Layers, back.Layers);
    Assert.True(back.IsCut);
    Assert.Equal(bed.OreAtCut, back.OreAtCut);
    Assert.Equal(bed.FluxAtCut, back.FluxAtCut);
    Assert.Equal(88, back.Left);
  }

  // Fails when FromTree keeps the layers it held before.
  [Fact]
  public void An_empty_tree_reads_as_an_empty_bed() {
    var bed = Laid(ore: 70, lime: 9);

    bed.FromTree(new TreeAttribute(), null!);

    Assert.True(bed.IsEmpty);
    Assert.False(bed.IsCut);
  }

  private const string Burden = "iiex:burden";
  private const string Coal = "game:ore-bituminouscoal";
  private const string Lump = "iiex:ore-ironstone";
  private const string Charge = "iiex:kilncharge";

  // Burden laid in whole items of six laid items: 60 items at 98 % ore is 352.8 ore and 7.2 flux of 360.
  private static BeddingBed Remix() {
    var bed = new BeddingBed();
    bed.Lay(Burden, BedRole.Burden, 60 * 6, share: 0.98f);
    bed.Lay(Ore, BedRole.Ore, 700);
    bed.Lay(Lime, BedRole.Flux, 50);
    return bed;
  }

  // Fails when a burden layer counts whole as ore (flux 50, not 57.2), or its share is ignored.
  [Fact]
  public void Burden_laid_back_joins_a_new_mix_by_its_share() {
    var bed = Remix();

    Assert.Equal(1052.8f, bed.Ore, 2);
    Assert.Equal(57.2f, bed.Flux, 2);
    Assert.Equal(1110, bed.Total);
    Assert.Equal(57.2f / 1110f, bed.DigMix.FluxFrac, 4);
    Assert.True(bed.Cut());
    Assert.Equal(185, bed.BurdenAtCut);
  }

  // Fails when two burden stamps of one grade band start two layers, when the merged share is not the count-weighted
  // blend, or when a stamp of another band thickens the layer.
  [Fact]
  public void Burden_of_one_band_thickens_with_a_blended_share_and_another_band_starts_a_layer() {
    var bed = new BeddingBed();
    bed.Lay(Burden, BedRole.Burden, 60, share: 0.95f);
    bed.Lay(Burden, BedRole.Burden, 60, share: 0.93f);

    BedLayer merged = Assert.Single(bed.Layers);
    Assert.Equal(120, merged.Count);
    Assert.Equal(0.94f, merged.Share, 4);

    bed.Lay(Burden, BedRole.Burden, 60, share: 0.8f);
    Assert.Equal(2, bed.Layers.Count);
  }

  // Fails when a burden lay is not cut down to whole items (7 laid items on a capacity of 1125 would split one).
  [Fact]
  public void Burden_is_laid_and_taken_back_in_whole_items() {
    var bed = new BeddingBed();
    Assert.Equal(12, bed.Lay(Burden, BedRole.Burden, 15, share: 0.95f));

    BedLayer taken = bed.TakeBack(10)!.Value;

    Assert.Equal(6, taken.Count);
    Assert.Equal(6, bed.Total);
  }

  // Fails when the frozen stamp keeps the laid items under the last burden item, so the digs plus the returned items
  // carry more iron than was laid.
  [Fact]
  public void The_iron_dug_and_returned_equals_the_iron_laid() {
    var bed = new BeddingBed();
    bed.Lay(Burden, BedRole.Burden, 60, share: 0.9f);
    bed.Lay(Lime, BedRole.Flux, 20);
    bed.Lay(Ore, BedRole.Ore, 233);
    float laid = bed.Ore;
    Assert.Equal(313, bed.Total);

    var digs = new List<BedDig>();
    while (bed.Dig() is { } dig)
      digs.Add(dig);

    float dug = digs.Sum(d => d.Units * 6 * d.Mix.Iron);
    float back = digs.Last()
      .Returned!.Where(l => l.Role == BedRole.Ore)
      .Sum(l => l.Count);
    Assert.Equal(52, digs.Sum(d => d.Units));
    Assert.Equal(laid, dug + back, 2);
  }

  // Fails when a bed with no ore cuts: it must stay uncut so its layers come back as laid (mutant: Mixes true).
  [Fact]
  public void A_bed_with_no_ore_is_a_store_that_never_cuts() {
    var fuel = new BeddingBed();
    fuel.Lay(Coal, BedRole.KilnFuel, 40);
    var flux = new BeddingBed();
    flux.Lay(Lime, BedRole.Flux, 40);
    var lumps = new BeddingBed();
    lumps.Lay(Lump, BedRole.Lump, 40);

    foreach (BeddingBed bed in new[] { fuel, flux, lumps }) {
      Assert.False(bed.Mixes);
      Assert.False(bed.Cut());
      Assert.Null(bed.Dig());
      Assert.False(bed.IsCut);
      Assert.Equal(40, bed.TakeBack(96)!.Value.Count);
    }
  }

  // Fails when ore laid on a fuel store leaves it a store: it becomes a kiln mix.
  [Fact]
  public void Ore_laid_on_a_fuel_store_makes_it_a_mix() {
    var bed = new BeddingBed();
    bed.Lay(Coal, BedRole.KilnFuel, 10);
    Assert.False(bed.Mixes);

    bed.Lay(Ore, BedRole.Ore, 100);

    Assert.True(bed.Mixes);
    Assert.Equal(BedKind.Kiln, bed.Kind);
  }

  // Fails when lumps go on a bed holding anything (mutant: IsEmpty dropped), when a lump bed takes anything but lumps
  // (mutant: the Lumps guard dropped), or when a lump is laid on a bed holding ore.
  [Fact]
  public void Lumps_go_on_an_empty_or_lump_bed_and_a_lump_bed_takes_only_lumps() {
    var empty = new BeddingBed();
    Assert.True(empty.Accepts(BedRole.Lump));

    var lumps = new BeddingBed();
    lumps.Lay(Lump, BedRole.Lump, 5);
    Assert.True(lumps.Accepts(BedRole.Lump));
    foreach (
      BedRole other in new[]
      {
        BedRole.Ore,
        BedRole.Flux,
        BedRole.KilnFuel,
        BedRole.Flint,
        BedRole.Burden,
        BedRole.KilnCharge,
      }
    )
      Assert.False(lumps.Accepts(other), other.ToString());

    var ore = new BeddingBed();
    ore.Lay(Ore, BedRole.Ore, 5);
    Assert.False(ore.Accepts(BedRole.Lump));
  }

  // Fails when burden is taken by a kiln bed or kiln charge by a burden bed, or when a flint charge goes over crushed
  // ore (mutant: the charge ore code ignored).
  [Fact]
  public void Burden_and_kiln_charge_each_go_on_their_own_kind_of_bed() {
    var open = new BeddingBed();
    open.Lay(Ore, BedRole.Ore, 5);
    Assert.True(open.Accepts(BedRole.Burden));
    Assert.True(open.Accepts(BedRole.KilnCharge, Ore));
    Assert.False(open.Accepts(BedRole.KilnCharge, BeddingBed.FlintCode));

    var burden = new BeddingBed();
    burden.Lay(Lime, BedRole.Flux, 5);
    Assert.True(burden.Accepts(BedRole.Burden));
    Assert.False(burden.Accepts(BedRole.KilnCharge, Ore));

    var kiln = new BeddingBed();
    kiln.Lay(Coal, BedRole.KilnFuel, 5);
    Assert.False(kiln.Accepts(BedRole.Burden));
    Assert.True(kiln.Accepts(BedRole.KilnCharge, Ore));
    Assert.True(kiln.Accepts(BedRole.KilnCharge, BeddingBed.FlintCode));
  }

  // Fails when a kiln charge layer brings no fuel heat (mutant: FuelHeat sums kiln fuel only) or counts no ore, and
  // when charges of another stamp thicken one layer.
  [Fact]
  public void Kiln_charge_laid_back_joins_the_ore_and_the_fuel_heat() {
    var bed = new BeddingBed();
    bed.Lay(Charge, BedRole.KilnCharge, 100, value: 0.4f, chargeOre: Ore);
    bed.Lay(Coal, BedRole.KilnFuel, 10);

    Assert.Equal(100f, bed.Ore);
    Assert.Equal(50f, bed.FuelHeat, 3);
    Assert.Equal(100, bed.LaidBackCharge);

    bed.Lay(Coal, BedRole.KilnFuel, 1);
    bed.Lay(Charge, BedRole.KilnCharge, 5, value: 0.4f, chargeOre: Ore);
    bed.Lay(Charge, BedRole.KilnCharge, 5, value: 0.4f, chargeOre: Ore);
    bed.Lay(Charge, BedRole.KilnCharge, 5, value: 0.9f, chargeOre: Ore);
    Assert.Equal(4, bed.Layers.Count);
    Assert.Equal(10, bed.Layers[2].Count);
  }

  // Fails when the share or the charge ore is left out of the tree, or an old whole-number cut count is not read.
  [Fact]
  public void The_share_and_the_charge_ore_survive_a_round_trip() {
    var bed = Remix();
    bed.Cut();
    var tree = new TreeAttribute();
    bed.ToTree(tree);
    var back = new BeddingBed();

    back.FromTree(tree, null!);

    Assert.Equal(bed.Layers, back.Layers);
    Assert.Equal(0.98f, back.Layers[0].Share, 4);
    Assert.Equal(bed.OreAtCut, back.OreAtCut, 3);

    var kiln = new BeddingBed();
    kiln.Lay(Charge, BedRole.KilnCharge, 4, value: 0.4f, chargeOre: Ore);
    var kilnTree = new TreeAttribute();
    kiln.ToTree(kilnTree);
    var kilnBack = new BeddingBed();
    kilnBack.FromTree(kilnTree, null!);
    Assert.Equal(Ore, kilnBack.Layers[0].ChargeOre);

    var old = new TreeAttribute();
    old.SetInt("oreAtCut", 560);
    old.SetInt("fluxAtCut", 64);
    var legacy = new BeddingBed();
    legacy.FromTree(old, null!);
    Assert.Equal(560f, legacy.OreAtCut);
    Assert.Equal(64f, legacy.FluxAtCut);
  }

  // Fails when a bed of laid-back burden alone does not cut at once, carry the one stamp, or refuse more.
  [Fact]
  public void A_bed_of_burden_alone_cuts_once_with_one_stamp() {
    var bed = new BeddingBed();
    bed.Lay(Burden, BedRole.Burden, 20 * 6, share: 0.95f);

    BedDig dig = bed.Dig()!.Value;

    Assert.True(bed.IsCut);
    Assert.Equal(16, dig.Units);
    Assert.Equal(0.95f, dig.Mix.Iron, 3);
    Assert.Equal(0, bed.Lay(Burden, BedRole.Burden, 6, share: 0.95f));
    Assert.Equal(4, bed.Left);
  }
}
