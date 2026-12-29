using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The <see cref="Block.OnLoaded"/> postfix that resolves a dashed block's snow cover
/// variants from its whole code: the snow levels, the weather's snowed variant, and
/// <c>BreakSnowFirst</c> clearing a snowed block.</summary>
[Collection(ExHarmonyCollection.Name)]
public class SnowCoverPatchTests {
  private static readonly BlockPos Pos = new(64, 16, 64, 0);

  private static HarmonyFixture Patched() =>
    new("exlibtest.snowcover", typeof(SnowCoverPatch).Assembly);

  private sealed class Path {
    public readonly TestWorld World = new();
    public readonly Block Free;
    public readonly Block Snow;
    public readonly Block Bare;
    public readonly Block Wall;

    public Path() {
      Free = Cover("free", 1);
      Snow = Cover("snow", 2);
      Bare = Cover("bare", 3);
      Wall = TestBlocks.Configure(new Block(), "exlib:slag-wall", 4);
      foreach (Block block in new[] { Free, Snow, Bare, Wall })
        World.Register(block);
      foreach (Block block in new[] { Free, Snow, Bare, Wall })
        block.OnLoaded(World.Api);
    }

    private static Block Cover(string state, int id) =>
      TestBlocks.Configure(
        new Block(),
        $"exlib:slag-path-{state}",
        id,
        ("cover", state)
      );
  }

  // Fails when the postfix builds the codes from the first dash-segment, as vanilla does, or
  // reads no snow level off them.
  [Fact]
  public void A_dashed_block_finds_its_snowed_and_free_variants() {
    using var fixture = Patched();
    var path = new Path();

    Assert.Same(path.Free, path.Snow.notSnowCovered);
    Assert.Same(path.Snow, path.Free.snowCovered1);
    Assert.Equal(1f, path.Snow.snowLevel);
    Assert.Equal(0f, path.Free.snowLevel);
    Assert.Same(path.Snow, path.Free.GetSnowCoveredVariant(Pos, 1));
    Assert.Null(path.Wall.notSnowCovered);
  }

  // Fails when the postfix resolves a cover state that is neither free nor snow, which vanilla
  // leaves without snow variants.
  [Fact]
  public void A_cover_state_neither_free_nor_snowed_gets_no_snow_variants() {
    using var fixture = Patched();
    var path = new Path();

    Assert.Null(path.Bare.notSnowCovered);
    Assert.Null(path.Bare.snowCovered1);
  }

  // Fails when the postfix builds the free variant from the first dash-segment: the snowed block
  // then has none and breaks whole.
  [Fact]
  public void Breaking_a_snowed_dashed_block_clears_its_snow() {
    using var fixture = Patched();
    var path = new Path();
    var breakFirst = new BlockBehaviorBreakSnowFirst(path.Snow);
    path.Snow.BlockBehaviors = [breakFirst];
    path.Snow.CollectibleBehaviors = [breakFirst];
    path.World.Place(Pos, path.Snow);
    TestPlayer player = path.World.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    path.Snow.OnBlockBroken(path.World.World, Pos, player.Player);

    Assert.Equal(
      "exlib:slag-path-free",
      path.World.GetBlock(Pos).Code.ToString()
    );
  }

  private static (Block Free, Block Snow) Pair(
    string code,
    string? freeEntity = null,
    string? snowEntity = null
  ) {
    var world = new TestWorld();
    world.Mods.Add("exlib", "1.0.0");
    world.Mods.Add("dependent", "1.0.0", true, "exlib");
    world.Mods.Add("independent", "1.0.0");
    Block Cover(string state, int id, string? entity) {
      Block block = TestBlocks.Configure(
        new Block(),
        $"{code}-{state}",
        id,
        ("cover", state)
      );
      block.EntityClass = entity;
      world.Register(block);
      return block;
    }
    Block free = Cover("free", 1, freeEntity);
    Block snow = Cover("snow", 2, snowEntity);
    free.OnLoaded(world.Api);
    snow.OnLoaded(world.Api);
    return (free, snow);
  }

  // Fails when the postfix takes blocks of every domain.
  [Theory]
  [InlineData("game:beam-plane-oak")]
  [InlineData("independent:slag-path")]
  public void A_block_of_the_game_or_an_independent_mod_stays_unlinked(
    string code
  ) {
    using var fixture = Patched();

    (Block free, Block snow) = Pair(code);

    Assert.Null(free.snowCovered1);
    Assert.Null(snow.notSnowCovered);
    Assert.Equal(0f, snow.snowLevel);
  }

  // Fails when the postfix takes exlib's own blocks alone.
  [Fact]
  public void A_block_of_a_mod_that_depends_on_exlib_is_linked() {
    using var fixture = Patched();

    (Block free, Block snow) = Pair("dependent:slag-path");

    Assert.Same(snow, free.snowCovered1);
    Assert.Same(free, snow.notSnowCovered);
  }

  // Fails when the postfix asks no block for its entity, or only the block it is called on.
  [Theory]
  [InlineData("test.Kept", "test.Kept")]
  [InlineData("test.Kept", null)]
  [InlineData(null, "test.Kept")]
  public void A_block_with_an_entity_in_any_cover_stays_unlinked(
    string? freeEntity,
    string? snowEntity
  ) {
    using var fixture = Patched();

    (Block free, Block snow) = Pair("exlib:slag-path", freeEntity, snowEntity);

    Assert.Null(free.snowCovered1);
    Assert.Null(snow.notSnowCovered);
  }
}
