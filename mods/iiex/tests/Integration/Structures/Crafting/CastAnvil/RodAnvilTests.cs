using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A hot iron rod laid on the cast anvil's face: its voxels, the cold refusal, the recipes it offers, the
/// grade it hands to the product, the work taken off and laid again, and the face told from the horn.</summary>
[Collection(IiexWorldCollection.Name)]
public class RodAnvilTests : IClassFixture<IiexWorld>, IDisposable {
  private const string PatchId = "iiextest.rodanvil";
  private const int TwoRodsRecipe = 41;

  private readonly TestWorld _world;
  private readonly BlockPos Pos;

  private readonly System.Func<
    IWorldAccessor,
    ItemStack,
    IReadOnlyList<HornRoute>
  > _routes = CastAnvilHorn.Routes;

  public RodAnvilTests(IiexWorld shared) {
    _world = shared.World;
    Pos = shared.Cell();
    new Harmony(PatchId)
      .CreateClassProcessor(typeof(AnvilGradePatches))
      .Patch();
    AnvilRods.Attach(_world.Api);
  }

  private CollectibleBehavior[]? _behaviours;

  public void Dispose() {
    if (_behaviours != null)
      Loaded("game:rod-iron").CollectibleBehaviors = _behaviours;
    new Harmony(PatchId).UnpatchAll(PatchId);
    CastAnvilHorn.Routes = _routes;
  }

  private Item Loaded(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Rod(float temperature = 1000f, int grade = 1) {
    var stack = new ItemStack(Loaded("game:rod-iron"));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    Grades.Set(stack, grade);
    return stack;
  }

  // A hot product handed to a survival player's hotbar is dropped by the harness, so the player is in creative.
  private TestPlayer NewPlayer() {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    return player;
  }

  private SmithingRecipe Recipe(int id, string ingot, string output, int layers) {
    string[] rows =
    [
      .. Enumerable.Repeat(
        new string('#', CollectibleBehaviorAnvilRod.Length),
        CollectibleBehaviorAnvilRod.Width
      ),
    ];
    var recipe = new SmithingRecipe {
      RecipeId = id,
      Name = new AssetLocation($"iiex:{output}"),
      Pattern = [.. Enumerable.Range(0, layers).Select(_ => rows)],
      Ingredient = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation($"game:ingot-{ingot}"),
        ResolvedItemStack = new ItemStack(Loaded($"game:ingot-{ingot}")),
      },
      Output = new JsonItemStack {
        Code = null!,
        ResolvedItemstack = new ItemStack(Loaded($"game:{output}")),
      },
    };
    recipe.GenVoxels();
    return recipe;
  }

  private List<SmithingRecipe> Vanilla() {
    var recipes = new List<SmithingRecipe>();
    int loaded = 0;
    int failed = 0;
    string folder = Path.Combine(
      VsAssemblyResolver.InstallPath!,
      "assets",
      "survival",
      "recipes",
      "smithing"
    );
    foreach (string file in Directory.GetFiles(folder, "*.json").Order()) {
      var location = new AssetLocation(
        "game",
        $"recipes/smithing/{Path.GetFileName(file)}"
      );
      JToken content = JToken.Parse(File.ReadAllText(file));
      foreach (JToken token in content is JArray a ? a : [content])
        RecipeLoader.LoadRecipe(
          _world.Api,
          location,
          token.ToObject<SmithingRecipe>("game")!,
          true,
          r => {
            var recipe = (SmithingRecipe)r;
            recipe.RecipeId = 1000 + recipes.Count;
            recipes.Add(recipe);
          },
          ref loaded,
          ref failed
        );
    }
    return recipes;
  }

  private SmithingRecipe Real(string output) {
    var ingot = new ItemStack(Loaded("game:ingot-iron"));
    return Vanilla()
      .Single(r =>
        r.Output.ResolvedItemstack.Collectible.Code.ToString()
          == $"game:{output}"
        && r.Ingredient.SatisfiesAsIngredient(ingot)
      );
  }

