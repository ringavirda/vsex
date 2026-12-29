using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil block as the game loads it: each state's tier, shape and texture, its boxes against the
/// entity's, and the in-place swap between states.</summary>
[Collection(IiexWorldCollection.Name)]
public class CastAnvilBlockTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _cell = shared.Cell();

  private Block Anvil(string face) {
    VanillaMetals();
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:castanvil-{face}")
    );
    Assert.NotNull(block);
    ReflectionHelpers.SetField(block, "api", _world.Api);
    block.OnLoaded(_world.Api);
    return block;
  }

  private void VanillaMetals() {
    var core = new SurvivalCoreSystem {
      metalsByCode = new() {
        ["copper"] = Metal("copper", 1),
        ["iron"] = Metal("iron", 3),
        ["meteoriciron"] = Metal("meteoriciron", 3),
        ["steel"] = Metal("steel", 4),
      },
    };
    _world.Mods.Register(core);
  }

  private static MetalPropertyVariant Metal(string code, int tier) =>
    new() { Code = new AssetLocation(code), Tier = tier };

  // Fails when the face metal moves off the last code part, as a trailing variant group (castanvil-{face}-cast) does.
  [Theory]
  [InlineData("bare", 0)]
  [InlineData("iron", 3)]
  [InlineData("meteoriciron", 3)]
  [InlineData("steel", 4)]
  public void MetalTier_is_3_3_4_for_iron_meteoriciron_steel_and_0_for_bare(
    string face,
    int tier
  ) {
    Assert.Equal(tier, ((BlockAnvil)Anvil(face)).MetalTier);
  }

  // Fails when the group is renamed metal: the handbook then finds vanilla's anvil base for the faced anvil.
  [Theory]
  [InlineData("bare")]
  [InlineData("iron")]
  [InlineData("meteoriciron")]
  [InlineData("steel")]
  public void The_faced_anvils_handbook_finds_no_anvilpart_base(string face) {
    Block block = Anvil(face);

    Assert.NotNull(
      _world.World.GetBlock(new AssetLocation("anvilpart-base-iron"))
    );
    Assert.Null(
      _world.World.GetBlock(
        new AssetLocation("anvilpart-base-" + block.Variant["metal"])
      )
    );
  }

  // Fails when the exchange names the bare state, so the tier never follows.
  [Fact]
  public void Exchange_keeps_the_entity_and_follows_the_tier() {
    foreach (string face in new[] { "iron", "meteoriciron", "steel" })
      Anvil(face);
    var pos = _cell.Copy();
    var entity = new BlockEntityCastAnvil();
    _world.Place(pos, Anvil("bare"), entity);
    _world.Initialize(entity);

    Assert.True(entity.ExchangeFace("iron"));
    Assert.Equal(
      "iiex:castanvil-iron",
      _world.World.BlockAccessor.GetBlock(pos).Code.ToString()
    );
    Assert.Same(entity, _world.World.BlockAccessor.GetBlockEntity(pos));
    Assert.Equal(3, entity.OwnMetalTier);

    Assert.True(entity.ExchangeFace("steel"));
    Assert.Equal(4, entity.OwnMetalTier);

    Assert.False(entity.ExchangeFace("steel"));
    Assert.False(entity.ExchangeFace("gold"));
    Assert.Equal(4, entity.OwnMetalTier);
  }

  // Fails when a state keeps another's shape, or the bare state is given a face texture to draw.
  [Theory]
  [InlineData("bare", "iiex:block/castanvil/body", null)]
  [InlineData(
    "iron",
    "iiex:block/castanvil/faced",
    "game:block/metal/anvil/iron"
  )]
  [InlineData(
    "meteoriciron",
    "iiex:block/castanvil/faced",
    "game:block/metal/anvil/meteoriciron"
  )]
  [InlineData(
    "steel",
    "iiex:block/castanvil/faced",
    "game:block/metal/anvil/steel"
  )]
  public void Each_state_draws_its_shape_and_face_texture(
    string face,
    string shape,
    string? faceTexture
  ) {
    Block block = Anvil(face);

    Assert.Equal(shape, block.Shape.Base.ToString());
    Assert.Equal(
      faceTexture,
      block.Textures.TryGetValue("face", out CompositeTexture? texture)
        ? texture.Base.ToString()
        : null
    );
    Assert.Equal(
      "game:block/metal/anvil/iron",
      block.Textures["key"].Base.ToString()
    );
    Assert.Equal(
      "iiex:block/metal/castiron",
      block.Textures["cast-iron1"].Base.ToString()
    );
  }

  private Block PlaceAt(string face, float angle) {
    Block block = Anvil(face);
    var entity = new BlockEntityCastAnvil { MeshAngle = angle };
    _world.Place(_cell.Copy(), block, entity);
    _world.Initialize(entity);
    return block;
  }

  // Fails when collision is left to BlockAnvil's, which hands back the selection boxes and stops a player at the horn's tip.
  [Fact]
  public void Selection_reaches_past_the_cell_where_collision_stops() {
    Block block = PlaceAt("iron", 0);
    IBlockAccessor accessor = _world.World.BlockAccessor;
    var pos = _cell.Copy();

    Cuboidf[] selection = block.GetSelectionBoxes(accessor, pos);
    Cuboidf[] collision = block.GetCollisionBoxes(accessor, pos);

    Assert.True(selection.Max(b => b.X2) > 1f);
    Assert.True(collision.Max(b => b.X2) <= 1f);
    Assert.True(selection.Length > collision.Length);
  }

  // Fails when the boxes ignore the entity's turn.
  [Fact]
  public void The_boxes_follow_the_entitys_turn() {
    var pos = _cell.Copy();
    Block unturned = PlaceAt("iron", 0);
    Cuboidf[] before = unturned.GetSelectionBoxes(
      _world.World.BlockAccessor,
      pos
    );
    Block turned = PlaceAt("iron", MathF.PI);
    Cuboidf[] after = turned.GetSelectionBoxes(_world.World.BlockAccessor, pos);

    Assert.True(before.Max(b => b.X2) > 1f);
    Assert.True(after.Min(b => b.X1) < 0f);
  }
}
