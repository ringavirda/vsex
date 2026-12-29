using System;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola hat is an item on the furnace's drawn shape, and both bench recipes make that item.</summary>
public class CupolaHatDefinitionTests {
  private static JToken[] HatRecipes() =>
    [
      .. HoopedBrickRecipeDefinitions
        .Definitions("iiex")
        .Select(d => d.ToJson())
        .SelectMany(j => j is JArray a ? a : [j])
        .Where(r => ((string)r["name"]!).StartsWith("Cupola Hat")),
    ];

  [Fact]
  // Fails when the hat's def stops being an item of the drawn furnace/cupolahat shape.
  public void The_hat_is_an_item_on_the_drawn_shape() {
    ExItemDef def = CupolaHatDefinitions.Definitions("iiex").Single();
    JToken json = def.ToJson();

    Assert.Equal("cupolahat", (string)json["code"]!);
    Assert.Equal("iiex:furnace/cupolahat", (string)json["shape"]!["base"]!);
  }

  // Fails when the cap no longer hides itself in the hand, or hides in the slot or on the ground too.
  [Theory]
  [InlineData(EnumItemRenderTarget.HandTp, 0f)]
  [InlineData(EnumItemRenderTarget.HandTpOff, 0f)]
  [InlineData(EnumItemRenderTarget.Gui, 1f)]
  [InlineData(EnumItemRenderTarget.Ground, 1f)]
  public void The_cap_is_not_drawn_in_the_hand(
    EnumItemRenderTarget target,
    float scale
  ) {
    var cap = new ItemCupolaCap { Code = new AssetLocation("iiex:cupolahat") };
    var info = new ItemRenderInfo {
      Transform = new ModelTransform().EnsureDefaultValues(),
    };

    cap.OnBeforeRender(null!, new ItemStack(cap), target, ref info);

    Assert.Equal(scale, info.Transform.ScaleXYZ.X);
  }

  [Fact]
  // Fails when either hat recipe outputs the block furnace-cupolahat instead of the item.
  public void Both_recipes_output_the_hat_item() {
    JToken[] recipes = HatRecipes();

    Assert.Equal(2, recipes.Length);
    Assert.All(
      recipes,
      r => {
        Assert.Equal("iiex:cupolahat", (string)r["output"]!["code"]!);
        Assert.Equal("item", (string)r["output"]!["type"]!);
      }
    );
  }

  [Fact]
  // Fails when the plate count stops being the drawn sheet's area, 884 vx2, over one plate's 9 x 9 face, rounded up, or the legs stop being 8 rods.
  public void The_bill_pays_the_drawn_sheet_by_area() {
    const double sheetArea = 514.5 + 356.5 + 13;
    JToken ingredients = HatRecipes()[0]["ingredients"]!;

    Assert.Equal(
      (int)Math.Ceiling(sheetArea / 81),
      (int)ingredients["P"]!["quantity"]!
    );
    Assert.Equal("game:rod-*", (string)ingredients["S"]!["code"]!);
    Assert.Equal(8, (int)ingredients["S"]!["quantity"]!);
  }
}
