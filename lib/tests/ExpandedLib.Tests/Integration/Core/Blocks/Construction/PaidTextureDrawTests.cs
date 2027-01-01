using System.IO;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A construction face bound in <c>paidTextures</c> draws in the variant the stage stored.</summary>
public class PaidTextureDrawTests {
  private static readonly BlockPos Here = new(0, 64, 0);

  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Data",
    "Harness",
    "ConstructFixture"
  );

  private static TestWorld Stand(int stage) {
    var world = new TestWorld();
    world.LoadAssets(Fixture);
    world.ClientAssets(
      "constructfixture",
      Path.Combine(Fixture, "assets", "constructfixture")
    );
    world.ClientTesselates = true;
    Block block = world.World.GetBlock(
      new AssetLocation("constructfixture:paidstand")
    );
    world.Accessor.SetBlock(block.BlockId, Here, new ItemStack(block));
    ExRightClickConstructable behavior = world
      .GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();
    StructureBreaks.Pay(
      world,
      Here,
      block,
      behavior,
      stage,
      StructureBreaks.Payment.CreativeWithCtrl,
      []
    );
    return world;
  }

  private static ExRightClickConstructable Twin(TestWorld world) =>
    world
      .ClientApi.World.BlockAccessor.GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();

  private static void Resync(TestWorld world, string variant) {
    ExRightClickConstructable server = world
      .GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();
    server.Construction.StoredWildCards["brick"] = variant;
    Sync(world);
  }

  private static void Sync(TestWorld world) {
    ExRightClickConstructable server = world
      .GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();
    var tree = new TreeAttribute();
    server.Blockentity.ToTreeAttributes(tree);
    Twin(world).Blockentity.FromTreeAttributes(tree, world.ClientApi.World);
  }

  // Fails when PaidTextures.Of reads the base build's keys alone, or a refit's key replaces the base's.
  [Fact]
  public void A_refits_stored_key_draws_where_the_base_build_stored_none() {
    using TestWorld world = Stand(2);
    Item brown = world.RegisterItem("game:burnedbrick-brown");
    ExRightClickConstructable server = world
      .GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();
    Assert.Null(server.MarkRefit("constructfixture:lining").Code);
    TestPlayer payer = world.Player("refitter");
    payer.GameMode = EnumGameMode.Creative;
    payer.CtrlHeld = true;
    // A creative payment with an empty hotbar stores no key.
    payer.Hotbar[0].Itemstack = new ItemStack(brown);
    var handling = EnumHandling.PassThrough;
    server.OnBlockInteractStart(
      world.World,
      payer.Player,
      new BlockSelection { Position = Here },
      ref handling
    );
    Assert.Equal(
      ExRefitState.Complete,
      server.RefitStateOf("constructfixture:lining")
    );
    Assert.Contains("all-red", DrawnCell.Of(world, Here).TextureKeys);

    server.Construction.StoredWildCards.Remove("brick");
    Sync(world);

    Assert.Contains("all-brown", DrawnCell.Of(world, Here).TextureKeys);
  }

  // Fails when PaidTextureSourceOver passes textureCode through unchanged.
  [Fact]
  public void The_paid_face_draws_the_stored_variant() {
    using TestWorld world = Stand(2);

    DrawnCell cell = DrawnCell.Of(world, Here);

    Assert.Contains("all-red", cell.TextureKeys);
    Assert.DoesNotContain("all", cell.TextureKeys);
  }

  // Fails when the Block.Textures membership check in PaidTextures.Of is dropped.
  [Fact]
  public void A_variant_the_block_does_not_list_draws_the_default() {
    using TestWorld world = Stand(2);
    DrawnCell.Of(world, Here);
    Resync(world, "gray");

    DrawnCell cell = DrawnCell.Of(world, Here);

    Assert.Contains("all", cell.TextureKeys);
    Assert.DoesNotContain("all-gray", cell.TextureKeys);
  }

  // Fails when PaidTextures.Of fills a stored code with its domain kept.
  [Fact]
  public void A_stored_code_draws_by_its_path() {
    using TestWorld world = Stand(2);
    DrawnCell.Of(world, Here);
    Resync(world, "game:brown");

    DrawnCell cell = DrawnCell.Of(world, Here);

    Assert.Contains("all-brown", cell.TextureKeys);
  }

  // Fails when the cache key drops "|" + now.Key (the red mesh is served again), or when RefreshPaidTextures() is dropped from FromTreeAttributes.
  [Fact]
  public void A_repaid_variant_draws_a_new_mesh() {
    using TestWorld world = Stand(2);
    DrawnCell.Of(world, Here);
    Resync(world, "brown");

    DrawnCell cell = DrawnCell.Of(world, Here);

    Assert.Contains("all-brown", cell.TextureKeys);
  }
}
