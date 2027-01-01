using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What reads a machine's stage table reads its refits too. Each test fails when its reader reads the base
/// build alone.</summary>
[Collection("WorldState")]
public class RefitReadersTests {
  private const string Hood = "stub:hood";
  private const string Diagram = "stub:diagram-hood";

  private static JObject Properties(params string[] stages) =>
    new() {
      ["stages"] = JArray.Parse(
        """[{}, { "requireStacks": [{ "type": "item", "code": "game:beam", "quantity": 2 }] }]"""
      ),
      ["refits"] = new JArray(
        new JObject {
          ["name"] = Hood,
          ["slot"] = "smoke",
          ["diagram"] = Diagram,
          ["stages"] = new JArray(
            stages.Select(s => new JObject {
              ["tool"] = "wrench",
              ["requireStacks"] = JArray.Parse(s),
            })
          ),
        }
      ),
    };

  private static readonly string[] Sheets =
  [
    """[{ "type": "item", "code": "game:plate", "quantity": 3 }]""",
    """[{ "type": "item", "code": "game:plate", "quantity": 1 }]""",
  ];

  private static Block Machine(int id = 760, string code = "stub:rig") {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = "ExRightClickConstructable",
        properties = new JsonObject(Properties(Sheets)),
      },
    ];
    return block;
  }

  private static TestWorld World(params Block[] machines) {
    var world = new TestWorld();
    foreach (string code in new[] { "game:beam", "game:plate", Diagram })
      world.RegisterItem(code);
    foreach (Block machine in machines)
      world.Register(machine);
    return world;
  }

  // Two blocks that declare the same refit give one bill of it.
  [Fact]
  public void The_bills_hold_the_refit_apart_from_the_machine() {
    using TestWorld world = World(Machine(), Machine(761, "stub:rig-b"));

    BillEdge[] edges = [.. new ConstructionBillSource().Edges(world.World)];

    BillEdge refit = Assert.Single(edges, e => e.Source == "refit");
    Assert.Equal("stub:refit-hood", refit.Output);
    Assert.Equal(
      [
        (Diagram, 1d, BillUse.Kept),
        ("game:plate", 4d, BillUse.Consumed),
        ("wrench", 1d, BillUse.Kept),
      ],
      refit.Inputs.Select(i => (i.Code, i.Quantity, i.Use))
    );
    Assert.DoesNotContain(
      edges.Single(e => e.Output == "stub:rig").Inputs,
      i => i.Code == "game:plate"
    );
  }

  // Fails when a machine is listed once a side, or by another side than north (mutants: grouped by the block's code; the
  // first loaded block taken).
  [Fact]
  public void A_diagram_lists_each_machine_once_by_its_north_side() {
    static Block Side(int id, string side) {
      Block block = Machine(id, "stub:kiln-" + side);
      block.Variant = new(new Dictionary<string, string> { ["side"] = side });
      return block;
    }
    using TestWorld world = World(
      Side(762, "e"),
      Side(763, "n"),
      Machine(764, "stub:rig")
    );

    Assert.Equal(
      ["stub:kiln-n", "stub:rig"],
      ExRefit.MachinesFor(world.Api, Diagram).Select(b => b.Code.ToString())
    );
    Assert.Empty(ExRefit.MachinesFor(world.Api, "stub:diagram-none"));
  }

  [Fact]
  public void The_material_texts_name_the_refit() {
    ProcessEdge edge = Assert.Single(
      ConstructionTextSource.Edges(Machine()),
      e => e.Input == "game:plate"
    );

    Assert.Equal(4, edge.InputCount);
    ProcessDetail told = Assert.Single(edge.Details);
    Assert.Equal("exlib:processtext-building-refit", told.Key);
    Assert.Equal(["lang:stub:refit-hood"], told.Args);
  }

  // Fails when the bills or the material texts name a refit whose diagram the running release withholds (mutant: Shipped
  // returns every refit).
  [Fact]
  public void A_refit_with_a_withheld_diagram_has_no_bill_and_no_text() {
    using var scope = new ReleaseScope();
    ExReleases.Declare("stub", "alpha", ["alpha", "later"]);
    ExDefinitions.RegisterItem(
      ExItemDef.Create("stub", "diagram-hood").Release("later")
    );
    Block machine = Machine();
    using TestWorld world = World(machine);

    Assert.Equal(
      ["stub:rig"],
      new ConstructionBillSource().Edges(world.World).Select(e => e.Output)
    );
    Assert.Equal(
      ["game:beam"],
      ConstructionTextSource.Edges(machine).Select(e => e.Input)
    );
  }

  private static RecipeStubSource Source(params string[] stages) =>
    new RecipeStubSource().Definition(
      ExBlockDef
        .Create("stub", "rig")
        .EntityBehavior("ExRightClickConstructable", Properties(stages))
    );

  private const string Trim =
    """[{ "type": "item", "code": "game:trim-*", "storeWildCard": "metal", "allowedVariants": ["iron", "brass"], "quantity": 1 }]""";

  // Two stages that store one key would give both back in the last metal: the second store is refused.
  [Fact]
  public void An_unpaid_key_and_a_key_stored_twice_are_found_in_a_refit() {
    TestModDomain.Register();
    Assert.Equal(
      [
        $"stub:rig refit {Hood} stage 1 game:cap-{{metal}}: (e) {{metal}} is stored by no earlier paid stage",
      ],
      StageWildcardsCheck
        .Run(
          Source(
            """[{ "type": "item", "code": "game:cap-{metal}", "quantity": 1 }]"""
          ),
          "stub"
        )
        .Errors
    );
    Assert.Contains(
      StageWildcardsCheck.Run(Source(Trim, Trim), "stub").Errors,
      e => e.Contains($"refit {Hood} stage 2") && e.Contains("(g)")
    );
  }

  [Fact]
  public void A_wrong_code_of_a_refit_is_found_with_its_own_keys_filled() {
    TestModDomain.Register();
    LoadedStubGame game = new LoadedStubGame(
      Source(
        Trim,
        """[{ "type": "item", "code": "game:cap-{metal}", "quantity": 1 }]"""
      )
    )
      .Item("game:beam")
      .Item("game:trim-iron")
      .Item("game:cap-iron");

    string line = Assert.Single(GameReferencesCheck.Run(game, "stub").Errors);
    Assert.Contains($"refit {Hood}: game:cap-brass", line);
  }

  [Fact]
  public void The_costs_read_and_write_a_refits_counts() {
    Block machine = Machine();
    using TestWorld world = World(machine);
    var rows = new Dictionary<string, RecipeCostEntry> {
      ["rig"] = new() { Type = "rcc", Match = "stub:rig" },
    };

    Assert.True(ExRecipeCosts.EnsureNormalExtracted(world.Api, rows));
    Dictionary<string, Dictionary<string, int>> normal = rows["rig"]
      .Profiles["normal"]
      .Stages!;
    Assert.Equal(["1", $"{Hood}/1", $"{Hood}/2"], normal.Keys);
    Assert.Equal(3, normal[$"{Hood}/1"]["game:plate"]);

    normal[$"{Hood}/2"]["game:plate"] = 7;
    ExRecipeCosts.Apply(world.Api, rows, "normal");
    Assert.Equal(
      [3, 7],
      RefitLists.Of(machine)[0].Stages.Select(s => s.RequireStacks![0].Quantity)
    );
  }
}
