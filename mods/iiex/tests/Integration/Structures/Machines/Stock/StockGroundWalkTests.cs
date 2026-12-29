using System.Linq;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.BlockStructures.Storage.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Patches;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Stock and the puddled ball set down by a sneak click on vanilla's ground storage, in the order the client
/// asks the block and the held item.</summary>
[Collection(IiexWorldCollection.Name)]
public class StockGroundWalkTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string HarmonyId = "iiextest.stockground";

  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _floor = shared.Cell();

  private BlockPos Above => _floor.UpCopy();

  private ItemStack Of(string code, int size = 1) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return new ItemStack(item, size);
  }

  private ItemStack Bloom(float thickness, string family) {
    ItemStack stack = Of(Shingling.BloomCode);
    (
      WorkPiece.Fresh(Stock.Bloom) with {
        Thickness = thickness,
        Family = family,
      }
    ).ToStack(stack);
    return stack;
  }

  private TestPlayer OnFloor(
    string code = "game:rock-granite",
    bool solid = true
  ) {
    Block storage = _world.World.GetBlock(new AssetLocation("groundstorage"));
    ReflectionHelpers.SetField(storage, "api", _world.Api);
    storage.OnLoaded(_world.Api);
    Block floor = _world.World.GetBlock(new AssetLocation(code));
    floor.SideSolid = new SmallBoolArray(solid ? 0x3F : 0);
    _world.Accessor.MapSizeY.Returns(256);
    if (
      _world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>() == null
    )
      _world.StartModSystem<ModSystemBlockReinforcement>();
    _world.Place(_floor, floor);
    TestPlayer player = _world.Player("stockground", "Player");
    // South of the cell, so a pile is laid unturned and its halves split on the hit's x.
    player.Entity.Pos.SetPos(_floor.X + 0.5, _floor.Y + 1, _floor.Z + 2.5);
    return player;
  }

  private BlockEntityGroundStorage? Pile() =>
    _world.World.BlockAccessor.GetBlockEntity(Above)
    as BlockEntityGroundStorage;

  private bool SneakClick(
    TestPlayer player,
    BlockPos pos,
    ItemStack held,
    double x
  ) {
    var hit = new Vec3d(x, 0.1, 0.5);
    player.Hold(held);
    Block block = _world.World.BlockAccessor.GetBlock(pos);
    EntityControls controls = player.Entity.Controls;
    controls.ShiftKey = controls.Sneak = true;
    try {
      if (
        block.PlacedPriorityInteract
        && block.OnBlockInteractStart(
          _world.World,
          player.Player,
          new BlockSelection {
            Position = pos.Copy(),
            Face = BlockFacing.UP,
            HitPosition = hit,
          }
        )
      )
        return true;
    } finally {
      controls.ShiftKey = controls.Sneak = false;
    }
    return player.UseHeld(pos, null, hit, BlockFacing.UP, true, false, 0f)
      != EnumHandHandling.NotHandled;
  }

  // Fails when the item has no GroundStorable (mutant: StockGround.Lay adds no behaviour), or a layout other than its
  // class's takes the wrong count.
  [Theory]
  [InlineData("iiex:stock-bloom", 2)]
  [InlineData("iiex:merchantbar", 1)]
  [InlineData("iiex:puddled-ironball", 4)]
  [InlineData("iiex:merchantbarhalf", 256)]
  public void A_piece_is_set_down_with_its_heat(string code, int capacity) {
    TestPlayer player = OnFloor();
    ItemStack hot = Of(code, 2);
    hot.Collectible.SetTemperature(_world.World, hot, 1100f);

    SneakClick(player, _floor, hot, 0.2);

    BlockEntityGroundStorage pile = Pile()!;
    Assert.NotNull(pile);
    Assert.Equal(capacity, pile.Capacity);
    ItemStack laid = pile.Inventory.First(s => !s.Empty).Itemstack;
    Assert.Equal(code, laid.Collectible.Code.ToString());
    Assert.Equal(1, laid.StackSize);
    Assert.Equal(
      1100f,
      laid.Collectible.GetTemperature(_world.World, laid),
      0f
    );
    Assert.Equal(1, hot.StackSize);
  }

  // Fails when a piece over one block lands in the free half beside a bloom (mutant: GroundStorageLongPiecePatch lets
  // it through).
  [Fact]
  public void A_piece_over_one_block_is_refused_on_the_ground_and_beside_another() {
    var harmony = new Harmony(HarmonyId);
    try {
      harmony.CreateClassProcessor(typeof(GroundStorageLongPiecePatch)).Patch();
      TestPlayer player = OnFloor();
      ItemStack bar = Bloom(0.5f, "flat");
      Assert.Equal(20, ((ItemStockPiece)bar.Item).PosedLength(bar), 2);

      SneakClick(player, _floor, bar, 0.2);
      Assert.Null(Pile());
      SneakClick(player, _floor, Of("iiex:stock-pile4"), 0.2);
      Assert.Null(Pile());

      SneakClick(player, _floor, Bloom(1f, "flat"), 0.2);
      Assert.Equal(0f, Pile()!.MeshAngle);
      Assert.Single(Pile()!.Inventory, s => !s.Empty);
      SneakClick(player, Above, bar, 0.8);
      Assert.Single(Pile()!.Inventory, s => !s.Empty);
      SneakClick(player, Above, Bloom(1f, "flat"), 0.8);
      Assert.Equal(2, Pile()!.Inventory.Count(s => !s.Empty));
    } finally {
      harmony.UnpatchAll(HarmonyId);
    }
  }

  // Fails when the refusal lets a long piece down on bare ground, or takes a short one (mutant: LandsOnGround
  // inverted in CollectibleBehaviorStockFits).
  [Fact]
  public void A_long_piece_is_refused_on_bare_ground_and_a_short_one_is_not() {
    TestPlayer player = OnFloor();
    EntityControls controls = player.Entity.Controls;
    controls.ShiftKey = controls.Sneak = true;
    try {
      (ItemStack Stack, EnumHandling Expected)[] cases =
      [
        (Bloom(0.5f, "flat"), EnumHandling.PreventSubsequent),
        (Bloom(1f, "flat"), EnumHandling.PassThrough),
      ];
      foreach ((ItemStack stack, EnumHandling expected) in cases) {
        var fits =
          stack.Collectible.GetBehavior<CollectibleBehaviorStockFits>()!;
        var hand = EnumHandHandling.NotHandled;
        var handling = EnumHandling.PassThrough;
        fits.OnHeldInteractStart(
          new DummySlot(stack),
          player.Entity,
          new BlockSelection {
            Position = _floor.Copy(),
            Face = BlockFacing.UP,
            HitPosition = new Vec3d(0.5, 1, 0.5),
          },
          null,
          true,
          ref hand,
          ref handling
        );
        Assert.Equal(expected, handling);
      }
    } finally {
      controls.ShiftKey = controls.Sneak = false;
    }
  }

  // Fails when the refusal takes the click off a block no ground storage lands on, so a forge never sees the piece
  // (mutant: LandsOnGround always true).
  [Fact]
  public void A_long_piece_aimed_at_a_forge_is_left_to_the_forge() {
    OnFloor("game:forge", solid: false);
    Assert.Equal(
      EnumHandHandling.NotHandled,
      _world
        .Player("forge", "Forge")
        .UseHeld(
          _floor,
          Of("iiex:stock-pile4"),
          null,
          BlockFacing.UP,
          true,
          false,
          0f
        )
    );
  }

  // Fails when a block that takes stock is asked after the held piece (mutant: PlacedPriorityInteract left false on
  // the rack): the piece would lie down on top of it.
  [Fact]
  public void Blocks_that_take_stock_are_asked_first() {
    var takers = _world
      .World.Blocks.Where(b =>
        b
          is BlockStorageRack
            or BlockStructures.Forming.Blocks.BlockBellyHelve
            or BlockStructures.Forming.Blocks.BlockFastenerBench
            or BlockStructures.Forming.Blocks.BlockRollingMill
            or BlockStructures.Forming.Blocks.BlockShear
            or BlockStructures.Furnaces.Blocks.BlockHeatingHearth
            or BlockStructures.Furnaces.Blocks.BlockHollowFire
            or BlockStructures.Crafting.Blocks.BlockWorkbench
      )
      .ToList();

    Assert.Equal(8, takers.Select(b => b.GetType()).Distinct().Count());
    Assert.All(takers, b => Assert.True(b.PlacedPriorityInteract, b.Code));
  }

  // Fails when a machine asked first takes the click of a player sneaking with a block in hand, so the block is not
  // placed against it (mutant: the PlacesBlock guard dropped from BlockHeatingHearth.OnBlockInteractStart).
  [Fact]
  public void A_sneaking_block_is_placed_against_a_machine_asked_first() {
    var hearth = new BlockStructures.Furnaces.Blocks.BlockHeatingHearth();
    ReflectionHelpers.SetField(hearth, "api", _world.Api);
    _world.Place(
      Above,
      hearth,
      new BlockStructures.Furnaces.BlockEntities.BlockEntityHeatingHearth {
        Pos = Above.Copy(),
      }
    );
    TestPlayer player = _world.Player("hearthclick", "Player");
    var selection = new BlockSelection {
      Position = Above.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    EntityControls controls = player.Entity.Controls;
    controls.ShiftKey = controls.Sneak = true;
    try {
      player.Hold(
        new ItemStack(
          _world.World.GetBlock(new AssetLocation("game:rock-granite"))
        )
      );
      Assert.False(
        hearth.OnBlockInteractStart(_world.World, player.Player, selection)
      );
      player.Hold(Of("iiex:merchantbar"));
      Assert.True(
        hearth.OnBlockInteractStart(_world.World, player.Player, selection)
      );
    } finally {
      controls.ShiftKey = controls.Sneak = false;
    }
  }

  // Fails when two blooms of different gauge share a mesh (mutant: the key is the code) or a worked one is drawn from
  // the base shape (mutant: GenMesh never asks ChunkMeshFor).
  [Fact]
  public void A_worked_bloom_is_drawn_at_its_gauge() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      ItemStack fresh = Of(Shingling.BloomCode);
      ItemStack worked = Bloom(1f, "flat");
      ReflectionHelpers.SetField(fresh.Item, "api", capi);
      var source = (IContainedMeshSource)fresh.Item;

      Assert.NotEqual(
        source.GetMeshCacheKey(new DummySlot(fresh)),
        source.GetMeshCacheKey(new DummySlot(worked))
      );
      Assert.Equal((5f, 2f), Size(source, capi, fresh));
      Assert.Equal((10f, 1f), Size(source, capi, worked));
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  // Fails when a part-used small square is drawn from the whole shape (mutant: GenMesh never shortens by the strokes
  // done) or two states share a mesh (mutant: the key is the code).
  [Fact]
  public void A_part_used_small_square_is_drawn_at_its_own_length() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      ItemStack fresh = Of("iiex:smallsquare");
      ReflectionHelpers.SetField(fresh.Item, "api", capi);
      ItemStack used = Of("iiex:smallsquare");
      ReflectionHelpers.SetField(used.Item, "api", capi);
      used.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
      var source = (IContainedMeshSource)fresh.Item;

      Assert.NotEqual(
        source.GetMeshCacheKey(new DummySlot(fresh)),
        source.GetMeshCacheKey(new DummySlot(used))
      );
      (float whole, _) = Size(source, capi, fresh);
      (float part, _) = Size(source, capi, used);
      float kept = ItemBenchStock.LengthKept(
        2,
        BenchDieItemDefinitions.StrokesOf("smallsquare")
      );
      Assert.InRange(kept, 0.01f, 0.99f);
      Assert.Equal(whole * kept, part, 1f);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  // Fails on the stock-smallsquare arm of StrokesOf removed, GenMesh never shortening by the strokes done, or the
  // strokes left out of the mesh key: a part-used square is drawn whole or shares the whole one's mesh.
  [Fact]
  public void A_part_used_stock_square_is_drawn_at_its_own_length() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      ItemStack fresh = Of("iiex:stock-smallsquare");
      ReflectionHelpers.SetField(fresh.Item, "api", capi);
      ItemStack used = Of("iiex:stock-smallsquare");
      ReflectionHelpers.SetField(used.Item, "api", capi);
      used.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
      var source = (IContainedMeshSource)fresh.Item;

      Assert.NotEqual(
        source.GetMeshCacheKey(new DummySlot(fresh)),
        source.GetMeshCacheKey(new DummySlot(used))
      );
      (float whole, _) = Size(source, capi, fresh);
      (float part, _) = Size(source, capi, used);
      Assert.Equal(whole / 2f, part, 1f);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  // Length along z and height, in voxels.
  private static (float, float) Size(
    IContainedMeshSource source,
    ICoreClientAPI capi,
    ItemStack stack
  ) {
    MeshData mesh = source.GenMesh(
      new DummySlot(stack),
      capi.BlockTextureAtlas,
      new BlockPos(0, 0, 0)
    );
    float[] y =
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i => mesh.xyz[i * 3 + 1]),
    ];
    float[] z =
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i => mesh.xyz[i * 3 + 2]),
    ];
    Assert.Equal(0f, y.Min(), 3);
    return (
      (float)System.Math.Round((z.Max() - z.Min()) * 16, 2),
      (float)System.Math.Round(y.Max() * 16, 2)
    );
  }
}
