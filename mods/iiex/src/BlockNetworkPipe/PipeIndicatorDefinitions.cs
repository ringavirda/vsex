using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe;

/// <summary>The pipe indicator: a single-cell fitting that reads pressure, temperature and flow.</summary>
public class PipeIndicatorDefinitions : IExBlockDefProvider {
  /// <summary>The clip names the shapes carry frames for: the two readings, then the cock.</summary>
  public static readonly string[] Clips =
  [
    "pressure",
    "temperature",
    "cockshut",
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Indicator(domain, BlockPipe.CastTier)];

  private static ExBlockDef Indicator(string domain, string tier) {
    string s = $"{domain}:pipe/{tier}/indicator";
    ExBlockDef def = ExBlockDef
      .Create(domain, "pipe", $"pipe/{tier}/indicator")
      .Class<BlockIndicator>()
      .EntityClass<BlockEntityIndicator>()
      .HandAssembly("game:wrench-*", "iiex:bolt", 2, "iiex:pipecap-cast")
      .EntityBehavior("Animatable")
      .Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .MaxStackSize(8)
      .CreativeTab("general", $"*-{tier}-indicator-ns-u")
      .CreativeTab(domain, $"*-{tier}-indicator-ns-u")
      .Handbook($"pipe-{tier}-indicator-*")
      .Behavior("Lockable")
      .RenderPass("OpaqueNoCull")
      .FaceCullMode("NeverCull")
      .LightAbsorption(0)
      .SideSolid(false)
      .SideOpaque(false)
      .VariantGroup("tier", tier)
      .VariantGroup("type", "indicator")
      .VariantGroup("orientation", "ns", "we", "ud")
      .VariantGroup("turn", "u", "d", "n", "s", "e", "w")
      .NetworkOriented()
      .SkipVariants(
        PipeTurns.Skipped(
          [.. Orientations.Select(o => o.Orientation)],
          PipeTurns.Indicator
        )
      )
      .Layout("iiex:pipe/indicator");
    foreach (var (orientation, rotX, rotY) in Orientations)
      foreach (string turn in PipeTurns.Indicator(orientation)) {
        int rotZ = PipeTurns.Angle(rotX, rotY, new Vec3i(0, 1, 0), turn);
        def.ShapeByType(
          $"*-{tier}-indicator-{orientation}-{turn}",
          s,
          rotateX: rotX == 0 ? null : rotX,
          rotateY: rotY == 0 ? null : rotY,
          rotateZ: rotZ == 0 ? null : rotZ
        );
      }
    return def;
  }

  /// <summary>Each orientation token with its shape's rotation about X and Y.</summary>
  private static readonly (
    string Orientation,
    int RotX,
    int RotY
  )[] Orientations = [("ns", 0, 0), ("we", 0, 90), ("ud", 90, 0)];
}
