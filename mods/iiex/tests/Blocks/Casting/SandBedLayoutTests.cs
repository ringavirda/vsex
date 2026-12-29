using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Casting.Beds;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the sand bed's slots: the six controls and the cell each one's metal sits in, their capacities, and the shape elements that draw each carved state.</summary>
public class SandBedLayoutTests {
  private static List<BedSlotState> AllSand() =>
    [.. Enumerable.Repeat(BedSlotState.Sand, SandBedLayout.Slots.Length)];

  #region Slots and controls

  [Fact]
  public void The_bed_is_a_main_channel_and_five_sow_rows() {
    Assert.Equal(6, SandBedLayout.Slots.Length);
    BedSlot main = Assert.Single(SandBedLayout.Slots, s => s.IsMain);
    Assert.Equal(new BedSlot(BedSlot.MainRow), main);
    Assert.Equal([1, 2, 3, 4, 5], SandBedLayout.RowSlots.Select(s => s.Row));
  }

  // Fails when the main channel's control id is not the basin or a row's is not row{n}.
  [Fact]
  public void Six_controls_each_work_one_slot() {
    Assert.Equal(
      new BedSlot(BedSlot.MainRow),
      SandBedLayout.SlotOfControl("basin")
    );
    for (int row = 1; row <= 5; row++)
      Assert.Equal(new BedSlot(row), SandBedLayout.SlotOfControl($"row{row}"));
    Assert.Equal(
      ["basin", "row1", "row2", "row3", "row4", "row5"],
      SandBedLayout.Slots.Select(s => s.ControlId)
    );
    Assert.Null(SandBedLayout.SlotOfControl("row6"));
    Assert.Null(SandBedLayout.SlotOfControl("row0"));
    Assert.Null(SandBedLayout.SlotOfControl(null));
  }

  [Fact]
  public void Slot_order_is_stable_because_states_persist_by_index() {
    Assert.Equal(new BedSlot(0), SandBedLayout.Slots[0]);
    Assert.Equal(new BedSlot(1), SandBedLayout.Slots[1]);
    Assert.Equal(new BedSlot(5), SandBedLayout.Slots[5]);
    Assert.Equal(-1, SandBedLayout.IndexOf(new BedSlot(6)));
  }

  #endregion

  #region Home cells

  // Each row's home is the cell its sow channel is drawn in (CastingBedFootprintGuards checks that against the
  // shape at all four facings). Fails when any home moves, the rows 3 to 5 back to z 3, 4, 5 among them.
  [Theory]
  [InlineData(0, 0, 1)]
  [InlineData(1, -2, 0)]
  [InlineData(2, -2, 1)]
  [InlineData(3, -2, 2)]
  [InlineData(4, -2, 3)]
  [InlineData(5, -2, 4)]
  public void Each_slots_metal_sits_in_its_home_cell(int row, int dx, int dz) {
    Assert.Equal((dx, dz), SandBedLayout.HomeOf(new BedSlot(row)));
    Assert.Equal(new BedSlot(row), SandBedLayout.SlotAt(dx, dz));
  }

  [Fact]
  public void The_principals_own_cell_holds_no_slot() {
    Assert.Null(SandBedLayout.SlotAt(0, 0));
  }

  [Fact]
  public void Cells_off_the_bed_are_not_slots() {
    Assert.Null(SandBedLayout.SlotAt(2, 1));
    Assert.Null(SandBedLayout.SlotAt(0, -1));
    Assert.Null(SandBedLayout.SlotAt(-2, 5)); // the last cell holds no sow channel
    Assert.Null(SandBedLayout.SlotAt(-3, 0));
  }

  [Fact]
  public void Homes_are_distinct_cells() {
    Assert.Equal(
      SandBedLayout.Slots.Length,
      SandBedLayout.Slots.Select(SandBedLayout.HomeOf).Distinct().Count()
    );
  }

  #endregion

  #region What a slot will accept

