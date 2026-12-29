using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The crucible furnace's drawing: one column of ash pit, hearth, damper and flue, then the
/// first course of a chimney the player carries up.
/// </summary>
public class CrucibleFurnaceLayoutTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static ExBlockDef Def =>
    BlockCrucibleFurnaceCore.Definitions("iiex").Single();

  private static ExBlockDef HearthDef =>
    BlockCrucibleHearth.Definitions("iiex").Single();

  /// <summary>The furnace stood at <paramref name="side"/>, completing itself from a raised
  /// footprint.</summary>
  private static (BlockEntityCrucibleFurnace Furnace, StructureRig Rig) Stood(
    string side
  ) {
    var furnace = new BlockEntityCrucibleFurnace();
    StructureRig rig = Stand(
      furnace,
      Def,
      Anchor,
      "iiex:furnace-cruciblecore-tier1",
      side
    );
    return (furnace, rig);
  }

  #endregion

  #region The drawing

  /// <summary>One fire cell, and it is the hearth.</summary>
  [Fact]
  public void The_fire_and_the_work_are_one_cell() {
    Assert.Equal(
      [new Vec3i(0, 3, -2)],
      RoleCellsOf(Def, FurnaceCellRoles.Firebox)
    );
  }

  /// <summary>One declared course, at the top of a chimney that rises beside the pot hole
  /// rather than over it.</summary>
  [Fact]
  public void The_flue_is_one_course_at_the_stack_base() {
    var flue = RoleCellsOf(Def, FurnaceCellRoles.Flue);

    Assert.Equal([new Vec3i(0, 5, 0)], flue);
  }

  /// <summary>The damper sits in the underfloor flue, between the ash pit and the foot of the
  /// chimney.</summary>
  [Fact]
  public void The_damper_is_at_the_foot_of_the_stack_not_its_top() {
    var damper = RoleCellsOf(Def, FurnaceCellRoles.Damper);
    var flue = RoleCellsOf(Def, FurnaceCellRoles.Flue);

    Assert.Equal([new Vec3i(0, 1, -1)], damper);
    Assert.All(flue, c => Assert.True(c.Y > damper[0].Y));
  }

  /// <summary>Exactly these four roles: Damper, Firebox, Flue and nosnow.</summary>
  [Fact]
  public void The_drawing_marks_exactly_firebox_flue_damper_and_nosnow() {
    // Sorted by key (ordinal): "Damper" < "Firebox" < "Flue" < "nosnow".
    Assert.Equal(["Damper", "Firebox", "Flue", "nosnow"], RoleNamesOf(Def));
  }

  #endregion

  #region Standing it up

  /// <summary>It completes at every facing, from a raised footprint and without being told
  /// to.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_furnace_completes_at_every_facing(string side) {
    Assert.True(Stood(side).Furnace.StructureComplete);
  }

  /// <summary>The hearth resolves as the furnace's own part at every facing.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_hearth_resolves_as_the_furnaces_own_part(string side) {
    (BlockEntityCrucibleFurnace furnace, StructureRig rig) = Stood(side);
    SeatCrucibleHearth(rig, furnace, unitsPerCell: 12);

    Assert.NotNull(furnace.Hearth);
    Assert.Equal(
      furnace.Hearth,
      furnace
        .FireboxCells.Select(c =>
          rig.World.World.BlockAccessor.GetBlockEntity(c)
        )
        .Single()
    );
  }

  /// <summary>This furnace has no work door: the lid over the pot hole is its mouth.</summary>
  [Fact]
  public void The_lid_over_the_pot_hole_is_the_mouth() {
    var door = (Vec3i?)
      ReflectionHelpers.GetProperty(
        new BlockEntityCrucibleFurnace(),
        "DoorCell"
      );

    Assert.NotNull(door);
    Assert.Contains("chargelid", At(LayoutOf(Def), door!));
  }

  #endregion

  #region The hearth blocktype

  /// <summary>The hearth carries the fuel bed behaviour.</summary>
  [Fact]
  public void The_hearth_is_a_fuel_bed() {
    var behaviours = HearthDef.ToJson()["entityBehaviors"];

    Assert.NotNull(behaviours);
    Assert.Contains("iiex.BEBehaviorFirebox", behaviours!.ToString());
  }

  /// <summary>The hearth wears whatever refractory it was built from.</summary>
  [Fact]
  public void The_hearth_wears_the_tier_it_was_built_from() {
    Assert.Equal(
      "game:block/clay/refractory/{tier}/front1",
      (string?)HearthDef.ToJson()["textures"]!["front1"]!["base"]
    );
    Assert.Equal(
      ["tier1", "tier2", "tier3"],
      HearthDef.ToJson()["variantgroups"]!.First(g =>
        (string?)g["code"] == "tier"
      )["states"]!
        .Select(s => (string)s!)
        .ToArray()
    );
  }

  #endregion

  #region The four holes

  /// <summary>Four holes, and the element names are the shape's own.</summary>
  [Fact]
  public void Every_hole_names_the_elements_the_shape_declares() {
    Assert.Equal(4, CrucibleHearthLayout.Holes);
    Assert.Equal(CrucibleHearthLayout.Holes, CrucibleHearthLayout.All.Count);

    var names = ShapeElementNames();
    foreach (CrucibleHearthLayout.Hole hole in CrucibleHearthLayout.All) {
      Assert.Contains(CrucibleHearthLayout.Pot(hole), names);
      Assert.Contains(CrucibleHearthLayout.Charge(hole), names);
      Assert.Contains(CrucibleHearthLayout.Slag(hole), names);
      Assert.Contains(CrucibleHearthLayout.Cover(hole), names);
    }
  }

  /// <summary>An empty hearth draws its structure and its bed and nothing else; a loaded hole
  /// adds one element per thing standing in it.</summary>
  [Fact]
  public void A_hole_draws_one_element_for_each_thing_in_it() {
    var empty = new CrucibleHearthLayout.HoleContents[4];
    string[] bare = CrucibleHearthLayout.ElementsFor(empty, null, 6);

    Assert.Equal(BlockFirebox.ElementsFor(null, 6), bare);

    var loaded = new CrucibleHearthLayout.HoleContents[4];
    loaded[0] = new(Pot: true, Charge: true, Slag: true, Cover: true);
    loaded[2] = new(Pot: true, Charge: false, Slag: false, Cover: false);

    string[] drawn = CrucibleHearthLayout.ElementsFor(loaded, null, 6);

    Assert.Equal(bare.Length + 5, drawn.Length);
    Assert.Contains(
      CrucibleHearthLayout.Cover(CrucibleHearthLayout.Hole.NorthWest),
      drawn
    );
    Assert.DoesNotContain(
      CrucibleHearthLayout.Cover(CrucibleHearthLayout.Hole.SouthEast),
      drawn
    );
  }

  /// <summary>A hearth's own bed names its courses, not always the shipped default.</summary>
  [Fact]
  public void The_bed_courses_come_from_the_bed_actually_handed_in() {
    var world = new TestWorld();
    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );
    bed.Initialize(
      world.Api,
      new JsonObject(
        new JObject { ["bedElement"] = "CoalLayers", ["layerPrefix"] = "L" }
      )
    );

    var empty = new CrucibleHearthLayout.HoleContents[4];
    string[] drawn = CrucibleHearthLayout.ElementsFor(empty, bed, 2);

    Assert.Contains("CoalLayers/L1", drawn);
    Assert.Contains("CoalLayers/L2", drawn);
    Assert.DoesNotContain("Coke/CokeL1", drawn);
  }

  private static System.Collections.Generic.HashSet<string> ShapeElementNames() {
    var json = Newtonsoft.Json.Linq.JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "cruciblehearth.json"
        )
      )
    );
    var names = new System.Collections.Generic.HashSet<string>();

    void Walk(Newtonsoft.Json.Linq.JToken? elements, string prefix) {
      foreach (
        Newtonsoft.Json.Linq.JToken e in elements
          ?? new Newtonsoft.Json.Linq.JArray()
      ) {
        string name = prefix + (string)e["name"]!;
        names.Add(name);
        Walk(e["children"], name + "/");
      }
    }
    Walk(json["elements"], "");
    return names;
  }

  #endregion
}
