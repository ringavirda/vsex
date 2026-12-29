using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>One megablock part placed by a player through its own placement.</summary>
internal static class PlacedPart {
  private static readonly BlockPos Origin = new(64, 64, 64);

  /// <summary><paramref name="part"/> and, for a drawn puddling part, its mirrored hand: the blocks a placement of
  /// it looks up.</summary>
  public static IEnumerable<ExBlockDef> Hands(ExBlockDef part) {
    var mirror = (string?)
      part.ToJson()
        .SelectToken(
          "behaviors[?(@.name == 'ExSideChoice')].properties.mirror"
        );
    return PuddlingMirrorDefinitions
      .Definitions("iiex")
      .Where(m =>
        (string?)m.ToJson().SelectToken("variantgroups[0].states[0]") == mirror
      )
      .Prepend(part);
  }

  /// <summary>A world that knows <paramref name="part"/> in its <see cref="Hands"/> and the filler.</summary>
  public static TestWorld Stand(ExBlockDef part) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    ExBlockDef[] defs =
    [
      ExDefinitions
        .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
        .Single(),
      .. Hands(part),
    ];
    foreach (ExBlockDef def in defs)
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  /// <summary>Places <paramref name="code"/> as a player standing <paramref name="dx"/>, <paramref name="dz"/>
  /// blocks off it.</summary>
  /// <returns>The principal's cell.</returns>
  public static BlockPos Place(TestWorld world, string code, int dx, int dz) {
    Block block = world.World.GetBlock(new AssetLocation(code));
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Origin.X + 0.5 + dx,
      Origin.Y + 0.5,
      Origin.Z + 0.5 + dz
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = Origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    return Origin.Copy();
  }
}
