using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the bench window reads to fill its list and to enable its Craft button. The window itself
/// needs a running client, so only these two seams are composed here.</summary>
[Collection(SharedIiex.Name)]
public class WorkbenchDialogTests(SharedIiex shared) {
  private const string Canal = "iiex:diagram-molten-canal";

  private IWorldAccessor World => shared.World.World;

  private static WindowRig EnglishRig() {
    var rig = new WindowRig(1f, 800, 600);
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
    );
    return rig;
  }

  private GridRecipe Plain(string name) {
    var ingredient = new CraftingRecipeIngredient {
      Type = EnumItemClass.Item,
      Code = new AssetLocation("game:stick"),
      Id = "A",
    };
    Assert.True(ingredient.Resolve(World, "WorkbenchDialogTests"));
    return new GridRecipe {
      Name = new AssetLocation(name),
      Width = 1,
      Height = 1,
      ResolvedIngredients = [ingredient],
    };
  }

  // Fails when the list is filled from every keyed recipe: one row per colour makes forty-nine.
  // Fails when Groups keys on the recipe name: the canal then lists thirteen rows, one per recipe name.
  [Fact]
  public void The_list_holds_the_slot_diagram_members() {
    GridRecipe decoy = Plain("iiex:test decoy");
    decoy.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JObject.FromObject(
        new { diagram = "iiex:diagram-other" }
      )
    );
    using WindowRig rig = EnglishRig();
    IList<GridRecipe> recipes = World.GridRecipes;
    recipes.Add(decoy);
    try {
      IReadOnlyList<StationListEntry> entries = GuiDialogWorkbench.ListEntries(
        World,
        Canal
      );

      Assert.Equal(7, entries.Count);
      Assert.All(entries, e => Assert.NotEmpty(e.Stacks));
      Assert.Empty(GuiDialogWorkbench.ListEntries(World, null));
    } finally {
      recipes.Remove(decoy);
    }
  }

  // Fails when the disable is dropped: the sequenced recipe is still crafted from the button.
  [Fact]
  public void The_Craft_button_is_disabled_for_a_sequenced_match() {
    GridRecipe sequenced = Plain("iiex:test dialog sequenced");
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        "workbench",
        [
          new CraftSequence(
            "iiex:test dialog sequenced",
            [new CraftStep("game:hammer-*", null, 2f, null, null, null)],
            []
          ),
        ]
      )
    );

    Assert.False(GuiDialogWorkbench.ButtonCrafts(World, sequenced));
    Assert.True(
      GuiDialogWorkbench.ButtonCrafts(World, Plain("iiex:test dialog plain"))
    );
    Assert.False(GuiDialogWorkbench.ButtonCrafts(World, null));
  }
}
