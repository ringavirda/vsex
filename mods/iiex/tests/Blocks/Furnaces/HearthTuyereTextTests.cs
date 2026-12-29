using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the ledger, the handbook, the block info and the hover line say in English of the two tuyeres
/// and the hearths they are built into, over the loaded recipes.</summary>
[Collection(ItemViewsCollection.Name)]
public class HearthTuyereTextTests : IClassFixture<BillHandbookTests.Recipes> {
  private const string Riveted = "iiex:riveted-tuyere";
  private const string Cast = "iiex:cast-tuyere";
  private const string Blast = "iiex:furnace-coldblasthearth-n";
  private const string Cupola = "iiex:furnace-cupolahearth-n";
  private const string BothDiagrams = "Blast furnace diagram or Cupola diagram";

  private readonly TestWorld _world;

  public HearthTuyereTextTests(BillHandbookTests.Recipes recipes) =>
    _world = recipes.World;

  // Fails when a furnace's bill makes other than two riveted tuyeres, or asks for the other furnace's diagram
  // (mutant: exlib's Bill.DiagramsOf empty).
  [Theory]
  [InlineData(Blast, "iiex:diagram-furnace-blast")]
  [InlineData(Cupola, "iiex:diagram-furnace-cupola")]
  public void A_furnace_takes_two_riveted_tuyeres_and_its_own_diagram(
    string hearth,
    string diagram
  ) {
    IReadOnlyList<BillLine> bill = Bill.Expand(_world.World, hearth, 1);

    double For(string code) =>
      bill.Where(l => l.Code == code)
        .SelectMany(l => l.For ?? [])
        .Where(f => f.Code == Riveted)
        .Sum(f => f.Count);
    Assert.Equal(2, bill.Single(l => l.Code == Riveted).Pieces);
    Assert.Equal(6, For("game:metalplate-iron"));
    Assert.Equal(24, For("iiex:rivet"));
    Assert.Equal(
      [diagram],
      bill.Where(l => l.Kind == BillLineKind.Kept)
        .Select(l => l.Code)
        .Where(c => c.StartsWith("iiex:diagram-furnace-"))
    );
  }

  // Fails when the two recipes of a tuyere or its pattern are offered as two ways (mutant: exlib's
  // GridBillSource.DiagramTwin null).
  [Theory]
  [InlineData(Riveted)]
  [InlineData("iiex:pattern-casttuyere")]
  public void Either_furnace_diagram_is_one_way(string code) =>
    Assert.Equal(
      [$"Vice bench, {BothDiagrams}"],
      BillText.Ways(_world.World, code).Select(w => w.Text)
    );

  // Fails when a furnace's diagram does not make both tuyeres (mutants: casttuyere on one diagram in
  // DiagramItemDefinitions.ComponentDiagrams; RivetedTuyere's recipes cut to one).
  [Theory]
  [InlineData("iiex:diagram-furnace-blast")]
  [InlineData("iiex:diagram-furnace-cupola")]
  public void Each_furnace_diagram_makes_the_tuyere_pattern_and_the_riveted_tuyere(
    string diagram
  ) =>
    Assert.Equal(
      ["iiex:pattern-casttuyere", Riveted],
      _world
        .World.GridRecipes.Where(r => RecipeDiagram.Of(r) == diagram)
        .Select(r => r.Output.ResolvedItemStack.Collectible.Code.ToString())
        .Where(c => c is "iiex:pattern-casttuyere" or Riveted)
        .Distinct()
        .Order()
    );

  // Fails when a riveted tuyere takes less iron than the cast one is poured of, or melts back to other iron than its
  // recipe takes (mutant: CastPartItemDefinitions.RivetedTuyerePlates 2).
  [Fact]
  public void A_riveted_tuyere_is_not_cheaper_in_iron_than_a_cast_one() {
    int Units(string code) =>
      _world
        .World.GetItem(new AssetLocation(code))
        .Attributes["materialUnits"]
        .AsInt();
    GridRecipe[] recipes =
    [
      .. _world.World.GridRecipes.Where(r =>
        r.Output.ResolvedItemStack.Collectible.Code.ToString() == Riveted
      ),
    ];
    Assert.NotEmpty(recipes);
    foreach (GridRecipe recipe in recipes) {
      int Taken(string code) =>
        recipe
          .ResolvedIngredients!.Where(i => i?.Code?.ToString() == code)
          .Sum(i => i!.Quantity);
      double iron =
        Taken("game:metalplate-iron") * Shingling.PlateUnits
        + Taken("iiex:rivet") * FastenerItemDefinitions.RivetUnits;
      Assert.InRange(iron, Units(Cast), double.MaxValue);
      Assert.Equal(Units(Riveted), (int)iron);
    }
  }

