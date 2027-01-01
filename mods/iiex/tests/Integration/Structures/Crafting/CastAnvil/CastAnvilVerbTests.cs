using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil's fitting verbs: seating the plate, setting and driving the key, knocking it out, taking
/// the parts back, the six refusals, the drops and what the entity draws and lists.</summary>
[Collection(IiexWorldCollection.Name)]
public class CastAnvilVerbTests(IiexWorld shared)
  : IClassFixture<IiexWorld>,
    IDisposable {
  private readonly System.Func<
    IWorldAccessor,
    ItemStack,
    IReadOnlyList<HornRoute>
  > _routes = CastAnvilHorn.Routes;

  public void Dispose() => CastAnvilHorn.Routes = _routes;

  private readonly TestWorld _world = shared.World;
  private readonly BlockPos Pos = shared.Cell();

  private bool _routed;

  private static CraftStep Bend(int hits) =>
    new("game:hammer-*", null, 0f, null, null, null, null, hits);

  private static ItemStack Part() =>
    new(new Item { Code = new AssetLocation("iiex:hoop"), ItemId = 9104 });

  private static IReadOnlyList<HornRoute> OneRoute(params int[] stepHits) =>
    [
      new HornRoute(
        new CraftSequence("hoop-horn", [.. stepHits.Select(Bend)], []),
        Part()
      ),
    ];

  internal BlockEntityCastAnvil Place(string face, float angle = 0) {
    if (!_routed)
      CastAnvilHorn.Routes = (_, _) => OneRoute(5);
    _world.Mods.Register(new RecipeRegistrySystem());
    _world.Mods.Register(
      new SurvivalCoreSystem {
        metalsByCode = new() {
          ["copper"] = Metal("copper", 1),
          ["iron"] = Metal("iron", 3),
          ["meteoriciron"] = Metal("meteoriciron", 3),
          ["steel"] = Metal("steel", 4),
        },
      }
    );
    foreach (string state in new[] { "bare", "iron", "meteoriciron", "steel" }) {
      Block block = _world.World.GetBlock(
        new AssetLocation($"iiex:castanvil-{state}")
      );
      ReflectionHelpers.SetField(block, "api", _world.Api);
      block.OnLoaded(_world.Api);
    }
    Blank();
    Blank("metalplate-iron");
    JobLoader.Load(_world.Api);
    var entity = new BlockEntityCastAnvil { MeshAngle = angle };
    _world.Place(
      Pos,
      _world.World.GetBlock(new AssetLocation($"iiex:castanvil-{face}")),
      entity
    );
    _world.Initialize(entity);
    return entity;
  }

  private static MetalPropertyVariant Metal(string code, int tier) =>
    new() { Code = new AssetLocation(code), Tier = tier };

  private ItemStack Part(string path) =>
    new(_world.World.GetItem(new AssetLocation($"iiex:{path}"))!);

  internal ItemStack Plate(string metal = "iron") {
    ItemStack plate = Part($"{AnvilFace.FaceCode}-{metal}");
    ReflectionHelpers.SetField(plate.Item, "api", _world.Api);
    plate.Item.OnLoaded(_world.Api);
    return plate;
  }

  internal ItemStack Key() => Part(AnvilFace.KeyCode);

  internal ItemStack Hammer() =>
    new(
      new Item {
        Code = new AssetLocation("game:hammer-iron"),
        ItemId = 9100,
        Tool = EnumTool.Hammer,
        Durability = 100,
      }
    );

  private static ItemStack CopperIngot() =>
    new(
      new ItemShingleWorkItem {
        Code = new AssetLocation("game:ingot-copper"),
        ItemId = 9101,
      }
    );

  private string BlockCode() =>
    _world.World.BlockAccessor.GetBlock(Pos).Code.ToString();

  private void Fit(TestPlayer player) {
    Assert.True(player.Interact(Pos, Plate(), sneak: true));
    Assert.True(player.Interact(Pos, Key(), sneak: true));
  }

  private static void AssertError(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  private static void AssertNoError(TestPlayer player) =>
    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        Arg.Any<string>(),
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );

  private bool Received(TestPlayer player, string path) =>
    player.ActiveSlot.Itemstack?.Collectible.Code.Path == path
    || player.Hotbar.Any(s => s.Itemstack?.Collectible.Code.Path == path)
    || _world.Drops.Any(d => d.Collectible.Code.Path == path);

  private static string Text(BlockEntityCastAnvil anvil) {
    var text = new StringBuilder();
    anvil.GetBlockInfo(null!, text);
    return text.ToString();
  }

  // Fails when the bare guard is dropped and the copper ingot is taken as work.
  [Fact]
  public void Bare_refuses_a_copper_ingot() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    ItemStack ingot = CopperIngot();

    player.Interact(Pos, ingot, sneak: true);

    AssertError(player, BlockCastAnvil.NoFaceError);
    Assert.Null(anvil.WorkItemStack);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the guard tests only for a seated plate, so a seated plate with no key also answers keyloose, or when
  // a seated plate with no key answers noface (mutant: the NoKeyError pick dropped from the work refusal).
  [Fact]
  public void Key_loose_refuses_the_same_ingot() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Assert.True(player.Interact(Pos, Plate(), sneak: true));

    player.Interact(Pos, CopperIngot(), sneak: true);
    AssertError(player, BlockCastAnvil.NoKeyError);
    player.ServerPlayer!.ClearReceivedCalls();

    Assert.True(player.Interact(Pos, Key(), sneak: true));
    player.Interact(Pos, CopperIngot(), sneak: true);
    AssertError(player, BlockCastAnvil.KeyLooseError);
    Assert.Null(anvil.WorkItemStack);
  }

  // Fails when the exchange names the bare state, so the block never becomes the plate's.
  [Fact]
  public void Fit_key_drive_makes_castanvil_iron() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Fit(player);
    ItemStack hammer = Hammer();

    Assert.True(
      player.UseControl(Pos, BlockCastAnvil.KeyControl, hammer, seconds: 1.6f)
    );

    Assert.Equal("iiex:castanvil-iron", BlockCode());
    Assert.Same(anvil, _world.World.BlockAccessor.GetBlockEntity(Pos));
    Assert.Equal(3, anvil.OwnMetalTier);
    Assert.Null(anvil.Plate);
    Assert.Null(anvil.Key);
    AssertNoError(player);
  }

  // Fails when a blow wears the hammer by anything but 1, or the hold wears it outside the three blows.
  [Fact]
  public void Each_blow_wears_the_hammer_by_one() {
    Place("bare");
    TestPlayer player = _world.Player();
    Fit(player);
    ItemStack hammer = Hammer();

    player.UseControl(Pos, BlockCastAnvil.KeyControl, hammer, seconds: 1.6f);

    Assert.Equal(97, hammer.Collectible.GetRemainingDurability(hammer));
  }

  // Fails when the drive finishes in fewer than three blows.
  [Fact]
  public void A_hold_short_of_three_blows_drives_nothing() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Fit(player);
    ItemStack hammer = Hammer();

    player.UseControl(Pos, BlockCastAnvil.KeyControl, hammer, seconds: 1.2f);

    Assert.Equal("iiex:castanvil-bare", BlockCode());
    Assert.NotNull(anvil.Key);
    Assert.Equal(98, hammer.Collectible.GetRemainingDurability(hammer));
  }

  // Fails when the work-on guard is dropped.
  [Fact]
  public void The_key_will_not_come_out_under_work() {
    BlockEntityCastAnvil anvil = Place("iron");
    ReflectionHelpers.SetField(anvil, "workItemStack", CopperIngot());
    TestPlayer player = _world.Player();

    player.UseControl(
      Pos,
      BlockCastAnvil.KeyControl,
      Hammer(),
      sneak: true,
      seconds: 1.6f
    );

    AssertError(player, BlockCastAnvil.WorkOnError);
    Assert.Equal("iiex:castanvil-iron", BlockCode());
  }

  // Fails when the knock-out leaves the block faced, or the plate or key are not kept.
  [Fact]
  public void Knock_out_gives_bare_with_plate_and_loose_key() {
    BlockEntityCastAnvil anvil = Place("steel");
    TestPlayer player = _world.Player();

    player.UseControl(
      Pos,
      BlockCastAnvil.KeyControl,
      Hammer(),
      sneak: true,
      seconds: 1.6f
    );

    Assert.Equal("iiex:castanvil-bare", BlockCode());
    Assert.Equal("anvilface-steel", anvil.Plate!.Collectible.Code.Path);
    Assert.Equal(AnvilFace.KeyCode, anvil.Key!.Collectible.Code.Path);
    Assert.True(anvil.KeyLoose);
  }

  // Fails when the take order is reversed, so the plate comes off under the key.
  [Fact]
  public void Knock_out_gives_bare_then_take_key_then_plate() {
    BlockEntityCastAnvil anvil = Place("iron");
    TestPlayer player = _world.Player();
    player.UseControl(
      Pos,
      BlockCastAnvil.KeyControl,
      Hammer(),
      sneak: true,
      seconds: 1.6f
    );
    player.Hold(null);

    Assert.True(player.Interact(Pos));
    Assert.Null(anvil.Key);
    Assert.NotNull(anvil.Plate);
    Assert.True(Received(player, AnvilFace.KeyCode));
    Assert.False(Received(player, "anvilface-iron"));
    player.Hold(null);

    Assert.True(player.Interact(Pos));
    Assert.Null(anvil.Plate);
    Assert.True(Received(player, "anvilface-iron"));
    Assert.False(player.Interact(Pos));
  }

  // Fails when a row's guard is dropped, so it gives no error or changes the state.
  [Theory]
  [InlineData("noface")]
  [InlineData("keyloose")]
  [InlineData("workon")]
  [InlineData("seated")]
  [InlineData("noplate")]
  [InlineData("keyed")]
  public void Each_refusal_names_its_code_and_leaves_the_state(string refusal) {
    TestPlayer player = _world.Player();
    string block;
    string code;
    BlockEntityCastAnvil anvil;
    switch (refusal) {
      case "noface":
        anvil = Place("bare");
        player.Interact(Pos, CopperIngot(), sneak: true);
        (block, code) = ("bare", BlockCastAnvil.NoFaceError);
        break;
      case "keyloose":
        anvil = Place("bare");
        Fit(player);
        player.Interact(Pos, CopperIngot(), sneak: true);
        (block, code) = ("bare", BlockCastAnvil.KeyLooseError);
        break;
      case "workon":
        anvil = Place("meteoriciron");
        ReflectionHelpers.SetField(anvil, "workItemStack", CopperIngot());
        player.UseControl(
          Pos,
          BlockCastAnvil.KeyControl,
          Hammer(),
          sneak: true,
          seconds: 1.6f
        );
        (block, code) = ("meteoriciron", BlockCastAnvil.WorkOnError);
        break;
      case "seated":
        anvil = Place("bare");
        Assert.True(player.Interact(Pos, Plate(), sneak: true));
        player.Interact(Pos, Plate("steel"), sneak: true);
        (block, code) = ("bare", BlockCastAnvil.SeatedError);
        Assert.Equal("anvilface-iron", anvil.Plate!.Collectible.Code.Path);
        Assert.Equal(1, player.ActiveSlot.StackSize);
        break;
      case "noplate":
        anvil = Place("bare");
        player.Interact(Pos, Key(), sneak: true);
        (block, code) = ("bare", BlockCastAnvil.NoPlateError);
        Assert.Equal(1, player.ActiveSlot.StackSize);
        break;
      default:
        anvil = Place("steel");
        player.Interact(Pos, Plate(), sneak: true);
        (block, code) = ("steel", BlockCastAnvil.KeyedError);
        Assert.Equal(1, player.ActiveSlot.StackSize);
        break;
    }

    AssertError(player, code);
    Assert.Equal($"iiex:castanvil-{block}", BlockCode());
    Assert.Equal(refusal is "keyloose", anvil.KeyLoose);
    Assert.Equal(refusal is "seated" or "keyloose", anvil.Plate != null);
  }

  // Fails when a hot face is refused as keyed, so a worn steel face cannot be reforged on a faced cast anvil.
  [Fact]
  public void A_hot_face_is_not_refused_on_a_faced_anvil() {
    Place("iron");
    TestPlayer player = _world.Player();
    ItemStack hot = Plate("steel");
    hot.Collectible.SetTemperature(_world.World, hot, 1200f);

    player.Interact(Pos, hot, sneak: true);

    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        BlockCastAnvil.KeyedError,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the spill is dropped.
  [Fact]
  public void Breaking_a_half_fitted_bare_anvil_spills_plate_and_key() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Fit(player);
    _world.Drops.Clear();

    anvil.OnBlockBroken();

    Assert.Equal(
      ["anvilface-iron", AnvilFace.KeyCode],
      _world.Drops.Select(d => d.Collectible.Code.Path).Order()
    );
  }

  // Fails when a faced anvil's break spills a plate or key it does not hold.
  [Fact]
  public void Breaking_a_faced_anvil_spills_nothing_of_its_own() {
    BlockEntityCastAnvil anvil = Place("iron");
    _world.Drops.Clear();

    anvil.OnBlockBroken();

    Assert.Empty(_world.Drops);
  }

  // Fails when the key box is placed before the voxel boxes, where the strike reads it as a voxel.
  [Fact]
  public void A_strike_on_the_key_box_reaches_nothing() {
    BlockEntityCastAnvil anvil = Place("iron");
    ReflectionHelpers.SetField(anvil, "selectionBoxes", new Cuboidf[6]);
    ItemStack work = CopperIngot();
    ReflectionHelpers.SetField(anvil, "workItemStack", work);
    TestPlayer player = _world.Player();
    Block block = _world.World.BlockAccessor.GetBlock(Pos);
    int key = Array.FindIndex(
      block.GetSelectionBoxes(_world.World.BlockAccessor, Pos),
      b => b is CuboidfWithId { Id: BlockCastAnvil.KeyControl }
    );

    typeof(BlockEntityAnvil)
      .GetMethod(
        "OnUseOver",
        BindingFlags.Instance | BindingFlags.NonPublic,
        null,
        [typeof(IPlayer), typeof(int)],
        null
      )!
      .Invoke(anvil, [player.Player, key]);

    Assert.True(key >= 6);
    Assert.Same(work, anvil.WorkItemStack);
  }

  // Fails when the key box is left off a bare anvil holding a loose key, or given no id.
  [Fact]
  public void A_loose_key_has_its_own_box_and_a_bare_anvil_without_one_has_none() {
    Place("bare");
    Block block = _world.World.BlockAccessor.GetBlock(Pos);
    Func<Cuboidf[]> boxes = () =>
      block.GetSelectionBoxes(_world.World.BlockAccessor, Pos);
    Assert.DoesNotContain(
      boxes(),
      b => b is CuboidfWithId { Id: BlockCastAnvil.KeyControl }
    );

    TestPlayer player = _world.Player();
    Fit(player);

    Assert.Single(
      boxes(),
      b => b is CuboidfWithId { Id: BlockCastAnvil.KeyControl }
    );
    Assert.True(
      boxes()
        .OfType<CuboidfWithId>()
        .Single(b => b.Id == BlockCastAnvil.KeyControl)
        .X1 < 0f
    );
  }

  // Fails when a bare anvil lists vanilla's work verbs, or a faced one loses the knock-out.
  [Fact]
  public void Help_lists_fitting_on_bare_and_the_knock_out_on_faced() {
    Place("bare");
    Block bare = _world.World.BlockAccessor.GetBlock(Pos);
    var selection = new BlockSelection { Position = Pos };

    string[] bareCodes =
    [
      .. bare.GetPlacedBlockInteractionHelp(_world.World, selection, null!)
        .Select(w => w.ActionLangCode),
    ];

    Assert.Equal(
      [
        "iiex:blockhelp-castanvil-fitface",
        "iiex:blockhelp-castanvil-fitkey",
        "iiex:blockhelp-castanvil-drive",
        "iiex:blockhelp-castanvil-take",
      ],
      bareCodes
    );

    Place("iron");
    Block faced = _world.World.BlockAccessor.GetBlock(Pos);
    string[] facedCodes =
    [
      .. faced
        .GetPlacedBlockInteractionHelp(_world.World, selection, null!)
        .Select(w => w.ActionLangCode),
    ];

    Assert.Contains("iiex:blockhelp-castanvil-knockout", facedCodes);
    Assert.Contains("blockhelp-anvil-takeworkable", facedCodes);
  }

  // Fails when a state's info line names another state.
  [Fact]
  public void Info_names_the_state() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Assert.Contains("castanvil-info-bare", Text(anvil));

    Assert.True(player.Interact(Pos, Plate(), sneak: true));
    Assert.Contains("castanvil-info-seated", Text(anvil));

    Assert.True(player.Interact(Pos, Key(), sneak: true));
    Assert.Contains("castanvil-info-keyloose", Text(anvil));

    BlockEntityCastAnvil faced = Place("steel");
    string text = Text(faced);
    Assert.Contains("castanvil-info-face", text);
    Assert.DoesNotContain("castanvil-info-bare", text);
  }

  // Fails when the loose key is drawn at the plate's place, the plate or key is not drawn on a bare anvil, or either is
  // tesselated on the item atlas, which the chunk's pools never draw.
  [Fact]
  public void A_bare_anvil_draws_the_plate_and_the_key_three_voxels_out() {
    const int BlockAtlas = 7;
    const int ItemAtlas = 8;
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Fit(player);
    ReflectionHelpers.SetField(anvil, "currentMesh", new MeshData(4, 4));
    var capi = Substitute.For<ICoreClientAPI>();
    capi.BlockTextureAtlas[Arg.Any<AssetLocation>()]
      .Returns(new TextureAtlasPosition { atlasTextureId = BlockAtlas });
    static MeshData Piece(int atlas) {
      var mesh = new MeshData(4, 4);
      mesh.AddVertex(0.5f, 0.5f, 0.5f, 0, 0);
      mesh.TextureIds = [atlas];
      return mesh;
    }
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .When(t => t.TesselateItem(Arg.Any<Item>(), out MeshData _))
      .Do(call => call[1] = Piece(ItemAtlas));
    tesselator
      .When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out MeshData _,
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call =>
        call[1] = Piece(call.Arg<ITexPositionSource>()["all"].atlasTextureId)
      );
    var drawn = new List<MeshData>();
    var mesher = Substitute.For<ITerrainMeshPool>();
    mesher
      .When(m => m.AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>()))
      .Do(call => drawn.Add(call.Arg<MeshData>()));
    ICoreAPI server = anvil.Api;
    anvil.Api = capi;
    try {
      Assert.True(anvil.OnTesselation(mesher, tesselator));
    } finally {
      anvil.Api = server;
    }

    Assert.Equal(3, drawn.Count);
    Assert.Equal(0.5f, drawn[1].xyz[0], 4);
    Assert.Equal(0.5f - 3 / 16f, drawn[2].xyz[0], 4);
    Assert.Equal([BlockAtlas], drawn[1].TextureIds);
    Assert.Equal([BlockAtlas], drawn[2].TextureIds);
  }

  private ItemStack Blank(string path = "rod-iron", int size = 1) {
    var code = new AssetLocation($"game:{path}");
    return new(
      _world.World.GetItem(code) ?? _world.RegisterItem(code.ToString()),
      size
    );
  }

  private bool SeatRod(TestPlayer player, ItemStack? blank = null) =>
    player.UseControl(
      Pos,
      BlockCastAnvil.HornControl,
      blank ?? Blank(),
      sneak: true
    );

  // Fails when the horn's box carries no id, or the horn is drawn as more than one box.
  [Fact]
  public void The_horn_is_one_box_carrying_the_horn_control() {
    Place("iron");
    Block block = _world.World.BlockAccessor.GetBlock(Pos);

    CuboidfWithId[] horn =
    [
      .. block
        .GetSelectionBoxes(_world.World.BlockAccessor, Pos)
        .OfType<CuboidfWithId>()
        .Where(b => b.Id == BlockCastAnvil.HornControl),
    ];

    Assert.Single(horn);
    Assert.All(horn, b => Assert.True(b.X1 >= 1f));
  }

  // Fails when the horn id check is dropped, so a rod aimed at the horn falls to vanilla's TryPut and never seats.
  [Theory]
  [InlineData("bare")]
  [InlineData("iron")]
  public void A_rod_sneak_clicked_on_the_horn_seats(string face) {
    BlockEntityCastAnvil anvil = Place(face);
    TestPlayer player = _world.Player();
    ItemStack held = Blank(size: 3);

    Assert.True(SeatRod(player, held));

    Assert.Equal("rod-iron", anvil.HornSlot.Itemstack!.Collectible.Code.Path);
    Assert.Equal(1, anvil.HornSlot.StackSize);
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Null(anvil.WorkItemStack);
  }

  // Fails when the horn takes a stack that is no blank, so a hot ingot aimed at the horn is taken onto it.
  [Fact]
  public void A_hot_ingot_aimed_at_the_horn_is_not_taken_onto_it() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    ItemStack ingot = CopperIngot();
    ingot.Collectible.SetTemperature(_world.World, ingot, 1000f);

    player.UseControl(Pos, BlockCastAnvil.HornControl, ingot, sneak: true);

    Assert.True(anvil.HornSlot.Empty);
    AssertError(player, BlockCastAnvil.NoFaceError);
  }

  // Fails when a plain click seats, so a rod held without sneak is laid on the horn.
  [Fact]
  public void A_rod_without_sneak_is_not_seated() {
    BlockEntityCastAnvil anvil = Place("iron");
    TestPlayer player = _world.Player();

    player.UseControl(Pos, BlockCastAnvil.HornControl, Blank());

    Assert.True(anvil.HornSlot.Empty);
  }

  // Fails when the taken-horn guard is dropped, so a second blank replaces or joins the piece.
  [Fact]
  public void A_second_blank_on_a_taken_horn_is_refused() {
    BlockEntityCastAnvil anvil = Place("iron");
    TestPlayer player = _world.Player();
    Assert.True(SeatRod(player));

    Assert.True(SeatRod(player, Blank("metalplate-iron")));

    AssertError(player, BlockCastAnvil.HornTakenError);
    Assert.Equal("rod-iron", anvil.HornSlot.Itemstack!.Collectible.Code.Path);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the empty hand does not take the piece off, or the progress and heat are lost on the way.
  [Fact]
  public void An_empty_hand_takes_the_piece_off_with_its_progress_and_heat() {
    BlockEntityCastAnvil anvil = Place("iron");
    TestPlayer player = _world.Player();
    ItemStack rod = Blank();
    rod.Collectible.SetTemperature(_world.World, rod, 200f);
    new HornWork("hoop-horn", 1, 3).WriteTo(rod);
    Assert.True(SeatRod(player, rod));

    Assert.True(player.UseControl(Pos, BlockCastAnvil.HornControl));

    Assert.True(anvil.HornSlot.Empty);
    ItemStack back = player
      .Hotbar.Select(s => s.Itemstack)
      .OfType<ItemStack>()
      .Concat(_world.Drops)
      .Single();
    Assert.Equal(new HornWork("hoop-horn", 1, 3), HornWork.Of(back));
    Assert.Equal(200f, back.Collectible.GetTemperature(_world.World, back), 0);
  }

  // Fails when an empty horn swallows the click, so vanilla never hands the face work to the empty hand.
  [Fact]
  public void An_empty_hand_on_an_empty_horn_takes_the_face_work() {
    BlockEntityCastAnvil anvil = Place("iron");
    ItemStack work = CopperIngot();
    ItemStack returned = CopperIngot();
    ReflectionHelpers.SetField(anvil, "workItemStack", work);
    ReflectionHelpers.SetField(anvil, "returnOnCancelStack", returned);
    TestPlayer player = _world.Player();

    player.UseControl(Pos, BlockCastAnvil.HornControl);

    Assert.Null(anvil.WorkItemStack);
    Assert.Contains(
      player.Hotbar.Select(s => s.Itemstack).Concat(_world.Drops)!,
      s => s?.Collectible.Code == returned.Collectible.Code
    );
    AssertNoError(player);
  }

  // Fails when the horn piece's mesh does not stand with its lowest point on the horn's top, turned with the anvil,
  // or does not glow by the stack's temperature.
  [Theory]
  [InlineData(0f)]
  [InlineData(MathF.PI / 2)]
  public void The_blank_rides_the_horn_top(float angle) {
    BlockEntityCastAnvil anvil = Place("bare", angle);
    TestPlayer player = _world.Player();
    Assert.True(player.Interact(Pos, Plate(), sneak: true));
    Assert.True(SeatRod(player));
    var raw = new MeshData(4, 4);
    raw.AddVertex(0.5f, 0f, 0.5f, 0, 0);
    raw.AddVertex(0.5f, 2 / 16f, 0.25f, 0, 0);
    _world
      .ClientApi.Tesselator.When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out MeshData _,
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call => call[1] = raw);
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ItemStack piece = anvil.HornSlot.Itemstack!;
    piece.Collectible.SetTemperature(_world.World, piece, 900f);

    ClientTwin twin = ClientTwin.Stand(_world, anvil)[0];
    MotionPart part = Assert.Single(twin.DrawMotion().Parts);

    float[] seat = new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateY(angle)
      .Translate(-0.5f, 0f, -0.5f)
      .Translate(21 / 16f, 10.75f / 16f, 0.5f)
      .Translate(-0.5f, 0f, -0.5f)
      .Values;
    for (int v = 0; v < 6; v += 3) {
      var from = new Vector3(raw.xyz[v], raw.xyz[v + 1], raw.xyz[v + 2]);
      float[] expected = Mat4f.MulWithVec4(seat, [from.X, from.Y, from.Z, 1f]);
      Vector3 at = Vector3.Transform(from, part.Moved());
      Assert.Equal(expected[0], at.X, 4);
      Assert.Equal(expected[1], at.Y, 4);
      Assert.Equal(expected[2], at.Z, 4);
    }
    Assert.Equal(900f, part.WorkTempC);
  }

  // Fails when a piece taken off the horn, or laid on it, is not taken up by the twin's next drawing.
  [Fact]
  public void The_horn_s_drawing_follows_the_piece() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Assert.True(player.Interact(Pos, Plate(), sneak: true));
    var raw = new MeshData(4, 4);
    raw.AddVertex(0.5f, 0f, 0.5f, 0, 0);
    _world
      .ClientApi.Tesselator.When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out MeshData _,
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call => call[1] = raw);
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ClientTwin twin = ClientTwin.Stand(_world, anvil)[0];
    Assert.Empty(twin.DrawMotion().Parts);

    Assert.True(SeatRod(player));
    Assert.True(twin.Sync());
    Assert.Single(twin.DrawMotion().Parts);

    anvil.HornSlot.Itemstack = null;
    anvil.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Empty(twin.DrawMotion().Parts);
  }

  // Fails when the empty-hand take row shows over a piece on the horn, beside the horn's own take row.
  [Fact]
  public void The_bare_take_row_is_hidden_on_a_taken_horn() {
    BlockEntityCastAnvil anvil = Place("bare");
    TestPlayer player = _world.Player();
    Assert.True(player.Interact(Pos, Plate(), sneak: true));
    Assert.True(SeatRod(player));
    Block block = _world.World.BlockAccessor.GetBlock(Pos);
    bool Shown(string? box) =>
      block
        .GetPlacedBlockInteractionHelp(
          _world.World,
          new BlockSelection { Position = Pos, SelectionBoxId = box },
          null!
        )
        .Single(w => w.ActionLangCode == "iiex:blockhelp-castanvil-take")
        .ShouldApply(
          null!,
          new BlockSelection { Position = Pos, SelectionBoxId = box },
          null!
        );

    Assert.True(Shown(null));
    Assert.False(Shown("horn"));
  }

  // Fails when the break leaves the piece on the horn out of the spill, on either state.
  [Theory]
  [InlineData("bare")]
  [InlineData("steel")]
  public void Breaking_the_anvil_spills_the_piece_on_the_horn(string face) {
    BlockEntityCastAnvil anvil = Place(face);
    TestPlayer player = _world.Player();
    ItemStack rod = Blank();
    new HornWork("hoop-horn", 1, 2).WriteTo(rod);
    Assert.True(SeatRod(player, rod));
    _world.Drops.Clear();

    anvil.OnBlockBroken();

    ItemStack spilled = Assert.Single(_world.Drops);
    Assert.Equal("rod-iron", spilled.Collectible.Code.Path);
    Assert.Equal(new HornWork("hoop-horn", 1, 2), HornWork.Of(spilled));
  }

  // Fails when the piece is left out of the saved tree, so a reload empties the horn.
  [Fact]
  public void The_piece_on_the_horn_survives_a_save() {
    BlockEntityCastAnvil anvil = Place("iron");
    ItemStack rod = Part(AnvilFace.KeyCode);
    new HornWork("band-horn", 1, 4).WriteTo(rod);
    anvil.HornSlot.Itemstack = rod;
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    anvil.ToTreeAttributes(tree);

    BlockEntityCastAnvil loaded = Place("iron");
    loaded.FromTreeAttributes(tree, _world.World);

    Assert.Equal(
      new HornWork("band-horn", 1, 4),
      HornWork.Of(loaded.HornSlot.Itemstack)
    );
  }

  // Fails when the horn's lines are missing, show for a blank with no work, or the bent line shows for a blank.
  [Fact]
  public void Info_names_the_piece_its_work_and_when_it_is_bent() {
    BlockEntityCastAnvil anvil = Place("iron");
    Assert.DoesNotContain("castanvil-info-horn", Text(anvil));
    TestPlayer player = _world.Player();
    Assert.True(SeatRod(player));

    string fresh = Text(anvil);
    Assert.Contains("castanvil-info-horn", fresh);
    Assert.DoesNotContain("castanvil-info-hornwork", fresh);
    Assert.DoesNotContain("castanvil-info-hornbent", fresh);

    new HornWork("hoop-horn", 1, 3).WriteTo(anvil.HornSlot.Itemstack!);
    Assert.Contains("castanvil-info-hornwork", Text(anvil));

    anvil.HornSlot.Itemstack = Part(AnvilFace.KeyCode);
    Assert.Contains("castanvil-info-hornbent", Text(anvil));
  }

  // Fails when the horn rows show off the horn, or the wrong set shows for an empty or taken horn.
  [Fact]
  public void Help_lists_the_horn_rows_only_on_the_horn() {
    BlockEntityCastAnvil anvil = Place("bare");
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
          .Where(c => c.Contains("-horn")),
      ];

    Assert.Empty(Codes(null));
    Assert.Equal(["iiex:blockhelp-castanvil-hornseat"], Codes("horn"));

    anvil.HornSlot.Itemstack = Blank();

    Assert.Empty(Codes(null));
    Assert.Equal(
      [
        "iiex:blockhelp-castanvil-hornbend",
        "iiex:blockhelp-castanvil-horntake",
      ],
      Codes("horn")
    );
  }

  private const int RodMelting = 1482;

  private ItemStack HotRod(float temperature) {
    var rod = new ItemStack(
      new Item {
        Code = new AssetLocation("game:rod-iron"),
        ItemId = 9103,
        CombustibleProps = new CombustibleProperties {
          MeltingPoint = RodMelting,
        },
      }
    );
    rod.Collectible.SetTemperature(_world.World, rod, temperature);
    return rod;
  }

  private void Route(params int[] stepHits) {
    _routed = true;
    CastAnvilHorn.Routes = (_, _) => OneRoute(stepHits);
  }

  private (BlockEntityCastAnvil, TestPlayer) HornAt(ItemStack piece) {
    BlockEntityCastAnvil anvil = Place("iron");
    TestPlayer player = _world.Player();
    anvil.HornSlot.Itemstack = piece;
    player.Hold(Hammer());
    player.LookAt(Pos, BlockCastAnvil.HornControl);
    return (anvil, player);
  }

  // Fails when the prefix is keyed on any index past the voxel boxes instead of the horn id: the base's box then
  // skips vanilla, or the horn's runs it.
  [Fact]
  public void The_prefix_takes_the_horns_boxes_and_leaves_every_other_index_to_vanilla() {
    BlockEntityCastAnvil anvil = Place("iron");
    Cuboidf[] boxes = _world
      .World.BlockAccessor.GetBlock(Pos)
      .GetSelectionBoxes(_world.World.BlockAccessor, Pos);
    int[] horn =
    [
      .. Enumerable
        .Range(0, boxes.Length)
        .Where(i =>
          boxes[i] is CuboidfWithId { Id: BlockCastAnvil.HornControl }
        ),
    ];

    Assert.Single(horn);
    Assert.All(
      horn,
      i => Assert.False(CastAnvilEntityPatches.UseOverPrefix(anvil, i))
    );
    Assert.All(
      Enumerable.Range(0, boxes.Length).Except(horn),
      i => Assert.True(CastAnvilEntityPatches.UseOverPrefix(anvil, i))
    );
  }

  // Fails when the heat check is dropped, so a blow at 740 counts and wears; or when it reads a limit other than half
  // the melting point.
  [Fact]
  public void A_blow_below_741_counts_nothing_and_wears_nothing_and_at_741_counts() {
    Route(5);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(740f));
    ItemSlot hand = player.ActiveSlot;

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Rang,
      anvil.Blow(player.Player)
    );
    Assert.Null(HornWork.Of(anvil.HornSlot.Itemstack));
    Assert.Equal(
      100,
      hand.Itemstack.Collectible.GetRemainingDurability(hand.Itemstack)
    );

    anvil.HornSlot.Itemstack!.Collectible.SetTemperature(
      _world.World,
      anvil.HornSlot.Itemstack,
      741f
    );

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Counted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      new HornWork("hoop-horn", 1, 1),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
    Assert.Equal(
      99,
      hand.Itemstack.Collectible.GetRemainingDurability(hand.Itemstack)
    );
  }

  // Fails when the step's hits are read one short, so the fourth blow already makes the part.
  [Fact]
  public void Five_blows_make_a_hoop_and_four_do_not() {
    Route(5);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(800f));

    for (int i = 0; i < 4; i++)
      Assert.Equal(
        BlockEntityCastAnvil.HornBlowResult.Counted,
        anvil.Blow(player.Player)
      );
    Assert.Equal("rod-iron", anvil.HornSlot.Itemstack!.Collectible.Code.Path);
    Assert.Equal(
      new HornWork("hoop-horn", 1, 4),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      anvil.Blow(player.Player)
    );
    ItemStack part = anvil.HornSlot.Itemstack!;
    Assert.Equal("hoop", part.Collectible.Code.Path);
    Assert.Equal(800f, part.Collectible.GetTemperature(_world.World, part), 0);
    Assert.Equal(
      95,
      player.ActiveSlot.Itemstack.Collectible.GetRemainingDurability(
        player.ActiveSlot.Itemstack
      )
    );
  }

  // Fails when progress is kept on the entity and not the piece: a hoop taken off at 3 blows and reseated starts again.
  [Fact]
  public void A_hoop_taken_off_at_three_blows_and_reseated_finishes_in_two() {
    Route(5);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(800f));
    for (int i = 0; i < 3; i++)
      anvil.Blow(player.Player);
    ItemStack taken = anvil.HornSlot.Itemstack!;
    anvil.HornSlot.Itemstack = null;
    var hand = new DummySlot(taken);

    Assert.True(anvil.SeatHorn(hand, OneRoute(5)[0]));

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Counted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      anvil.Blow(player.Player)
    );
  }

  // Fails when a finished step does not move the piece on to the next step with its hits at 0.
  [Fact]
  public void A_finished_step_moves_the_piece_to_the_next_with_no_hits() {
    Route(2, 3);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(800f));

    anvil.Blow(player.Player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.StepDone,
      anvil.Blow(player.Player)
    );

    Assert.Equal(
      new HornWork("hoop-horn", 2, 0),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }

  // Fails when the blow ignores the selection or the hand: a blow aimed at the key, at another block, struck with no
  // hammer or with any other held item, counts.
  [Fact]
  public void A_blow_off_the_horn_or_without_a_hammer_is_refused() {
    Route(5);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(800f));

    player.LookAt(Pos, BlockCastAnvil.KeyControl);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Refused,
      anvil.Blow(player.Player)
    );

    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = Pos.UpCopy(),
        SelectionBoxId = BlockCastAnvil.HornControl,
      }
    );
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Refused,
      anvil.Blow(player.Player)
    );

    player.LookAt(Pos, BlockCastAnvil.HornControl);
    player.Hold(null);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Refused,
      anvil.Blow(player.Player)
    );

    player.Hold(Part());
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Refused,
      anvil.Blow(player.Player)
    );
    Assert.Null(HornWork.Of(anvil.HornSlot.Itemstack));
  }

  // Fails when the blow reaches the server's packet handler no further than vanilla's: a HornBlow packet counts a hit.
  [Fact]
  public void The_blow_packet_gives_the_piece_a_hit() {
    Route(5);
    (BlockEntityCastAnvil anvil, TestPlayer player) = HornAt(HotRod(800f));

    anvil.OnReceivedClientPacket(
      player.Player,
      CastAnvilHorn.BlowPacket,
      null!
    );

    Assert.Equal(
      new HornWork("hoop-horn", 1, 1),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }
}
