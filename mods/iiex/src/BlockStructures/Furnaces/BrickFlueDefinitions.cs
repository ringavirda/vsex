using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Code-first blocktype of the brick flue, <c>iiex:flue-{type}-{brick}-{orientation}</c>.</summary>
public class BrickFlueDefinitions : IExBlockDefProvider {
  /// <summary>The <c>type</c> state of a flue with two opposite openings.</summary>
  public const string Straight = "straight";

  /// <summary>The <c>orientation</c> state of a flue open below and above.</summary>
  public const string Upright = "ud";

  /// <summary>The common bricks a flue is made of, the types of <c>game:burnedbrick</c>.</summary>
  public static readonly string[] CommonBricks =
  [
    "fire",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
  ];

  /// <summary>Every state of the <c>brick</c> group: <see cref="CommonBricks"/> and the refractory
  /// tiers.</summary>
  public static readonly string[] Bricks =
  [
    .. CommonBricks,
    .. BandedBrick.RefractoryBricks,
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Flue(domain)];

  private static ExBlockDef Flue(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "flue", "flue/straight")
      .Class<BlockBrickFlue>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SideSolid(
        new {
          north = true,
          east = true,
          south = true,
          west = true,
          up = false,
          down = false,
        }
      )
      .SideOpaque(false)
      .LightAbsorption(99)
      .VariantGroup("type", Straight)
      .VariantGroup("brick", Bricks)
      .VariantGroup("orientation", Upright)
      .Shape($"{domain}:furnace/flue-straight-ud")
      .Views(ItemViewKind.Cube)
      .Handbook("flue-*")
      .CreativeCommon("*");
    foreach (string brick in Bricks) {
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(brick);
      def = def.TextureByType($"*-{brick}-*", "brick", baseTexture, overlays);
    }
    return def;
  }
}
