using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>One lit flag over several heat sources, and the fuel beds of a furnace burnt as one.</summary>
public class FireTests {
  private sealed class Host : BlockEntity { }

  private sealed class Burner(float share) : IFurnaceHeat {
    public List<HeatAsk> Asked { get; } = [];
    public bool Lit { get; private set; }
    public bool HasHeat => share > 0f;

    public float Give(HeatAsk ask) {
      Asked.Add(ask);
      return share;
    }

    public void SetLit(bool lit) => Lit = lit;
  }

  private static BEBehaviorFuelBed Bed(
    TestWorld world,
    int units,
    string code = "game:heavy"
  ) {
    var bed = new BEBehaviorFuelBed(new Host { Pos = new BlockPos(1, 2, 3) });
    bed.Initialize(world.Api, new JsonObject(new JObject()));
    var item = new Item {
      Code = new AssetLocation(code),
      CombustibleProps = new CombustibleProperties {
        BurnTemperature = 1300,
        BurnDuration = 1,
      },
    };
    Assert.Equal(units, bed.TryAdd(new ItemStack(item, units), units));
    return bed;
  }

  private static float Mass(string? code) => code == "game:heavy" ? 2f : 0.5f;

  // Fails when a cold source catches (mutant: the HasHeat test dropped from TryLight).
  [Fact]
  public void A_fire_catches_only_from_a_source_with_heat() {
    var fire = new Fire();
    var cold = new Burner(0f);
    Assert.False(fire.TryLight([]));
    Assert.False(fire.TryLight([cold]));
    Assert.False(fire.Lit);

    var hot = new Burner(1f);
    Assert.True(fire.TryLight([cold, hot]));
    Assert.True(fire.Lit && cold.Lit && hot.Lit);
    Assert.False(fire.TryLight([hot]));
  }

  // Fails when a source keeps burning on its own (mutant: Show dropped from GoOut).
  [Fact]
  public void Going_out_reaches_every_source() {
    var fire = new Fire();
    var burner = new Burner(1f);
    fire.TryLight([burner]);

    fire.GoOut([burner]);

    Assert.False(fire.Lit);
    Assert.False(burner.Lit);
  }

  // Fails when the second source is asked for the whole (mutant: the ask not scaled by what is left).
  [Fact]
  public void Each_source_is_asked_for_what_the_ones_before_left() {
    var half = new Burner(0.5f);
    var quarter = new Burner(0.25f);

    float met = Fire.Burn([half, quarter], new HeatAsk(2f, 8f));

    Assert.Equal(new HeatAsk(2f, 8f), Assert.Single(half.Asked));
    Assert.Equal(new HeatAsk(1f, 4f), Assert.Single(quarter.Asked));
    Assert.Equal(0.625f, met);
  }

  // Fails when a met ask still draws on the next source (mutant: the break dropped).
  [Fact]
  public void A_source_after_a_met_ask_is_left_alone() {
    var spare = new Burner(1f);

    Assert.Equal(1f, Fire.Burn([new Burner(1f), spare], new HeatAsk(1f, 1f)));
    Assert.Empty(spare.Asked);
    Assert.Equal(0f, Fire.Burn([], new HeatAsk(1f, 1f)));
  }

  // Fails when each bed burns the draw (mutant: every bed consumed), or when the thinner bed is taken (mutant: the
  // comparison turned round).
  [Fact]
  public void The_fullest_bed_burns_one_item_at_a_time() {
    var world = new TestWorld();
    BEBehaviorFuelBed thin = Bed(world, 3);
    BEBehaviorFuelBed full = Bed(world, 5);
    var beds = new FuelBeds(Mass) { Beds = [thin, full] };

    Assert.Equal(1f, beds.Give(new HeatAsk(0f, 1.5f)));
    Assert.Equal((3, 5), (thin.Units, full.Units));
    Assert.Equal(1.5f, beds.OwedKg);

    Assert.Equal(1f, beds.Give(new HeatAsk(0f, 5f)));
    Assert.Equal((2, 3), (thin.Units, full.Units));
    Assert.Equal(0.5f, beds.OwedKg);
  }

  // Fails when a spent bed carries its debt to the next fuel (mutant: the debt not cleared on empty beds).
  [Fact]
  public void Spent_beds_owe_nothing_and_give_nothing() {
    var world = new TestWorld();
    var beds = new FuelBeds(Mass) { Beds = [Bed(world, 1, "game:light")] };

    Assert.Equal(1f, beds.Give(new HeatAsk(0f, 9f)));
    Assert.Equal(0f, beds.OwedKg);
    Assert.False(beds.HasHeat);
    Assert.Equal(0f, beds.Give(new HeatAsk(0f, 9f)));
    Assert.Equal(0f, beds.OwedKg);
  }

  // Fails when the debt outlives the fire (mutant: the clearing dropped from SetLit).
  [Fact]
  public void A_fire_gone_out_lets_the_beds_debt_go() {
    var world = new TestWorld();
    BEBehaviorFuelBed bed = Bed(world, 4);
    var beds = new FuelBeds(Mass) { Beds = [bed] };
    var fire = new Fire();
    fire.TryLight([beds]);
    beds.Give(new HeatAsk(0f, 1f));
    Assert.True(bed.Lit);

    fire.GoOut([beds]);

    Assert.Equal(0f, beds.OwedKg);
    Assert.False(bed.Lit);
  }

  // Fails when either stops saving (mutant: a Declare emptied) or a missing key reads lit.
  [Fact]
  public void The_flag_and_the_debt_save_under_the_hosts_keys() {
    var world = new TestWorld();
    var fire = new Fire();
    var beds = new FuelBeds(Mass) { Beds = [Bed(world, 4)] };
    fire.TryLight([beds]);
    beds.Give(new HeatAsk(0f, 1.25f));
    var tree = new TreeAttribute();
    var state = new ExBlockState();
    fire.Declare(state, "burns");
    beds.Declare(state, "owed");
    state.ToTree(tree);
    Assert.True(tree.GetBool("burns"));
    Assert.Equal(1.25f, tree.GetFloat("owed"));

    state.FromTree(new TreeAttribute(), world.World);
    Assert.False(fire.Lit);
    Assert.Equal(0f, beds.OwedKg);

    state.FromTree(tree, world.World);
    Assert.True(fire.Lit);
    Assert.Equal(1.25f, beds.OwedKg);
  }
}
