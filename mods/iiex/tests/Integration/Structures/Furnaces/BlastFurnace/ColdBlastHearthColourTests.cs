using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blast furnace hearth in every common brick colour: the creative tabs list one stack of each, the
/// item is drawn in its colour, a part placed from a stack lays that colour and a picked part gives it back, and
/// every stack opens the hearth's one handbook page.</summary>
[Collection(IiexWorldCollection.Name)]
public class ColdBlastHearthColourTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private const string Code = "iiex:furnace-coldblasthearth-n";

  private readonly TestWorld _world = shared.World;

  private Block Hearth => _world.World.GetBlock(new AssetLocation(Code));

  public static IEnumerable<object[]> Colours() =>
    RecipeIngredients.Bricks.Select(c => new object[] { c });

  // Fails when the bare stack is listed again beside the coloured ones, a tab lacks a colour, or a stack names the
  // colour wrongly.
  [Fact]
  public void The_definition_lists_one_stack_per_colour_in_both_tabs() {
    JObject json = BlockColdBlastHearth.Definitions("iiex").Single().ToJson();

    Assert.Null(json["creativeinventory"]);
    JArray tabs = (JArray)json["creativeinventoryStacksByType"]!["*-n"]!;
    JToken list = Assert.Single(tabs);
    Assert.Equal(["general", "iiex"], list["tabs"]!.Select(t => (string)t!));
    JToken[] stacks = [.. list["stacks"]!];
    Assert.Equal(
      RecipeIngredients.Bricks,
      stacks.Select(s =>
        (string)s["attributes"]![BlockColdBlastHearth.BrickKey]!
      )
    );
    Assert.All(stacks, s => Assert.Equal(Code, (string?)s["code"]));
    Assert.Equal(
      true,
      (bool?)json["attributes"]!["handbook"]!["ignoreCreativeInvStacks"]
    );
  }

  // Fails when the loaded block lists no stacks, a stack resolves to another block, or a colour is missing from
  // a tab.
  [Fact]
  public void The_loaded_block_resolves_every_colours_stack_in_both_tabs() {
    Block block = Hearth;

    Assert.Empty(block.CreativeInventoryTabs ?? []);
    Assert.Equal(1, block.CreativeInventoryStacks.Length);
    CreativeTabAndStackList list = block.CreativeInventoryStacks[0];
    Assert.Equal(["general", "iiex"], list.Tabs);
    var colours = new List<string>();
    foreach (JsonItemStack stack in list.Stacks) {
      Assert.True(stack.Resolve(_world.World, "test"));
      Assert.Same(block, stack.ResolvedItemstack.Collectible);
      colours.Add(BlockColdBlastHearth.BrickOf(stack.ResolvedItemstack));
    }
    Assert.Equal(RecipeIngredients.Bricks, colours);
  }

  // Fails when a creative stack of a colour lays another colour as the bottom stone.
  [Theory]
  [MemberData(nameof(Colours))]
  public void Placing_a_creative_stack_lays_its_colour(string colour) {
    JsonItemStack stack = Hearth
      .CreativeInventoryStacks[0]
      .Stacks.Single(s => s.Attributes["brick"].AsString() == colour);
    stack.Resolve(_world.World, "test");
    var (world, _, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Code,
      0,
      carried => {
        foreach (var a in stack.ResolvedItemstack.Attributes)
          carried.Attributes[a.Key] = a.Value.Clone();
      }
    );

    var furnace = (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!;

    Assert.Equal(colour, furnace.Brick);
  }

  // Fails when the part picked with the middle click gives a stack of another colour than it was laid in, such as
  // the bare cream one.
  [Theory]
  [MemberData(nameof(Colours))]
  public void Picking_a_placed_part_gives_its_colour(string colour) {
    var (world, _, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Code,
      0,
      carried =>
        carried.Attributes.SetString(BlockColdBlastHearth.BrickKey, colour)
    );

    ItemStack picked = world
      .World.BlockAccessor.GetBlock(pos)
      .OnPickBlock(world.World, pos);

    Assert.Equal(colour, BlockColdBlastHearth.BrickOf(picked));
  }

  // Fails when the bare stack is listed in the handbook beside the coloured ones: the hearth would hold a page
  // for each colour.
  [Fact]
  public void The_handbook_lists_the_hearth_once_as_the_bare_stack() {
    List<ItemStack>? listed = Hearth.GetHandBookStacks(_world.ClientApi);

    ItemStack only = Assert.Single(listed!);
    Assert.Null(only.Attributes?.GetString(BlockColdBlastHearth.BrickKey));
    Assert.Equal(
      GuiHandbookItemStackPage.PageCodeForStack(new ItemStack(Hearth)),
      GuiHandbookItemStackPage.PageCodeForStack(only)
    );
  }

  // Fails when a stack naming a colour opens another page than the hearth's bare one, a tab stack or the output of
  // the recipe that makes it.
  [Fact]
  public void Every_stack_of_the_hearth_opens_its_one_page() {
    Block block = Hearth;
    string page = GuiHandbookItemStackPage.PageCodeForStack(
      new ItemStack(block)
    );
    ICoreClientAPI capi = _world.ClientApi;
    ClearUnresolvedStacks(capi, block);
    string[] made =
    [
      .. FurnaceRecipeDefinitions
        .Definitions("iiex")
        .Select(d => d.ToJson())
        .SelectMany(j => j is JArray a ? a : [j])
        .Where(r => (string?)r["output"]?["code"] == Code)
        .Select(r =>
          (string)r["output"]!["attributes"]![BlockColdBlastHearth.BrickKey]!
        ),
    ];
    Assert.Equal(RecipeIngredients.Bricks, made);

    foreach (string colour in made) {
      var stack = new ItemStack(block);
      stack.Attributes.SetString(BlockColdBlastHearth.BrickKey, colour);
      var provider = (IHandBookPageCodeProvider)stack.Collectible;
      Assert.Equal(page, provider.HandbookPageCodeForStack(capi.World, stack));
    }
  }

  // The handbook walks every collectible's creative stacks, which the harness leaves unresolved; the hearth's own
  // are left to fail.
  private static void ClearUnresolvedStacks(
    ICoreClientAPI capi,
    CollectibleObject except
  ) {
    foreach (
      CollectibleObject c in capi.World.Collectibles.Where(c => c != except)
    )
      try {
        c.GetHandBookStacks(capi);
      } catch (NullReferenceException) {
        c.CreativeInventoryStacks = null;
      }
  }

  private IEnumerable<MeshData> Uploaded(ICoreClientAPI capi, int from) =>
    capi
      .Render.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "UploadMultiTextureMesh")
      .Skip(from)
      .Select(c => (MeshData)c.GetArguments()[0]!);

  private static int Uploads(ICoreClientAPI capi) =>
    capi
      .Render.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "UploadMultiTextureMesh");

  // Fails when a coloured hearth is drawn with the cream mesh (no upload), two colours share one mesh, a colour is
  // tesselated again on every draw, or the cream stack gets a mesh of its own.
  [Fact]
  public void A_hearth_item_is_drawn_once_per_colour_and_cream_by_default() {
    ICoreClientAPI capi = _world.ClientApi;
    bool tesselates = _world.ClientTesselates;
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ExMeshCache.DisposeGroup(capi, BlockColdBlastHearth.MeshGroup);
    try {
      _world.ClientTesselates = true;
      Block block = Hearth;
      int before = Uploads(capi);

      void Draw(string? colour) {
        var stack = new ItemStack(block);
        if (colour != null)
          stack.Attributes.SetString(BlockColdBlastHearth.BrickKey, colour);
        var info = new ItemRenderInfo();
        block.OnBeforeRender(capi, stack, EnumItemRenderTarget.Gui, ref info);
      }

      Draw(null);
      Draw("cream");
      Assert.Equal(before, Uploads(capi));
      Draw("brown");
      Draw("red");
      Draw("brown");
      MeshData[] meshes = [.. Uploaded(capi, before)];

      Assert.Equal(2, meshes.Length);
      Assert.NotEqual(meshes[0].Uv, meshes[1].Uv);
    } finally {
      _world.ClientTesselates = tesselates;
      ExMeshCache.DisposeGroup(capi, BlockColdBlastHearth.MeshGroup);
    }
  }

  // Fails when the shape's common texture code is answered as itself, or another code is answered as a brick.
  [Fact]
  public void The_brick_texture_source_answers_only_the_common_code() {
    ITexPositionSource inner = Substitute.For<ITexPositionSource>();
    var common = new TextureAtlasPosition { x1 = 1f };
    var other = new TextureAtlasPosition { x1 = 2f };
    inner[BlockColdBlastHearth.BrickTexture("tan")].Returns(common);
    inner["burned"].Returns(other);
    var source = new BlockColdBlastHearth.BrickTextures(inner, "tan");

    Assert.Same(common, source[BlockColdBlastHearth.CommonTexture]);
    Assert.Same(other, source["burned"]);
  }

  // Fails when the loaded hearth keeps its uploaded meshes after the client unloads it.
  [Fact]
  public void Unloading_disposes_the_uploaded_meshes() {
    ICoreClientAPI capi = _world.ClientApi;
    var held = new MultiTextureMeshRef([], []);
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>()).Returns(held);
    ExMeshCache.DisposeGroup(capi, BlockColdBlastHearth.MeshGroup);
    ExMeshCache.GetOrCreateRef(
      capi,
      BlockColdBlastHearth.MeshGroup,
      "brown",
      () => new MeshData()
    );

    Hearth.OnUnloaded(capi);

    Assert.True(held.Disposed);
  }
}
