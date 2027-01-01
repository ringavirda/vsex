using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The static ladle's block and bath: its 3 x 3 x 3 footprint, the clips its shape holds, the bath that
/// holds <c>LadleCapacity</c> and cools by its depth, and its save shape.</summary>
public class LadleTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    return world;
  }

  private static BlockEntityLadle Ladle(TestWorld world) {
    var be = new BlockEntityLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:molten-ladle-n", 60),
    };
    world.Attach(be);
    RccFake.Complete(be);
    return be;
  }

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    ExpandedLib.Industry.Molten.MoltenMetal.CreateStack(
      world.World,
      code,
      temp
    )!;

  private static JObject Def() =>
    DefinitionLayouts.Resolved(BlockLadle.Definitions("iiex").Single());

  private static JObject Shape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "molten", "ladle.json")
      )
    );

  private static JToken Element(JToken from, string name) =>
    from.SelectTokens("$..elements[?(@.name == '" + name + "')]")
      .Concat(from.SelectTokens("$..children[?(@.name == '" + name + "')]"))
      .First();

  #region Numbers

  // Fails when LadleCapacity's default is not the drawn bath's 28 400.
  [Fact]
  public void The_ladle_holds_28400_units() {
    Assert.Equal(28400, IiexValues.LadleCapacity);
  }

  // Fails when the capacity leaves the volume of the bath drawn in the shape, 16 panels of a 16-gon to the metal line
  // above the floor, at 2.5 units a cubic sixteenth.
  [Fact]
  public void The_capacity_is_the_drawn_baths_volume() {
    JToken shape = Shape();
    JToken[] panels = Element(shape, "Bath")["children"]!.ToArray();
    double apothem = panels.Max(p => (double)p["to"]![2]!);
    double top = panels.Max(p => (double)p["to"]![1]!);
    double floor = Element(shape, "FloorIn")["children"]!.Max(p =>
      (double)p["to"]![1]!
    );
    double area =
      panels.Length * apothem * apothem * Math.Tan(Math.PI / panels.Length);

    double units = area * (top - floor) * 2.5;

    Assert.InRange(
      units,
      IiexValues.LadleCapacity * 0.99,
      IiexValues.LadleCapacity * 1.01
    );
  }

  #endregion

  #region Megablock

  // Fails when the outlet cell under the nozzle or either L1 cell beside it joins the footprint, or an upper cell leaves it.
  [Fact]
  public void The_footprint_is_two_whole_levels_and_the_two_standards() {
    var cells = ((JArray)Def()["attributes"]!["fillerOffsets"]!)
      .Select(c => ((int)c["x"]!, (int)c["y"]!, (int)c["z"]!))
      .ToHashSet();

    var expected = (
      from y in new[] { 0, 1 }
      from x in new[] { -1, 0, 1 }
      from z in new[] { -1, 0, 1 }
      where (x, y, z) != (0, 0, 0)
      select (x, y, z)
    )
      .Concat([(0, -1, -1), (0, -1, 1)])
      .ToHashSet();

    Assert.Equal(19, cells.Count);
    Assert.True(
      expected.SetEquals(cells),
      string.Join(" ", cells.Except(expected).Concat(expected.Except(cells)))
    );
  }

  private static JObject HeldShape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "molten",
          "ladle-held.json"
        )
      )
    );

  private static string[] LeafNames(JToken elements) =>
    [
      .. elements
        .SelectTokens("$..children[?(@.faces)]")
        .Concat(elements.Where(e => e["faces"] != null))
        .Select(e => (string)e["name"]!)
        .Order(),
    ];

  // Fails when the inventory shape is not molten/ladle-held (the placed stand, 47.5 long), or the held shape
  // draws more or fewer leaves than the two standards of the stand.
  [Fact]
  public void The_inventory_shape_is_the_two_standards_as_drawn() {
    Assert.Equal(
      "iiex:molten/ladle-held",
      (string)Def()["shapeInventory"]!["base"]!
    );

    JToken stand = Element(Shape(), "Stand");
    Assert.Equal(
      LeafNames(stand["children"]!),
      LeafNames(HeldShape()["elements"]!)
    );
  }

  // Fails when the standards in the held shape are not laid flat one on the other: the leaves' box, turned a quarter about X, is not
  // 14 across (x 1 to 15), 8.5 high (two standards of 4.25, from 0) and 34.5 long (z from 0).
  [Fact]
  public void The_held_standards_lie_flat_one_on_the_other() {
    JToken[] groups = [.. HeldShape()["elements"]!];
    Assert.Equal(2, groups.Length);

    double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
    double[] hi = [double.MinValue, double.MinValue, double.MinValue];
    foreach (JToken group in groups) {
      double turn = (double)group["rotationX"]! * Math.PI / 180;
      double[] pivot = [.. group["from"]!.Select(v => (double)v)];
      foreach (
        JToken leaf in group["children"]![0]!["children"]!.Where(l =>
          l["faces"] != null
          && l["rotationX"] == null
          && l["rotationY"] == null
          && l["rotationZ"] == null
        )
      )
        foreach (int yEnd in new[] { 1, 2 })
          foreach (int zEnd in new[] { 1, 2 }) {
            double y = (double)leaf[yEnd == 1 ? "from" : "to"]![1]!;
            double z = (double)leaf[zEnd == 1 ? "from" : "to"]![2]!;
            double[] at =
            [
              (double)leaf["from"]![0]!,
          pivot[1] + y * Math.Cos(turn) - z * Math.Sin(turn),
          pivot[2] + y * Math.Sin(turn) + z * Math.Cos(turn),
        ];
            double[] far = [(double)leaf["to"]![0]!, at[1], at[2]];
            for (int k = 0; k < 3; k++) {
              lo[k] = Math.Min(lo[k], Math.Min(at[k], far[k]));
              hi[k] = Math.Max(hi[k], Math.Max(at[k], far[k]));
            }
          }
    }

    Assert.Equal([1.0, 0.0, 0.0], lo.Select(v => Math.Round(v, 2)));
    Assert.Equal([15.0, 8.5, 34.5], hi.Select(v => Math.Round(v, 2)));
  }

  #endregion

  #region Clips

  // Fails when a clip action is dropped or points at another state key: the stopper clips follow stopperOpen, the bath follows bathLevel.
  [Fact]
  public void The_block_declares_open_shut_and_fill() {
    JObject def = Def();
    JObject Declared(string clip) =>
      ((JArray)def["attributes"]!["clipActions"]!)
        .OfType<JObject>()
        .Single(a => (string?)a["clip"] == clip);

    Assert.Equal("play", (string?)Declared("open")["pose"]);
    Assert.Equal(BlockEntityLadle.OpenKey, (string?)Declared("open")["state"]);
    Assert.Equal(1f, (float)Declared("open")["when"]!);
    Assert.Equal("play", (string?)Declared("shut")["pose"]);
    Assert.Equal(BlockEntityLadle.OpenKey, (string?)Declared("shut")["state"]);
    Assert.Equal(0f, (float)Declared("shut")["when"]!);
    Assert.Equal("frame", (string?)Declared("fill")["pose"]);
    Assert.Equal(BlockEntityLadle.LevelKey, (string?)Declared("fill")["state"]);
    Assert.Contains(
      "ClipActions",
      ((JArray)def["entityBehaviors"]!).Select(b => (string?)b["name"])
    );
  }

  // Fails when the shipped shape lacks one of the four clips by code, or an exported clip ends on Repeat, which loops a held pose.
  [Fact]
  public void The_shape_holds_idle_open_shut_and_fill_and_the_poses_end_on_hold() {
    var anims = ((JArray)Shape()["animations"]!).ToDictionary(a =>
      (string)a["code"]!
    );

    Assert.Equal("Repeat", (string?)anims["idle"]["onAnimationEnd"]);
    foreach (string clip in new[] { "open", "shut", "fill" })
      Assert.Equal("Hold", (string?)anims[clip]["onAnimationEnd"]);
  }

  // Fails when shut does not start at open's last pose or open at shut's: the stopper jumps when the clip changes.
  [Fact]
  public void Shut_starts_where_open_ends_and_open_where_shut_ends() {
    var anims = ((JArray)Shape()["animations"]!).ToDictionary(a =>
      (string)a["code"]!
    );
    JToken Pose(string clip, bool last) {
      JArray frames = (JArray)anims[clip]["keyframes"]!;
      return (last ? frames.Last! : frames.First!)["elements"]!;
    }

    Assert.True(JToken.DeepEquals(Pose("shut", false), Pose("open", true)));
    Assert.True(JToken.DeepEquals(Pose("open", false), Pose("shut", true)));
  }

  // Fails when the runtime shape lacks the launder section of the west, north or south side, or carries one for the lever's east.
  [Fact]
  public void The_shape_carries_a_launder_section_for_west_north_and_south() {
    string[] names = ((JArray)Shape()["elements"]!)
      .Select(e => (string)e["name"]!)
      .Where(n => n.StartsWith("Launder"))
      .ToArray();

    Assert.Equal(["LaunderW", "LaunderN", "LaunderS"], names);
  }

  // Fails when a launder path is drawn for a side with no support, or a supported side's section adds nothing to the mesh.
  [Fact]
  public void A_launder_section_is_drawn_only_on_a_supported_side() {
    var world = new TestWorld { ClientTesselates = true };
    int Vertices(params BlockFacing[] sides) {
      Shape shape = world.ClientApi.Assets.Get<Shape>(
        new AssetLocation("iiex:shapes/molten/ladle.json")
      );
      world.ClientApi.Tesselator.TesselateShape(
        new TesselationMetaData {
          TypeForLogging = "ladle",
          TexSource = new AskedTextures(),
          SelectiveElements = BlockEntityLadle.DrawnElements(
            LadleStages.Ladle,
            null,
            sides
          ),
        },
        shape,
        out MeshData mesh
      );
      return mesh.VerticesCount;
    }

    int bare = Vertices();
    int west = Vertices(BlockFacing.WEST);
    int all = Vertices(BlockFacing.WEST, BlockFacing.NORTH, BlockFacing.SOUTH);

    Assert.True(west > bare);
    Assert.True(all > west);
    Assert.Equal(west - bare, Vertices(BlockFacing.NORTH) - bare);
  }

  #endregion

  #region Bath

  // Fails when Receive takes more than the room left: 28 400 + 100 units are held.
  [Fact]
  public void A_bath_takes_up_to_capacity_and_returns_what_it_took() {
    var world = NewWorld();
    var be = Ladle(world);

    int first = be.Receive(Metal(world, Iron, 1500f), 28000, 1500f);
    int second = be.Receive(Metal(world, Iron, 1500f), 900, 1500f);
    int third = be.Receive(Metal(world, Iron, 1500f), 50, 1500f);

    Assert.Equal(28000, first);
    Assert.Equal(400, second);
    Assert.Equal(0, third);
    Assert.Equal(28400, be.Units);
  }

  // Fails when a second metal is poured onto the first: the bath holds both and the carrier names one.
  [Fact]
  public void A_bath_refuses_a_second_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1500f), 100, 1500f);

    int taken = be.Receive(
      Metal(world, "game:ingot-copper", 1200f),
      100,
      1200f
    );

    Assert.Equal(0, taken);
    Assert.Equal(100, be.Units);
    Assert.Equal(Iron, be.Metal!.Collectible.Code.ToString());
  }

  // Fails when the rate is one fixed value at every fill: a quarter-full bath then cools no faster than a full one,
  // against the law's rate from the bath's depth (1.79 full, 4.66 at 7 100 u).
  [Fact]
  public void The_bath_cools_by_its_depth() {
    var world = NewWorld();
    var full = Ladle(world);
    var quarter = Ladle(world);

    full.Receive(Metal(world, Iron, 1500f), 28400, 1500f);
    quarter.Receive(Metal(world, Iron, 1500f), 7100, 1500f);

    Assert.Equal(1.79f, CooldownSpeedOf(full.Metal!), 0.02f);
    Assert.Equal(4.66f, CooldownSpeedOf(quarter.Metal!), 0.05f);
  }

  // Fails when the tick stops syncing the rate: a changed MoltenCoolingConstant never reaches metal already in the bath.
  [Fact]
  public void A_changed_rate_reaches_metal_already_in_the_bath() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1500f), 28400, 1500f);
    float before = CooldownSpeedOf(be.Metal!);

    float original = IndustryValues.MoltenCoolingConstant;
    try {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original * 10f);
      ReflectionHelpers.Invoke(be, "OnServerTick");

      Assert.Equal(before * 10f, CooldownSpeedOf(be.Metal!), 0.1f);
    } finally {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original);
    }
  }

  private static float CooldownSpeedOf(ItemStack stack) =>
    ((ITreeAttribute)stack.Attributes["temperature"]).GetFloat("cooldownSpeed");

  // Fails when a second tap sets the bath's temperature, not the mass-weighted mean: 100 u at 1500 C and 300 u at 1700 C.
  [Fact]
  public void A_second_tap_averages_the_temperature_by_mass() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1500f), 100, 1500f);

    be.Receive(Metal(world, Iron, 1700f), 300, 1700f);

    Assert.Equal(1650f, be.Temperature, 0);
  }

  // Fails when a bath that has set takes metal: 1 u at 1600 C would re-melt 28 000 u of it.
  [Fact]
  public void A_bath_that_has_set_takes_no_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 900f), 28000, 900f);

    int taken = be.Receive(Metal(world, Iron, 1600f), 1, 1600f);

    Assert.Equal(0, taken);
    Assert.Equal(28000, be.Units);
    Assert.Equal(900f, be.Temperature, 0);
  }

  // Fails when IsLiquid reads true below the liquid threshold or false above it (iron at 1300 C is liquid, under its
  // melting point of 1500), or an empty bath reads liquid.
  [Fact]
  public void The_bath_is_liquid_above_its_melting_point_only() {
    var world = NewWorld();
    var empty = Ladle(world);
    var hot = Ladle(world);
    var cold = Ladle(world);
    var warm = Ladle(world);
    hot.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    warm.Receive(Metal(world, Iron, 1300f), 100, 1300f);
    cold.Receive(Metal(world, Iron, 900f), 100, 900f);

    Assert.False(empty.IsLiquid);
    Assert.True(hot.IsLiquid);
    Assert.True(warm.IsLiquid);
    Assert.False(cold.IsLiquid);
  }

  // Fails when Level is not units over capacity: the fill clip then stands at the wrong frame.
  [Fact]
  public void The_level_is_the_fraction_of_capacity() {
    var world = NewWorld();
    var be = Ladle(world);

    Assert.Equal(0f, be.Level);
    be.Receive(Metal(world, Iron, 1500f), 7100, 1500f);

    Assert.Equal(0.25f, be.Level, 4);
  }

  #endregion

  #region Stopper and save shape

  // Fails when SetStopper skips the write: the stopperOpen key the clients animate from stays as it was.
  [Fact]
  public void The_stopper_state_rides_the_synced_tree() {
    var world = NewWorld();
    var be = Ladle(world);

    Assert.False(be.StopperOpen);
    be.SetStopper(true);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    Assert.True(be.StopperOpen);
    Assert.True(tree.GetBool(BlockEntityLadle.OpenKey));
    be.SetStopper(true);
    be.SetStopper(false);
    Assert.False(be.StopperOpen);
  }

  // Fails when a key leaves the save: the bath, its units, the stopper or the level a client animates from is lost on reload.
  [Fact]
  public void The_bath_and_stopper_survive_a_reload() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 7100, 1600f);
    be.SetStopper(true);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var reloaded = Ladle(world);
    reloaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(0.25f, tree.GetFloat(BlockEntityLadle.LevelKey), 4);
    Assert.Equal(7100, reloaded.Units);
    Assert.Equal(Iron, reloaded.Metal!.Collectible.Code.ToString());
    Assert.True(reloaded.StopperOpen);
    Assert.Equal(1600f, reloaded.Temperature, 0);
  }

  // Fails when the readout prints an empty bath as holding metal, or a held one as empty.
  [Fact]
  public void The_readout_names_an_empty_and_a_held_bath() {
    var world = NewWorld();
    var be = Ladle(world);
    var empty = new System.Text.StringBuilder();
    be.GetBlockInfo(null!, empty);
    be.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    var held = new System.Text.StringBuilder();
    be.GetBlockInfo(null!, held);

    Assert.Contains("info-empty", empty.ToString());
    Assert.Contains("ladle-info-bath", held.ToString());
  }

  // Fails when the bath line does not lead with the held metal's name, or names another metal (mutant: the name
  // argument dropped or the offered code read in its place).
  [Fact]
  public void The_bath_line_leads_with_the_metals_name() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, "game:ingot-copper", 1300f), 100, 1300f);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(null!, new System.Text.StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        IiexLang.LadleInfoBath,
        Arg.Is<object[]>(a =>
          a.Length == 5
          && (string)a[0] == MoltenMetal.DisplayName("game:ingot-copper")
          && (int)a[1] == 100
        )
      );
    Assert.NotEqual(
      MoltenMetal.DisplayName("game:ingot-copper"),
      MoltenMetal.DisplayName(Iron)
    );
  }

  // Fails when the readout names the stopper by the wrong state.
  [Fact]
  public void The_readout_names_the_stoppers_state() {
    var world = NewWorld();
    var be = Ladle(world);
    var shut = new System.Text.StringBuilder();
    be.GetBlockInfo(null!, shut);
    be.SetStopper(true);
    var open = new System.Text.StringBuilder();
    be.GetBlockInfo(null!, open);

    Assert.Contains("ladle-info-stopper-shut", shut.ToString());
    Assert.Contains("ladle-info-stopper-open", open.ToString());
  }

  #endregion

  #region Pour

  // Fails when slag left by a save that lost the metal's stack counts as the bath, which then refuses every metal.
  [Fact]
  public void Slag_left_without_its_metal_refuses_no_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    tree.SetInt(BlockEntityLadle.SlagKey, 7);
    be.FromTreeAttributes(tree, world.World);

    Assert.Null(be.RefusalKey(Iron));
  }

  // Fails when the ladle keeps the code its stack had before the schematic's mapping: the bath then takes the metal
  // the old id names here onto its own, and refuses its own.
  [Fact]
  public void A_pasted_bath_is_of_the_metal_its_schematic_names() {
    var world = NewWorld();
    var source = Ladle(world);
    ItemStack copper = Metal(world, "game:ingot-copper", 1600f);
    source.Receive(copper, 100, 1600f);
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);
    var be = Ladle(world);
    be.FromTreeAttributes(tree, world.World);

    be.OnLoadCollectibleMappings(
      world.World,
      [],
      new() { [copper.Id] = new AssetLocation(Iron) },
      0,
      false
    );

    Assert.Equal(Iron, be.Metal!.Collectible.Code.ToString());
    Assert.Equal(100, be.Units);
    Assert.Null(be.RefusalKey(Iron));
    Assert.Equal(
      IiexLang.LadleWaitsLaunderMetal,
      be.RefusalKey("game:ingot-copper")
    );
  }

  // Fails when the cover stays on a bath that was chiselled out.
  [Fact]
  public void A_chiselled_out_bath_loses_its_cover() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron");
    var be = Full(world);
    be.TryCover(Holding(world, "game:charcoal", 5).Player);
    world.AdvanceHours(1000);

    Assert.NotEmpty(be.ChiselOutAll());

    Assert.Null(be.Cover);
  }

  private static BlockEntityMoltenCanalStart StartBelow(
    TestWorld world,
    BlockEntityLadle be
  ) {
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(be.Pos.DownCopy(), start.Block, start);
    world.Attach(start);
    return start;
  }

  private static BlockEntityLadle FilledLadle(
    TestWorld world,
    int units,
    float temperature,
    bool open
  ) {
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, temperature), units, temperature);
    be.SetStopper(open);
    return be;
  }

  // Fails when the open stopper pours any other rate than LadlePourRate, or the bath keeps what was poured.
  [Fact]
  public void An_open_stopper_pours_the_rate_into_the_start_below() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: true);
    var start = StartBelow(world, be);

    int poured = be.Pour(1f);

    Assert.Equal(44, poured);
    Assert.Equal(44, start.CellAmount);
    Assert.Equal(Iron, start.CellMetalType);
    Assert.Equal(956, be.Units);
  }

  // Fails when a shut stopper pours: the start fills with the stopper seated on the nozzle.
  [Fact]
  public void A_shut_stopper_pours_nothing() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: false);
    var start = StartBelow(world, be);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(0, start.CellAmount);
    Assert.Equal(1000, be.Units);
  }

  // Fails when the pour ignores the bath's state: a bath below its melting point runs out of the nozzle.
  [Fact]
  public void A_bath_below_its_melting_point_does_not_pour() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 900f, open: true);
    var start = StartBelow(world, be);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(0, start.CellAmount);
  }

  // Fails when a pour with nothing under the nozzle takes units from the bath.
  [Fact]
  public void An_open_stopper_with_no_start_below_keeps_the_bath() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: true);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(1000, be.Units);
  }

  // Fails when the pour takes more than the bath holds, or leaves an emptied bath's metal behind.
  [Fact]
  public void The_last_units_empty_the_bath() {
    var world = NewWorld();
    var be = FilledLadle(world, 30, 1600f, open: true);
    StartBelow(world, be);

    Assert.Equal(30, be.Pour(1f));

    Assert.Equal(0, be.Units);
    Assert.Null(be.Metal);
  }

  // Fails when the elapsed time is dropped from the metering: half a second pours half the rate.
  [Fact]
  public void The_pour_is_metered_by_elapsed_time() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: true);
    StartBelow(world, be);

    Assert.Equal(22, be.Pour(0.5f));
    Assert.Equal(7, be.Pour(0.16f));
  }

  // Fails when the fraction of a unit is dropped each call: 0.4 s is 17.6 units, so two calls pour 17 then 18.
  [Fact]
  public void The_pour_carries_the_fraction_of_a_unit() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: true);
    StartBelow(world, be);

    Assert.Equal(17, be.Pour(0.4f));
    Assert.Equal(18, be.Pour(0.4f));
  }

  // Fails when a full start takes metal from the bath, or is not soaked with the bath's heat.
  [Fact]
  public void A_full_start_refuses_and_is_soaked_with_the_baths_heat() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1700f, open: true);
    var start = StartBelow(world, be);
    start.PushMetalRaw(start.MaxUnitCapacity, Iron, 1550f, world.World);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(1000, be.Units);
    Assert.Equal(1700f, start.CellTemperature, 0);
  }

  // Fails when a pour heats a start that holds another metal: the start's own refusal returns before it soaks.
  [Fact]
  public void A_start_holding_another_metal_is_left_alone() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1700f, open: true);
    var start = StartBelow(world, be);
    start.PushMetalRaw(10, "game:ingot-copper", 1100f, world.World);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(1000, be.Units);
    Assert.Equal(1100f, start.CellTemperature, 0);
  }

  #endregion

  #region Heat

  // Fails when the depth rule is left uncapped: a shallow bath then cools many times faster than the same units in a
  // shank ladle (mutant: BathRate returns the depth rule alone).
  [Theory]
  [InlineData(90)]
  [InlineData(300)]
  [InlineData(600)]
  [InlineData(1000)]
  [InlineData(5120)]
  public void A_small_bath_cools_no_faster_than_the_same_units_in_a_shank_ladle(
    int units
  ) {
    Assert.Equal(
      LadleCooling.ShankRate(
        Math.Min(units, IiexValues.ShankLadleMaxUnits),
        null
      ),
      LadleCooling.BathRate(units, null),
      3
    );
  }

  // Fails when the cap reaches past the point where the depth rule is the slower: a bath of 7 100 u then cools at the
  // shank ladle's 6 and not its depth's (mutant: BathRate returns the shank rate alone).
  [Fact]
  public void A_deep_bath_keeps_its_depth_rule() {
    Assert.True(
      LadleCooling.BathRate(7100, null) < LadleCooling.ShankRate(7100, null)
    );
    Assert.Equal(1.79f, LadleCooling.BathRate(28400, null), 0.04f);
  }

  private static float Read(ItemStack stack, TestWorld world) =>
    MoltenMetal.GetTemperature(world.World, stack);

  // Fails when the tick does not read the bath's temperature: an hour unread cools in one straight step at the starting speed and ends
  // far colder than a bath read each second (mutant: OnServerTick does not read the temperature).
  [Fact]
  public void A_bath_read_by_its_tick_cools_as_if_read_each_second() {
    var world = NewWorld();
    var ticked = Ladle(world);
    var unread = Ladle(world);
    ticked.Receive(Metal(world, Iron, 1700f), 90, 1700f);
    unread.Receive(Metal(world, Iron, 1700f), 90, 1700f);
    ItemStack reference = Metal(world, Iron, 1700f);
    MoltenMetal.SetCooldownSpeed(reference, ticked.CooldownSpeed);

    for (int second = 0; second < 600; second++) {
      world.AdvanceHours(1.0 / 120);
      ReflectionHelpers.Invoke(ticked, "OnServerTick");
      Read(reference, world);
    }

    Assert.Equal(Read(reference, world), ticked.Temperature, 1);
    Assert.True(ticked.Temperature > unread.Temperature + 20f);
  }

  // Fails when the tick does not mark the ladle changed once the whole degree moves: the client's bath keeps the
  // temperature of the last sync (mutant: the degree is not compared).
  [Fact]
  public void A_bath_that_loses_a_degree_is_sent_to_the_client() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1700f), 90, 1700f);
    ReflectionHelpers.Invoke(be, "OnServerTick");
    world.Accessor.ClearReceivedCalls();

    ReflectionHelpers.Invoke(be, "OnServerTick");
    world.Accessor.DidNotReceive().MarkBlockEntityDirty(be.Pos);
    world.AdvanceHours(1.0 / 120);
    ReflectionHelpers.Invoke(be, "OnServerTick");

    world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
  }

  // Fails when the tick does not mark the ladle changed once the stamped rate does: the client keeps the old rate
  // (mutant: the rate is not compared).
  [Fact]
  public void A_changed_rate_is_sent_to_the_client() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1700f), 28400, 1700f);
    ReflectionHelpers.Invoke(be, "OnServerTick");
    world.Accessor.ClearReceivedCalls();

    float original = IndustryValues.MoltenCoolingConstant;
    try {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original * 2f);
      ReflectionHelpers.Invoke(be, "OnServerTick");

      world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
    } finally {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original);
    }
  }

  // Fails when the open stopper passes metal under its melting point that is still above the liquid threshold, or does
  // not pass again once fresh hot metal lifts the bath (mutant: Pour gates on IsLiquid).
  [Fact]
  public void An_open_stopper_passes_nothing_under_the_melting_point() {
    var world = NewWorld();
    var be = FilledLadle(world, 100, 1400f, open: true);
    var start = StartBelow(world, be);

    Assert.True(be.IsLiquid);
    Assert.True(be.TooColdToPour);
    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(0, start.CellAmount);

    be.Receive(Metal(world, Iron, 1700f), 1000, 1700f);

    Assert.False(be.TooColdToPour);
    Assert.Equal(44, be.Pour(1f));
  }

  // Fails when the bound is kept above the melting point: metal exactly at it is held back (mutant: the comparison is
  // not strict).
  [Fact]
  public void Metal_at_its_melting_point_still_pours() {
    var world = NewWorld();
    var be = FilledLadle(world, 100, 1500f, open: true);
    StartBelow(world, be);

    Assert.False(be.TooColdToPour);
    Assert.Equal(44, be.Pour(1f));
  }

  // Fails when the readout does not say why an open ladle is held: too cold, then each fault of the outlet start in
  // its order (mutants: a reason dropped or swapped with another).
  [Fact]
  public void An_open_ladle_that_stops_says_which_reason() {
    var world = NewWorld();
    var cold = FilledLadle(world, 100, 1400f, open: true);
    Assert.Equal(IiexLang.LadleInfoTooCold, cold.StoppedKey);

    var hotWorld = NewWorld();
    var hot = FilledLadle(hotWorld, 100, 1700f, open: true);
    var start = StartBelow(hotWorld, hot);
    Assert.Null(hot.StoppedKey);

    start.PushMetalRaw(10, "game:ingot-copper", 1100f, hotWorld.World);
    Assert.Equal(IiexLang.LadleInfoOutletMetal, hot.StoppedKey);

    start.DrainMetal(10);
    start.PushMetalRaw(start.MaxUnitCapacity, Iron, 1700f, hotWorld.World);
    Assert.Equal(IiexLang.LadleInfoOutletFull, hot.StoppedKey);

    ReflectionHelpers.SetProperty(start, nameof(start.Solidified), true);
    Assert.Equal(IiexLang.LadleInfoOutletSet, hot.StoppedKey);

    hot.SetStopper(false);
    Assert.Null(hot.StoppedKey);
  }

  // Fails when the block info leaves the reason out (mutant: the readout skips StoppedKey).
  [Fact]
  public void The_readout_names_why_the_open_ladle_is_held() {
    var world = NewWorld();
    var be = FilledLadle(world, 100, 1400f, open: true);
    StartBelow(world, be);
    var info = new System.Text.StringBuilder();

    be.GetBlockInfo(null!, info);

    Assert.Contains(IiexLang.LadleInfoTooCold, info.ToString());
  }

  private static IServerPlayer ClickStopper(
    TestWorld world,
    BlockLadle block,
    BlockEntityLadle be
  ) {
    var player = Substitute.For<IServerPlayer>();
    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player,
      new BlockSelection {
        Position = be.Pos.Copy(),
        SelectionBoxId = "stopper",
      },
      new BlockPos(11, 5, 10)
    );
    return player;
  }

  // Fails when opening the stopper on a bath under its melting point says nothing, or says it for a hot one (mutant:
  // the click sends no error, or sends it without the bound).
  [Fact]
  public void Opening_the_stopper_on_a_cold_bath_says_it_is_too_cold() {
    var world = NewWorld();
    var (block, cold) = Standing(world, "n");
    cold.Receive(Metal(world, Iron, 1400f), 100, 1400f);

    ClickStopper(world, block, cold)
      .Received()
      .SendIngameError(BlockLadle.TooColdError);
    Assert.True(cold.StopperOpen);

    var hotWorld = NewWorld();
    var (hotBlock, hot) = Standing(hotWorld, "n");
    hot.Receive(Metal(hotWorld, Iron, 1700f), 100, 1700f);

    ClickStopper(hotWorld, hotBlock, hot)
      .DidNotReceive()
      .SendIngameError(BlockLadle.TooColdError);
  }

  #endregion

  #region Lever and break

  private static (BlockLadle Block, BlockEntityLadle Be) Standing(
    TestWorld world,
    string side
  ) {
    var block = (BlockLadle)
      TestBlocks.Configure(
        new BlockLadle(),
        $"iiex:molten-ladle-{side}",
        61,
        ("side", side)
      );
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      81
    );
    ReflectionHelpers.SetField(filler, "api", world.Api);
    world.Register(filler);
    var be = new BlockEntityLadle {
      Pos = new BlockPos(10, 5, 10),
      Block = block,
    };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    RccFake.Complete(be);
    return (block, be);
  }

  // Fails when the ladle names its launder sections by world side or turns them the wrong way: a ladle turned off north has its lever on another face and its supports on the three others, which the shape draws as west, north and south.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_turned_ladle_names_its_launder_sections_in_the_shapes_frame(
    string side
  ) {
    var world = NewWorld();
    var (_, be) = Standing(world, side);
    foreach (
      BlockFacing face in BlockFacing.HORIZONTALS.Where(f => f != be.LeverSide)
    )
      be.RecordSupport(face);

    Assert.Equal(
      ["north", "south", "west"],
      be.ShapeSupportSides.Select(f => f.Code).Order()
    );
  }

  private static bool ClickLever(
    TestWorld world,
    BlockLadle block,
    BlockEntityLadle be,
    BlockPos cell,
    string control,
    IPlayer? player = null
  ) =>
    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player ?? Substitute.For<IPlayer>(),
      new BlockSelection { Position = be.Pos.Copy(), SelectionBoxId = control },
      cell
    );

  // Fails when a click on the stopper's control does not flip the stopper each time, or a click on the vessel, in the lever's cell or another, flips it.
  [Fact]
  public void A_click_on_the_lever_opens_and_shuts_the_stopper() {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");
    var lever = new BlockPos(11, 5, 10);

    Assert.True(ClickLever(world, block, be, lever, "stopper"));
    Assert.True(be.StopperOpen);
    Assert.True(ClickLever(world, block, be, lever, "stopper"));
    Assert.False(be.StopperOpen);

    ClickLever(world, block, be, new BlockPos(9, 5, 10), "vessel");
    ClickLever(world, block, be, lever, "vessel");
    Assert.False(be.StopperOpen);
  }

  // Fails when the click lifts the stopper for nobody (mutant: WorkStopper passes "").
  [Fact]
  public void The_ladle_knows_who_clicked_its_stopper_up() {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");

    ClickLever(
      world,
      block,
      be,
      new BlockPos(11, 5, 10),
      "stopper",
      world.Player("opener").Player
    );

    Assert.Equal("opener", be.OpenedByUid);
  }

  // Fails when a liquid ladle is broken: the principal is gone and the bath with it.
  [Fact]
  public void A_liquid_ladle_refuses_the_break() {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");
    be.Receive(Metal(world, Iron, 1600f), 500, 1600f);
    var player = Substitute.For<IServerPlayer>();

    block.OnBlockBroken(world.World, be.Pos, player);

    Assert.Same(block, world.GetBlock(be.Pos));
    Assert.Equal(500, be.Units);
    player.Received().SendIngameError("iiex-ladleliquid");
  }

  // Fails when the refusal covers a Creative player: the page lets Creative break a liquid ladle freely.
  [Fact]
  public void A_creative_player_breaks_a_liquid_ladle() {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");
    be.Receive(Metal(world, Iron, 1600f), 500, 1600f);
    var player = Substitute.For<IServerPlayer>();
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    block.OnBlockBroken(world.World, be.Pos, player);

    Assert.NotSame(block, world.GetBlock(be.Pos));
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the refusal covers a hardened bath or an empty ladle: they break as any block does, the principal gone.
  [Theory]
  [InlineData(0, 1600f)]
  [InlineData(500, 900f)]
  public void A_ladle_that_is_not_liquid_breaks(int units, float temperature) {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");
    if (units > 0)
      be.Receive(Metal(world, Iron, temperature), units, temperature);
    var player = Substitute.For<IServerPlayer>();

    block.OnBlockBroken(world.World, be.Pos, player);

    Assert.NotSame(block, world.GetBlock(be.Pos));
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when a bath that has set is lost with the block: 500 u drops as 100 metal bits of 5 units.
  [Fact]
  public void A_set_bath_drops_metal_bits_when_the_ladle_breaks() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron", 1500f);
    var (block, be) = Standing(world, "n");
    be.Receive(Metal(world, Iron, 900f), 500, 900f);

    block.OnBlockBroken(world.World, be.Pos, Substitute.For<IServerPlayer>());

    world
      .World.Received()
      .SpawnItemEntity(
        Arg.Is<ItemStack>(s => s.StackSize == 100),
        Arg.Any<Vec3d>(),
        Arg.Any<Vec3d>()
      );
  }

  #endregion

  #region Chisel and crowbar

  // Fails when the chip-out leaves the bath or its cover in the ladle (mutant: ChiselOut leaves _charge and Cover).
  [Fact]
  public void A_hardened_bath_chips_out_as_its_units_in_bits_and_takes_metal_again() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron", 1500f);
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 300f), 100, 300f);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.HasChiselableContent);
    Assert.True(chisel.CanChiselOut);

    ItemStack? drop = chisel.ChiselOut();

    Assert.Equal("game:metalbit-iron", drop!.Collectible.Code.ToString());
    Assert.Equal(20, drop.StackSize);
    Assert.Equal(0, be.Units);
    Assert.Null(be.Cover);
    Assert.Equal(40, be.Receive(Metal(world, Iron, 1600f), 40, 1600f));
  }

  // Fails when the chisel reads set where it reads hardened (mutant: CanChiselOut returns IsSet).
  [Fact]
  public void A_set_but_hot_bath_is_refused_the_chisel_and_given_to_the_bar() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron", 1500f);
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1000f), 100, 1000f);
    var chisel = (IChiselableMolten)be;

    Assert.True(chisel.HasChiselableContent);
    Assert.False(chisel.CanChiselOut);
    Assert.Equal("iiex-canaltoohot", chisel.ChiselBlockedError);
    Assert.True(chisel.CanBreakOut);
    Assert.Equal(20, chisel.ChiselOut()!.StackSize);
    Assert.Equal(0, be.Units);
  }

  // Fails when a liquid bath reads as set (mutant: IsSet drops the liquid check).
  [Fact]
  public void A_liquid_bath_is_neither_chiselled_nor_broken_out() {
    var world = NewWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    var chisel = (IChiselableMolten)be;

    Assert.False(chisel.HasChiselableContent);
    Assert.False(chisel.CanChiselOut);
    Assert.False(chisel.CanBreakOut);
    Assert.Null(chisel.ChiselOut());
    Assert.Equal(100, be.Units);
  }

  #endregion

  #region Cover

  private static TestPlayer Holding(TestWorld world, string code, int count) {
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(new ItemStack(world.RegisterItem(code), count));
    return player;
  }

  private static BlockEntityLadle Full(TestWorld world) {
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1500f), 28400, 1500f);
    return be;
  }

  // Fails when the factor or the items are not the page's: a cover halves the cooldown and takes 2 pieces.
  [Fact]
  public void The_cover_halves_the_cooldown_and_takes_two_pieces() {
    Assert.Equal(0.5f, IiexValues.LadleCoverCooldownFactor, 3);
    Assert.Equal(2, IiexValues.LadleCoverItems);
    Assert.Equal(1, IiexValues.ShankLadleCoverItems);
  }

  // Fails when the cover does not reach the bath's rate (the factor is not applied), or the fuel is not taken from the hand.
  [Fact]
  public void A_cover_laid_on_a_full_bath_halves_its_rate_and_costs_two_pieces() {
    var world = NewWorld();
    var be = Full(world);
    TestPlayer player = Holding(world, "game:charcoal", 5);

    Assert.True(be.TryCover(player.Player));

    Assert.Equal(LadleCover.Charcoal, be.Cover);
    Assert.Equal(3, player.ActiveSlot.StackSize);
    Assert.Equal(0.8953f, CooldownSpeedOf(be.Metal!), 3);
    Assert.Equal(0.8953f, be.CooldownSpeed, 3);
  }

  // Fails when coke is read as charcoal: the cover names the wrong fuel.
  [Theory]
  [InlineData("game:charcoal", LadleCover.Charcoal)]
  [InlineData("game:coke", LadleCover.Coke)]
  public void The_cover_names_the_fuel_laid(string code, string fuel) {
    var world = NewWorld();
    var be = Full(world);

    be.TryCover(Holding(world, code, 2).Player);

    Assert.Equal(fuel, be.Cover);
  }

  // Fails when the empty-bath guard is gone: a cover is laid on no metal and the pieces are spent.
  [Fact]
  public void A_cover_is_not_laid_on_an_empty_ladle() {
    var world = NewWorld();
    var be = Ladle(world);
    TestPlayer player = Holding(world, "game:charcoal", 5);

    Assert.False(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(5, player.ActiveSlot.StackSize);
  }

  // Fails when a covered bath takes a second cover: the pieces are spent again.
  [Fact]
  public void A_covered_bath_takes_no_second_cover() {
    var world = NewWorld();
    var be = Full(world);
    TestPlayer player = Holding(world, "game:charcoal", 6);
    be.TryCover(player.Player);

    Assert.False(be.TryCover(player.Player));

    Assert.Equal(4, player.ActiveSlot.StackSize);
  }

  // Fails when the cost is not checked: one piece lays a cover that costs two, or the pieces are taken and no cover lies.
  [Fact]
  public void Too_few_pieces_lay_no_cover() {
    var world = NewWorld();
    var be = Full(world);
    TestPlayer player = Holding(world, "game:coke", 1);

    Assert.True(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Equal(1.7905f, CooldownSpeedOf(be.Metal!), 3);
  }

  // Fails when coal on a bare bath says nothing (mutants: TryCover without LadleCover.Refuse; Refuse without its
  // SendIngameError).
  [Fact]
  public void Coal_on_a_bare_bath_is_refused_with_what_a_cover_takes() {
    var world = NewWorld();
    var be = Full(world);
    TestPlayer player = Holding(world, "game:ore-bituminouscoal", 4);
    player.ActiveSlot.Itemstack.Collectible.CombustibleProps =
      new CombustibleProperties { BurnTemperature = 1200 };

    Assert.True(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(4, player.ActiveSlot.StackSize);
    player
      .ServerPlayer!.Received(1)
      .SendIngameError(
        "iiex-ladlecover",
        null,
        Arg.Is<object[]>(a => (int)a[0] == IiexValues.LadleCoverItems)
      );
  }

  // Fails when another fuel or a bare hand lays a cover: the click is not the cover's.
  [Fact]
  public void Only_charcoal_and_coke_lay_a_cover() {
    var world = NewWorld();
    var be = Full(world);
    TestPlayer player = Holding(world, "game:ingot-iron", 4);

    Assert.False(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(4, player.ActiveSlot.StackSize);
  }

  // Fails when the bath poured out keeps its cover: the next bath cools at the covered rate.
  [Fact]
  public void The_cover_is_spent_when_the_bath_is_poured_out() {
    var world = NewWorld();
    var be = FilledLadle(world, 30, 1600f, open: true);
    StartBelow(world, be);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);
    Assert.Equal(LadleCover.Charcoal, be.Cover);

    Assert.Equal(30, be.Pour(1f));
    Assert.Null(be.Cover);

    be.Receive(Metal(world, Iron, 1600f), 28400, 1600f);
    Assert.Equal(1.7905f, CooldownSpeedOf(be.Metal!), 3);
  }

  // Fails when a pour that leaves metal in the bath takes the cover with it.
  [Fact]
  public void A_part_pour_keeps_the_cover() {
    var world = NewWorld();
    var be = FilledLadle(world, 1000, 1600f, open: true);
    StartBelow(world, be);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);

    be.Pour(1f);

    Assert.Equal(LadleCover.Charcoal, be.Cover);
  }

  // Fails when the cover is not in the save: it is lost on reload and the bath cools bare.
  [Fact]
  public void The_cover_survives_a_reload() {
    var world = NewWorld();
    var be = Full(world);
    be.TryCover(Holding(world, "game:coke", 2).Player);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var reloaded = Ladle(world);
    reloaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(LadleCover.Coke, reloaded.Cover);
    Assert.Equal(0.8953f, reloaded.CooldownSpeed, 3);
  }

  // Fails when the readout does not name the cover.
  [Fact]
  public void The_readout_names_the_cover() {
    var world = NewWorld();
    var be = Full(world);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);
    var text = new System.Text.StringBuilder();

    be.GetBlockInfo(world.Player().Player, text);

    Assert.Contains("iiex:ladle-info-cover-charcoal", text.ToString());
  }

  // Fails when a click off the lever does not reach the cover, or a click on the lever lays one.
  [Fact]
  public void A_click_with_fuel_covers_off_the_lever_and_works_the_lever_on_it() {
    var world = NewWorld();
    var (block, be) = Standing(world, "n");
    be.Receive(Metal(world, Iron, 1500f), 1000, 1500f);
    TestPlayer player = Holding(world, "game:charcoal", 4);
    var target = (IFillerInteractionTarget)block;
    BlockSelection Aimed(string control) =>
      new() { Position = be.Pos.Copy(), SelectionBoxId = control };

    target.OnFillerInteractStart(
      world.World,
      player.Player,
      Aimed("stopper"),
      new BlockPos(11, 5, 10)
    );
    Assert.Null(be.Cover);
    Assert.True(be.StopperOpen);

    Assert.True(
      target.OnFillerInteractStart(
        world.World,
        player.Player,
        Aimed("vessel"),
        new BlockPos(9, 5, 10)
      )
    );
    Assert.Equal(LadleCover.Charcoal, be.Cover);
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  private sealed class AskedTextures : ITexPositionSource {
    public readonly System.Collections.Generic.HashSet<string> Keys = [];

    public Size2i AtlasSize { get; } = new(256, 256);

    public TextureAtlasPosition this[string textureCode] {
      get {
        Keys.Add(textureCode);
        return new TextureAtlasPosition {
          x2 = 1f / 16,
          y2 = 1f / 16,
          atlasTextureId = 1,
        };
      }
    }
  }

  // Fails when the drawn set shows both covers, neither, or the wrong one, or leaves a part of the shape out: the game's own tesselator asks the texture of each cover it draws.
  [Theory]
  [InlineData(null, null, null)]
  [InlineData(LadleCover.Charcoal, "charcoal", "coke")]
  [InlineData(LadleCover.Coke, "coke", "charcoal")]
  public void The_drawn_set_is_the_shape_with_the_cover_laid(
    string? cover,
    string? drawnKey,
    string? absentKey
  ) {
    var world = new TestWorld { ClientTesselates = true };
    Shape shape = world.ClientApi.Assets.Get<Shape>(
      new AssetLocation("iiex:shapes/molten/ladle.json")
    );
    Shape bare = world.ClientApi.Assets.Get<Shape>(
      new AssetLocation("iiex:shapes/molten/ladle.json")
    );
    var asked = new AskedTextures();
    var askedBare = new AskedTextures();

    world.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        TypeForLogging = "ladle",
        TexSource = asked,
        SelectiveElements = BlockEntityLadle.DrawnElements(
          LadleStages.Ladle,
          cover,
          []
        ),
      },
      shape,
      out MeshData mesh
    );
    world.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        TypeForLogging = "ladle",
        TexSource = askedBare,
        SelectiveElements = BlockEntityLadle.DrawnElements(
          LadleStages.Ladle,
          null,
          []
        ),
      },
      bare,
      out MeshData bareMesh
    );

    Assert.NotEqual(0, bareMesh.VerticesCount);
    if (drawnKey == null) {
      Assert.Equal(bareMesh.VerticesCount, mesh.VerticesCount);
      Assert.DoesNotContain("charcoal", asked.Keys);
      Assert.DoesNotContain("coke", asked.Keys);
      return;
    }
    Assert.True(mesh.VerticesCount > bareMesh.VerticesCount);
    Assert.Contains(drawnKey, asked.Keys);
    Assert.DoesNotContain(absentKey!, asked.Keys);
    Assert.DoesNotContain("charcoal", askedBare.Keys);
    Assert.DoesNotContain("coke", askedBare.Keys);
  }

  #endregion

  #region Slag

  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static string SlagDrop =>
    MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString();

  private static TestWorld SlagWorld() {
    TestWorld world = NewWorld();
    world.RegisterItem(Slag, 720f);
    world.RegisterItem(SlagDrop);
    world.RegisterItem("game:metalbit-iron", 1500f);
    return world;
  }

  private static int Float(
    TestWorld world,
    BlockEntityLadle be,
    int units,
    float temperature
  ) => be.Receive(Metal(world, Slag, temperature), units, temperature);

  private static int Pour(
    BlockEntityLadle be,
    BlockEntityMoltenCanalStart start
  ) {
    int poured = be.Pour(1f);
    Assert.Equal(poured, start.DrainMetal(start.CellAmount));
    return poured;
  }

  // Fails when slag does not share the capacity with the metal (mutant: Level reads the metal's units alone).
  [Fact]
  public void Slag_floats_on_the_metal_and_shares_its_capacity() {
    var world = SlagWorld();
    var be = Ladle(world);

    int iron = be.Receive(Metal(world, Iron, 1600f), 28000, 1600f);
    int slag = Float(world, be, 1000, 1500f);
    int more = Float(world, be, 10, 1500f);

    Assert.Equal(28000, iron);
    Assert.Equal(400, slag);
    Assert.Equal(0, more);
    Assert.Equal(28000, be.Units);
    Assert.Equal(400, be.SlagUnits);
    Assert.Equal(iron + slag, be.Held);
    Assert.Equal(1f, be.Level, 3);
    Assert.Equal(Iron, be.Metal!.Collectible.Code.ToString());
    Assert.True(be.SlagOnTop);
  }

  // Fails when a metal poured on slag alone does not go under it (mutant: Store leaves the slag count out).
  [Fact]
  public void Iron_poured_on_slag_alone_goes_under_it() {
    var world = SlagWorld();
    var be = Ladle(world);
    Float(world, be, 100, 1000f);

    int taken = be.Receive(Metal(world, Iron, 1600f), 50, 1600f);

    Assert.Equal(50, taken);
    Assert.Equal(50, be.Units);
    Assert.Equal(100, be.SlagUnits);
    Assert.Equal(150, be.Held);
    Assert.Equal(Iron, be.Metal!.Collectible.Code.ToString());
    Assert.Equal(1200f, be.Temperature, 0);
  }

  // Fails when a second metal is taken or let wait unnamed while slag stands (mutant: RefusalKey skips the metal check
  // while slag floats).
  [Fact]
  public void A_second_metal_is_refused_and_named_while_slag_stands() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    Float(world, be, 40, 1600f);

    int taken = be.Receive(Metal(world, "game:ingot-copper", 1300f), 50, 1300f);

    Assert.Equal(0, taken);
    Assert.Equal(140, be.Held);
    Assert.Equal(
      IiexLang.LadleWaitsLaunderMetal,
      be.RefusalKey("game:ingot-copper")
    );
    Assert.Null(be.RefusalKey(Slag));
    Assert.Null(be.RefusalKey(Iron));
  }

  // Fails when the pour does not give the metal first and the slag after it, or loses the slag when the metal is out
  // (mutant: the pour clears the slag count with the last metal).
  [Fact]
  public void The_pour_gives_the_metal_then_the_slag_and_loses_none() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 40, 1600f);
    Float(world, be, 30, 1600f);
    be.Receive(Metal(world, Iron, 1600f), 20, 1600f);
    be.SetStopper(true);
    var start = StartBelow(world, be);
    Assert.Equal(90, be.Held);

    int first = be.Pour(1f);
    string firstCode = start.CellMetalType;
    start.DrainMetal(start.CellAmount);
    int second = Pour(be, start);
    string left = be.Metal!.Collectible.Code.ToString();
    int slagLeft = be.Units;
    int third = be.Pour(1f);
    string thirdCode = start.CellMetalType;

    Assert.Equal(44, first);
    Assert.Equal(Iron, firstCode);
    Assert.Equal(16, second);
    Assert.Equal(Slag, left);
    Assert.Equal(30, slagLeft);
    Assert.Equal(30, third);
    Assert.Equal(Slag, thirdCode);
    Assert.Equal(90, first + second + third);
    Assert.Equal(0, be.Held);
    Assert.Null(be.Metal);
  }

  // Fails when the cover is rated by the metal alone, or goes when the metal is out while slag stands (mutant:
  // CooldownSpeed reads Units; Store clears the cover when the bottom layer changes).
  [Fact]
  public void The_cover_lies_on_the_slag_and_goes_when_both_are_out() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 30, 1600f);
    Float(world, be, 20, 1600f);
    be.SetStopper(true);
    var start = StartBelow(world, be);

    Assert.True(be.TryCover(Holding(world, "game:charcoal", 2).Player));
    Assert.Equal(
      LadleCooling.BathRate(50, LadleCover.Charcoal),
      be.CooldownSpeed,
      3
    );
    int iron = Pour(be, start);

    Assert.Equal(30, iron);
    Assert.Equal(LadleCover.Charcoal, be.Cover);
    Assert.Equal(20, be.Held);
    Assert.Equal(20, Pour(be, start));
    Assert.Null(be.Cover);
    Assert.Equal(0, be.Held);
  }

  private static BlockEntityLadle Cooled(
    TestWorld world,
    int iron,
    int slag,
    float temperature
  ) {
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), iron, 1600f);
    Float(world, be, slag, 1600f);
    MoltenMetal.SetTemperature(world.World, be.Metal!, temperature);
    return be;
  }

  // Fails when the chisel leaves the slag in the bath, or gives it as anything but lumps of 5 units (mutant: the
  // slag left out of BreakRecovery).
  [Fact]
  public void A_hardened_bath_chips_out_as_bits_and_lumps_in_all_its_units() {
    var world = SlagWorld();
    var be = Cooled(world, 100, 50, 300f);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.CanChiselOut);

    IReadOnlyList<ItemStack> drops = chisel.ChiselOutAll();

    Assert.Equal(
      ["game:metalbit-iron", SlagDrop],
      drops.Select(d => d.Collectible.Code.ToString())
    );
    Assert.Equal([20, 10], drops.Select(d => d.StackSize));
    Assert.Equal(0, be.Held);
    Assert.Null(be.Cover);
    Assert.Equal(0, be.SlagUnits);
  }

  // Fails when slag that has set alone is given no lumps (mutant: BreakRecovery gives the bottom layer's bits only
  // while slag floats over it).
  [Fact]
  public void A_hardened_bath_of_slag_alone_chips_out_as_lumps() {
    var world = SlagWorld();
    var be = Ladle(world);
    Float(world, be, 50, 300f);

    IReadOnlyList<ItemStack> drops = ((IChiselableMolten)be).ChiselOutAll();

    Assert.Single(drops);
    Assert.Equal(10, drops[0].StackSize);
    Assert.Equal(0, be.Held);
  }

  // Fails when the state follows the slag: metal that has set under liquid slag pours, and the slag with it (mutant:
  // IsLiquid is true while slag floats).
  [Fact]
  public void Metal_set_under_slag_pours_nothing_and_breaks_out_with_it() {
    var world = SlagWorld();
    var be = Cooled(world, 100, 50, 1000f);
    be.SetStopper(true);
    var start = StartBelow(world, be);

    Assert.False(be.IsLiquid);
    Assert.True(be.IsSet);
    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(0, start.CellAmount);
    Assert.Equal(150, be.Held);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.CanBreakOut);
    Assert.Equal(30, chisel.ChiselOutAll().Sum(d => d.StackSize));
  }

  // Fails when the slag count is not in the save, or a save without it does not load as metal alone (mutant: the key
  // is not written).
  [Fact]
  public void The_slag_survives_a_reload_and_a_save_without_it_loads_as_before() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 7100, 1600f);
    Float(world, be, 3550, 1600f);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var reloaded = Ladle(world);
    reloaded.FromTreeAttributes(tree, world.World);
    tree.RemoveAttribute(BlockEntityLadle.SlagKey);
    var old = Ladle(world);
    old.FromTreeAttributes(tree, world.World);

    Assert.Equal(7100, reloaded.Units);
    Assert.Equal(3550, reloaded.SlagUnits);
    Assert.Equal(0.375f, Level(be), 4);
    Assert.Equal(7100, old.Units);
    Assert.Equal(0, old.SlagUnits);
    Assert.False(old.SlagOnTop);
  }

  private static float Level(BlockEntityLadle be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree.GetFloat(BlockEntityLadle.LevelKey);
  }

  // Fails when the readout prints no slag count for a bath with slag, or prints the slag line for metal alone
  // (mutant: the slag line is never chosen).
  [Fact]
  public void The_readout_names_the_slag_over_the_metal() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 340, 1600f);
    TestLang.Service.ClearReceivedCalls();
    be.GetBlockInfo(null!, new System.Text.StringBuilder());
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.LadleInfoBathSlag, Arg.Any<object[]>());
    Float(world, be, 60, 1600f);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(null!, new System.Text.StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        IiexLang.LadleInfoBathSlag,
        Arg.Is<object[]>(a =>
          a.Length == 6
          && (int)a[1] == 340
          && (int)a[2] == 60
          && (int)a[3] == 28400
        )
      );
  }

  // Fails when the drawn set keeps the metal's surface under slag, or never draws the slag's (mutant:
  // SlagSurfaceElements empty; DrawnState leaves the slag out so the redraw never fires).
  [Fact]
  public void The_surface_is_drawn_in_slag_once_slag_floats() {
    var world = SlagWorld();
    var be = Ladle(world);
    be.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    string[] metal = BlockEntityLadle.DrawnElements(
      LadleStages.Ladle,
      null,
      [],
      be.SlagOnTop,
      be.Held > 0
    );
    be.RefreshDrawn();
    Assert.False(be.RefreshDrawn());

    Float(world, be, 10, 1600f);
    string[] slag = BlockEntityLadle.DrawnElements(
      LadleStages.Ladle,
      null,
      [],
      be.SlagOnTop,
      be.Held > 0
    );

    Assert.True(be.RefreshDrawn());
    Assert.Contains("VesselLining/Bath/BathP0", metal);
    Assert.DoesNotContain("VesselLining/BathSlag/SlagP0", metal);
    Assert.Contains("VesselLining/BathSlag/SlagP15", slag);
    Assert.DoesNotContain("VesselLining/Bath/BathP0", slag);
    Assert.Equal(metal.Length, slag.Length);
  }

  // Fails when the slag panels draw in another texture than the slag's, or the metal's still show with them.
  [Fact]
  public void The_slag_surface_is_tesselated_in_the_slag_texture() {
    var world = new TestWorld { ClientTesselates = true };
    var asked = new AskedTextures();
    var askedSlag = new AskedTextures();
    Shape Load() =>
      world.ClientApi.Assets.Get<Shape>(
        new AssetLocation("iiex:shapes/molten/ladle.json")
      );

    world.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        TypeForLogging = "ladle",
        TexSource = asked,
        SelectiveElements = BlockEntityLadle.DrawnElements(
          LadleStages.Ladle,
          null,
          [],
          metal: true
        ),
      },
      Load(),
      out MeshData mesh
    );
    world.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        TypeForLogging = "ladle",
        TexSource = askedSlag,
        SelectiveElements = BlockEntityLadle.DrawnElements(
          LadleStages.Ladle,
          null,
          [],
          true,
          true
        ),
      },
      Load(),
      out MeshData slagMesh
    );

    Assert.Contains("ironingot", asked.Keys);
    Assert.DoesNotContain("slag", asked.Keys);
    Assert.Contains("slag", askedSlag.Keys);
    Assert.DoesNotContain("ironingot", askedSlag.Keys);
    Assert.Equal(mesh.VerticesCount, slagMesh.VerticesCount);
  }

  #endregion
}
