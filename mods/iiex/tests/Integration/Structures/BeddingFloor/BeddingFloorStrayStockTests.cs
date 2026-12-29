using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's layers of stray stock: burden and kiln charge laid back, fuel, flux, lumps and
/// scrap stored and dug back as laid, and the refusal line of each kind of bed.</summary>
[Collection(ItemViewsCollection.Name)]
public class BeddingFloorStrayStockTests {
  private static readonly Vec3d Here = new(64.5, 111, 64.5);

  private static Item Coal(BeddingFloorRig rig) =>
    rig.World.RegisterItem("game:ore-bituminouscoal");

  private static Item Charcoal(BeddingFloorRig rig) =>
    rig.World.RegisterItem("game:charcoal");

  private static Item Lump(BeddingFloorRig rig) {
    Item lump = rig.Stock("iiex:ore-ironstone");
    lump.CrushingProps = new CrushingProperties {
      CrushedStack = new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("game:crushed-iron"),
      },
    };
    return lump;
  }

  private static Item Chunk(BeddingFloorRig rig) =>
    rig.Stock("iiex:metalchunk-pigiron");

  private static ItemStack Box(BeddingFloorRig rig) =>
    new(rig.World.RegisterItem("iiex:chargingbox"));

  private static ItemStack Stamped(
    BeddingFloorRig rig,
    int count,
    float iron,
    float flux,
    float fuel
  ) {
    var stack = new ItemStack(rig.Burden, count);
    Burden.Write(stack, new BurdenMix(iron, flux, fuel));
    return stack;
  }

  private static void LayStack(BeddingFloorRig rig, ItemStack stack) =>
    Assert.Equal(
      LayResult.Laid,
      rig.Be.TryLay(new DummySlot(stack), wholeStack: true)
    );

  // Fails when a laid burden stack counts one laid item an item instead of six, or reads its fuel part into the
  // share: 20 items at 0.9 iron, 0.05 flux and 0.05 fuel lay 120 items at a share of 0.9 / 0.95.
  [Fact]
  public void Burden_lays_six_laid_items_an_item_at_its_ore_share_without_fuel() {
    var rig = new BeddingFloorRig();

    LayStack(rig, Stamped(rig, 20, 0.9f, 0.05f, 0.05f));

    BedLayer layer = Assert.Single(rig.Be.Bed.Layers);
    Assert.Equal(BedRole.Burden, layer.Role);
    Assert.Equal(120, layer.Count);
    Assert.Equal(0.9f / 0.95f, layer.Share, 4);
  }

  // Fails when an unstamped burden stack lays at its own guess instead of the shaft's default flux fraction.
  [Fact]
  public void Unstamped_burden_lays_at_the_default_flux_fraction() {
    var rig = new BeddingFloorRig();

    LayStack(rig, new ItemStack(rig.Burden, 4));

    Assert.Equal(
      1f - IiexValues.BfDefaultFluxFrac,
      rig.Be.Bed.Layers[0].Share,
      4
    );
  }

  // Fails when a take-back of a burden layer hands over laid items (60) rather than burden items (10), or loses the
  // stamp.
  [Fact]
  public void Taking_back_a_burden_layer_gives_stamped_burden_items() {
    var rig = new BeddingFloorRig();
    LayStack(rig, Stamped(rig, 10, 0.9f, 0.1f, 0f));

    ItemStack back = rig.Be.TryTakeBack()!;

    Assert.Equal(10, back.StackSize);
    Assert.Equal(0.9f, Burden.Read(back).IronFrac, 3);
    Assert.True(rig.Be.Bed.IsEmpty);
  }

  // Fails when a broken uncut bed drops a burden layer as laid-item counts (60 items) or unstamped.
  [Fact]
  public void A_broken_uncut_bed_drops_its_burden_layer_as_stamped_items() {
    var rig = new BeddingFloorRig();
    LayStack(rig, Stamped(rig, 10, 0.9f, 0.1f, 0f));

    rig.Be.OnBlockBroken();

    ItemStack dropped = Assert.Single(rig.World.Drops);
    Assert.Equal(10, dropped.StackSize);
    Assert.Equal(0.9f, Burden.Read(dropped).IronFrac, 3);
  }

  // Fails when kiln charge laid back loses its heat: 100 charge at 0.4 over 100 ore and 20 coal digs at
  // (40 + 20) / 200 = 0.3 a unit (mutant: the charge lays at value 1.0, giving 0.6).
  [Fact]
  public void Kiln_charge_laid_back_digs_with_the_fuel_it_carries() {
    var rig = new BeddingFloorRig();
    var charge = new ItemStack(rig.World.RegisterItem("iiex:kilncharge"), 100);
    KilnCharge.Write(charge, 0.4f, "game:crushed-iron");
    LayStack(rig, charge);
    rig.Lay(Coal(rig), 20);
    rig.Lay(rig.Ore, 100);

    while (rig.Be.TryDig(Here)) { }

    Assert.Equal(200, rig.World.Drops.Sum(d => d.StackSize));
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal(0.3f, KilnCharge.FuelPerOreUnit(d), 3)
    );
  }

  // Fails when the flux-only bed cuts into burden at 100 percent flux, or digs under the top layer.
  [Fact]
  public void A_flux_only_bed_digs_flux_back_as_flux() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 130);

    Assert.True(rig.Be.TryDig(Here));

    Assert.All(
      rig.World.Drops,
      d => Assert.Equal("iiex:crushed-limestone", d.Collectible.Code.ToString())
    );
    Assert.Equal(96, rig.World.Drops.Sum(d => d.StackSize));
    Assert.False(rig.Be.Bed.IsCut);
  }

  // Fails when a charging box on a fuel store is refused as a kiln mix (mutant: the box-kiln refusal ignores that
  // the bed mixes), or takes more than the box's 12, or from under the top layer.
  [Fact]
  public void A_box_takes_twelve_off_the_top_of_a_fuel_store() {
    var rig = new BeddingFloorRig();
    rig.Lay(Coal(rig), 40);
    rig.Lay(Charcoal(rig), 30);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Empty(hands.Errors);
    ItemStack load = ItemChargingBox.LoadOf(rig.World.World, box)!;
    Assert.Equal("game:charcoal", load.Collectible.Code.ToString());
    Assert.Equal(12, load.StackSize);
    Assert.Equal(18, rig.Be.Bed.Layers[^1].Count);
    Assert.Equal(40, rig.Be.Bed.Layers[0].Count);
  }

  // Fails when a box holding coke takes the charcoal of the top layer (mutant: the box's material check dropped).
  [Fact]
  public void A_box_of_another_fuel_is_refused_by_the_box() {
    var rig = new BeddingFloorRig();
    rig.Lay(Charcoal(rig), 30);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    ItemChargingBox.Fill(
      rig.World.World,
      box,
      new DummySlot(new ItemStack(rig.World.RegisterItem("game:coke"), 4)),
      out _
    );
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Equal(
      "iiex-chargingbox-othermaterial",
      Assert.Single(hands.Errors).Code
    );
    Assert.Equal(30, rig.Be.Bed.Total);
  }

  // Fails when ore lumps are laid as ore or refused, or when a lump bed's lumps are taken by a box (mutant: the box
  // dig on a store skips RoomFor): the box refuses what it cannot carry and the bed is unchanged.
  [Fact]
  public void A_lump_bed_stores_ore_lumps_and_a_box_refuses_them() {
    var rig = new BeddingFloorRig();
    rig.Lay(Lump(rig), 50);
    Assert.Equal(BedKind.Lumps, rig.Be.Bed.Kind);
    BeddingFloorRig.Hands hands = rig.Player(null);
    hands.Held.Itemstack = Box(rig);

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-chargingbox-notstock", Assert.Single(hands.Errors).Code);
    Assert.Equal(50, rig.Be.Bed.Total);
  }

  // Fails when furnace scrap is not laid on a lump bed (mutant: IsLump without the scrap role), when a box does not
  // take it off the top, or when the layers below it are touched.
  [Fact]
  public void Furnace_scrap_is_stored_on_a_lump_bed_and_a_box_takes_it() {
    var rig = new BeddingFloorRig();
    rig.Lay(Lump(rig), 50);
    rig.Lay(Chunk(rig), 40);
    rig.Lay(rig.Stock("iiex:metalbit-pigiron"), 30);
    Assert.Equal(3, rig.Be.Bed.Layers.Count);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Empty(hands.Errors);
    ItemStack load = ItemChargingBox.LoadOf(rig.World.World, box)!;
    Assert.Equal("iiex:metalbit-pigiron", load.Collectible.Code.ToString());
    Assert.Equal(3, rig.Be.Bed.Layers.Count);
    Assert.True(rig.Be.Bed.Layers[^1].Count < 30);
    Assert.Equal(40, rig.Be.Bed.Layers[1].Count);
  }

  // Fails when a lump bed takes ore or a mix bed takes lumps, or when a shovel digs more than the top layer.
  [Fact]
  public void A_lump_bed_takes_nothing_but_lumps_and_a_shovel_digs_the_top_layer() {
    var rig = new BeddingFloorRig();
    rig.Lay(Lump(rig), 120);
    var ore = new DummySlot(new ItemStack(rig.Ore, 5));

    Assert.Equal(LayResult.Kind, rig.Be.TryLay(ore));
    Assert.Equal(5, ore.StackSize);

    Assert.True(rig.Be.TryDig(Here));
    Assert.Equal(96, rig.World.Drops.Sum(d => d.StackSize));
    Assert.Equal(24, rig.Be.Bed.Total);

    var other = new BeddingFloorRig();
    other.Lay(other.Ore, 5);
    Assert.Equal(
      LayResult.Kind,
      other.Be.TryLay(new DummySlot(new ItemStack(Lump(other), 5)))
    );
  }

  // Fails when a refusal names another kind's line (mutant: TakesError maps two kinds to one code); each bed kind
  // answers with its own line and carries no list arguments.
  [Theory]
  [InlineData("empty")]
  [InlineData("open")]
  [InlineData("burden")]
  [InlineData("kiln")]
  [InlineData("flint")]
  [InlineData("kilnopen")]
  [InlineData("lumps")]
  public void A_refusal_is_one_line_for_the_kind_of_bed(string kind) {
    var rig = new BeddingFloorRig();
    switch (kind) {
      case "open":
        rig.Lay(rig.Ore, 5);
        break;
      case "burden":
        rig.Lay(rig.Lime, 5);
        break;
      case "kiln":
        rig.Lay(rig.Ore, 5);
        rig.Lay(Coal(rig), 5);
        break;
      case "flint":
        rig.Lay(rig.World.RegisterItem("game:flint"), 5);
        break;
      case "kilnopen":
        rig.Lay(Coal(rig), 5);
        break;
      case "lumps":
        rig.Lay(Lump(rig), 5);
        break;
    }
    BeddingFloorRig.Hands hands = rig.Player(rig.Pickaxe, shift: true);

    rig.Click(0, 0, hands.Player);

    (string code, object[] args) = Assert.Single(hands.Errors);
    Assert.Equal("iiex-beddingfloor-takes-" + kind, code);
    Assert.Empty(args);
  }

  // Fails when a family is missing from IsLump (mutant: "nugget-" dropped) or a layer does not dig back as itself.
  [Theory]
  [InlineData("game:ore-malachite")]
  [InlineData("game:nugget-cassiterite")]
  [InlineData("game:metalbit-gold")]
  [InlineData("othermod:ore-chunk-zinc")]
  public void The_general_store_takes_any_ore_chunk_nugget_or_metal_bit_and_digs_it_back_as_itself(
    string code
  ) {
    var rig = new BeddingFloorRig();
    Item item = rig.Stock(code);
    rig.Lay(Lump(rig), 10);
    rig.Lay(item, 7);

    Assert.Equal(2, rig.Be.Bed.Layers.Count);
    Assert.Equal(BedRole.Lump, rig.Be.Bed.Layers[^1].Role);
    ItemStack back = rig.Be.TryTakeBack()!;

    Assert.Equal(code, back.Collectible.Code.ToString());
    Assert.Equal(7, back.StackSize);
    Assert.Equal(10, rig.Be.Bed.Total);
  }

  // Fails when a block of an ore family, or an ingot, is taken as stock (mutant: the Item test dropped from the family
  // clause, or the families matched anywhere in the path).
  [Fact]
  public void Only_items_of_the_stored_families_are_stock() {
    var rig = new BeddingFloorRig();
    var block = TestBlocks.Configure(
      new Block(),
      "game:ore-copper-granite",
      700
    );

    Assert.False(BlockEntityBeddingFloor.IsLump(new ItemStack(block)));
    Assert.False(
      BlockEntityBeddingFloor.IsLump(
        new ItemStack(rig.Stock("game:ingot-copper"))
      )
    );
    Assert.False(
      BlockEntityBeddingFloor.IsLump(
        new ItemStack(rig.Stock("game:crushedore-nugget-x"))
      )
    );
    Assert.False(BlockEntityBeddingFloor.IsLump(new ItemStack(Coal(rig))));
  }

  // Fails when a mixing bed takes a store item, or a store takes a mixing ingredient (mutant: Accepts lets a lump onto
  // an open bed): the refusal is the bed's own line and the stack stays in the hand.
  [Theory]
  [InlineData("open")]
  [InlineData("burden")]
  [InlineData("kiln")]
  public void A_mixing_bed_refuses_a_nugget_when_it_is_laid(string kind) {
    var rig = new BeddingFloorRig();
    switch (kind) {
      case "open":
        rig.Lay(rig.Ore, 5);
        break;
      case "burden":
        rig.Lay(rig.Lime, 5);
        break;
      default:
        rig.Lay(Coal(rig), 5);
        break;
    }
    var nugget = new DummySlot(new ItemStack(rig.Stock("game:nugget-gold"), 4));
    int total = rig.Be.Bed.Total;

    Assert.Equal(LayResult.Kind, rig.Be.TryLay(nugget));

    Assert.Equal(4, nugget.StackSize);
    Assert.Equal(total, rig.Be.Bed.Total);
  }

  // Fails when a box takes a layer IsStock refuses (mutant: DigStoreInto without the box's own room check): a tin
  // nugget on top stays on the bed and the box stays empty.
  [Fact]
  public void A_box_refuses_a_store_layer_it_cannot_carry() {
    var rig = new BeddingFloorRig();
    rig.Lay(Chunk(rig), 20);
    rig.Lay(rig.Stock("game:nugget-cassiterite"), 30);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-chargingbox-notstock", Assert.Single(hands.Errors).Code);
    Assert.Null(ItemChargingBox.LoadOf(rig.World.World, box));
    Assert.Equal(50, rig.Be.Bed.Total);
  }

  // Fails when a lay asks for a texture or its PNG (mutant: the texture check back in Refusal): the game's server
  // package carries no item textures, and a mod's item may name none or a broken path.
  [Theory]
  [InlineData("game:nugget-ghost", null, false)]
  [InlineData("game:nugget-ghost", "item/missing/ghost", false)]
  [InlineData("game:nugget-gold", "item/nugget/gold", true)]
  [InlineData("game:ore-malachite", "item/ore/malachite", true)]
  public void A_lump_is_laid_whether_or_not_the_server_holds_its_texture(
    string code,
    string? texture,
    bool serverPackage
  ) {
    var rig = new BeddingFloorRig();
    if (serverPackage)
      rig.World.Api.Assets.Exists(Arg.Any<AssetLocation>())
        .Returns(ci => !ci.Arg<AssetLocation>().Path.StartsWith("textures/"));
    Item nugget =
      texture == null ? rig.World.RegisterItem(code) : rig.Stock(code, texture);
    var slot = new DummySlot(new ItemStack(nugget, 3));

    Assert.True(rig.Be.CanLay(slot));
    Assert.Equal(LayResult.Laid, rig.Be.TryLay(slot, wholeStack: true));

    Assert.True(slot.Empty);
    Assert.Equal(3, rig.Be.Bed.Total);
  }

  // Fails when an ore chunk whose texture is named only by its shape is refused or drawn from no texture (mutant:
  // TextureOf without the shape fallback): the bed lays it and the texture is the shape's first.
  [Fact]
  public void An_item_with_its_texture_only_in_its_shape_is_stored() {
    var rig = new BeddingFloorRig();
    Item ore = rig.World.RegisterItem("game:ore-malachite");
    ore.Shape = new CompositeShape {
      Base = new AssetLocation("game:item/ore/ungraded/malachite"),
    };
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
      .Returns(
        new Shape {
          Textures = new Dictionary<string, AssetLocation> {
            ["a"] = new AssetLocation("game:item/resource/ungraded/malachite"),
          },
        }
      );
    rig.World.Api.Assets.TryGet(
        Arg.Is<AssetLocation>(l =>
          l.Path == "shapes/item/ore/ungraded/malachite.json"
        ),
        Arg.Any<bool>()
      )
      .Returns(asset);

    Assert.Equal(
      LayResult.Laid,
      rig.Be.TryLay(new DummySlot(new ItemStack(ore, 2)))
    );

    Assert.Equal(
      "item/resource/ungraded/malachite",
      BedStockTextures.TextureOf(rig.World.Api, ore)!.Base.Path
    );
  }

  private static (ICoreClientAPI Capi, IBlockTextureAtlasAPI Atlas) Client(
    params Item[] items
  ) {
    var capi = Substitute.For<ICoreClientAPI>();
    var atlas = Substitute.For<IBlockTextureAtlasAPI>();
    var assets = Substitute.For<IAssetManager>();
    assets
      .Exists(Arg.Any<AssetLocation>())
      .Returns(ci => !ci.Arg<AssetLocation>().Path.Contains("missing"));
    var world = Substitute.For<IClientWorldAccessor>();
    world.Collectibles.Returns(items.Cast<CollectibleObject>().ToList());
    capi.World.Returns(world);
    capi.Assets.Returns(assets);
    capi.BlockTextureAtlas.Returns(atlas);
    atlas
      .GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(true);
    return (capi, atlas);
  }

  // Fails when Register does not subscribe, or Bake skips the lump test or Resolves (all three mutants).
  [Fact]
  public void The_atlas_holds_every_stock_texture_after_the_block_textures_load() {
    var rig = new BeddingFloorRig();
    Item copper = rig.Stock("game:ore-malachite", "item/ore/malachite");
    Item bit = rig.Stock("game:metalbit-gold", "item/metalbit/gold");
    Item ghost = rig.Stock("game:nugget-ghost", "item/missing/ghost");
    Item ingot = rig.Stock("game:ingot-copper", "item/ingot/copper");
    (ICoreClientAPI capi, IBlockTextureAtlasAPI atlas) = Client(
      copper,
      bit,
      ghost,
      ingot
    );

    BedStockTextures.Register(capi);
    atlas
      .DidNotReceiveWithAnyArgs()
      .GetOrInsertTexture(default(CompositeTexture)!, out _, out _, 0f);
    capi.Event.BlockTexturesLoaded += Raise.Event<Action>();

    var inserted = new List<string>();
    foreach (var call in atlas.ReceivedCalls())
      if (call.GetArguments()[0] is CompositeTexture texture)
        inserted.Add(texture.Base.Path);
    Assert.Equal(["item/ore/malachite", "item/metalbit/gold"], inserted);
  }

  // Fails when Bake leaves out the stock a charge heap draws (mutant: the stock test back to the lump bed's alone): the
  // burden and the fuel are in the atlas before the chunk mesh asks for them.
  [Fact]
  public void The_atlas_holds_the_burden_and_fuel_a_charge_heap_draws() {
    var rig = new BeddingFloorRig();
    Item burden = rig.Stock("iiex:burden", "item/resource/burden");
    Item charcoal = BeddingFloorRig.Textured(Charcoal(rig), "item/charcoal");
    Item ingot = rig.Stock("game:ingot-copper", "item/ingot/copper");
    (ICoreClientAPI capi, IBlockTextureAtlasAPI atlas) = Client(
      burden,
      charcoal,
      ingot
    );

    BedStockTextures.Register(capi);
    capi.Event.BlockTexturesLoaded += Raise.Event<Action>();

    var inserted = new List<string>();
    foreach (var call in atlas.ReceivedCalls())
      if (call.GetArguments()[0] is CompositeTexture texture)
        inserted.Add(texture.Base.Path);
    Assert.Equal(["item/resource/burden", "item/charcoal"], inserted);
  }

  // Fails when an item the client cannot draw gets no position (mutant: PositionOf without the unknown fallback), or
  // the atlas is asked for a texture whose PNG is not there (mutant: PositionOf without Resolves).
  [Theory]
  [InlineData(null, false)]
  [InlineData("item/missing/ghost", false)]
  [InlineData("item/nugget/gold", true)]
  public void A_lump_the_client_cannot_draw_takes_the_unknown_texture(
    string? texture,
    bool drawable
  ) {
    var rig = new BeddingFloorRig();
    Item nugget =
      texture == null
        ? rig.World.RegisterItem("game:nugget-ghost")
        : rig.Stock("game:nugget-ghost", texture);
    (ICoreClientAPI capi, IBlockTextureAtlasAPI atlas) = Client(nugget);
    var unknown = new TextureAtlasPosition();
    var own = new TextureAtlasPosition();
    atlas.UnknownTexturePosition.Returns(unknown);
    atlas
      .GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(ci => {
        ci[2] = own;
        return true;
      });

    TextureAtlasPosition position = BedStockTextures.PositionOf(capi, nugget);

    Assert.Same(drawable ? own : unknown, position);
    Assert.Equal(
      drawable ? 1 : 0,
      atlas
        .ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "GetOrInsertTexture")
    );
  }

  private static string English(string key) {
    JObject strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      )
    );
    return (string)strings[key]!;
  }

  // Fails when a refusal line lists an item instead of groups: each kind's line names its groups only.
  [Fact]
  public void Every_refusal_line_names_groups_and_no_item() {
    foreach (
      string kind in new[]
      {
        "empty",
        "open",
        "burden",
        "kiln",
        "flint",
        "kilnopen",
        "lumps",
      }
    )
      Assert.DoesNotContain(
        "{0}",
        English("game:ingameerror-iiex-beddingfloor-takes-" + kind)
      );
  }

  // Fails when the readout of a store prints the mix lines, or leaves out what it stores: stored, laid of capacity and
  // the layers top first.
  [Fact]
  public void A_store_reads_stored_and_laid_and_no_grade() {
    using WindowRig lang = ReadoutLang();
    var rig = new BeddingFloorRig();
    rig.Lay(Coal(rig), 64);
    rig.Lay(Charcoal(rig), 96);

    string info = Info(rig);

    Assert.Contains("Stored: digs back as laid, top first", info);
    Assert.Contains("Laid: 160 of 1125", info);
    Assert.DoesNotContain("Digs", info);
    Assert.DoesNotContain("Being laid", info);
  }

  // Fails when laid-back burden is not named in the readout, or counted as laid items rather than burden items.
  [Fact]
  public void A_mix_with_laid_back_burden_reads_it_in_items() {
    using WindowRig lang = ReadoutLang();
    var rig = new BeddingFloorRig();
    LayStack(rig, Stamped(rig, 60, 0.98f, 0.02f, 0f));
    rig.Lay(rig.Ore, 700);
    rig.Lay(rig.Lime, 50);

    string info = Info(rig);

    Assert.Contains("Laid back: ", info);
    Assert.Contains(
      " 60",
      info.Split('\n').First(l => l.StartsWith("Laid back"))
    );
    Assert.Contains("Laid: ore 1053, lime 57 of 1125", info);
    Assert.Contains("Digs to 185 burden", info);
    Assert.Contains("under-fluxed 60", info);
  }

  private static string Info(BeddingFloorRig rig) {
    var sb = new StringBuilder();
    rig.Be.GetBlockInfo(rig.Player(null).Player, sb);
    return sb.ToString();
  }

  private static WindowRig ReadoutLang() {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      )
    );
    var keyed = new JObject(
      strings
        .Properties()
        .Select(p => new JProperty(p.Name.Replace("iiex:", ""), p.Value))
    );
    string path = Path.Combine(
      Path.GetTempPath(),
      $"iiex-en-{System.Guid.NewGuid():N}.json"
    );
    File.WriteAllText(path, keyed.ToString());
    try {
      var rig = new WindowRig(1f, 800, 600);
      rig.LoadLang("iiex", path);
      return rig;
    } finally {
      File.Delete(path);
    }
  }
}
