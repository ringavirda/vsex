using System.Collections.Generic;
using ExpandedLib.Definitions;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Probes;

/// <summary>The flow probe: a creative-only lower slab whose entity draws flowing water on top and a
/// scrolling belt on its south side. No recipe makes it.</summary>
public class FlowProbeDefinitions : IExBlockDefProvider {
  /// <summary>The probe's code.</summary>
  public const string Code = "flowprobe";

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, Code, "probe/flowprobe")
        .EntityClass<BlockEntityFlowProbe>()
        .Material(EnumBlockMaterial.Wood)
        .Shape("game:block/basic/slab/slab-down")
        .Texture("all", "game:block/wood/planks/oak1")
        .CollisionBox(0f, 0f, 0f, 1f, 0.5f, 1f)
        .SelectionBox(0f, 0f, 0f, 1f, 0.5f, 1f)
        .SideSolid(new { all = false, down = true })
        .SideOpaque(new { all = false, down = true })
        .LightAbsorption(0)
        .MaxStackSize(1)
        .CreativeTab(domain, "*"),
    ];
}
