using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// Code-first blocktypes of the puddling furnace's stack foot: the brick of a foot cell with the irons it
/// has been fitted with and its lining, one block for each kind, side, fit state and brick.
/// </summary>
public class StackFootDefinitions : IExBlockDefProvider {
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Foot(domain)];

  private static ExBlockDef Foot(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/casing")
      .Class<BlockStackFoot>()
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(64)
      .Resistance(2.5f)
      .SolidNonOpaque()
      .LightAbsorption(99)
      .Texture("buff1", "iiex:block/furnace/refractorybuff1")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .VariantGroup(
        "type",
        [
          .. StackFoot.Kinds.Select(k => k.Code),
          .. StackFoot.LinedKinds.Select(k => k + StackFoot.LinedSuffix),
        ]
      )
      .SideVariant()
      .VariantGroup("fit", FurnaceCasing.Fits)
      .VariantGroup("brick", StackFoot.Bricks);
    (string Code, FurnaceCasing.Kind Kind, bool Lined)[] types =
    [
      .. StackFoot.Kinds.Select(k => (k.Code, k, false)),
      .. StackFoot.LinedKinds.Select(k =>
        (k + StackFoot.LinedSuffix, StackFoot.KindOf(k), true)
      ),
    ];
    def = def.SkipVariants([
      .. types.SelectMany(t =>
        FurnaceCasing
          .Fits.Except(t.Kind.ReachableFits)
          .Select(fit => $"*-{t.Code}-*-{fit}-*")
      ),
      .. types.SelectMany(t =>
        StackFoot
          .Bricks.Where(brick =>
            !StackFoot.Turns(t.Kind.Code, brick)
            || t.Lined
              && (
                BandedBrick.RefractoryBricks.Contains(brick)
                || t.Kind.Code == "stackfoot" && brick != "fire"
              )
          )
          .Select(brick => $"*-{t.Code}-*-{brick}")
      ),
    ]);
    foreach (string brick in StackFoot.Bricks) {
      // Fire brick under its irons is drawn buff, as a refractory brick is.
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(
          brick == "fire" || BandedBrick.RefractoryBricks.Contains(brick)
            ? "tier1"
            : brick
        );
      def = def.TextureByType($"*-{brick}", "common", baseTexture, overlays)
        .TextureByType($"*-{brick}", "mainmaterial", baseTexture, overlays);
    }
    foreach ((string code, FurnaceCasing.Kind kind, bool lined) in types)
      foreach (string side in BandedBrick.Sides)
        foreach (string fit in FurnaceCasing.Fits) {
          var shape = new JObject {
            ["base"] = $"{domain}:furnace/{code}",
            ["rotateY"] = ExOrientation.AngleFromSide(side),
          };
          if (kind.ShownAt(fit) is { } shown)
            shape["selectiveElements"] = new JArray(
              (lined ? [.. shown, "Lining"] : shown).Select(e => e + "/*")
            );
          def = def.RootKeyByType("shapebytype", $"*-{code}-{side}-{fit}-*", shape);
        }
    return def;
  }
}
