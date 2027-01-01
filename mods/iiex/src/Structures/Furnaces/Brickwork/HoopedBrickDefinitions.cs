using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// Code-first blocktypes of the hooped brick: a brick of the round furnace towers with
/// wrought hoops round the faces that show outside, one block a brick that takes its kind and side
/// from its neighbours, and the lined kind, which stays as placed.
/// </summary>
public class HoopedBrickDefinitions : IExBlockDefProvider {
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hooped(domain), Lined(domain)];

  private static ExBlockDef Common(ExBlockDef def, string[] bricks) {
    def = def.Class<BlockHoopedBrick>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SolidNonOpaque()
      .LightAbsorption(99)
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Views(ItemViewKind.Multicell, new Vec3d(-20, 45, 0))
      .Handbook("hoopedbrick-*");
    foreach (string brick in bricks) {
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(brick);
      def = def.TextureByType($"*-{brick}-*", "front1", baseTexture, overlays);
    }
    return def;
  }

  /// <summary>The lined kind, turned four ways, over the common bricks.</summary>
  private static ExBlockDef Lined(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "hoopedbrick", "furnace/hoopedbricklined"),
        HoopedBrick.CommonBricks
      )
      .VariantGroup("kind", HoopedBrick.LinedKinds)
      .VariantGroup("brick", HoopedBrick.CommonBricks)
      .SideVariant()
      .Texture("lining", "iiex:block/furnace/refractorybuff1");
    foreach (string side in BandedBrick.Sides)
      def = def.ShapeByType(
        $"*-{HoopedBrick.LinedFace}-*-{side}",
        $"{domain}:furnace/hoopedbricklinedface",
        rotateY: ExOrientation.AngleFromSide(side)
      );
    return def;
  }

  private static ExBlockDef Hooped(string domain) {
    ExBlockDef def = Common(
        ExBlockDef.Create(domain, "hoopedbrick", "furnace/hoopedbrick"),
        HoopedBrick.Bricks
      )
      .VariantGroup("kind", HoopedBrick.Kinds)
      .VariantGroup("brick", HoopedBrick.Bricks)
      .SideVariant();
    foreach (string kind in HoopedBrick.Kinds)
      foreach (string side in BandedBrick.Sides)
        def = def.ShapeByType(
          $"*-{kind}-*-{side}",
          $"{domain}:furnace/{ShapeOf(kind)}",
          rotateY: ExOrientation.AngleFromSide(side)
        );
    foreach (string kind in HoopedBrick.Kinds.Where(HoopedBrick.IsThin))
      foreach (string side in BandedBrick.Sides) {
        object[] boxes = BandedBrickDefinitions.TurnedBoxes(side, BoxesOf(kind));
        def = def.RootKeyByType(
            "collisionboxesByType",
            $"*-{kind}-*-{side}",
            boxes
          )
          .RootKeyByType("selectionboxesByType", $"*-{kind}-*-{side}", boxes);
      }
    return def;
  }

  private static string ShapeOf(string kind) =>
    kind switch {
      HoopedBrick.Face => "hoopedbrick",
      HoopedBrick.Corner => "hoopedbrickcorner",
      HoopedBrick.Thin => "hoopedbrickthin",
      HoopedBrick.Plain => "hoopedbrickplain",
      HoopedBrick.ThinPlain => "hoopedbrickthinplain",
      HoopedBrick.ThinCorner => "hoopedbrickcornerthin",
      HoopedBrick.StepCorner => "hoopedbrickcornerstep",
      HoopedBrick.Taper1Corner => "hoopedbrickcornertaper1",
      HoopedBrick.Taper2Corner => "hoopedbrickcornertaper2",
      _ => $"hoopedbrick{kind}",
    };

  private static (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] BoxesOf(string kind) =>
    kind switch {
      HoopedBrick.Step or HoopedBrick.StepCorner =>
        BandedBrickDefinitions.Layers(
          kind == HoopedBrick.StepCorner,
          BandedBrickDefinitions.Steps
        ),
      HoopedBrick.Taper1 or HoopedBrick.Taper1Corner => Lean(
        kind == HoopedBrick.Taper1Corner,
        0f
      ),
      HoopedBrick.Taper2 or HoopedBrick.Taper2Corner => Lean(
        kind == HoopedBrick.Taper2Corner,
        5f
      ),
      HoopedBrick.ThinCorner => ThinCornerBoxes,
      _ => ThinBoxes,
    };

  // A taper course goes in 5 voxels over its height, from `foot` voxels.
  private static (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] Lean(bool corner, float foot) =>
    BandedBrickDefinitions.Layers(
      corner,
      (4, foot),
      (8, foot + 1.25f),
      (12, foot + 2.5f),
      (16, foot + 3.75f)
    );

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinBoxes = [(0f, 0f, 0.4375f, 1f, 1f, 1f)];

  private static readonly (
    float X1,
    float Y1,
    float Z1,
    float X2,
    float Y2,
    float Z2
  )[] ThinCornerBoxes =
  [
    (0f, 0f, 0.5625f, 0.375f, 1f, 1f),
    (0f, 0f, 0.625f, 0.4375f, 1f, 1f),
  ];
}
