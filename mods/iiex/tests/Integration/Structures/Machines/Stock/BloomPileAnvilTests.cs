using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bloom piles on a vanilla anvil under the vanilla helve: each pile's one recipe, its output at No. 1, the
/// refusals, and the pile given back.</summary>
[Collection(IiexWorldCollection.Name)]
public class BloomPileAnvilTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos Pos = shared.Cell();

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Hot(string code, float temperature = 1400f) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private SmithingRecipe Recipe(ExRecipeDef def, int id) {
    var json = def.ToJson();
    string ingredient = (string)json["ingredient"]!["code"]!;
    var output = new ItemStack(Ready((string)json["output"]!["code"]!));
    if (json["output"]!["attributes"]?["grade"] is { } grade)
      Grades.Set(output, (int)grade);
    var recipe = new SmithingRecipe {
      RecipeId = id,
      Name = new AssetLocation("iiex:" + (string)json["code"]!),
      Pattern = json["pattern"]!.ToObject<string[][]>()!,
      Ingredient = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation(ingredient),
        ResolvedItemStack = new ItemStack(Ready(ingredient)),
      },
      Output = new JsonItemStack { Code = null!, ResolvedItemstack = output },
    };
    recipe.GenVoxels();
    return recipe;
  }

  private BlockEntityCastAnvil Place() {
    _world.Mods.Register(
      new RecipeRegistrySystem {
        SmithingRecipes =
        [
          .. ShinglingRecipeDefinitions
            .Definitions("iiex")
            .Select((def, i) => Recipe(def, i + 1)),
        ],
      }
    );
    _world.Mods.Register(
      new SurvivalCoreSystem {
        metalsByCode = new() {
          ["iron"] = new() { Code = new AssetLocation("iron"), Tier = 3 },
        },
      }
    );
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:castanvil-iron")
    );
    ReflectionHelpers.SetField(block, "api", _world.Api);
    block.OnLoaded(_world.Api);
    Ready(Shingling.WorkItemCode);
    var entity = new BlockEntityCastAnvil();
    _world.Place(Pos, block, entity);
    _world.Initialize(entity);
    return entity;
  }

  private static IAnvilWorkable Workable(ItemStack stack) =>
    (IAnvilWorkable)stack.Collectible;

  // Fails when a recipe takes the lone bloom again (no recipe matches the pile, so no hit lands), a recipe's output is
  // graded, or the slots or box of a form change the hits its voxels need.
  [Theory]
  [InlineData(Shingling.BloomPile2Code, Shingling.IngotCode, 40)]
  [InlineData(Shingling.BloomPileRodCode, Shingling.RodCode, 40)]
  [InlineData(Shingling.BloomPile4Code, Shingling.PlateCode, 60)]
  public void The_helve_works_a_pile_into_its_one_form_at_No_1(
    string pile,
    string output,
    int hits
  ) {
    BlockEntityCastAnvil anvil = Place();
    Assert.True(_world.Player().Interact(Pos, Hot(pile), sneak: true));
    Assert.Single(
      Workable(anvil.WorkItemStack).GetMatchingRecipes(anvil.WorkItemStack)
    );

    for (int i = 0; i < hits - 1; i++)
      anvil.OnHelveHammerHit();
    Assert.NotNull(anvil.WorkItemStack);
    anvil.OnHelveHammerHit();

    Assert.Null(anvil.WorkItemStack);
    ItemStack made = Assert.Single(_world.Drops);
    Assert.Equal(output, made.Collectible.Code.ToString());
    Assert.False(made.Attributes.HasAttribute(Grades.Attribute));
  }

  // Fails when the heat check is dropped, or a lone bloom becomes workable.
  [Theory]
  [InlineData(Shingling.BloomPile2Code, 749f)]
  [InlineData(Shingling.BloomPileRodCode, 749f)]
  [InlineData(Shingling.BloomPile4Code, 749f)]
  [InlineData(Shingling.BloomCode, 1400f)]
  public void A_cold_pile_and_a_lone_bloom_stay_in_the_hand(
    string code,
    float temperature
  ) {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();

    player.Interact(Pos, Hot(code, temperature), sneak: true);

    Assert.Null(anvil.WorkItemStack);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the work item answers a ball for every piece, or loses the pile's name off the anvil: the broken anvil's
  // piece then matches the bloom's recipe, and a cancelled one is a ball.
  [Theory]
  [InlineData(Shingling.BloomPile2Code)]
  [InlineData(Shingling.BloomPileRodCode)]
  [InlineData(Shingling.BloomPile4Code)]
  public void A_broken_or_cancelled_anvil_gives_the_pile_back(string pile) {
    BlockEntityCastAnvil anvil = Place();
    Assert.True(_world.Player().Interact(Pos, Hot(pile), sneak: true));
    ItemStack work = anvil.WorkItemStack.Clone();

    Assert.Equal(
      pile,
      Workable(work).GetBaseMaterial(work).Collectible.Code.ToString()
    );
    anvil.SelectedRecipeId = -1;
    ReflectionHelpers.SetField(anvil, "returnOnCancelStack", null);
    anvil.ditchWorkItemStack();

    IEnumerable<string> back = _world
      .Drops.Concat(_world.Spawns.Select(s => s.Stack))
      .Select(s => s.Collectible.Code.ToString())
      .Distinct();
    Assert.Equal([pile], back);
  }

  // Fails when the hand hammer is let through on a pile (HoldsLump false for a work item that names a pile).
  [Fact]
  public void The_hand_hammer_is_refused_on_a_pile() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();
    Assert.True(
      player.Interact(Pos, Hot(Shingling.BloomPileRodCode), sneak: true)
    );
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();

    Assert.False(AnvilShinglePatches.UseOverPrefix(anvil, player.Player));

    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
  }
}
