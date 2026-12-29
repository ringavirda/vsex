using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The slag slab, stairs and paths on their definitions, whose codes have a dash: the drop and the
/// pick, the wrench's cycle and turn, rotation, both flips, and the snow cover.
/// </summary>
public class SlagFacingTests(SlagFacingWorld shared)
  : IClassFixture<SlagFacingWorld> {
  private static readonly BlockPos Pos = new(64, 16, 64, 0);

  internal static (TestWorld World, ExBlockDef[] Defs) Stand(
    params string[] codes
  ) {
    var world = new TestWorld();
    world.Mods.Add("iiex", "1.0.0", true, "exlib");
    world.RegisterClasses(
      typeof(BlockExStairs).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    // The vanilla classes the definitions name, and vanilla's slab and stairs, so a definition
    // naming them still stands up.
    world
      .RegisterClass("BlockSlabSnowRemove", typeof(BlockSlabSnowRemove))
      .RegisterClass("BlockStairs", typeof(BlockStairs))
      .RegisterClass("WrenchOrientable", typeof(BlockBehaviorWrenchOrientable))
      .RegisterClass("OmniRotatable", typeof(BlockBehaviorOmniRotatable))
      .RegisterClass("BreakSnowFirst", typeof(BlockBehaviorBreakSnowFirst))
      .RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    ExBlockDef[] defs =
    [
      .. SlagBrickDefinitions
        .Definitions("iiex")
        .Concat(SlagPathDefinitions.Definitions("iiex"))
        .Where(d => codes.Contains(d.Code)),
    ];
    // A variant's drops resolve against the blocks already defined: the drop target goes first.
    foreach (ExBlockDef def in defs)
      foreach (
        DefinitionCodes.Registered variant in DefinitionCodes
          .Expand(def)
          .OrderByDescending(v =>
            v.Code.EndsWith("-down-free", StringComparison.Ordinal)
          )
      )
        world.DefineBlock(def, variant);
    return (world, defs);
  }

  private TestWorld World => shared.World;

  // The wrench's cycle under cycleKey as this class's world alone registers it: every other world
  // of the assembly adds to the same process-wide table.
  private SortedSet<AssetLocation>? CycleOf(string cycleKey) {
    BlockBehaviorWrenchOrientable.VariantsByType.Remove(cycleKey);
    foreach (Block block in World.World.Blocks.Where(b => b?.Code != null))
      block.GetBehavior<BlockBehaviorWrenchOrientable>()?.OnLoaded(World.Api);
    return BlockBehaviorWrenchOrientable.VariantsByType.GetValueOrDefault(
      cycleKey
    );
  }

  private Block Block(string code) =>
    World.World.GetBlock(new AssetLocation("iiex", code))
    ?? throw new InvalidOperationException($"iiex:{code} is not defined");

  #region Drop and pick

  // Fails when the slag stairs go back to vanilla's BlockStairs, whose drop and pick look up a code
  // built from the first dash-segment.
  [Theory]
  [InlineData("slag-brickslab-west-snow", "slag-brickslab-down-free")]
  [InlineData(
    "slag-brickstairs-up-east-snow",
    "slag-brickstairs-up-north-free"
  )]
  [InlineData("slag-pathstairs-up-west-free", "slag-pathstairs-up-north-free")]
  public void A_broken_or_picked_block_gives_its_canonical_variant(
    string placed,
    string canonical
  ) {
    Block block = Block(placed);
    World.Place(Pos, block);

    ItemStack[] drops = block.GetDrops(World.World, Pos, null!);
    ItemStack pick = block.OnPickBlock(World.World, Pos);

    Assert.Equal(
      [$"iiex:{canonical}"],
      drops.Select(d => d.Collectible.Code.ToString())
    );
    Assert.Equal($"iiex:{canonical}", pick.Collectible.Code.ToString());
  }

  #endregion

  #region Wrench, rotation and flips

  // Fails when a definition loses its WrenchOrientable behaviour or its baseCode names another
  // cycle.
  [Theory]
  [InlineData("slag-brickslab", "slag-brickslab-*-free", "free")]
  [InlineData("slag-brickstairs", "slag-brickstairs-up-*-snow", "snow")]
  [InlineData("slag-pathstairs", "slag-pathstairs-up-*-free", "free")]
  public void The_wrench_cycles_through_every_facing_of_a_cover(
    string code,
    string cycleKey,
    string cover
  ) {
    ExBlockDef def = shared.Defs.Single(d => d.Code == code);

    SortedSet<AssetLocation>? cycle = CycleOf(cycleKey);

    Assert.True(cycle != null, $"no wrench cycle under {cycleKey}");
    Assert.Equal(
      DefinitionCodes
        .Expand(def)
        .Select(v => "iiex:" + v.Code.Split(':')[^1])
        .Where(c => c.EndsWith("-" + cover, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal),
      cycle!.Select(c => c.ToString()).Order(StringComparer.Ordinal)
    );
  }

  // Fails when a snowed variant's behaviorsByType leaves out WrenchOrientable, which it replaces
  // the behaviors list with.
  [Theory]
  [InlineData("slag-pathstairs-up-north-snow", "slag-pathstairs-up-south-snow")]
  [InlineData("slag-pathstairs-up-north-free", "slag-pathstairs-up-south-free")]
  [InlineData(
    "slag-brickstairs-up-north-snow",
    "slag-brickstairs-up-south-snow"
  )]
  public void A_wrench_turns_a_block_to_the_next_facing_of_its_cover(
    string from,
    string to
  ) {
    var at = new BlockPos(70, 16, 64, 0);
    World.Place(at, Block(from));
    CycleOf(
      Block(from).GetBehavior<BlockBehaviorWrenchOrientable>()?.BaseCode ?? ""
    );
    var wrench = new ItemWrench();
    ReflectionHelpers.SetField(wrench, "api", World.Api);
    TestPlayer player = World.Player("wrencher");
    player.GameMode = EnumGameMode.Survival;

    object? turned = typeof(ItemWrench)
      .GetMethod(
        "rotate",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Instance
      )!
      .Invoke(
        wrench,
        [player.Entity, new BlockSelection { Position = at }, -1]
      );

    Assert.Equal(true, turned);
    Assert.Equal($"iiex:{to}", World.GetBlock(at).Code.ToString());
  }

  // Fails when the slag slab or stairs go back to vanilla's OmniRotatable or BlockStairs, whose
  // rotation builds the code from the first dash-segment.
  [Theory]
  [InlineData("slag-brickslab-west-free", 90, "slag-brickslab-north-free")]
  [InlineData(
    "slag-brickstairs-up-north-snow",
    90,
    "slag-brickstairs-up-east-snow"
  )]
  [InlineData(
    "slag-pathstairs-up-south-free",
    180,
    "slag-pathstairs-up-north-free"
  )]
  public void A_rotation_turns_the_facing_on_the_whole_code(
    string from,
    int angle,
    string to
  ) {
    Assert.Equal(
      $"iiex:{to}",
      Block(from).GetRotatedBlockCode(angle).ToString()
    );
  }

  // Fails when the slag slab or stairs go back to vanilla's OmniRotatable or BlockStairs, whose
  // flips build the code from the first dash-segment.
  [Theory]
  [InlineData("slag-brickslab-north-free", "Z", "slag-brickslab-south-free")]
  [InlineData(
    "slag-brickstairs-up-east-free",
    "X",
    "slag-brickstairs-up-west-free"
  )]
  [InlineData(
    "slag-pathstairs-up-north-snow",
    "Z",
    "slag-pathstairs-up-south-snow"
  )]
  public void A_horizontal_flip_reverses_the_facing_on_the_whole_code(
    string from,
    string axis,
    string to
  ) {
    Assert.Equal(
      $"iiex:{to}",
      Block(from)
        .GetHorizontallyFlippedBlockCode(Enum.Parse<EnumAxis>(axis))
        .ToString()
    );
  }

  // Fails when the slag slab goes back to vanilla's OmniRotatable, whose vertical flip builds the
  // code from the first dash-segment, or when the stairs, which have no down variant, turn over.
  [Theory]
  [InlineData("slag-brickslab-up-free", "slag-brickslab-down-free")]
  [InlineData(
    "slag-brickstairs-up-north-free",
    "slag-brickstairs-up-north-free"
  )]
  public void A_vertical_flip_turns_the_slab_over_and_keeps_the_stairs(
    string from,
    string to
  ) {
    Assert.Equal(
      $"iiex:{to}",
      Block(from).GetVerticallyFlippedBlockCode().ToString()
    );
  }

  #endregion

  #region Snow cover

  private static readonly string[] Covered =
  [
    "slag-brickslab",
    "slag-brickstairs",
    "slag-path",
    "slag-pathslab",
    "slag-pathstairs",
  ];

  // Every slag block with a cover group, each block's OnLoaded run again once all are registered,
  // as the engine runs it, under exlib's snow cover postfix.
  private static TestWorld Snowable() {
    TestWorld world = Stand(Covered).World;
    foreach (
      Block block in world.World.Blocks.Where(b => b?.Code?.Domain == "iiex")
    )
      block.OnLoaded(world.Api);
    return world;
  }

  private static HarmonyFixture ExlibPatches() =>
    new("exlib", typeof(BlockExStairs).Assembly);

  // Fails when exlib's snow cover postfix builds the codes from the first dash-segment, as
  // vanilla's OnLoaded does: the snowed variant then is none and weather never snows the block.
  [Theory]
  [InlineData("slag-brickslab-north-free", "slag-brickslab-north-snow")]
  [InlineData("slag-brickstairs-up-west-free", "slag-brickstairs-up-west-snow")]
  [InlineData("slag-path-free", "slag-path-snow")]
  [InlineData("slag-pathslab-free", "slag-pathslab-snow")]
  [InlineData("slag-pathstairs-up-east-free", "slag-pathstairs-up-east-snow")]
  public void A_slag_block_snows_to_its_snowed_variant_and_back(
    string free,
    string snowed
  ) {
    using HarmonyFixture fixture = ExlibPatches();
    TestWorld world = Snowable();
    Block bare = world.World.GetBlock(new AssetLocation("iiex", free));
    Block snowy = world.World.GetBlock(new AssetLocation("iiex", snowed));

    Assert.Same(snowy, bare.GetSnowCoveredVariant(Pos, 1));
    Assert.Same(bare, snowy.notSnowCovered);
    Assert.Equal(1f, snowy.snowLevel);
  }

  // Fails when exlib's snow cover postfix builds the free variant from the first dash-segment, or
  // a snowed variant loses BreakSnowFirst: the block then breaks whole.
  [Theory]
  [InlineData("slag-path-snow", "slag-path-free")]
  [InlineData("slag-pathslab-snow", "slag-pathslab-free")]
  [InlineData("slag-pathstairs-up-east-snow", "slag-pathstairs-up-east-free")]
  public void Breaking_a_snowed_slag_path_clears_its_snow(
    string snowed,
    string free
  ) {
    using HarmonyFixture fixture = ExlibPatches();
    TestWorld world = Snowable();
    Block snowy = world.World.GetBlock(new AssetLocation("iiex", snowed));
    world.Place(Pos, snowy);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    snowy.OnBlockBroken(world.World, Pos, player.Player);

    Assert.Equal($"iiex:{free}", world.GetBlock(Pos).Code.ToString());
  }

  #endregion
}

/// <summary>The slag slab, stairs and path stairs definitions stood up in a bare world, shared by every test of the
/// class.</summary>
public sealed class SlagFacingWorld : IDisposable {
  public TestWorld World { get; }
  public ExBlockDef[] Defs { get; }

  public SlagFacingWorld() {
    (World, Defs) = SlagFacingTests.Stand(
      "slag-brickslab",
      "slag-brickstairs",
      "slag-pathstairs"
    );
  }

  public void Dispose() => World.Dispose();
}
