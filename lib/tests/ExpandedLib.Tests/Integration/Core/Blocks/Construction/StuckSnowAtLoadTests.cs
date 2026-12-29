using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The load pass that turns a snowed block with a block entity, which nothing melts, into its
/// bare variant.</summary>
public class StuckSnowAtLoadTests {
  private const string Entity = "test.Kept";

  private static readonly BlockPos Pos = new(100, 5, 100, 0);

  private sealed class Kept : BlockEntity;

  private sealed class Rig : IDisposable {
    public readonly TestWorld World = new();
    public readonly Kept Holder = new();
    private Action<float>? _tick;
    private int _ids = 700;

    public Rig() {
      World.Mods.Add("exlib", "1.0.0");
      World.Mods.Add("dependent", "1.0.0", true, "exlib");
      World.Mods.Add("independent", "1.0.0");
    }

    public Block Cover(string code, string state, string? entity = Entity) {
      Block block = TestBlocks.Configure(
        new Block(),
        $"{code}-{state}",
        _ids++,
        ("cover", state)
      );
      block.EntityClass = entity;
      World.Register(block);
      return block;
    }

    public void Start() {
      ICoreServerAPI api = World.Api;
      api.Event.When(e =>
          e.RegisterGameTickListener(
            Arg.Any<Action<float>>(),
            Arg.Any<int>(),
            Arg.Any<int>()
          )
        )
        .Do(c => _tick = c.Arg<Action<float>>());
      new StuckSnowAtLoad().StartServerSide(api);
    }

    public void LoadColumn() {
      var chunk = Substitute.For<IWorldChunk>();
      chunk.BlockEntities.Returns(
        new Dictionary<BlockPos, BlockEntity> { [Pos] = Holder }
      );
      int size = GlobalConstants.ChunkSize;
      World.Api.Event.ChunkColumnLoaded +=
        Raise.Event<ChunkColumnLoadedDelegate>(
          new Vec2i(Pos.X / size, Pos.Z / size),
          new[] { chunk }
        );
    }

    public void Tick() => _tick!(0.2f);

    public string Load(Block standing) {
      World.Place(Pos, standing, Holder);
      Start();
      LoadColumn();
      Tick();
      return World.GetBlock(Pos).Code.ToString();
    }

    public void Dispose() => World.Dispose();
  }

  // Fails when the swap sets the block, which drops the entity, or when the domain rule leaves out
  // the game, exlib or the mods that depend on it.
  [Theory]
  [InlineData("game:beam-plane-oak")]
  [InlineData("exlib:shelf-stone")]
  [InlineData("dependent:iron-stairs-up")]
  public void A_snowed_block_turns_bare_and_keeps_its_entity(string code) {
    using var rig = new Rig();
    Block bare = rig.Cover(code, "free");
    Block snowed = rig.Cover(code, "snow");

    Assert.Equal($"{code}-free", rig.Load(snowed));

    Assert.Same(rig.Holder, rig.World.Accessor.GetBlockEntity(Pos));
    Assert.Same(bare, rig.Holder.Block);
  }

  // Fails when the domain rule is taken out.
  [Fact]
  public void A_block_of_an_independent_mod_is_left() {
    using var rig = new Rig();
    rig.Cover("independent:iron-stairs-up", "free");
    Block snowed = rig.Cover("independent:iron-stairs-up", "snow");

    Assert.Equal("independent:iron-stairs-up-snow", rig.Load(snowed));
  }

  // Fails when a block that vanilla itself melts is taken too.
  [Fact]
  public void A_block_with_snow_variants_of_its_own_is_left() {
    using var rig = new Rig();
    Block bare = rig.Cover("game:sapling", "free");
    Block snowed = rig.Cover("game:sapling", "snow");
    snowed.OnLoaded(rig.World.Api);
    Assert.Same(bare, snowed.notSnowCovered);

    Assert.Equal("game:sapling-snow", rig.Load(snowed));
  }

  // Fails when the cover is not read: a cover other than snow is then bared.
  [Fact]
  public void A_cover_other_than_snow_is_left() {
    using var rig = new Rig();
    rig.Cover("game:beam-plane-oak", "free");
    Block mossy = rig.Cover("game:beam-plane-oak", "moss");

    Assert.Equal("game:beam-plane-oak-moss", rig.Load(mossy));
  }

  // Fails when a block without an entity is taken.
  [Fact]
  public void A_snowed_block_without_an_entity_has_no_bare_variant_to_take() {
    using var rig = new Rig();
    rig.Cover("game:wall-plane-oak", "free", null);
    Block snowed = rig.Cover("game:wall-plane-oak", "snow", null);

    Assert.Null(SnowCoverPatch.BareOfStuckSnow(snowed, rig.World.Api));
  }

  // Fails when the bare variant is not asked for its entity.
  [Fact]
  public void A_bare_variant_with_another_entity_is_not_taken() {
    using var rig = new Rig();
    rig.Cover("game:beam-plane-oak", "free", "test.Other");
    Block snowed = rig.Cover("game:beam-plane-oak", "snow");

    Assert.Equal("game:beam-plane-oak-snow", rig.Load(snowed));
  }

  // Fails when the tick swaps every noted cell without reading what stands there, or drops no cell
  // it has seen to.
  [Fact]
  public void A_cell_that_changed_or_left_before_the_tick_is_left() {
    using var rig = new Rig();
    rig.Cover("game:beam-plane-oak", "free");
    Block snowed = rig.Cover("game:beam-plane-oak", "snow");
    Block wall = TestBlocks.Configure(new Block(), "game:wall", 900);
    rig.World.Place(Pos, snowed, rig.Holder);
    rig.Start();

    rig.LoadColumn();
    rig.World.UnloadChunkAt(Pos);
    rig.Tick();
    rig.World.LoadChunkAt(Pos);
    rig.Tick();
    Assert.Equal(
      "game:beam-plane-oak-snow",
      rig.World.GetBlock(Pos).Code.ToString()
    );

    rig.LoadColumn();
    rig.World.Place(Pos, wall);
    rig.Tick();
    Assert.Equal("game:wall", rig.World.GetBlock(Pos).Code.ToString());

    rig.World.Place(Pos, snowed, rig.Holder);
    rig.LoadColumn();
    rig.Tick();
    Assert.Equal(
      "game:beam-plane-oak-free",
      rig.World.GetBlock(Pos).Code.ToString()
    );
  }
}
