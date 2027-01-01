using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using PipesAndPowerExpanded.BlockStructures.MpPump.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using static PipesAndPowerExpanded.Tests.ConstructionRigs;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Builds the MP fluid pump and the twin-tub blower from their shipped JSON to each stage through
/// the real <see cref="ExRightClickConstructable"/> (exlib's construction on every version), paying
/// from a survival player's hotbar or building as a creative player, then breaks the structure and compares the refund with what was paid.
/// </summary>
public class ConstructionBreakTests {
  private const string Blower =
    "smex/assets/smex/blocktypes/blastfurnace/mpblower.json";

  public static TheoryData<string, int> EveryStage() {
    var data = new TheoryData<string, int>();
    foreach (string path in new[] { Pump, Blower })
      for (int built = 0; built < Stages(path).Count; built++)
        data.Add(path, built);
    return data;
  }

  #region Break

  [Theory]
  [MemberData(nameof(EveryStage))]
  public void A_structure_broken_at_any_stage_refunds_what_was_paid(
    string path,
    int built
  ) {
    var rig = new Rig(path);
    var paid = new List<ItemStack>();
    for (int stage = 1; stage <= built; stage++)
      paid.AddRange(rig.Pay(stage));

    rig.Behavior.OnBlockBroken(null);

    Assert.Equal(Tally(paid), Tally(rig.Drops));
  }

  #endregion

  #region Saved structures

  private const string ShippedPump =
    "ppex/tests/Data/shipped/mpfluidpump-0.6.8.json";
  private const string ShippedBlower =
    "smex/tests/Data/shipped/mpblower-0.9.8.json";

  public static TheoryData<string, string, int> SavedUnderTheShippedJson() {
    var data = new TheoryData<string, string, int>();
    foreach (
      (string path, string shipped) in new[]
      {
        (Pump, ShippedPump),
        (Blower, ShippedBlower),
      }
    ) {
      data.Add(path, shipped, 1);
      data.Add(path, shipped, Stages(path).Count - 1);
    }
    return data;
  }

  [Theory]
  [MemberData(nameof(SavedUnderTheShippedJson))]
  public void A_structure_saved_without_a_wood_key_refunds_its_wood_as_oak(
    string path,
    string shipped,
    int built
  ) {
    var old = new Rig(shipped, "pine");
    var paid = new List<ItemStack>();
    for (int stage = 1; stage <= built; stage++)
      paid.AddRange(old.Pay(stage));

    var rig = new Rig(path, "oak", Entity(path));
    rig.Load(old.Save());
    rig.Behavior.OnBlockBroken(null);

    Assert.Equal(
      Tally(paid)
        .ToDictionary(p => p.Key.Replace("-pine", "-oak"), p => p.Value),
      Tally(rig.Drops)
    );
  }

  [Theory]
  [InlineData(Pump)]
  [InlineData(Blower)]
  public void A_saved_structure_refunds_the_wood_and_metal_it_recorded(
    string path
  ) {
    var built = new Rig(path, "pine", metal: "steel");
    var paid = new List<ItemStack>();
    for (int stage = 1; stage < Stages(path).Count; stage++)
      paid.AddRange(built.Pay(stage));

    var rig = new Rig(path, "pine", Entity(path), "steel");
    rig.Load(built.Save());
    rig.Behavior.OnBlockBroken(null);

    Assert.Equal(Tally(paid), Tally(rig.Drops));
  }

  [Theory]
  [InlineData(Pump)]
  [InlineData(Blower)]
  public void A_structure_loaded_without_wood_or_metal_records_oak_and_iron(
    string path
  ) {
    var creative = new Rig(path);
    creative.Creative();
    Assert.True(creative.Interact());
    Assert.Empty((TreeAttribute)creative.Save()["wildcards"]);

    var rig = new Rig(path, "oak", Entity(path));
    rig.Load(creative.Save());

    var wildcards = (TreeAttribute)rig.Save()["wildcards"];
    Assert.Equal("oak", wildcards.GetString("wood"));
    Assert.Equal("iron", wildcards.GetString("metal"));
  }

  private static Func<BlockEntity> Entity(string path) =>
    path == Pump
      ? () => new BlockEntityMpFluidPump()
      : () => new BlockEntityMpBlower();

  #endregion

  #region Creative builds

  [Theory]
  [InlineData(Pump, true)]
  [InlineData(Pump, false)]
  [InlineData(Blower, true)]
  [InlineData(Blower, false)]
  public void A_creative_build_broken_without_a_reload_refunds_oak_and_iron(
    string path,
    bool emptyHotbar
  ) {
    var rig = new Rig(path, "oak", Entity(path));
    rig.Creative();
    rig.Hotbar(emptyHotbar ? Array.Empty<ItemStack>() : rig.Bill(1));
    var bill = new List<ItemStack>();
    // exlib's 1.20 and 1.21 port refuses the pipe stage of an empty-hotbar build, whose {metal}
    // was never recorded; 1.22 builds it.
    for (int stage = 1; stage < Stages(path).Count && rig.Interact(); stage++)
      bill.AddRange(rig.Bill(stage));
    Assert.NotEmpty(bill);

    rig.Break();

    Assert.Equal(Tally(bill), Tally(rig.Drops));
  }

  #endregion

  #region Payment

  [Theory]
  [InlineData("supportbeam-oak", true)]
  [InlineData("supportbeam-tarnishedmetal-iron", false)]
  public void The_blower_beam_stage_takes_wooden_beams_only(
    string beam,
    bool accepted
  ) {
    var rig = new Rig(Blower);
    Block block = rig.Block("game:" + beam);

    var stacks = rig.Bill(1).ToList();
    stacks[0] = new ItemStack(block, stacks[0].StackSize);
    rig.Hotbar(stacks);

    Assert.Equal(accepted, rig.Interact());
  }

  // Fails when the stage admits its stored wood in two variants: with OnAttemptConstruct cleared or
  // the mixed-variant check removed from exlib's construction, it takes both woods.
  [Fact]
  public void The_blower_beam_stage_refuses_beams_of_two_woods() {
    var rig = new Rig(Blower);
    var stacks = rig.Bill(1).ToList();
    Block pine = rig.Block("game:supportbeam-pine", ("wood", "pine"));
    stacks[0].StackSize = 2;
    stacks.Insert(1, new ItemStack(pine, 2));
    rig.Hotbar(stacks);

    Assert.False(rig.Interact());
    Assert.Equal(
      new Dictionary<string, int> {
        ["game:metalnailsandstrips-iron"] = 2,
        ["game:supportbeam-oak"] = 2,
        ["game:supportbeam-pine"] = 2,
      },
      Tally(rig.Held)
    );
  }

  #endregion

  private static Dictionary<string, int> Tally(IEnumerable<ItemStack> stacks) =>
    stacks
      .GroupBy(s => s.Collectible.Code.ToString())
      .OrderBy(g => g.Key)
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));
}
