using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins furnace layouts against the blocks that exist and the shape elements the shipped art has.</summary>
public class FurnacePartsTests {
  private static Shape LoadShape(string name) {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      $"{name}.json"
    );
    return JsonConvert.DeserializeObject<Shape>(File.ReadAllText(path))!;
  }

  private static HashSet<string> PathsOf(string shapeName) =>
    [.. ExShapeElements.AllPaths(LoadShape(shapeName))];

  #region Every layout code resolves to a real block

  [Fact]
  public void Every_multiblock_layout_code_names_a_block_that_exists() {
    IReadOnlyList<string> missing = MultiblockCodes.Unresolvable(
      out int checkedCodes,
      (
        "iiex",
        typeof(BlockStructures.Furnaces.Blocks.BlockPuddlingHearth).Assembly
      ),
      ("exlib", typeof(ExpandedLib.Structures.StructureFillers).Assembly)
    );
    Assert.True(
      missing.Count == 0,
      "Layout codes with no block behind them:\n" + string.Join("\n", missing)
    );

    Assert.True(
      checkedCodes >= 18,
      $"only {checkedCodes} layout codes examined - is collection broken?"
    );
  }

  [Fact]
  public void No_layout_pins_a_network_nodes_orientation() {
    IReadOnlyList<string> pinned = PinnedNetworkNodes.Violations(
      out int checkedCodes,
      (
        "iiex",
        typeof(BlockStructures.Furnaces.Blocks.BlockPuddlingHearth).Assembly
      ),
      ("exlib", typeof(ExpandedLib.Structures.StructureFillers).Assembly)
    );
    Assert.True(
      pinned.Count == 0,
      "Layouts pinning a network node:\n" + string.Join("\n", pinned)
    );
    Assert.True(
      checkedCodes > 0,
      "no pinned codes examined - is collection broken?"
    );
  }

  #endregion

  #region Hearth element names match the shipped art

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Every_puddling_hearth_element_exists_in_the_shape(int row) {
    HashSet<string> art = PathsOf("puddlinghearth");
    Assert.Contains(PuddlingHearthLayout.FettleElement(row), art);
    for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++) {
      Assert.Contains(PuddlingHearthLayout.PigElement(row, i), art);
      for (int c = 0; c < PuddlingHearthLayout.ChunksPerPlace; c++)
        Assert.Contains(PuddlingHearthLayout.ChunkElement(row, i, c), art);
    }
  }

  [Fact]
  public void Every_ball_element_exists_in_the_shape() {
    HashSet<string> art = PathsOf("puddlinghearth");
    for (int b = 0; b < 6; b++)
      Assert.Contains(PuddlingHearthLayout.BallElement(b), art);
    Assert.DoesNotContain("Balls/Ball7", art);
  }

  [Fact]
  public void Every_heating_hearth_element_exists_in_the_shape() {
    HashSet<string> art = PathsOf("heatinghearth");
    foreach (HearthRows.Row row in HearthRows.All)
      foreach (
        HeatingHearthLayout.Stock stock in Enum.GetValues<HeatingHearthLayout.Stock>()
      ) {
        // Element() ends in the "/*" subtree marker; the art holds the bare path.
        string el = HeatingHearthLayout.Element(row, stock)[..^2];
        Assert.Contains(el, art);
      }
  }

  /// <summary>The bath elements the melted state names exist in the shipped hearth shape.</summary>
  [Fact]
  public void The_bath_group_exists_in_the_shipped_hearth_shape() {
    HashSet<string> art = PathsOf("puddlinghearth");

    // ElementsFor emits the "/*" subtree marker; the art holds the bare group path.
    Assert.Contains(PuddlingHearthLayout.BathElement[..^2], art);
    Assert.Equal(
      PuddlingHearthLayout.Rows,
      art.Count(p =>
        p.StartsWith("Bath/", StringComparison.Ordinal)
        && p.Count(c => c == '/') == 1
      )
    );
  }

  /// <summary>Every construction stage's group and every part the door's animator draws exist in the shipped
  /// hearth shape. Fails if a stage group or a door part is renamed in the art and not in the code.</summary>
  [Fact]
  public void The_hearth_stage_groups_and_door_parts_exist() {
    HashSet<string> art = PathsOf("puddlinghearth");
    for (
      int stage = 0;
      stage < PuddlingHearthLayout.StageElements.Length;
      stage++
    )
      foreach (string group in PuddlingHearthLayout.StageGroups(stage))
        Assert.Contains(group, art);
    foreach (string part in BlockEntityPuddlingFurnace.DoorParts)
      Assert.Contains(part, art);
  }

  [Fact]
  public void The_structural_groups_every_hearth_always_draws_exist() {
    foreach (string group in new[] { "Base", "BaseExtension", "Bed" })
      Assert.Contains(group, PathsOf("heatinghearth"));
  }

  [Fact]
  public void The_four_pig_elements_are_distinct_and_cover_the_whole_charge() {
    var all = new HashSet<string>();
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        all.Add(PuddlingHearthLayout.PigElement(row, i));
    Assert.Equal(PuddlingHearthLayout.PigCapacity, all.Count);
  }

  [Fact]
  public void The_row_element_groups_are_not_in_name_order() {
    Assert.Equal(
      "Fillings/Items1",
      HearthRows.ElementGroup(HearthRows.Row.Left)
    );
    Assert.Equal(
      "Fillings/Items3",
      HearthRows.ElementGroup(HearthRows.Row.Centre)
    );
    Assert.Equal(
      "Fillings/Items2",
      HearthRows.ElementGroup(HearthRows.Row.Right)
    );
  }

  #endregion

  #region The access rule

  [Fact]
  public void A_loaded_centre_blocks_both_flanks_but_never_itself() {
    Assert.True(HearthRows.CanReach(HearthRows.Row.Centre, centreLoaded: true));
    Assert.False(HearthRows.CanReach(HearthRows.Row.Left, centreLoaded: true));
    Assert.False(HearthRows.CanReach(HearthRows.Row.Right, centreLoaded: true));

    Assert.Equal(3, HearthRows.Reachable(centreLoaded: false).Count());
    Assert.Equal(
      [HearthRows.Row.Centre],
      HearthRows.Reachable(centreLoaded: true)
    );
  }

  [Theory]
  [InlineData(-1, HearthRows.Row.Left)]
  [InlineData(0, HearthRows.Row.Centre)]
  [InlineData(1, HearthRows.Row.Right)]
  public void A_cell_offset_picks_its_row(int x, HearthRows.Row expected) =>
    Assert.Equal(
      expected,
      HearthRows.FromLocalOffset(new Vintagestory.API.MathTools.Vec3i(x, 0, 0))
    );

  [Fact]
  public void An_offset_off_the_bed_is_no_row_at_all() {
    Assert.Null(
      HearthRows.FromLocalOffset(new Vintagestory.API.MathTools.Vec3i(2, 0, 0))
    );
    Assert.Null(
      HearthRows.FromLocalOffset(new Vintagestory.API.MathTools.Vec3i(0, 1, 0))
    );
  }

  #endregion

  #region Stock recognition

  [Theory]
  [InlineData("caststock-billet", HeatingHearthLayout.Stock.CastBillet)]
  [InlineData("caststock-bloom", HeatingHearthLayout.Stock.CastBloom)]
  [InlineData("caststock-slab", HeatingHearthLayout.Stock.CastSlab)]
  public void The_hearth_recognises_every_form_it_has_a_bed_for(
    string path,
    HeatingHearthLayout.Stock want
  ) => Assert.Equal(want, HeatingHearthLayout.StockOf(path));

  [Fact]
  public void Every_cast_stock_code_the_mod_actually_ships_is_recognised() {
    foreach ((string form, _, _) in CastStockItemDefinitions.Forms)
      Assert.True(
        HeatingHearthLayout.StockOf($"caststock-{form}") != null,
        $"the hearth does not recognise the shipped caststock-{form}"
      );
  }

  [Theory]
  [InlineData("pig")]
  [InlineData("ingot-castiron")]
  [InlineData("")]
  [InlineData(null)]
  public void Anything_the_hearth_cannot_reheat_is_refused(string? path) =>
    Assert.Null(HeatingHearthLayout.StockOf(path));

  #endregion
}
