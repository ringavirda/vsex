using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;

namespace IronIndustryExpanded.BlockNetworkPipe;

/// <summary>iiex's cast pipe tier: the six cast forms (straight, bend, T, corner, X, junction box), placed by hand assembly, authored by the shared <see cref="BlockPipe.SetSegments"/> factory.</summary>
public class CastPipeDefinitions : IExBlockDefProvider {
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      .. BlockPipe
        .SetSegments(domain, BlockPipe.CastTier)
        .Select(d =>
          d.Class<BlockPipeSegment>()
            .EntityClass<BlockEntityPipeSegment>()
            .HandAssembly("game:wrench-*", "iiex:bolt", 2, "iiex:pipecap-cast")
        ),
      .. Passthroughs(domain),
    ];

  private static IEnumerable<ExBlockDef> Passthroughs(string domain) {
    List<ExBlockDef> defs =
    [
      .. BlockPipePassthrough
        .Passthroughs(domain, BlockPipe.CastTier)
        .Select(d => d.HandAssembly("game:wrench-*", "iiex:bolt", 2)),
    ];
    return [.. defs, BandedPassthrough.Of(domain, BlockPipe.CastTier, defs[0])];
  }
}
