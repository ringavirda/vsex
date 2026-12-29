using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>A world holding a machine's blocktypes beside the main shafts', each defined from its code-first
/// definition with its shape rotation, for the face test that picks the lip half a port draws.</summary>
internal static class PortLips {
  /// <summary>A world with every variant of <paramref name="machine"/> defined, and of the cast iron shafts unless
  /// <paramref name="shafts"/> is false.</summary>
  internal static TestWorld World(
    IEnumerable<ExBlockDef> machine,
    bool shafts = true
  ) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in shafts
        ? machine.Concat(BlockCastIronShaft.Definitions("iiex"))
        : machine
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  /// <summary>The defined blocktype <paramref name="code"/>.</summary>
  internal static Block Block(TestWorld world, string code) =>
    world.World.GetBlock(new AssetLocation(code));

  /// <summary>Turns <paramref name="block"/>'s shape a further 180 degrees about Y, in place, as a variant placed
  /// the other way round would carry it.</summary>
  internal static Block Turned(Block block) {
    block.Shape.rotateY = (block.Shape.rotateY + 180) % 360;
    return block;
  }

  /// <summary><paramref name="paths"/> as a construction stage hands them to the animator, each with its
  /// <c>/*</c> suffix.</summary>
  internal static string[] Staged(IEnumerable<string> paths) =>
    [.. paths.Select(p => p + "/*")];
}