  [Fact]
  public void The_main_channel_takes_a_runner_and_never_a_mold() {
    var main = new BedSlot(BedSlot.MainRow);
    Assert.True(main.Accepts(BedSlotState.Runner));
    Assert.True(main.Accepts(BedSlotState.Sand));
    Assert.False(main.Accepts(BedSlotState.Mold));
  }

  [Fact]
  public void A_sow_row_takes_a_mold_and_never_a_runner() {
    var row = new BedSlot(3);
    Assert.True(row.Accepts(BedSlotState.Mold));
    Assert.True(row.Accepts(BedSlotState.Sand));
    Assert.False(row.Accepts(BedSlotState.Runner));
  }

  [Fact]
  public void An_impossible_state_renders_as_sand_rather_than_throwing() {
    var row = new BedSlot(2);
    Assert.Equal(
      SandBedLayout.PathsFor(row, BedSlotState.Sand),
      SandBedLayout.PathsFor(row, BedSlotState.Runner)
    );
  }

  #endregion

  #region Pig and capacities

  // Fails when PigUnits or PigVoxels moves off 75 u in 30 voxels, or the 2.5 u per voxel drifts.
  [Fact]
  public void The_pig_is_75_units_in_30_voxels() {
    Assert.Equal(75, IronIndustryExpanded.Items.Materials.ItemPig.PigUnits);
    Assert.Equal(
      30,
      IronIndustryExpanded.Items.Materials.PigBreaking.PigVoxels
    );
    Assert.Equal(
      2.5f,
      IronIndustryExpanded.Items.Materials.PigBreaking.UnitsPerVoxel
    );
  }

  // Fails when MainCapacity moves off 555 u.
  [Fact]
  public void The_main_channel_holds_555_units() {
    Assert.Equal(555, SandBedLayout.MainCapacity);
    Assert.Equal(
      555,
      SandBedLayout.CapacityOf(new BedSlot(0), BedSlotState.Runner)
    );
  }

  // Fails when SowCapacity moves off 270 u: the row stops holding its sow and 18 pigs, 1620.
  [Fact]
  public void A_row_holds_its_sow_and_eighteen_pigs() {
    Assert.Equal(270, SandBedLayout.SowCapacity);
    Assert.Equal(18, SandBedLayout.FurrowsPerSow);
    Assert.Equal(1620, SandBedLayout.RowCapacity);
    foreach (BedSlot row in SandBedLayout.RowSlots)
      Assert.Equal(1620, SandBedLayout.CapacityOf(row, BedSlotState.Mold));
  }

  [Fact]
  public void A_fully_carved_bed_holds_8655_units_and_ninety_pigs() {
    Assert.Equal(90, SandBedLayout.BedCapacity);
    Assert.Equal(8655, SandBedLayout.BedUnits);
    Assert.Equal(
      SandBedLayout.BedUnits,
      SandBedLayout.Slots.Sum(s =>
        SandBedLayout.CapacityOf(
          s,
          s.IsMain ? BedSlotState.Runner : BedSlotState.Mold
        )
      )
    );
  }

  [Fact]
  public void A_state_a_slot_cannot_hold_has_no_cavity() {
    Assert.Equal(
      0,
      SandBedLayout.CapacityOf(new BedSlot(2), BedSlotState.Sand)
    );
    Assert.Equal(
      0,
      SandBedLayout.CapacityOf(new BedSlot(2), BedSlotState.Runner)
    );
    Assert.Equal(
      0,
      SandBedLayout.CapacityOf(new BedSlot(0), BedSlotState.Mold)
    );
  }

  // Fails when a furrow stops holding exactly one brick: 18 pigs' worth of slag then leaves a remainder.
  [Fact]
  public void A_brick_and_a_pig_share_a_furrow_so_neither_pour_strands_a_remainder() {
    Assert.Equal(
      IronIndustryExpanded.Items.Materials.ItemPig.PigUnits,
      IronIndustryExpanded.Items.Materials.SlagItemDefinitions.SlagBrickUnits
    );
    Assert.Equal(
      0,
      SandBedLayout.FurrowsPerSow
        * IronIndustryExpanded.Items.Materials.ItemPig.PigUnits
        % IronIndustryExpanded
          .Items
          .Materials
          .SlagItemDefinitions
          .SlagBrickUnits
    );
  }

