using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Events;

/// <summary>One hand-assembly gesture the server answered.</summary>
/// <param name="World">The server world it was done in.</param>
/// <param name="Player">The player who did it.</param>
/// <param name="Gesture">fix, takeoff, fit, cap, captakeoff or key.</param>
/// <param name="Cell">The cell it was done at.</param>
/// <param name="Code">The code of the part it was done with; null for none.</param>
/// <param name="Refusal">The refusal it got; null when it was done.</param>
internal readonly record struct HandAssemblyGesture(
  IWorldAccessor World,
  IPlayer Player,
  string Gesture,
  BlockPos Cell,
  string? Code,
  string? Refusal
);

/// <summary>What core tells a listener. The events are process-wide, so a handler reads the world off what was raised.
/// Handlers run on the raising thread.</summary>
internal static class ExEvents {
  /// <summary>Raised on the server after each hand-assembly gesture, done or refused.</summary>
  public static event Action<HandAssemblyGesture>? HandAssembly;

  public static void Raise(HandAssemblyGesture gesture) =>
    HandAssembly?.Invoke(gesture);

  /// <summary>The handlers now subscribed.</summary>
  public static IReadOnlyList<Delegate> Subscribers() =>
    HandAssembly?.GetInvocationList() ?? [];
}
