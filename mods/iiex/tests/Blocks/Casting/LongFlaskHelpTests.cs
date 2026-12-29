using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's placed help: a line for each action the flask would take now with sand, a pattern,
/// a hammer or an empty hand, and none for a click that only refuses or does nothing.</summary>
public partial class LongFlaskCopeTests {
  // The construction lines of the base help resolve every item of the stages left to pay.
  private static void RegisterBills(Rig rig) {
    foreach (
      (string code, int count) in DragStages()
        .SelectMany(s => s)
        .Concat(CastKinds())
        .Concat(Hardware())
    )
      Stack(rig.World, code, count);
  }

  private static string[] HelpAt(Rig rig, string box) =>
    [
      .. rig
        .Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          new BlockSelection { Position = Origin.Copy(), SelectionBoxId = box },
          rig.Player.Player
        )
        .Select(w => w.ActionLangCode)
        .Where(code => code.StartsWith("iiex:longflask-help-")),
    ];

  private static string Line(string verb) => $"iiex:longflask-help-{verb}";

  [Fact]
  // Fails when the sand's lines are offered before the drag's stages are built.
  public void An_unbuilt_drag_offers_no_line() {
    Rig rig = Stand(lay: false);
    RegisterBills(rig);

    Assert.Empty(HelpAt(rig, "sand"));
  }

  [Fact]
  // Fails when the lines on the sand are a fixed list: ram stays after the sand is full, press shows before it.
  public void The_sand_offers_ram_until_it_is_full_and_press_after() {
    Rig rig = Stand();
    RegisterBills(rig);
    Assert.Equal([Line("ramdrag")], HelpAt(rig, "sand"));

    ReflectionHelpers.SetField(rig.Flask, "_sand", SandStationLevel.Full);

    Assert.Equal([Line("press")], HelpAt(rig, "sand"));
  }

  [Fact]
  // Fails when the cope's lines ignore its state: lift offered while wedged, or ram once the cope sand is full.
  public void The_shut_cope_offers_ram_then_lift_and_nothing_while_wedged() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    Assert.Equal([Line("ramcope"), Line("lift")], HelpAt(rig, "cope"));

    ReflectionHelpers.SetField(rig.Flask, "_copeSand", SandLevel.Full);
    Assert.Equal([Line("lift")], HelpAt(rig, "cope"));

    ReflectionHelpers.SetField(rig.Flask, "_wedged1", true);
    ReflectionHelpers.SetField(rig.Flask, "_wedged2", true);
    Assert.Empty(HelpAt(rig, "cope"));
  }

  [Fact]
  // Fails when an open cope offers ram or lift, or a cramp offers its wedge with the cope thrown back.
  public void The_open_cope_with_nothing_bedded_offers_no_line() {
    Rig rig = PayAll();

    Assert.Empty(HelpAt(rig, "cope"));
    Assert.Empty(HelpAt(rig, "cramp1"));
  }

  [Fact]
  // Fails when a cramp's line follows the other cramp's flag, or the wedge shows over a driven one.
  public void Each_cramp_offers_its_own_wedge_or_unwedge() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    ReflectionHelpers.SetField(rig.Flask, "_wedged1", true);

    Assert.Equal([Line("unwedge")], HelpAt(rig, "cramp1"));
    Assert.Equal([Line("wedge")], HelpAt(rig, "cramp2"));
  }
}
