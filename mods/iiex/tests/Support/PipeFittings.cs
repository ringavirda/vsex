using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;

namespace IronIndustryExpanded.Tests;

/// <summary>Real fitting blocks from the iiex (cast) pipe tier, for fixtures that must satisfy a
/// machine's multiblock layout. A generic <c>PipeTestWorld.MakePipe</c> wears
/// <c>iiex:pipe-riveted-straight-*</c>, not <c>iiex:pipe-cast-passthrough-*</c>.</summary>
public static class PipeFittings {
  /// <summary>A pipe passthrough: the brick-cased segment that carries a line through a structure wall.</summary>
  public static BlockPipePassthrough Passthrough(
    int id,
    string orientation = "ns"
  ) =>
    (BlockPipePassthrough)Primed(
      TestBlocks.Configure(
        new BlockPipePassthrough(),
        $"iiex:pipe-cast-passthrough-fire-{orientation}",
        id,
        ("tier", "cast"),
        ("type", "passthrough"),
        ("orientation", orientation)
      ),
      "passthrough",
      orientation
    );

  /// <summary>A passthrough bend: a cased elbow, open on top for a chimney in its <c>u*</c> forms.</summary>
  public static BlockPipePassthrough PassthroughBend(
    int id,
    string orientation
  ) =>
    (BlockPipePassthrough)Primed(
      TestBlocks.Configure(
        new BlockPipePassthrough(),
        $"iiex:pipe-cast-passthroughbend-fire-{orientation}",
        id,
        ("tier", "cast"),
        ("type", "passthroughbend"),
        ("orientation", orientation)
      ),
      "passthroughbend",
      orientation
    );

  // OnLoaded parses these off variants but is skipped headlessly; sets Type/Orientation directly,
  // matching PipeTestWorld.MakePipe.
  private static BlockNetworkNode Primed(
    BlockNetworkNode block,
    string type,
    string orientation
  ) {
    block.SetNetworkTypeForTest(type);
    block.ApplyOrientationForTest(orientation);
    return block;
  }
}
