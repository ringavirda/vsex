using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A fuel's <c>fuelbed</c> attribute: what the shipped patch gives the game's fuels, what a foreign item's
/// gives it, and what a fault in one reports.</summary>
[Collection(ItemViewsCollection.Name)]
public class FuelBedDataTests : IDisposable {
  private static readonly BlockPos At = new(64, 64, 64);
  private const string Foreign = "othermod:biochar";
  private const string ForeignTexture = "othermod:block/coal/blue";

  public void Dispose() => ItemViewsCollection.Reseed();

  private static CatalogueLoadReport Load(string fuelbed) =>
    FuelBedRegistry.Load([
      new Item
      {
        Code = new AssetLocation(Foreign),
        Attributes = new JsonObject(
          JToken.Parse($$"""{ "fuelbed": {{fuelbed}} }""")
        ),
      },
    ]);

  // Fails when assets/iiex/patches/vanilla/fuelbed.json no longer gives a fuel its `as`.
  [Fact]
  public void The_game_fuels_keep_their_mass_texture_and_refusal() {
    FuelBedRegistry.ResetForWorld();
    using var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("iiex")]);
    (string Code, float Kg, string Texture, bool Taken)[] table =
    [
      ("game:coke", IiexValues.FuelItemMassCokeKg, "coke", true),
      ("game:charcoal", IiexValues.FuelItemMassCharcoalKg, "charcoal", true),
      (
        "game:ore-bituminouscoal",
        IiexValues.FuelItemMassCoalKg,
        "bituminous",
        true
      ),
      (
        "game:ore-anthracite",
        IiexValues.FuelItemMassCoalKg,
        "anthracite",
        true
      ),
      ("game:ore-lignite", IiexValues.FuelItemMassCharcoalKg, "coke", false),
    ];

    foreach (var row in table) {
      var stack = new ItemStack(
        world.World.GetItem(new AssetLocation(row.Code))!
      );

      Assert.True(BEBehaviorFuelBed.IsFuel(stack), row.Code);
      Assert.Equal(
        row,
        (
          row.Code,
          BlockEntityFurnaceCore.FuelItemMassKg(row.Code),
          BlockFirebox.TextureKeyOf(row.Code),
          BlockEntityFireboxFurnace.TakesAsFuel(stack)
        )
      );
    }
  }

  // Fails when FuelItemMassKg leaves the item's own kg unread.
  [Fact]
  public void A_foreign_fuel_burns_at_its_own_mass_and_draws_as_what_it_names() {
    CatalogueLoadReport report = Load("""{ "as": "charcoal", "kg": 0.7 }""");

    Assert.Empty(report.Errors);
    Assert.Equal(0.7f, BlockEntityFurnaceCore.FuelItemMassKg(Foreign));
    Assert.Equal("charcoal", BlockFirebox.TextureKeyOf(Foreign));
  }

  // Fails when an item with no attribute is read by the letters of its code.
  [Fact]
  public void A_fuel_with_no_attribute_takes_the_fallbacks() {
    var world = new TestWorld();
    Item item = world.RegisterItem("othermod:lignite-charcoal");
    item.CombustibleProps = new CombustibleProperties {
      BurnTemperature = 1300,
      BurnDuration = 10f,
    };
    string code = item.Code.ToString();

    Assert.Null(FuelBedRegistry.For(code));
    Assert.Equal(
      IiexValues.FuelItemMassCharcoalKg,
      BlockEntityFurnaceCore.FuelItemMassKg(code)
    );
    Assert.Equal(BlockFirebox.FuelTexture, BlockFirebox.TextureKeyOf(code));
    Assert.True(BlockEntityFireboxFurnace.TakesAsFuel(new ItemStack(item)));
  }

  // Fails when an unknown `as` loads without a problem.
  [Fact]
  public void An_unknown_as_is_a_load_problem() {
    CatalogueLoadReport report = Load("""{ "as": "peat" }""");

    string error = Assert.Single(report.Errors);
    Assert.StartsWith($"{Foreign}: attributes.fuelbed.as \"peat\"", error);
    Assert.Null(FuelBedRegistry.For(Foreign)!.As);
  }

  // Fails when a kg of 0 is taken as the item's mass.
  [Fact]
  public void A_kg_of_zero_is_a_load_problem() {
    CatalogueLoadReport report = Load("""{ "kg": 0 }""");

    Assert.Equal(
      $"{Foreign}: attributes.fuelbed.kg must be above 0",
      Assert.Single(report.Errors)
    );
    Assert.Null(FuelBedRegistry.For(Foreign)!.Kg);
  }

  // Fails when a missing texture is not reported or not dropped.
  [Fact]
  public void A_missing_texture_is_a_load_problem_and_is_dropped() {
    Load($$"""{ "as": "anthracite", "texture": "{{ForeignTexture}}" }""");
    var assets = Substitute.For<IAssetManager>();
    assets
      .Exists(new AssetLocation("othermod:textures/block/coal/blue.png"))
      .Returns(true);
    Assert.Empty(FuelBedRegistry.CheckTextures(assets).Errors);
    Assert.Equal(ForeignTexture, BlockFirebox.TextureKeyOf(Foreign));

    CatalogueLoadReport report = FuelBedRegistry.CheckTextures(
      Substitute.For<IAssetManager>()
    );

    Assert.Contains(
      $"{Foreign}: attributes.fuelbed.texture {ForeignTexture} is not a texture",
      report.Errors
    );
    Assert.Equal("anthracite", BlockFirebox.TextureKeyOf(Foreign));
  }

  // Fails when a client's AssetsFinalize leaves the textures unchecked.
  [Fact]
  public void A_client_checks_the_textures_as_it_finishes_loading() {
    var world = new TestWorld();
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(world.Mods);
    world.ClientApi.IsSinglePlayer.Returns(true);
    var assets = Substitute.For<IAssetManager>();
    assets
      .GetMany(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>())
      .Returns(_ => new List<IAsset>());
    ((ICoreAPI)world.ClientApi).Assets.Returns(assets);
    Register(FuelKind.Coke);
    world.Log.Expect(
      EnumLogType.Error,
      $"{Foreign}: attributes.fuelbed.texture"
    );

    new IndustryModule().AssetsFinalize(world.ClientApi);

    Assert.Null(FuelBedRegistry.For(Foreign)!.Texture);
  }

  // Fails when a world's start keeps the last world's fuel beds.
  [Fact]
  public void A_world_start_empties_the_registry() {
    var world = new TestWorld();
    Register(FuelKind.Coke);

    new IndustryModule().StartPre(world.Api);

    Assert.Null(FuelBedRegistry.For(Foreign));
  }

  // Fails when a bed of an item with its own texture takes a declared key.
  [Fact]
  public void A_bed_wears_the_item_s_own_texture() {
    Register(FuelKind.Coke);

    Assert.Equal(ForeignTexture, BlockFirebox.TextureKeyOf(Foreign));
  }

  // Fails when a bed of an item with its own texture is drawn from the block's declared textures.
  [Theory]
  [InlineData("iiex:furnace-firebox-tier1-n")]
  [InlineData("iiex:furnace-puddlingfirebox-n")]
  [InlineData("iiex:furnace-puddlingfireboxmirror-n")]
  public void A_firebox_draws_the_items_own_texture(string blockCode) {
    using TestWorld world = ItemViewsCollection.LoadIiex();
    Item item = ForeignItem(world);
    Block block = world.World.GetBlock(new AssetLocation(blockCode))!;
    world.Accessor.SetBlock(block.Id, At);
    BlockEntity be = world.GetBlockEntity(At)!;
    Assert.True(
      be.GetBehavior<BEBehaviorFuelBed>()!.TryAdd(new ItemStack(item, 12), 12)
        > 0
    );
    world.ClientTesselates = true;

    DrawnCell cell = DrawnCell.Of(ClientTwin.Stand(world, be)[0]);

    Assert.Null(cell.Threw);
    Assert.Contains(
      world.ClientApi.BlockTextureAtlas.ReceivedCalls(),
      call =>
        call.GetArguments().FirstOrDefault() is AssetLocation asked
        && asked.ToString() == ForeignTexture
    );
  }

  // Fails when the hollow fire's heap reads the item's texture path as a file of game:block/coal.
  [Fact]
  public void The_hollow_fire_heap_draws_the_items_own_texture() {
    using TestWorld world = ItemViewsCollection.LoadIiex();
    Item item = ForeignItem(world);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:furnace-hollowfire-n")
    )!;
    world.Accessor.SetBlock(block.Id, At);
    var fire = (BlockEntityHollowFire)world.GetBlockEntity(At)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          fire.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage = DefinitionStages.Last(
      BlockHollowFire.Definitions
    );
    fire.ToggleWest();
    Assert.Equal(
      HollowFireLayout.Refusal.None,
      fire.TryAddFuel(new DummySlot(new ItemStack(item)))
    );
    ITesselatorAPI tesselator = world.ClientApi.Tesselator;
    Shape? heap = null;
    ITexPositionSource? textures = null;
    tesselator
      .When(t =>
        t.TesselateShape(
          "hollow fire heap",
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int>(),
          Arg.Any<byte>(),
          Arg.Any<byte>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(call => {
        heap = call.ArgAt<Shape>(1);
        textures = call.ArgAt<ITexPositionSource>(3);
        call[2] = new MeshData(4, 6);
      });

    ClientTwin.Stand(world, fire);

    Assert.NotNull(heap);
    KeyValuePair<string, AssetLocation> worn = Assert.Single(
      heap.Textures,
      t => t.Value.ToString() == ForeignTexture
    );
    _ = textures![worn.Key];
    var own = new AssetLocation(ForeignTexture);
    Assert.Contains(
      world.ClientApi.BlockTextureAtlas.ReceivedCalls(),
      call =>
        call.GetArguments().FirstOrDefault() is AssetLocation asked
        && asked.ToString() == $"exlib:heat/{own.Domain}/{own.Path}-0"
    );
  }

  private static void Register(FuelKind kind) =>
    FuelBedRegistry.Register(
      Foreign,
      new FuelBedData(kind, null, new AssetLocation(ForeignTexture))
    );

  private static Item ForeignItem(TestWorld world) {
    Item item = world.RegisterItem(Foreign);
    item.CombustibleProps = new CombustibleProperties {
      BurnTemperature = 1300,
      BurnDuration = 10f,
    };
    Register(FuelKind.Coke);
    return item;
  }
}
