using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

namespace IronIndustryExpanded.Networks.Pipes.Segments;

/// <summary>iiex's riveted pipe tier: segments and wall passthroughs built from exlib's shared factories.</summary>
public class RivetedPipeDefinitions : IExBlockDefProvider {
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      .. BlockPipe
        .SetSegments(domain, BlockPipe.RivetedTier)
        .Select(d =>
          d.Class<BlockPipeSegment>()
            .EntityClass<BlockEntityPipeSegment>()
            .HandAssembly(
              "game:wrench-*",
              "iiex:bolt",
              1,
              $"{domain}:{PipeCapItemDefinitions.RivetedCode}"
            )
        ),
      .. Passthroughs(domain),
    ];

  private static IEnumerable<ExBlockDef> Passthroughs(string domain) {
    List<ExBlockDef> defs =
    [
      .. BlockPipePassthrough
        .Passthroughs(domain, BlockPipe.RivetedTier)
        .Select(d =>
          d.HandAssembly("game:wrench-*", "iiex:bolt", 1)
            .Behavior<BlockBehaviorCoursePassthrough>()
        ),
    ];
    return
    [
      .. defs,
      BandedPassthrough.Of(domain, BlockPipe.RivetedTier, defs[0]),
    ];
  }
}