  #endregion

  #region Element naming

  [Fact]
  public void A_row_names_its_sow_channel_and_eighteen_furrows() {
    string[] names = [.. SandBedLayout.CarvedNames(new BedSlot(3))];
    Assert.Equal(19, names.Length);
    Assert.Equal("SowChannel3", names[0]);
    Assert.Equal("Furrow3_1", names[1]);
    Assert.Equal("Furrow3_18", names[18]);
    Assert.Equal(["MainChannel"], SandBedLayout.CarvedNames(new BedSlot(0)));
  }

  [Fact]
  public void Carved_and_sand_paths_differ_by_the_Full_twin() {
    Assert.Equal(
      "SandRunners/Sow4/SowChannel4/*",
      SandBedLayout.PathsFor(new BedSlot(4), BedSlotState.Mold).First()
    );
    Assert.Equal(
      "SandRunners/Sow4/SowChannel4Full/*",
      SandBedLayout.PathsFor(new BedSlot(4), BedSlotState.Sand).First()
    );
    Assert.Equal(
      "SandRunners/Main/MainChannel/*",
      SandBedLayout.PathsFor(new BedSlot(0), BedSlotState.Runner).Single()
    );
    Assert.Equal(
      "SandRunners/Main/MainChannelFull/*",
      SandBedLayout.PathsFor(new BedSlot(0), BedSlotState.Sand).Single()
    );
  }

  #endregion

  #region Selective-element paths

  [Fact]
  public void Every_path_keeps_its_whole_subtree() {
    Assert.All(
      SandBedLayout.CarvedElements(AllSand()),
      p => Assert.EndsWith("/*", p)
    );
  }

  [Fact]
  public void No_ancestor_is_ever_named_on_its_own() {
    string[] paths = SandBedLayout.CarvedElements(AllSand());
    foreach (string group in new[] { "SandRunners", "SandRunners/Sow1" }) {
      Assert.DoesNotContain(group, paths);
      Assert.DoesNotContain(group + "/*", paths);
    }
  }

  [Fact]
  public void A_carved_bed_draws_each_slots_elements_once() {
    string[] paths = SandBedLayout.CarvedElements(AllSand());
    Assert.Equal(1 + 5 * 19, paths.Length);
    Assert.Equal(paths.Length, paths.Distinct().Count());
  }

  [Fact]
  public void Carving_one_slot_changes_only_that_slot() {
    List<BedSlotState> states = AllSand();
    string[] before = SandBedLayout.CarvedElements(states);
    states[2] = BedSlotState.Mold; // row 2

    string[] after = SandBedLayout.CarvedElements(states);
    Assert.Equal(19, after.Except(before).Count());
    Assert.Contains("SandRunners/Sow2/Furrow2_18/*", after);
    Assert.DoesNotContain("SandRunners/Sow2/Furrow2_18Full/*", after);
    Assert.Contains("SandRunners/Sow3/Furrow3_18Full/*", after);
  }

  [Fact]
  public void A_short_or_missing_state_list_renders_an_uncarved_bed() {
    Assert.Equal(
      SandBedLayout.CarvedElements(AllSand()),
      SandBedLayout.CarvedElements(null)
    );
    Assert.Equal(
      SandBedLayout.CarvedElements(AllSand()),
      SandBedLayout.CarvedElements([BedSlotState.Sand, BedSlotState.Sand])
    );
  }

  #endregion

  #region Composing with the construction behaviour

  private static readonly string[] Built =
  [
    "Base/*",
    "BaseExtension/*",
    "SandRunners/*",
  ];

