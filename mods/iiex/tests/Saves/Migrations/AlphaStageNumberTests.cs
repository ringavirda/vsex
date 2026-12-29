using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Compat;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The furnace trees of an alpha save, which holds a stage's number and no name, against a stage list
/// that has lost stages.</summary>
public class AlphaStageNumberTests {
  private sealed class StubBlockEntity : BlockEntity;

  // A cupola top finished in one of the owner's test worlds of the alpha, its places moved.
  private const string SavedCupolaTop = """
    {
      "posx:int": 1560, "posy:int": 60, "posz:int": 1100,
      "blockCode:string": "iiex:furnace-cupolatop-e",
      "ff_cursor:double": 1261.321613887139,
      "ff_ports:intarray": [1560, 55, 1099],
      "ff_peers:intarray": [
        1558, 56, 1088, 1559, 55, 1103, 1559, 56, 1106, 1559, 56, 1109, 1560, 55, 1097, 1560, 55, 1099,
        1560, 55, 1101, 1561, 55, 1103, 1561, 55, 1106, 1564, 55, 1104, 1565, 55, 1106, 1566, 55, 1077,
        1567, 55, 1105, 1569, 55, 1085, 1569, 55, 1088, 1569, 55, 1091, 1569, 65, 1087, 1572, 55, 1077
      ],
      "wildcards": {
        "brick1:string": "tier1",
        "brick2:string": "game:refractorybrick-fired-tier1",
        "brick3:string": "game:refractorybrick-fired-tier1",
        "brick4:string": "game:refractorybrick-fired-tier1",
        "wood:string": "oak"
      },
      "currentStage:int": 7,
      "tipped:int": 5,
      "lastfuel:string": "coke",
      "droppedfuel:int": 1,
      "droppedburden:int": 2,
      "bedload:bool": false,
      "bedtotal:int": 0,
      "open:bool": true,
      "queue": {}
    }
    """;

  // A list that lost stages: the released names it keeps, those it gained, and a row for each that went.
  private sealed record Shorter(
    string Block,
    string[] Stages,
    (string Gone, string ReadAs)[] Rows,
    string Mark = "irons",
    int Value = 1
  );

  private static readonly Shorter BlastTop = new(
    "iiex:furnace-coldblasttop",
    ["frame", "first-course", "second-course", "third-course", "door-shutter"],
    [("bands", "third-course"), ("shutter", "door-shutter")]
  );

  private static readonly Shorter CupolaTop = new(
    "iiex:furnace-cupolatop",
    [
      "frame",
      "first-course",
      "second-course",
      "third-course",
      "fourth-course",
      "charging-door",
    ],
    [
      ("hoops", "fourth-course"),
      ("hat", "fourth-course"),
      ("door", "charging-door"),
    ]
  );

  private static readonly Shorter CupolaHearth = new(
    "iiex:furnace-cupolahearth",
    [.. DefinitionStages.Names(BlockCupolaHearth.Definitions)!],
    [("hoops", "sand")],
    "hoops",
    7
  );

  private static JArray Released(string block) =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "released",
            "stages",
            "alpha.json"
          )
        )
      )[block]!.Select(stage => stage["name"]),
    ];

  // The cupola hearth's are the definition's own; the others are made from the record.
  private static JsonObject Properties(Shorter list) =>
    list == CupolaHearth
      ? new(
        DefinitionLayouts.Resolved(
          BlockCupolaHearth.Definitions("iiex").Single()
        )["entityBehaviors"]!.Single(b =>
          (string?)b["name"] == nameof(ExRightClickConstructable)
        )["properties"]!
      )
      : new(
        new JObject {
          ["stages"] = new JArray(
            list.Stages.Select(name => new JObject { ["name"] = name })
          ),
          ["stagesGone"] = new JObject(
            list.Rows.Select(row => new JProperty(
              row.Gone,
              new JObject {
                ["readAs"] = row.ReadAs,
                ["marks"] = new JObject { [list.Mark] = list.Value },
              }
            ))
          ),
          ["stagesNumbered"] = Released(list.Block),
        }
      );

  // irons: the mark of the row the tree runs, 0 for a stage the list keeps.
  private static void Loads(
    JObject saved,
    Shorter list,
    string expected,
    int irons = 1
  ) {
    var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:numbered", 5004),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    JsonObject properties = Properties(list);
    ExRightClickConstructable Behaviour() {
      var behaviour = new ExRightClickConstructable(be) {
        properties = properties,
      };
      behaviour.Initialize(world.Api, properties);
      return behaviour;
    }
    TreeAttribute tree = AlphaTrees.Build(saved, world.World);
    Assert.False(tree.HasAttribute("currentStageName"));
    if (list == CupolaHearth)
      CupolaSlagHole.Rewrite(tree);
    ExRightClickConstructable loaded = Behaviour();

    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(
      Array.IndexOf(list.Stages, expected),
      loaded.CurrentCompletedStage
    );
    Assert.Equal(irons * list.Value, tree.GetInt(list.Mark));
    var first = new TreeAttribute();
    loaded.ToTreeAttributes(first);
    byte[] once = first.ToBytes();
    ExRightClickConstructable again = Behaviour();
    again.FromTreeAttributes(first, world.World);
    var second = new TreeAttribute();
    again.ToTreeAttributes(second);
    Assert.Equal(once, second.ToBytes());
  }

  // Fails when a tree with no stage name is read against the shorter list: it clamps and no row runs. The two
  // south-tuyere rows are controls, their number is the same in both lists.
  [Theory]
  [InlineData("iiex.BlockEntityTunnelDoor 0", "door-shutter", 1)]
  [InlineData("iiex.BlockEntityTunnelDoor 1", "charging-door", 1)]
  [InlineData("iiex.BlockEntityTunnelDoor 2", "door-shutter", 1)]
  [InlineData("iiex.BlockEntityCupolaFurnace 0", "south-tuyere", 0)]
  [InlineData("iiex.BlockEntityCupolaFurnace 1", "sand", 1)]
  [InlineData("iiex.BlockEntityCupolaFurnace 2", "south-tuyere", 0)]
  public void A_made_furnace_tree_loads_at_the_stage_it_had_built(
    string save,
    string expected,
    int irons
  ) {
    AlphaTrees.Saved saved = AlphaTrees.All.Single(s => s.Name == save);
    Shorter list =
      saved.Block.StartsWith(BlastTop.Block, StringComparison.Ordinal)
        ? BlastTop
      : saved.Block.StartsWith(CupolaTop.Block, StringComparison.Ordinal)
        ? CupolaTop
      : CupolaHearth;

    Loads(saved.Tree, list, expected, irons);
  }

  // Fails as above, on the tree a played world wrote.
  [Fact]
  public void A_saved_cupola_top_loads_at_the_stage_it_had_built() =>
    Loads(JObject.Parse(SavedCupolaTop), CupolaTop, "charging-door");
}
