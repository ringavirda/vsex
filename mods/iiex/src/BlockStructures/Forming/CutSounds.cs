using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>The sound the lathe, shaper and drilling machine make while they cut.</summary>
internal static class CutSounds {
  /// <summary>Plays vanilla's metal grinding, the sound its grinding wheel makes on a blade, on the client while <paramref name="tool"/> cuts, once a clip at a
  /// time.</summary>
  /// <param name="tool">The machine; nothing plays on the server or while it is not cutting.</param>
  /// <param name="lastMs">The world time in milliseconds of the last play, kept by the caller.</param>
  public static void Play(BlockEntityMachineTool tool, ref long lastMs) {
    if (tool.Api is { } api && Sounds(tool.IsCutting, api.Side))
      ExSounds.PlayLoop(
        api.World,
        tool.Pos,
        ExSounds.MetalGrinding,
        ref lastMs,
        ExSounds.ClipLengthMs(ExSounds.MetalGrinding),
        0.5f
      );
  }

  /// <summary>Whether a machine sounds its cut: while it cuts, on the client.</summary>
  internal static bool Sounds(bool cutting, EnumAppSide side) =>
    cutting && side == EnumAppSide.Client;
}
