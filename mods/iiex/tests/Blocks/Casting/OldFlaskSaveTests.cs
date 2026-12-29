using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A flask saved under a pattern that no longer resolves, or has no entry for the flask any more, loads, keeps its metal and is shaken out.</summary>
public class OldFlaskSaveTests {
  private const int Units = 100;

  private static CastingCellScenes Flask(string station) =>
    station switch {
      "floorflask" => CastingCellScenes.RammedFullFloorFlask(),
      "pitflask" => CastingCellScenes.RammedFullPitFlask(),
      "longflask" => CastingCellScenes.RammedFullLongFlask(),
      _ => CastingCellScenes.RammedFull(),
    };

  /// <summary>A fresh flask loading the save of one poured full through a pattern of <paramref name="saved"/>: with the pattern gone (<paramref name="gone"/> true), or kept with an entry for another flask only.</summary>
  private static CastingCellScenes Loaded(
    string station,
    string saved,
    bool gone
  ) {
    var before = Flask(station);
    before.Interact(before.PatternStack(saved, size: station, capacity: Units));
    before.PourUntilFull(1500f);
    var tree = new TreeAttribute();
    before.Cell.ToTreeAttributes(tree);

    var rig = Flask(station);
    if (gone)
      tree.SetString("cc_pattern", "iiex:pattern-castvanished");
    else
      rig.PatternStack(
        saved,
        size: station == "smallflask" ? "longflask" : "smallflask"
      );
    rig.World.Log.Expect(EnumLogType.Warning, "has no entry for");
    rig.Cell.FromTreeAttributes(tree, rig.World.World);
    return rig;
  }

  public static TheoryData<string, bool> Cases() {
    var data = new TheoryData<string, bool>();
    foreach (
      string station in new[]
      {
        "smallflask",
        "floorflask",
        "pitflask",
        "longflask",
      }
    )
      foreach (bool gone in new[] { true, false })
        data.Add(station, gone);
    return data;
  }

  // Fails when the unheld pattern's impression is kept (the rewrite of the saved tree dropped), so the flask has no spec and cannot be shaken out.
  [Theory]
  [MemberData(nameof(Cases))]
  public void The_flask_loads_without_an_impression_and_keeps_its_metal(
    string station,
    bool gone
  ) {
    var rig = Loaded(station, "castold", gone);

    Assert.False(rig.Cell.HasImpression);
    Assert.Equal(0, rig.Cell.Pressed);
    Assert.Equal(
      Units,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount
    );
    Assert.Equal(SandStationLevel.Full, rig.Cell.Sand);
  }

  // Fails when a solid pour with no impression cannot be shaken out, or comes back as other than its units in bits of five.
  [Theory]
  [MemberData(nameof(Cases))]
  public void The_metal_is_shaken_out_as_bits(string station, bool gone) {
    var rig = Loaded(station, "castold", gone).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack bits = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, bits.Collectible.Code.ToString());
    Assert.Equal(Units / 5, bits.StackSize);
    Assert.Equal(0, rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
  }

  // Fails when the metal is shaken out while it is still liquid.
  [Fact]
  public void Liquid_metal_is_not_shaken_out() {
    var rig = Loaded("floorflask", "castold", gone: true);

    rig.InteractEmptyHanded();

    Assert.Empty(rig.Harvested);
    Assert.Equal("exlib-sandstation-toohot", rig.LastError);
  }

  // Fails when a flask with a pattern that still has an entry for it loses its impression on load.
  [Fact]
  public void A_pattern_that_still_has_its_entry_keeps_the_impression() {
    var rig = Flask("floorflask");
    rig.Interact(rig.PatternStack("castkept", size: "floorflask"));
    var tree = new TreeAttribute();
    rig.Cell.ToTreeAttributes(tree);

    rig.Cell.FromTreeAttributes(tree, rig.World.World);

    Assert.True(rig.Cell.HasImpression);
    Assert.Equal(1, rig.Cell.Pressed);
  }

  // Fails when a flask saved part poured keeps the capacity it was saved with.
  [Theory]
  [InlineData("pitflask", "casthollowfirereducer", 390, 535 + 190)]
  [InlineData("pitflask", "casthollowfirenozzle", 105, 255 + 65)]
  [InlineData("pitflask", "casthollowfirecock", 85, 185 + 55)]
  [InlineData("longflask", "castpuddlingchimneytop", 1588, 681 + 250)]
  public void A_part_poured_flask_takes_the_shipped_units_after_loading(
    string station,
    string type,
    int saved,
    int full
  ) {
    var before = Flask(station);
    if (before.Cell is BlockEntitySandCastingLongFlask flask)
      flask.FitCope();
    before.Interact(before.ShippedPatternStack(type));
    Assert.Null(before.LastError);
    before.Pour(100, 1500f);
    var tree = new TreeAttribute();
    before.Cell.ToTreeAttributes(tree);
    Assert.Equal(full, tree.GetInt("mc_patcap"));
    tree.SetInt("mc_patcap", saved);
    var rig = Flask(station);
    rig.ShippedPatternStack(type);

    rig.Cell.FromTreeAttributes(tree, rig.World.World);
    rig.World.Initialize(rig.Cell);
    var molten = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.Equal(100, molten.CellAmount);
    rig.Pour(2000, 1500f);

    Assert.Equal(full, molten.CellAmount);
  }
}