  private ProcessText Built() {
    var text = new ProcessText();
    text.Register(new ConstructionTextSource());
    text.Register(new CraftSequenceTextSource());
    text.Register(new JobTextSource());
    text.Register(new RecipeDiagramTextSource());
    IiexProcessText.Register(text, _world.World);
    text.Build(_world.World);
    return text;
  }

  // Fails when a tuyere's page names a hearth once a side, or a product of either diagram names one alone
  // (mutants: exlib's ConstructionTextSource ungrouped; RecipeDiagramTextSource with the recipe's own diagram).
  [Fact]
  public void The_lists_name_each_hearth_once_and_both_diagrams() {
    ProcessText text = Built();
    ProcessWords words = ProcessWords.Of(_world.World);

    foreach (string tuyere in new[] { Riveted, Cast }) {
      Assert.Equal(
        ["building the blast furnace hearth", "building the cupola hearth"],
        text.IngredientFor(tuyere, words).Select(e => e.Head)
      );
      Assert.Equal(
        ["Built into: blast furnace hearth and cupola hearth"],
        text.Lines(
          new ItemStack(_world.World.GetItem(new AssetLocation(tuyere))),
          words
        )
      );
    }
    foreach (string code in new[] { Riveted, "iiex:pattern-casttuyere" })
      Assert.Equal(
        "with the blast furnace diagram or cupola diagram; the diagram is kept",
        text.CreatedBy(code, words).Single().Details[^1]
      );
  }

  // Fails when a tuyere stage reads otherwise than the rows beside it: in the handbook, in the block info or in
  // the hover line (mutant: the stage's name left out of HearthPartStages).
  [Theory]
  [InlineData(Blast)]
  [InlineData(Cupola)]
  public void A_tuyere_stage_reads_one_tuyere_riveted_or_cast(string code) {
    ICoreClientAPI capi = _world.ClientApi;
    foreach (CollectibleObject c in capi.World.Collectibles)
      try {
        c.GetHandBookStacks(capi);
      } catch (NullReferenceException) {
        c.CreativeInventoryStacks = null;
      }
    Block block = _world.World.GetBlock(new AssetLocation(code));
    int stage =
      code == Cupola
        ? DefinitionStages.Index(
          BlockCupolaHearth.Definitions,
          CupolahearthLayout.Stages.NorthTuyere
        )
        : DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.NorthTuyere
        );

    string[] page = HandbookText.Lines(capi, new ItemStack(block));
    string[] rows = page[
      (Array.IndexOf(page, Lang.Get(ExlibLang.HandbookBuiltinplace)) + 1)..
    ];
    var pos = new BlockPos(code == Cupola ? 40 : 80, 5, 40);
    BlockEntity hearth = _world.World.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    hearth.CreateBehaviors(block, _world.World);
    _world.Place(pos, block, hearth);
    _world.Initialize(hearth);
    var tree = new TreeAttribute();
    hearth.ToTreeAttributes(tree);
    tree.SetInt("currentStage", stage - 1);
    tree.RemoveAttribute("currentStageName");
    hearth.FromTreeAttributes(tree, _world.World);
    var info = new StringBuilder();
    hearth.GetBlockInfo(_world.Player().Player, info);
    WorldInteraction[] hover =
      hearth
        .GetBehavior<ExRightClickConstructable>()!
        .GetConstructionInteractionHelp()
      ?? [];

    const string Needs = "1x Tuyere, riveted or cast";
    Assert.Equal(
      [$"Stage {stage}: {Needs}", $"Stage {stage + 1}: {Needs}"],
      rows.Where(r => r.StartsWith("Stage ") && r.Contains("Tuyere"))
    );
    Assert.Equal(
      ["Next stage needs:", "  " + Needs],
      ExInfo.Plain(info.ToString()).Split(Environment.NewLine)[1..3]
    );
    WorldInteraction line = Assert.Single(hover);
    Assert.Equal("Construct", Lang.Get(line.ActionLangCode));
    Assert.Equal(
      ["1x Riveted tuyere", "1x Tuyere casting"],
      line.Itemstacks.Select(s => $"{s.StackSize}x {s.GetName()}").Order()
    );
  }
}
