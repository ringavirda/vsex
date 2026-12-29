using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Heat;

/// <summary>What the world around a hot body reads.</summary>
internal static class Surroundings {
  /// <summary>The climate's temperature (C) at <paramref name="pos"/> now, or <paramref name="fallback"/> where
  /// there is no accessor or no climate.</summary>
  public static float Ambient(
    IBlockAccessor? accessor,
    BlockPos pos,
    float fallback
  ) =>
    accessor?.GetClimateAt(pos, EnumGetClimateMode.NowValues)?.Temperature
    ?? fallback;
}
