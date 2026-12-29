using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's hearth part: the bill of its ten stages, the 24 filler cells of its footprint, the
/// shape groups each stage draws and the two tuyeres a player hands over.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CupolaHearthTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockCupolaHearth.Definitions("iiex").Single());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  // Fails when a stage pays another count of bricks, mortar, clay, plate or sand than the page's bill.
  [Fact]
  public void Stages_pay_the_page_bill() {
    JArray stages = Stages();
    string common = $"@({string.Join('|', PartBrick.Codes)})";

    Assert.Equal(10, stages.Count);
    Assert.Empty(Paid(stages[0]));
    Assert.Equal(
      new Dictionary<string, int> { [common] = 18, ["game:mortar"] = 3 },
      Paid(stages[1])
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 14, ["game:mortar"] = 2 },
      Paid(stages[2])
    );
    Assert.Equal(
      new Dictionary<string, int> {
        [common] = 2,
        ["game:clay-fire"] = 12,
        ["iiex:bolt"] = 1,
      },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockCupolaHearth.Definitions,
            CupolahearthLayout.Stages.IronTap
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { ["game:metalplate-iron"] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockCupolaHearth.Definitions,
            CupolahearthLayout.Stages.IronTapPlate
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 12, ["game:mortar"] = 2 },
      Paid(stages[5])
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 4, ["game:mortar"] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockCupolaHearth.Definitions,
            CupolahearthLayout.Stages.TuyereBricks
          )
        ]
      )
    );
    foreach (
      int tuyere in new[]
      {
        DefinitionStages.Index(
          BlockCupolaHearth.Definitions,
          CupolahearthLayout.Stages.NorthTuyere
        ),
        DefinitionStages.Index(
          BlockCupolaHearth.Definitions,
          CupolahearthLayout.Stages.SouthTuyere
        ),
      }
    ) {
      Assert.Equal(
        new Dictionary<string, int> {
          ["@(iiex:riveted-tuyere|iiex:cast-tuyere)"] = 1,
        },
        Paid(stages[tuyere])
      );
      Assert.Null(stages[tuyere]["tool"]);
    }
    Assert.Equal(
      new Dictionary<string, int> { ["game:sand-*"] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockCupolaHearth.Definitions,
            CupolahearthLayout.Stages.Sand
          )
        ]
      )
    );
  }

  // Fails when a cell of the 3x3x3 block is dropped from the footprint or one that is not the drawing's is added.
  [Fact]
  public void Footprint_is_the_drawing() {
    var expected = new HashSet<(int, int, int)>(
      from x in new[] { -1, 0, 1 }
      from y in new[] { 0, 1, 2 }
      from z in new[] { -1, 0, 1 }
      where (x, y, z) != (0, 0, 0)
      where !(x == 0 && z == 0 && y > 0)
      select (x, y, z)
    );

    var cells = BlockCupolaHearth
      .Footprint.Select(c => (c.X, c.Y, c.Z))
      .ToList();

    Assert.Equal(24, cells.Count);
    Assert.Equal(expected, cells.ToHashSet());
  }

  private static HashSet<string> TexturesOf(
    JToken? elements,
    string[] groups,
    string prefix = ""
  ) {
    HashSet<string> found = [];
    foreach (JToken e in elements ?? new JArray()) {
      string path = prefix + (string)e["name"]!;
      bool drawn = groups.Any(g => path == g || path.StartsWith(g + "/"));
      if (drawn && e["faces"] is JObject faces)
        foreach (JProperty f in faces.Properties())
          found.Add((string)f.Value["texture"]!);
      found.UnionWith(TexturesOf(e["children"], groups, path + "/"));
    }
    return found;
  }

  private static HashSet<string> StageTextures(int stage) =>
    TexturesOf(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "furnace",
            "cupolahearth.json"
          )
        )
      )["elements"],
      [.. ((JArray)Stages()[stage]["addElements"]!).Select(e => (string)e!)]
    );

  // Fails when a plate stage draws only clay, a tap course draws more iron than its bolts, or a plate stage draws
  // brick: swap the stage lines.
  [Fact]
  public void Tap_stages_draw_the_material_they_pay() {
    string[] iron = ["#iron4", "#iron5", "#cast-iron1"];
    string[] ceramic = ["#burned", "#buff1", "#common"];

    int plate = DefinitionStages.Index(
      BlockCupolaHearth.Definitions,
      CupolahearthLayout.Stages.IronTapPlate
    );
    Assert.Contains(StageTextures(plate), iron.Contains);
    Assert.DoesNotContain(StageTextures(plate), ceramic.Contains);
    int course = DefinitionStages.Index(
      BlockCupolaHearth.Definitions,
      CupolahearthLayout.Stages.IronTap
    );
    Assert.Contains(StageTextures(course), ceramic.Contains);
    Assert.Contains(StageTextures(course), iron.Contains);
  }

  // Fails when the groups of a stage shift by one: stage 3 draws stages 0 to 3 and not the plate of stage 4.
  [Fact]
  public void Stage_groups_follow_the_stage() {
    string[] drawn = CupolaHearthLayout.DrawnElements(
      3,
      null,
      null,
      false,
      0,
      0
    );

    Assert.Equal(
      [
        "PlateSquare/*",
        "Stage1/*",
        "SquareY0/*",
        "Stage2/*",
        "Stage4/*",
        "SquareY1/*",
        "BareCourse1/*",
        "Stage3/IronTapBrick/*",
        "BareIronTap/*",
        "Stage3/IronTapCanal/*",
        "Stage3/IronBreast/*",
        "Stage3/IronTapPlate/BoltE/*",
        "Stage3/IronTapPlate/BoltW/*",
      ],
      drawn
    );
    Assert.Contains(
      "Stage3/IronTrough/*",
      CupolaHearthLayout.DrawnElements(4, null, null, false, 0, 0)
    );
    Assert.Equal(
      ["Stage6/TuyereBrickW", "Stage6/TuyereBrickE", "BareTuyeres"],
      DefinitionStages.Elements(
        BlockCupolaHearth.Definitions("iiex").Single(),
        "tuyere-bricks"
      )
    );
  }

  // Fails when a stage of the layout file draws other groups than the built shape is pruned to (mutant: an
  // element dropped from a stage of cupolahearth.json).
  [Fact]
  public void The_layout_stages_draw_the_groups_the_built_shape_keeps() {
    JArray stages = Stages();

    Assert.Equal(CupolaHearthLayout.StageElements.Length, stages.Count);
    for (int i = 0; i < stages.Count; i++)
      Assert.Equal(
        CupolaHearthLayout.StageElements[i].Select(e => e[..^"/*".Length]),
        ((JArray)stages[i]["addElements"]!).Select(e => (string)e!)
      );
  }

  // Fails when a hooped course keeps its square corners or plate, a banded one loses them, or an iron lands on
  // another course than its bit (mutants: the corner swap dropped; the bands drawn from the hoops mask).
  [Fact]
  public void Each_course_draws_the_iron_of_its_own_bit() {
    string[] drawn = CupolaHearthLayout.DrawnElements(
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      null,
      null,
      false,
      0b001,
      0b100
    );

    Assert.Equal(
      [
        "BandY2/*",
        "PlateRound/*",
        "RoundY0/*",
        "SquareY1/*",
        "SquareY2/*",
        "Stage8/HoopsY0/*",
      ],
      drawn
        .Where(e =>
          e.StartsWith("Band")
          || e.StartsWith("Plate")
          || e.StartsWith("Round")
          || e.StartsWith("Square")
          || e.StartsWith("Stage8")
        )
        .Order(System.StringComparer.Ordinal)
    );
  }

  // Fails when the plate is rounded by another course's hoop (mutant: the plate swap asks any hoop).
  [Fact]
  public void The_plate_is_round_only_under_a_hooped_bottom_course() {
    string[] drawn = CupolaHearthLayout.DrawnElements(
      DefinitionStages.Last(BlockCupolaHearth.Definitions),
      null,
      null,
      false,
      0b110,
      0
    );

    Assert.Contains("PlateSquare/*", drawn);
    Assert.DoesNotContain("PlateRound/*", drawn);
  }

  // Fails when a course draws its iron before its bricks are laid (mutant: the stage test on a course dropped).
  [Fact]
  public void A_course_not_yet_laid_draws_no_iron() {
    string[] drawn = CupolaHearthLayout.DrawnElements(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.SecondCourse
      ) - 1,
      null,
      null,
      false,
      0b111,
      0b111
    );

    Assert.Contains("BandY0/*", drawn);
    Assert.DoesNotContain("BandY1/*", drawn);
    Assert.DoesNotContain("Stage8/HoopsY2/*", drawn);
    Assert.DoesNotContain("RoundY1/*", drawn);
  }

  // Fails when the finished look wears the hoops paid after the last stage (mutant: FinishedElements passes a full mask).
  [Fact]
  public void The_finished_look_has_no_hoops() {
    var block = new BlockCupolaHearth();

    Assert.DoesNotContain("Stage8/HoopsY2/*", block.FinishedElements);
    Assert.Contains("PlateSquare/*", block.FinishedElements);
    Assert.Contains("SquareY2/*", block.FinishedElements);
  }

  // Fails when a drawn group is not in the shape, so its course draws nothing (mutants: BandY renamed; Tuyeres
  // renamed in LiningGroups).
  [Fact]
  public void Every_drawn_group_is_in_the_shape() {
    JToken shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "cupolahearth.json"
        )
      )
    )["elements"]!;
    int last = DefinitionStages.Last(BlockCupolaHearth.Definitions);

    foreach (
      (int hoops, int bands, int lined) in new[]
      {
        (0, 0, 0),
        (7, 0, 0),
        (0, 7, 0),
        (0, 0, CupolaHearthLayout.LinedCourses),
      }
    )
      foreach (
        string pattern in CupolaHearthLayout.DrawnElements(
          last,
          HearthPartStages.Cast,
          HearthPartStages.Riveted,
          true,
          hoops,
          bands,
          lined
        )
      ) {
        JToken? at = shape;
        foreach (string name in pattern[..^2].Split('/'))
          at = (
            at is JArray list ? list : (JArray?)at?["children"]
          )?.FirstOrDefault(e => (string?)e["name"] == name);
        Assert.True(at is not null, pattern);
      }
  }

  // Fails when a tuyere is drawn as the other kind than it was paid: a cast tuyere north and a riveted pipe south.
  [Fact]
  public void Tuyeres_are_drawn_as_paid() {
    string[] drawn = CupolaHearthLayout.DrawnElements(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.SouthTuyere
      ),
      HearthPartStages.Cast,
      HearthPartStages.Riveted,
      false,
      0,
      0
    );

    Assert.Contains("Stage6/TuyereWCast/*", drawn);
    Assert.DoesNotContain("Stage6/TuyereWRiveted/*", drawn);
    Assert.Contains("Stage6/TuyereERiveted/*", drawn);
    Assert.DoesNotContain("Stage6/TuyereECast/*", drawn);
    Assert.DoesNotContain(
      "Stage6/TuyereWCast/*",
      CupolaHearthLayout.DrawnElements(
        DefinitionStages.Index(
          BlockCupolaHearth.Definitions,
          CupolahearthLayout.Stages.NorthTuyere
        ) - 1,
        HearthPartStages.Cast,
        null,
        false,
        0,
        0
      )
    );
  }

  // Fails when the plug is drawn before its tap's stage, kept after the hole opens, or left out while the hole
  // stands stopped (mutant: the iron plug guard drops its stage test).
  [Fact]
  public void The_plug_is_drawn_while_the_iron_tap_stands_stopped() {
    string[] DrawnAt(int stage, bool iron) =>
      CupolaHearthLayout.DrawnElements(stage, null, null, iron, 0, 0);
    int tap = DefinitionStages.Index(
      BlockCupolaHearth.Definitions,
      CupolahearthLayout.Stages.IronTap
    );

    Assert.DoesNotContain("IronClayPlug/*", DrawnAt(tap - 1, true));
    Assert.Contains("IronClayPlug/*", DrawnAt(tap, true));
    Assert.DoesNotContain(
      "IronClayPlug/*",
      DrawnAt(DefinitionStages.Last(BlockCupolaHearth.Definitions), false)
    );
  }

  // Fails when the hearth's mesh key ignores the plug, so a pulled plug keeps its cached mesh (mutant: MeshKey
  // drops the iron plug state).
  [Fact]
  public void Pulling_a_plug_changes_the_mesh_and_the_drawn_elements() {
    var rig = new CupolaRig(charge: -1);
    BlockEntityCupolaFurnace furnace = rig.Furnace;
    CupolaScenes.Stage(
      furnace,
      DefinitionStages.Last(BlockCupolaHearth.Definitions) + 1,
      DefinitionStages.Last(BlockCupolaHearth.Definitions)
    );
    string key = furnace.MeshKey;
    Assert.Contains("IronClayPlug/*", furnace.DrawnElements());

    furnace.IronHole.SetPlugged(false);
    Assert.NotEqual(key, furnace.MeshKey);
    Assert.DoesNotContain("IronClayPlug/*", furnace.DrawnElements());
  }

  private const string Pig = "iiex:pig";

  private static int Dropped(CupolaRig rig, string code) =>
    rig
      .World.Drops.Where(d => d.Collectible.Code.ToString() == code)
      .Sum(d => d.StackSize);

  private static CupolaRig ChargedThroughTheDoor() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    rig.Stock(CupolaRig.CokeCode);
    rig.Stock(Pig, materialUnits: 75);
    rig.Charge(CupolaRig.CokeCode, 4).Charge(Pig, 15);
    Assert.True(rig.CokeUnits > 0);
    rig.World.Drops.Clear();
    return rig;
  }

  // Fails when a survival break leaves the shaft's coke or burden out of the drops, or drops them other than as stood
  // (mutant: the drop loop in BlockEntityShaftFurnace.OnBlockBroken removed).
  [Fact]
  public void Breaking_the_furnace_returns_the_coke_and_burden_of_the_shaft() {
    CupolaRig rig = ChargedThroughTheDoor();
    TestPlayer player = rig.World.Player();

    rig.Furnace.OnBlockBroken(player.Player);
    rig.Furnace.OnBlockRemoved();

    Assert.Equal(4, Dropped(rig, CupolaRig.CokeCode));
    Assert.Equal(15, Dropped(rig, Pig));
  }

  // Fails when a creative break drops the charge (mutant: the creative check in BlockEntityShaftFurnace.OnBlockBroken
  // removed).
  [Fact]
  public void A_creative_break_returns_none_of_the_shaft_charge() {
    CupolaRig rig = ChargedThroughTheDoor();
    TestPlayer player = rig.World.Player();
    player.GameMode = EnumGameMode.Creative;

    rig.Furnace.OnBlockBroken(player.Player);

    Assert.Empty(rig.World.Drops);
  }

  // Fails when a second break call drops the charge again (mutant: the column clear, Take, in
  // BlockEntityShaftFurnace.OnBlockBroken replaced by a read).
  [Fact]
  public void A_second_break_drops_no_more_of_the_charge() {
    CupolaRig rig = ChargedThroughTheDoor();
    TestPlayer player = rig.World.Player();
    rig.Furnace.OnBlockBroken(player.Player);

    rig.Furnace.OnBlockBroken(player.Player);

    Assert.Equal(4, Dropped(rig, CupolaRig.CokeCode));
    Assert.Equal(15, Dropped(rig, Pig));
    Assert.All(
      rig.Furnace.ShaftColumns.Values,
      c => Assert.Equal(0, c.TotalUnits)
    );
  }

  // Fails when a break drops the metal pooled in the well as an item; no mutation is applied to it, the drop code never
  // reads the pool.
  [Fact]
  public void Breaking_a_furnace_with_molten_iron_in_the_well_drops_no_metal() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false);
    rig.SetMoltenCastIron(300f);
    rig.World.Drops.Clear();
    TestPlayer player = rig.World.Player();

    rig.Furnace.OnBlockBroken(player.Player);

    ItemStack lining = Assert.Single(rig.World.Drops);
    Assert.Equal(
      "game:refractorybrick-fired-tier1",
      lining.Collectible.Code.ToString()
    );
    Assert.Equal(8, lining.StackSize);
  }
}
