using ExpandedLib.Rendering;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Motion;

/// <summary>The glow of a work piece a machine carries, from its stack's temperature. Keep one for each carried
/// piece and hand <see cref="Of"/> to <see cref="MotionAttachment.Glow"/>.</summary>
public sealed class MotionHeat {
  // The game cools a stack in steps of 1/150 hour.
  private const double CoolingStepsPerHour = 150.0;

  // What the temperature was last read from, and what it read, C.
  private (ItemStack?, float, long) _from;
  private float _tempC;

  /// <summary>The glow of <paramref name="piece"/> now. Allocates only when the stack, its stored temperature or the
  /// game's cooling step has changed, or while it glows.</summary>
  /// <param name="world">The world whose calendar the stack cools by.</param>
  /// <param name="piece">The carried stack, or null.</param>
  /// <returns>A glow of level 0 with <see cref="MotionGlow.WorkTempC"/>, or null with no piece, a piece that was never
  /// heated or one under the glow.</returns>
  public MotionGlow? Of(IWorldAccessor world, ItemStack? piece) {
    if (piece?.Attributes["temperature"] is not ITreeAttribute heat)
      return null;
    // GetTemperature allocates on every call.
    var from = (
      piece,
      heat.GetFloat("temperature"),
      (long)(world.Calendar.TotalHours * CoolingStepsPerHour)
    );
    if (from != _from) {
      _from = from;
      _tempC = piece.Collectible.GetTemperature(world, piece);
    }
    return HeatGlow.Vertex(_tempC) > 0
      ? new MotionGlow(0) { WorkTempC = _tempC }
      : null;
  }
}