  [Fact]
  public void Before_construction_completes_the_builder_is_left_alone() {
    Assert.Equal(
      Built,
      SandBedLayout.Compose(Built, AllSand(), constructed: false)
    );
  }

  [Fact]
  public void Completing_construction_expands_the_sand_group_into_one_entry_per_element() {
    string[] composed = SandBedLayout.Compose(
      Built,
      AllSand(),
      constructed: true
    );

    Assert.DoesNotContain("SandRunners/*", composed);
    Assert.Contains("Base/*", composed);
    Assert.Contains("BaseExtension/*", composed);
    Assert.Contains("SandRunners/Main/MainChannelFull/*", composed);
    Assert.Contains("SandRunners/Sow5/Furrow5_18Full/*", composed);
  }

  [Fact]
  public void A_freshly_built_bed_is_uncarved() {
    Assert.Equal(BedSlotState.Sand, default(BedSlotState));

    string[] composed = SandBedLayout.Compose(
      Built,
      new BedSlotState[SandBedLayout.Slots.Length],
      true
    );
    foreach (BedSlot slot in SandBedLayout.Slots)
      Assert.All(
        SandBedLayout.PathsFor(slot, BedSlotState.Sand),
        p => Assert.Contains(p, composed)
      );
  }

  [Fact]
  public void Composing_runs_over_the_builders_own_list_so_a_later_stage_cannot_clobber_it() {
    string[] built = [.. Built, "Chimney/*"];
    string[] composed = SandBedLayout.Compose(
      built,
      AllSand(),
      constructed: true
    );
    Assert.Contains("Chimney/*", composed);
  }

  [Fact]
  public void An_absent_builder_list_still_yields_a_drawable_bed() {
    Assert.Equal(
      SandBedLayout.CarvedElements(AllSand()),
      SandBedLayout.Compose(null, AllSand(), constructed: true)
    );
    Assert.Empty(SandBedLayout.Compose(null, AllSand(), constructed: false));
  }

  #endregion

  #region The art actually has these elements

  [Fact]
  public void Every_element_this_can_emit_exists_in_the_shipped_shape() {
    // Element names are literals against art; a missing one renders as a hole in the bed, not an error.
    HashSet<string> inShape = ShapeElementNames("casting/sandcastingbed");

    foreach (BedSlot slot in SandBedLayout.Slots) {
      Assert.Contains(SandBedLayout.GroupOf(slot), inShape);
      foreach (string name in SandBedLayout.CarvedNames(slot)) {
        Assert.True(inShape.Contains(name), $"shape has no element '{name}'");
        Assert.True(
          inShape.Contains(name + "Full"),
          $"shape has no element '{name}Full'"
        );
      }
    }

    Assert.Contains(SandBedLayout.RunnersGroup, inShape);
  }

  [Fact]
  public void The_shipped_shape_has_no_leftovers_from_the_four_row_bed() {
    HashSet<string> inShape = ShapeElementNames("casting/sandcastingbed");
    foreach (
      string retired in new[]
      {
        "RunnerRow1",
        "RunnerCenter1",
        "Mold1E",
        "Mold1EFull",
        "Mold4W",
      }
    )
      Assert.False(
        inShape.Contains(retired),
        $"shipped shape still carries retired element '{retired}'"
      );
  }

  private static HashSet<string> ShapeElementNames(string shapePath) {
    string file = System.IO.Path.Combine(
      System.AppContext.BaseDirectory,
      "assets",
      "iiex",
      "shapes",
      shapePath.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".json"
    );
    Assert.True(System.IO.File.Exists(file), $"shape asset not found: {file}");

    var names = new HashSet<string>();
    void Walk(Newtonsoft.Json.Linq.JToken? elements) {
      if (elements == null)
        return;
      foreach (Newtonsoft.Json.Linq.JToken el in elements) {
        if (el["name"]?.ToString() is { Length: > 0 } n)
          names.Add(n);
        Walk(el["children"]);
      }
    }
    Walk(
      Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(file))[
        "elements"
      ]
    );
    return names;
  }

  #endregion
}
