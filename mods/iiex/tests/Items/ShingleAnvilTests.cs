using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A puddled ball laid on a vanilla anvil: the lump it becomes, the helve's hits, the hand hammer's
/// refusal and the lump taken off and laid again.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShingleAnvilTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos Pos = shared.Cell();

  private const int RecipeId = 7;

  #region Harness

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Hot(string code, float temperature) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private ItemStack Ball(float temperature = 1400f, int size = 1) {
    ItemStack ball = Hot(
      $"iiex:{WroughtBallItemDefinitions.Code}",
      temperature
    );
    ball.StackSize = size;
    return ball;
  }

  private SmithingRecipe ShingleRecipe() {
    ExRecipeDef def = ShinglingRecipeDefinitions.Definitions("iiex").First();
    var recipe = new SmithingRecipe {
      RecipeId = RecipeId,
      Name = new AssetLocation("iiex:bloom"),
      Pattern = def.ToJson()["pattern"]!.ToObject<string[][]>()!,
      Ingredient = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation($"iiex:{WroughtBallItemDefinitions.Code}"),
        ResolvedItemStack = new ItemStack(
          Ready($"iiex:{WroughtBallItemDefinitions.Code}")
        ),
      },
      Output = new JsonItemStack {
        Code = null!,
        ResolvedItemstack = new ItemStack(Ready(Shingling.BloomCode)),
      },
    };
    recipe.GenVoxels();
    return recipe;
  }

  private BlockEntityCastAnvil Place() {
    _world.Mods.Register(
      new RecipeRegistrySystem { SmithingRecipes = [ShingleRecipe()] }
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

  private BlockEntityCastAnvil Laid(
    TestPlayer player,
    float temperature = 1400f
  ) {
    BlockEntityCastAnvil anvil = Place();
    Assert.True(player.Interact(Pos, Ball(temperature), sneak: true));
    return anvil;
  }

  private static int Count(byte[,,] voxels, EnumVoxelMaterial material) =>
    voxels.Cast<byte>().Count(v => v == (byte)material);

  private IEnumerable<ItemStack> Held(TestPlayer player) =>
    player
      .Hotbar.Select(s => s.Itemstack)
      .Concat(_world.Drops)
      .Where(s => s != null)!;

  private static void AssertHandRefusal(TestPlayer player) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        Shingling.HandRefusedCode,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );

  private static void Hit(BlockEntityAnvil anvil, int times) {
    for (int i = 0; i < times; i++)
      anvil.OnHelveHammerHit();
  }

  private static int HitsToFinish(byte[,,] voxels) {
    int hits = 0;
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (
            voxels[x, y, z] == (byte)EnumVoxelMaterial.Slag
            || (
              voxels[x, y, z] == (byte)EnumVoxelMaterial.Metal
              && !Shingling.BloomBox.Contains(x, y, z)
            )
          )
            hits++;
    return hits;
  }

  private bool BloomSpawned() =>
    _world.Drops.Any(d => d.Collectible.Code.ToString() == Shingling.BloomCode);

  #endregion

  #region The lay

  // Fails when ItemPuddledBall.TryPlaceOn returns the work stack without Shingling.LayBall.
  [Fact]
  public void A_hot_ball_lays_a_lump_under_a_slag_crust() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);

    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (anvil.Voxels[x, y, z] != 0)
            Assert.True(
              x >= Shingling.EnvelopeMinX
                && x < Shingling.EnvelopeMinX + Shingling.EnvelopeX
                && y < Shingling.EnvelopeY
                && z >= Shingling.EnvelopeMinZ
                && z < Shingling.EnvelopeMinZ + Shingling.EnvelopeZ,
              $"voxel {x},{y},{z}"
            );
    Assert.Equal(20, Count(anvil.Voxels, EnumVoxelMaterial.Metal));
    Assert.Equal(
      Shingling.CrustVoxels,
      Count(anvil.Voxels, EnumVoxelMaterial.Slag)
    );
    Assert.Equal(
      "iiex:shingleworkitem-iron",
      anvil.WorkItemStack!.Collectible.Code.ToString()
    );
    Assert.Equal(
      1400f,
      anvil.WorkItemStack.Collectible.GetTemperature(
        _world.World,
        anvil.WorkItemStack
      ),
      0
    );
    Assert.Equal(RecipeId, anvil.SelectedRecipeId);
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when LayBall writes no crust: the lump then finishes in fewer hits than its metal outside the form.
  [Fact]
  public void The_helve_finishes_a_lump_in_a_hit_for_each_voxel_to_move_or_clear() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);
    int hits = HitsToFinish(anvil.Voxels);

    Hit(anvil, hits - 1);
    Assert.NotNull(anvil.WorkItemStack);
    Assert.False(BloomSpawned());

    Hit(anvil, 1);
    Assert.Null(anvil.WorkItemStack);
    Assert.True(BloomSpawned());
  }

  // Fails when the occupied check is dropped: the second ball is taken from the hand and the lump laid again.
  [Fact]
  public void A_ball_on_an_occupied_anvil_stays_in_hand() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);
    Hit(anvil, 3);
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();

    Assert.False(player.Interact(Pos, Ball(size: 2), sneak: true));

    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
  }

  // Fails when the CanWork check is dropped or its bound moves up: a ball at 749 is laid.
  [Fact]
  public void A_ball_under_750_degrees_is_not_laid() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();

    Assert.False(player.Interact(Pos, Ball(749f), sneak: true));

    Assert.Null(anvil.WorkItemStack);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the CanWork bound moves past 750: a ball at exactly half the melting point is refused.
  [Fact]
  public void A_ball_at_750_degrees_is_laid() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();

    Assert.True(player.Interact(Pos, Ball(750f), sneak: true));

    Assert.NotNull(anvil.WorkItemStack);
  }

  #endregion

  #region The hand hammer

  // Fails when the stroke prefix returns true: vanilla's stroke then runs on the lump.
  [Fact]
  public void The_hand_stroke_on_a_lump_is_refused_and_told() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();

    bool run = AnvilShinglePatches.UseOverPrefix(anvil, player.Player);

    Assert.False(run);
    AssertHandRefusal(player);
    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
  }

  // Fails when the stroke prefix refuses every work item, not only the lump.
  [Fact]
  public void The_hand_stroke_on_iron_work_is_vanillas() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();
    ReflectionHelpers.SetField(
      anvil,
      "workItemStack",
      new ItemStack(
        new ItemWorkItem { Code = new AssetLocation("game:workitem-iron") }
      )
    );

    Assert.True(AnvilShinglePatches.UseOverPrefix(anvil, player.Player));

    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        Arg.Any<string>(),
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the rotate prefix returns true: vanilla then turns the lump.
  [Fact]
  public void The_rotation_of_a_lump_is_refused_as_used() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();
    bool result = false;

    bool run = AnvilShinglePatches.RotatePrefix(anvil, ref result);

    Assert.False(run);
    Assert.True(result);
    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
  }

  // Fails when the put prefix returns true: a hot ingot then adds its voxels to the lump.
  [Fact]
  public void Nothing_is_put_onto_a_lump() {
    TestPlayer player = _world.Player();
    BlockEntityCastAnvil anvil = Laid(player);
    ItemStack ingot = Hot("game:ingot-iron", 1200f);
    player.Hold(ingot);
    bool result = true;

    bool run = AnvilShinglePatches.PutPrefix(anvil, ref result);

    Assert.False(run);
    Assert.False(result);
    Assert.Same(ingot, player.ActiveSlot.Itemstack);
  }

  // Fails when the patches target other methods: the lump is then open to the hand hammer.
  [Collection(HarmonyCollection.Name)]
  public class Landing {
    [Fact]
    public void The_three_prefixes_land_on_the_anvil() {
      MethodBase[] originals =
      [
        AccessTools.Method(
          typeof(BlockEntityAnvil),
          "OnUseOver",
          [typeof(IPlayer), typeof(Vec3i), typeof(BlockSelection)]
        ),
        AccessTools.Method(typeof(BlockEntityAnvil), "RotateWorkItem"),
        AccessTools.Method(typeof(BlockEntityAnvil), "TryPut"),
      ];
      var harmony = new Harmony("iiextest.shingleanvil");
      try {
        harmony.CreateClassProcessor(typeof(AnvilShinglePatches)).Patch();

        foreach (MethodBase original in originals)
          Assert.Contains(
            Harmony.GetPatchInfo(original).Prefixes,
            p => p.owner == "iiextest.shingleanvil"
          );
      } finally {
        harmony.UnpatchAll("iiextest.shingleanvil");
      }
    }
  }

  #endregion

  #region The work item

  // Fails when TryPlaceOn ignores the attributes: the laid lump has no voxels and no recipe, so no hit lands.
  [Fact]
  public void A_lump_taken_off_goes_back_with_its_voxels_and_recipe() {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    BlockEntityCastAnvil anvil = Laid(player);
    int hits = HitsToFinish(anvil.Voxels);
    Hit(anvil, 5);
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();

    Assert.True(player.Interact(Pos, null));
    Assert.Null(anvil.WorkItemStack);
    ItemStack lump = Held(player)
      .Single(s => s.Collectible.Code.ToString() == Shingling.WorkItemCode);
    Assert.NotNull(lump.Attributes.GetBytes("voxels"));

    player.Hold(lump);
    Assert.True(player.Interact(Pos, lump, sneak: true));
    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
    Assert.Equal(RecipeId, anvil.SelectedRecipeId);

    Hit(anvil, hits - 5 - 1);
    Assert.NotNull(anvil.WorkItemStack);
    Hit(anvil, 1);
    Assert.Null(anvil.WorkItemStack);
    Assert.True(BloomSpawned());
  }

  // Fails when a cold ball set on an empty anvil is declined in silence: the client shows nothing, as vanilla's own
  // ingot does not.
  [Fact]
  public void A_cold_ball_set_on_the_anvil_says_it_is_too_cold() {
    ItemStack cold = Ball(701f);
    var anvil = new BlockEntityAnvil { Api = _world.ClientApi };

    Assert.Null(((IAnvilWorkable)cold.Collectible).TryPlaceOn(cold, anvil));

    _world
      .ClientApi.Received(1)
      .TriggerIngameError(
        anvil,
        Shingling.ColdCode,
        Lang.Get(
          $"game:ingameerror-{Shingling.ColdCode}",
          Shingling.ColdArgs(_world.World, cold)
        )
      );
  }

  // Fails when the cold line is raised for an anvil that already holds work, which refuses any piece for that reason.
  [Fact]
  public void A_cold_ball_set_on_a_used_anvil_is_declined_without_the_cold_line() {
    ItemStack cold = Ball(701f);
    var anvil = new BlockEntityAnvil { Api = _world.ClientApi };
    ReflectionHelpers.SetField(
      anvil,
      "workItemStack",
      Hot(Shingling.WorkItemCode, 1200f)
    );

    Assert.Null(((IAnvilWorkable)cold.Collectible).TryPlaceOn(cold, anvil));

    _world
      .ClientApi.DidNotReceive()
      .TriggerIngameError(anvil, Shingling.ColdCode, Arg.Any<string>());
  }

  // Fails when the voxels check is dropped: deserialising nothing throws.
  [Fact]
  public void A_work_item_without_voxels_is_not_laid() {
    Place();
    ItemStack bare = Hot(Shingling.WorkItemCode, 1200f);

    Assert.Null(
      ((IAnvilWorkable)bare.Collectible).TryPlaceOn(
        bare,
        new BlockEntityAnvil()
      )
    );
  }

  // Fails when GetBaseMaterial is dropped: the lump breaks down to an iron ingot of twice the metal.
  [Fact]
  public void A_lump_ditched_with_no_recipe_gives_the_ball_back() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    ReflectionHelpers.SetField(
      anvil,
      "workItemStack",
      Hot(Shingling.WorkItemCode, 1200f)
    );
    anvil.SelectedRecipeId = -1;

    anvil.ditchWorkItemStack(player.Player);

    Assert.Equal(
      [$"iiex:{WroughtBallItemDefinitions.Code}"],
      Held(player).Select(s => s.Collectible.Code.ToString())
    );
  }

  // Fails when GetMatchingRecipes is dropped: the base lists iron's ingot recipes, none of them the bloom's.
  [Fact]
  public void The_work_item_matches_the_shingle_recipe_alone() {
    Place();
    ItemStack lump = Hot(Shingling.WorkItemCode, 1200f);

    List<SmithingRecipe> matching = (
      (IAnvilWorkable)lump.Collectible
    ).GetMatchingRecipes(lump);

    Assert.Equal([RecipeId], matching.Select(r => r.RecipeId));
  }

  // Fails when the work item loses forgable: the forge then refuses a lump taken off the anvil.
  [Fact]
  public void The_work_item_is_forgable() {
    Assert.True(Ready(Shingling.WorkItemCode).Attributes?.IsTrue("forgable"));
  }

  #endregion
}