  private static int VoxelsOf(SmithingRecipe recipe) =>
    recipe.Voxels.Cast<bool>().Count(v => v);

  // The state a hammered anvil is in when it matches the recipe; the game checks it after each hit.
  private static void Hammered(
    BlockEntityCastAnvil anvil,
    SmithingRecipe recipe,
    TestPlayer player
  ) {
    anvil.Voxels = new byte[16, 6, 16];
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < recipe.Voxels.GetLength(1); y++)
        for (int z = 0; z < 16; z++)
          if (recipe.Voxels[x, y, z])
            anvil.Voxels[x, y, z] = (byte)EnumVoxelMaterial.Metal;
    anvil.CheckIfFinished(player.Player);
  }

  private BlockEntityCastAnvil Place(params SmithingRecipe[] recipes) {
    var registry = new RecipeRegistrySystem { SmithingRecipes = [.. recipes] };
    if (_world.Api.ModLoader.GetModSystem<RecipeRegistrySystem>() is { } known)
      known.SmithingRecipes = registry.SmithingRecipes;
    else
      _world.Mods.Register(registry);
    if (
      _world.Api.ModLoader.GetModSystem<ModSystemSubTongsDurability>() == null
    )
      _world.Mods.Register(new ModSystemSubTongsDurability());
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
    Loaded("game:workitem-iron");
    var entity = new BlockEntityCastAnvil();
    _world.Place(Pos, block, entity);
    _world.Initialize(entity);
    return entity;
  }

  private static int Metal(byte[,,] voxels) =>
    voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Metal);

  private IEnumerable<ItemStack> Held(TestPlayer player) =>
    player
      .Hotbar.Select(s => s.Itemstack)
      .Concat(_world.Drops)
      .Where(s => s != null)!;

  private static IAnvilWorkable Workable(ItemStack rod) =>
    rod.Collectible.GetCollectibleInterface<IAnvilWorkable>()!;

  // Fails when the behaviour is not attached: the game finds no IAnvilWorkable on the rod and the anvil ignores it.
  [Fact]
  public void The_game_finds_a_behaviour_on_the_rod() {
    ItemStack rod = Rod();

    Assert.IsType<CollectibleBehaviorAnvilRod>(Workable(rod));
    Assert.False(rod.Collectible is IAnvilWorkable);
  }

  // Fails when the rod lays other than 40 voxels, 10 along the anvil: 42 laid, or the 2 x 2 section changed.
  [Fact]
  public void A_hot_rod_lies_along_the_anvil_as_forty_voxels() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = NewPlayer();

    Assert.True(player.Interact(Pos, Rod(1000f), sneak: true));

    Assert.Equal(40, Metal(anvil.Voxels));
    var cells = new List<(int X, int Y, int Z)>();
    for (int x = 0; x < 16; x++)
      for (int y = 0; y < 6; y++)
        for (int z = 0; z < 16; z++)
          if (anvil.Voxels[x, y, z] != 0)
            cells.Add((x, y, z));
    Assert.Equal((3, 12), (cells.Min(c => c.X), cells.Max(c => c.X)));
    Assert.Equal((0, 1), (cells.Min(c => c.Y), cells.Max(c => c.Y)));
    Assert.Equal((7, 8), (cells.Min(c => c.Z), cells.Max(c => c.Z)));
    Assert.Equal("workitem-iron", anvil.WorkItemStack!.Collectible.Code.Path);
    Assert.Equal(
      1000f,
      anvil.WorkItemStack.Collectible.GetTemperature(
        _world.World,
        anvil.WorkItemStack
      ),
      0
    );
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when the heat check is dropped: a rod at 700 C is laid.
  [Fact]
  public void A_cold_rod_is_not_laid() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = NewPlayer();

    Assert.False(player.Interact(Pos, Rod(700f), sneak: true));

    Assert.Null(anvil.WorkItemStack);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the cold refusal is silent: the client is told nothing in the game's words.
  [Fact]
  public void A_cold_rod_says_it_is_too_cold_to_work() {
    Place();
    ItemStack cold = Rod(700f);
    var anvil = new BlockEntityAnvil { Api = _world.ClientApi };
    string text = Lang.Get("Too cold to work");

    Assert.Null(Workable(cold).TryPlaceOn(cold, anvil));

    _world
      .ClientApi.Received(1)
      .TriggerIngameError(
        Arg.Any<object>(),
        CollectibleBehaviorAnvilRod.ColdCode,
        text
      );
  }

  // Fails when the rod's own recipe is offered, or the recipes of another metal or the ingot's own are left out.
  [Fact]
  public void The_rod_offers_the_ingots_recipes_except_its_own() {
    Place(
      Recipe(1, "iron", "rod-iron", 2),
      Recipe(2, "iron", "pickaxehead-iron", 2),
      Recipe(3, "copper", "pickaxehead-copper", 2),
      Recipe(4, "iron", "metalplate-iron", 2)
    );
    ItemStack rod = Rod();

    Assert.Equal(
      [4, 2],
      Workable(rod).GetMatchingRecipes(rod).Select(r => r.RecipeId)
    );
  }

  // Fails when a recipe of more than 40 voxels is finished by one rod, or the second rod is not added.
  [Fact]
  public void A_recipe_of_eighty_voxels_takes_a_second_rod() {
    BlockEntityCastAnvil anvil = Place(
      Recipe(TwoRodsRecipe, "iron", "pickaxehead-iron", 4)
    );
    TestPlayer player = NewPlayer();

    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    Assert.Equal(TwoRodsRecipe, anvil.SelectedRecipeId);
    Assert.NotNull(anvil.WorkItemStack);

    Assert.True(player.Interact(Pos, Rod(), sneak: true));

    Assert.Null(anvil.WorkItemStack);
    Assert.Contains(
      Held(player),
      s => s.Collectible.Code.Path == "pickaxehead-iron"
    );
  }

  // Fails when the rod's grade is not given to the product of a vanilla recipe of 40 voxels: a No. 3 rod gives a
  // hammer head of grade 1.
  [Fact]
  public void A_vanilla_recipe_of_forty_voxels_is_finished_from_one_rod_with_its_grade() {
    SmithingRecipe recipe = Real("hammerhead-iron");
    Assert.Equal(CollectibleBehaviorAnvilRod.Voxels, VoxelsOf(recipe));
    BlockEntityCastAnvil anvil = Place(recipe);
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = recipe.RecipeId;

    Hammered(anvil, recipe, player);

    Assert.Null(anvil.WorkItemStack);
    ItemStack head = Held(player)
      .Single(s => s.Collectible.Code.Path == "hammerhead-iron");
    Assert.Equal(3, Grades.Of(head));
  }

  // Fails when a vanilla recipe of more than 40 voxels is finished from one rod, the second rod is not laid on the
  // first, or the lower of the two grades does not reach the product.
  [Fact]
  public void A_vanilla_recipe_of_fifty_eight_voxels_takes_a_second_rod_and_the_lower_grade() {
    SmithingRecipe recipe = Real("metalchain-iron");
    Assert.InRange(
      VoxelsOf(recipe),
      CollectibleBehaviorAnvilRod.Voxels + 1,
      2 * CollectibleBehaviorAnvilRod.Voxels
    );
    BlockEntityCastAnvil anvil = Place(recipe);
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = recipe.RecipeId;
    Assert.Equal(CollectibleBehaviorAnvilRod.Voxels, Metal(anvil.Voxels));
    Assert.Equal(3, Grades.Of(anvil.WorkItemStack));

    Assert.True(player.Interact(Pos, Rod(grade: 1), sneak: true));

    Assert.Equal(2 * CollectibleBehaviorAnvilRod.Voxels, Metal(anvil.Voxels));
    Assert.Equal(1, Grades.Of(anvil.WorkItemStack));
    Hammered(anvil, recipe, player);
    Assert.Null(anvil.WorkItemStack);
    ItemStack chain = Held(player)
      .Single(s => s.Collectible.Code.Path == "metalchain-iron");
    Assert.Equal(1, Grades.Of(chain));
  }

  // Fails when the take-off drops the grade, the voxels or the chosen recipe of a half-done vanilla piece, the
  // laying again does not bring them back, or the piece does not finish with its grade.
  [Fact]
  public void A_half_done_vanilla_piece_taken_off_and_laid_again_finishes_with_its_grade() {
    SmithingRecipe recipe = Real("metalchain-iron");
    BlockEntityCastAnvil anvil = Place(recipe);
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = recipe.RecipeId;
    byte[,,] before = (byte[,,])anvil.Voxels.Clone();

    Assert.True(player.Interact(Pos, null));
    Assert.Null(anvil.WorkItemStack);
    ItemStack work = Held(player)
      .Single(s => s.Collectible.Code.Path == "workitem-iron");
    Assert.Equal(3, Grades.Of(work));
    Assert.True(player.Interact(Pos, work, sneak: true));

    Assert.Equal(before.Cast<byte>(), anvil.Voxels.Cast<byte>());
    Assert.Equal(3, Grades.Of(anvil.WorkItemStack));
    Assert.Equal(recipe.RecipeId, anvil.SelectedRecipeId);
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    Hammered(anvil, recipe, player);
    Assert.Null(anvil.WorkItemStack);
    ItemStack chain = Held(player)
      .Single(s => s.Collectible.Code.Path == "metalchain-iron");
    Assert.Equal(3, Grades.Of(chain));
  }

  // The attributes half of Smithing Plus 1.9.0's patch of the rod; the other half names their anvil behaviour, a
  // class this test does not load.
  private const string OtherModRodPatch = """
    [
      {
        "file": "game:itemtypes/part/rod.json",
        "op": "addMerge",
        "path": "/attributes",
        "value": {
          "isPureMetal": true,
          "forgable": true,
          "inForgeTransform": {
            "translation": { "x": 0, "y": 0, "z": 0.005 },
            "scale": 0.95
          }
        },
        "side": "Server"
      }
    ]
    """;

  private static Dictionary<string, JToken?> LoadedRodAttributes(
    bool? otherFirst
  ) {
    string other = Directory.CreateTempSubdirectory("iiex-rod-patch").FullName;
    try {
      Directory.CreateDirectory(
        Path.Combine(other, "assets", "othermod", "patches")
      );
      File.WriteAllText(
        Path.Combine(other, "modinfo.json"),
        """{ "type": "content", "modid": "othermod", "name": "Other", "version": "1.0.0" }"""
      );
      File.WriteAllText(
        Path.Combine(other, "assets", "othermod", "patches", "rod.json"),
        OtherModRodPatch
      );
      string iiex = RepoPaths.Mod("iiex");
      using var world = new TestWorld();
      try {
        world.LoadAsGame(
          otherFirst switch {
            null => [iiex],
            true => [other, iiex],
            false => [iiex, other],
          }
        );
      } finally {
        ItemViewsCollection.Reseed();
      }
      var found = new Dictionary<string, JToken?>();
      foreach (string metal in (string[])["iron", "steel"])
        found[metal] = JToken.Parse(
          world
            .World.GetItem(new AssetLocation($"game:rod-{metal}"))!
            .Attributes.Token.ToString()
        );
      return found;
    } finally {
      Directory.Delete(other, true);
    }
  }

  // Fails when our patch and another mod's do not both land: the iron rod loses forgable, isPureMetal or its forge
  // transform in either load order, or a second forge transform appears, or the steel rod gets our by-type entry.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Another_mods_rod_patch_and_ours_merge_to_one_forgable_pure_metal_rod(
    bool otherFirst
  ) {
    var attributes = LoadedRodAttributes(otherFirst);

    JToken iron = attributes["iron"]!;
    Assert.True(iron["forgable"]!.Value<bool>());
    Assert.True(iron["isPureMetal"]!.Value<bool>());
    Assert.Single(
      ((JObject)iron).Properties(),
      p => p.Name == "inForgeTransform"
    );
    Assert.Equal(0.75f, iron["inForgeTransform"]!["scale"]!.Value<float>());
    Assert.Equal(
      0.5f,
      iron["inForgeTransform"]!["origin"]!["x"]!.Value<float>()
    );
    JToken steel = attributes["steel"]!;
    Assert.True(steel["forgable"]!.Value<bool>());
    Assert.Equal(0.95f, steel["inForgeTransform"]!["scale"]!.Value<float>());
    Assert.Null(steel["inForgeTransform"]!["origin"]);
  }

  // Fails when our patch forges another metal's rod or leaves the iron rod out of the forge.
  [Fact]
  public void Our_patch_alone_makes_only_the_iron_rod_forgable() {
    var attributes = LoadedRodAttributes(null);

    Assert.True(attributes["iron"]!["forgable"]!.Value<bool>());
    Assert.Null(attributes["steel"]!["forgable"]);
    Assert.Null(attributes["steel"]!["inForgeTransform"]);
  }

  // Fails when the rod's own recipe is offered with the real recipe list, or one of the ingot's is left out.
  [Fact]
  public void The_rod_offers_every_vanilla_recipe_of_the_ingot_but_its_own() {
    List<SmithingRecipe> all = Vanilla();
    Place([.. all]);
    ItemStack rod = Rod();
    var ingot = new ItemStack(Loaded("game:ingot-iron"));
    var matching = Workable(rod).GetMatchingRecipes(rod);

    Assert.Contains(
      all,
      r =>
        r.Output.ResolvedItemstack.Collectible.Code.Path == "rod-iron"
        && r.Ingredient.SatisfiesAsIngredient(ingot)
    );
    Assert.DoesNotContain(
      matching,
      r => r.Output.ResolvedItemstack.Collectible.Code.Path == "rod-iron"
    );
    Assert.Equal(
      all.Count(r => r.Ingredient.SatisfiesAsIngredient(ingot))
        - all.Count(r =>
          r.Ingredient.SatisfiesAsIngredient(ingot)
          && r.Output.ResolvedItemstack.Collectible.Code.Path == "rod-iron"
        ),
      matching.Count
    );
    Assert.Contains(
      matching,
      r => r.Output.ResolvedItemstack.Collectible.Code.Path == "hammerhead-iron"
    );
  }

  // Fails when a full anvil takes another rod: the voxels are not added and the rod stays in hand.
  [Fact]
  public void A_rod_is_refused_when_no_column_has_room() {
    BlockEntityCastAnvil anvil = Place(Real("metalplate-iron"));
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    Assert.Equal(120, Metal(anvil.Voxels));

    Assert.False(player.Interact(Pos, Rod(), sneak: true));

    Assert.Equal(120, Metal(anvil.Voxels));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a rod laid and not chosen for a recipe comes back as anything but that rod, or as more than one.
  [Fact]
  public void A_rod_taken_back_with_no_recipe_is_the_rod() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = -1;

    anvil.ditchWorkItemStack(player.Player);

    ItemStack back = Held(player).Single();
    Assert.Equal("rod-iron", back.Collectible.Code.Path);
    Assert.Equal(3, Grades.Of(back));
  }

  // Fails when a work item with no remembered rod breaks down to more than one ingot, the metal of one rod.
  [Fact]
  public void A_forgotten_rod_breaks_down_to_one_ingot_and_a_rod_is_one_ingot_of_metal() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    anvil.SelectedRecipeId = -1;
    ReflectionHelpers.SetField(anvil, "returnOnCancelStack", null);

    anvil.ditchWorkItemStack(player.Player);

    ItemStack back = Held(player).Single();
    Assert.Equal("ingot-iron", back.Collectible.Code.Path);
    Assert.Equal(1, back.StackSize);
    CombustibleProperties rod = Rod().Collectible.CombustibleProps;
    Assert.Equal("game:ingot-iron", rod.SmeltedStack.Code.ToString());
    Assert.Equal(1, rod.SmeltedRatio);
    Assert.Equal(1, rod.SmeltedStack.StackSize);
  }

  // Fails when the anvil broken or the work split holds more metal than was laid.
  [Fact]
  public void Breaking_or_splitting_yields_no_more_than_the_rods_laid() {
    BlockEntityCastAnvil anvil = Place();
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(), sneak: true));

    anvil.OnSplit(new Vec3i(3, 0, 7));
    Assert.Equal(39, Metal(anvil.Voxels));

    anvil.OnBlockBroken(player.Player);

    ItemStack spilled = Held(player).Single();
    Assert.Equal("workitem-iron", spilled.Collectible.Code.Path);
    Assert.Equal(
      39,
      Metal(
        BlockEntityAnvil.deserializeVoxels(
          spilled.Attributes.GetBytes("voxels")
        )
      )
    );
  }

  // Fails when the click cell does not decide: a sneak click on the horn forges the rod, or one on the face seats it.
  [Fact]
  public void The_horn_seats_the_rod_and_the_face_forges_it() {
    BlockEntityCastAnvil anvil = Place();
    CastAnvilHorn.Routes = (_, _) =>
      [
        new HornRoute(
          new CraftSequence(
            "hoop-horn",
            [new("game:hammer-*", null, 0f, null, null, null, null, 5)],
            []
          ),
          new ItemStack(Loaded("game:rod-iron"))
        ),
      ];
    TestPlayer player = NewPlayer();

    Assert.True(
      player.UseControl(Pos, BlockCastAnvil.HornControl, Rod(), sneak: true)
    );
    Assert.False(anvil.HornSlot.Empty);
    Assert.Null(anvil.WorkItemStack);

    Assert.True(player.Interact(Pos, Rod(), sneak: true));
    Assert.NotNull(anvil.WorkItemStack);
    Assert.Equal(40, Metal(anvil.Voxels));
    Assert.False(anvil.HornSlot.Empty);
  }

  // Fails when the help names the face line on the horn or leaves it off the face.
  [Fact]
  public void Help_names_the_face_for_the_rod_and_the_horn_for_the_horn() {
    Place();
    Block block = _world.World.BlockAccessor.GetBlock(Pos);
    string[] Codes(string? box) =>
      [
        .. block
          .GetPlacedBlockInteractionHelp(
            _world.World,
            new BlockSelection { Position = Pos, SelectionBoxId = box },
            null!
          )
          .Select(w => w.ActionLangCode)
          .Where(c => c.Contains("rodface") || c.Contains("hornseat")),
      ];

    Assert.Equal(["iiex:blockhelp-castanvil-rodface"], Codes(null));
    Assert.Equal(["iiex:blockhelp-castanvil-hornseat"], Codes("horn"));
  }

  /// <summary>A rod behaviour of another mod's shape: workable at any heat above 700, a fresh grade-less work item,
  /// its own 40 voxels.</summary>
  private sealed class StandIn(CollectibleObject collObj, ICoreAPI api)
    : CollectibleBehavior(collObj),
      IAnvilWorkable {
    public int GetRequiredAnvilTier(ItemStack stack) => 0;

    public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) =>
      [
        .. api.GetSmithingRecipes()
          .Where(r =>
            r.Ingredient.SatisfiesAsIngredient(
              new ItemStack(
                api.World.GetItem(new AssetLocation("game:ingot-iron"))
              )
            )
          ),
      ];

    public bool CanWork(ItemStack stack) =>
      stack.Collectible.GetTemperature(api.World, stack) >= 700f;

    public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
      if (!CanWork(stack))
        return null;
      if (beAnvil.WorkItemStack == null)
        CollectibleBehaviorAnvilRod.CreateVoxels(ref beAnvil.Voxels);
      else if (CollectibleBehaviorAnvilRod.AddVoxels(ref beAnvil.Voxels) == 0)
        return null;
      return new ItemStack(
        api.World.GetItem(new AssetLocation("game:workitem-iron"))
      );
    }

    public ItemStack GetBaseMaterial(ItemStack stack) => stack;

    public EnumHelveWorkableMode GetHelveWorkableMode(
      ItemStack stack,
      BlockEntityAnvil beAnvil
    ) => EnumHelveWorkableMode.NotWorkable;

    public int VoxelCountForHandbook(ItemStack stack) => 40;
  }

  private void Swap(bool standIn) {
    Item rod = Loaded("game:rod-iron");
    _behaviours ??= rod.CollectibleBehaviors;
    CollectibleBehavior[] others =
    [
      .. _behaviours.Where(b => b is not CollectibleBehaviorAnvilRod),
    ];
    rod.CollectibleBehaviors = standIn
      ? [.. others, new StandIn(rod, _world.Api)]
      : [.. others, .. _behaviours.OfType<CollectibleBehaviorAnvilRod>()];
  }

  // Fails when Attach does not look for an existing IAnvilWorkable: it gives the rod a second behaviour.
  [Fact]
  public void A_rod_already_workable_by_another_behaviour_is_left_alone() {
    Swap(standIn: true);

    Assert.Equal(0, AnvilRods.Attach(_world.Api));

    Item rod = Loaded("game:rod-iron");
    Assert.Null(rod.GetCollectibleBehavior<CollectibleBehaviorAnvilRod>(false));
    Assert.IsType<StandIn>(rod.GetCollectibleInterface<IAnvilWorkable>());
  }

  // Fails when the grade is carried only by our behaviour: the other mod's rod gives a head of grade 1.
  [Fact]
  public void Another_behaviours_rod_still_gives_its_grade_and_works_face_and_horn() {
    Swap(standIn: true);
    SmithingRecipe recipe = Real("hammerhead-iron");
    BlockEntityCastAnvil anvil = Place(recipe);
    CastAnvilHorn.Routes = (_, _) =>
      [
        new HornRoute(
          new CraftSequence(
            "hoop-horn",
            [new("game:hammer-*", null, 0f, null, null, null, null, 5)],
            []
          ),
          new ItemStack(Loaded("game:rod-iron"))
        ),
      ];
    TestPlayer player = NewPlayer();
    Assert.True(
      player.UseControl(Pos, BlockCastAnvil.HornControl, Rod(), sneak: true)
    );
    Assert.False(anvil.HornSlot.Empty);

    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = recipe.RecipeId;
    Hammered(anvil, recipe, player);

    ItemStack head = Held(player)
      .Single(s => s.Collectible.Code.Path == "hammerhead-iron");
    Assert.Equal(3, Grades.Of(head));
  }

  // Fails when work begun with our rod loses voxels or grade once another behaviour lays the second rod.
  [Fact]
  public void Work_begun_with_one_behaviour_is_finished_with_the_other() {
    SmithingRecipe recipe = Real("metalchain-iron");
    BlockEntityCastAnvil anvil = Place(recipe);
    TestPlayer player = NewPlayer();
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    anvil.SelectedRecipeId = recipe.RecipeId;
    Assert.Equal(40, Metal(anvil.Voxels));

    Swap(standIn: true);
    Assert.True(player.Interact(Pos, Rod(grade: 3), sneak: true));
    Assert.Equal(80, Metal(anvil.Voxels));
    Hammered(anvil, recipe, player);

    ItemStack chain = Held(player)
      .Single(s => s.Collectible.Code.Path == "metalchain-iron");
    Assert.Equal(3, Grades.Of(chain));
  }
}
