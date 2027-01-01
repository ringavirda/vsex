using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using NSubstitute;
using Vintagestory.API.Datastructures;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The damped fire: lit, both leaves shut and no air, at 600 C on coke and a third of the coke.</summary>
[Collection(ItemViewsCollection.Name)]
public class HollowFireDampedTests {
  // The fire, the coke an hour burns of 8, and whether the info says damped.
  private static (float FireC, float Burned, bool Named) Run(
    HollowFireBlockTests.Rig rig
  ) {
    float before = rig.Fire.Coke;
    HollowFireFireTests.Pass(rig, 1.0);
    var info = new StringBuilder();
    rig.Fire.GetBlockInfo(rig.Player.Player, info);
    return (
      rig.Fire.FireC,
      before - rig.Fire.Coke,
      info.ToString().Contains("hollowfire-damped")
    );
  }

  private static HollowFireBlockTests.Rig Lit(float blast) {
    var rig = HollowFireBlockTests.Stand();
    HollowFireFireTests.Charge(
      rig,
      Place.WestBack,
      HollowFireFireTests.Bloom,
      blast: blast
    );
    return rig;
  }

  [Theory]
  [InlineData(0f, false, 600f, 0.5f / 3f, true)]
  [InlineData(0f, true, 800f, 0.5f, false)]
  [InlineData(MaxBlast, false, 1314.3f, 0.5f * (1f + MaxBlast), false)]
  [InlineData(MaxBlast, true, 1314.3f, 0.5f * (1f + MaxBlast), false)]
  public void Air_and_leaves_set_the_fire(
    float blast,
    bool leafUp,
    float fireC,
    float burned,
    bool named
  ) {
    var rig = Lit(blast);
    if (leafUp)
      rig.Fire.ToggleEast();

    var run = Run(rig);

    Assert.Equal(fireC, run.FireC, 0.5f);
    Assert.Equal(burned, run.Burned, 0.01f);
    Assert.Equal(named, run.Named);
  }

  // Fails when the damped line tells the missing blast, which the line of the fire's air tells under it (mutant: the
  // line ends in "no air").
  [Theory]
  [InlineData("en", "air|blast")]
  [InlineData("ru", "дут|возд")]
  [InlineData("uk", "дут|повіт")]
  public void The_damped_line_leaves_the_blast_to_its_own_line(
    string locale,
    string air
  ) {
    string line = Newtonsoft.Json.Linq.JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "lang",
          locale + ".json"
        )
      )
    )["hollowfire-damped"]!.ToString();

    Assert.DoesNotMatch(air, line);
  }

  [Fact]
  public void The_damped_figures_scale_by_the_fuel() {
    Assert.Equal(600f * 1200f / 1340f, FireTempC(0f, true, 1200f), 0.1f);
    Assert.Equal(0.5f * 0.5f / 3f, CokeBurnPerHour(0f, true, 80f), 1e-4f);
  }

  // Fails when the lit heap is drawn at the damped fire's own heat (mutant: HeatOf gives FireC), under which black coal
  // at 537 C shows no glow at all.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_burning_heap_is_drawn_as_embers_whatever_the_leaves(bool leafUp) {
    var rig = Lit(0f);
    if (leafUp)
      rig.Fire.ToggleEast();
    IGlowsWithHeat heap = rig.Fire;

    float? drawn = heap.HeatOf("Coke/Lit/Full");
    Assert.NotNull(drawn);
    Assert.True(HeatGlow.Embers(HeatGlow.Band(drawn.Value)));

    rig.Fire.ToggleWest();
    while (rig.Fire.Coke > 0f)
      rig.Fire.TryRake(out _);
    Assert.Null(heap.HeatOf("Coke/Lit/Full"));
  }

  [Fact]
  public void A_piece_hotter_than_the_damped_fire_is_not_cooled_by_it() {
    var rig = Lit(0f);
    var stack = rig.Fire.StockIn(Place.WestBack)!;
    stack.Collectible.SetTemperature(rig.World.World, stack, 900f);

    HollowFireFireTests.Pass(rig, 0.1);

    Assert.Equal(
      900f,
      stack.Collectible.GetTemperature(rig.World.World, stack),
      1f
    );
  }

  [Fact]
  public void A_fire_saved_with_its_leaves_shut_loads_damped() {
    var rig = Lit(0f);
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    var loaded = new BlockEntityHollowFire {
      Pos = HollowFireBlockTests.Origin,
      Block = rig.Block,
    };
    rig.World.Attach(loaded);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.True(loaded.Lit);
    Assert.Equal(600f, loaded.FireC, 0.5f);
  }
}
