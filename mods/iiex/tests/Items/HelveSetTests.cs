using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Recipes.Smithing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's hammer face and pad: the pad forged from two plates, the plans as drawn and the last
/// stage that takes one of each.</summary>
[Collection(IiexWorldCollection.Name)]
public class HelveSetTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos Pos = shared.Cell();

  private const int RecipeId = 11;

  #region Harness

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private static int Metal(byte[,,] voxels) =>
    voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Metal);

  private SmithingRecipe PadRecipe() {
    JObject body = HelvePartRecipeDefinitions
      .Definitions("iiex")
      .Select(d => d.ToJson())
      .OfType<JObject>()
      .Single(d => (string?)d["output"]!["code"] == "iiex:helvepad");
    var recipe = new SmithingRecipe {
      RecipeId = RecipeId,
      Name = new AssetLocation("iiex:helvepad"),
      Pattern = body["pattern"]!.ToObject<string[][]>()!,
      Ingredient = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation((string)body["ingredient"]!["code"]!),
        ResolvedItemStack = new ItemStack(
          Ready((string)body["ingredient"]!["code"]!)
        ),
      },
      Output = new JsonItemStack {
        Code = null!,
        ResolvedItemstack = new ItemStack(Ready("iiex:helvepad")),
      },
    };
    recipe.GenVoxels();
    return recipe;
  }

  private BlockEntityAnvil Anvil() {
    _world.Mods.Register(
      new RecipeRegistrySystem { SmithingRecipes = [PadRecipe()] }
    );
    _world.Mods.Register(
      new SurvivalCoreSystem {
        metalsByCode = new() {
          ["iron"] = new() { Code = new AssetLocation("iron"), Tier = 3 },
        },
      }
    );
    _world.Mods.Register(new ModSystemSubTongsDurability());
    Block block = _world.World.GetBlock(new AssetLocation("game:anvil-iron"));
    ReflectionHelpers.SetField(block, "api", _world.Api);
    block.OnLoaded(_world.Api);
    Ready("game:workitem-iron");
    var entity = new BlockEntityAnvil();
    _world.Place(Pos, block, entity);
    _world.Initialize(entity);
    return entity;
  }

  private ItemStack HotPlate() {
    var stack = new ItemStack(Ready("game:metalplate-iron"));
    stack.Collectible.SetTemperature(_world.World, stack, 1400f);
    return stack;
  }

  // Two plates lie 9 by 9 and 2 deep over x and z 3..11. In each row of the grid four voxels of the upper layer are
  // drawn out past the plate's edges, to x 1, 2, 12 and 13, and the one left beside the tenon is cut off.
  private static void Forge(BlockEntityAnvil anvil) {
    for (int z = 3; z <= 11; z++) {
      foreach (int x in new[] { 3, 4, 3, 2 })
        anvil.OnUpset(new Vec3i(x, 1, z), BlockFacing.WEST);
      foreach (int x in new[] { 11, 10, 11, 12 })
        anvil.OnUpset(new Vec3i(x, 1, z), BlockFacing.EAST);
      anvil.OnSplit(new Vec3i(5, 1, z));
    }
  }

  private BlockEntityBellyHelve LastStageNext() {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-bellyhelve-n")
    );
    var helve = new BlockEntityBellyHelve();
    helve.CreateBehaviors(block, _world.World);
    _world.Place(Pos, block, helve);
    _world.Initialize(helve);
    var rcc = helve.GetBehavior<ExRightClickConstructable>()!;
    int last =
      ((ExRightClickConstruction)ReflectionHelpers.GetField(rcc, "rcc")!)
        .Stages
        .Length - 1;
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    tree.SetInt("currentStage", last - 1);
    tree.RemoveAttribute("currentStageName");
    helve.FromTreeAttributes(tree, _world.World);
    Assert.Equal(last - 1, rcc.CurrentCompletedStage);
    return helve;
  }

  #endregion

  // Fails when the pad's plan is widened past what two plates draw out to, or its tenon moves off the plates.
  [Fact]
  public void Two_hot_iron_plates_forge_the_pad() {
    BlockEntityAnvil anvil = Anvil();
    TestPlayer player = _world.Player();

    Assert.True(player.Interact(Pos, HotPlate(), sneak: true));
    Assert.True(player.Interact(Pos, HotPlate(), sneak: true));

    Assert.Equal(RecipeId, anvil.SelectedRecipeId);
    Assert.Equal(162, Metal(anvil.Voxels));

    // A full hand, so the hot pad goes to a free slot and is not dropped.
    player.Hold(new ItemStack(Ready("game:hammer-iron")));
    Forge(anvil);
    Assert.Equal(153, Metal(anvil.Voxels));
    anvil.CheckIfFinished(player.Player);

    Assert.Null(anvil.WorkItemStack);
    Assert.Contains(
      player.Hotbar.Select(s => s.Itemstack),
      s => s?.Collectible.Code.ToString() == "iiex:helvepad"
    );
  }

  // Fails when a voxel of either plan moves from the page's rows.
  [Fact]
  public void The_face_and_pad_plans_are_the_drawn_rows() {
    string[] pad = [.. Enumerable.Repeat("#############", 9)];
    string[] tenon = [.. Enumerable.Repeat("_____####____", 9)];
    string[] face = [.. Enumerable.Repeat("######", 5)];
    string[] wedge = ["______", "######", "######", "######", "______"];

    Assert.Equal([pad, tenon], HelvePartRecipeDefinitions.PadPattern);
    Assert.Equal([face, face, wedge], HelvePartRecipeDefinitions.FacePattern);
  }

  // Fails when the last stage asks two of one part in place of one of each.
  [Theory]
  [InlineData("iiex:helveface", 2, "iiex:helvepad", 0, false)]
  [InlineData("iiex:helveface", 0, "iiex:helvepad", 2, false)]
  [InlineData("iiex:helveface", 1, "iiex:helvepad", 1, true)]
  public void The_last_stage_takes_one_face_and_one_pad(
    string face,
    int faces,
    string pad,
    int pads,
    bool paid
  ) {
    BlockEntityBellyHelve helve = LastStageNext();
    var rcc = helve.GetBehavior<ExRightClickConstructable>()!;
    int before = rcc.CurrentCompletedStage;
    TestPlayer player = _world.Player();
    if (faces > 0)
      player.Hotbar[1].Itemstack = new ItemStack(Ready(face), faces);
    if (pads > 0)
      player.Hotbar[2].Itemstack = new ItemStack(Ready(pad), pads);

    player.Interact(Pos, new ItemStack(Ready("game:hammer-iron")));

    Assert.Equal(paid ? before + 1 : before, rcc.CurrentCompletedStage);
    Assert.Equal(paid ? 0 : faces, player.Hotbar[1].StackSize);
    Assert.Equal(paid ? 0 : pads, player.Hotbar[2].StackSize);
  }
}
