using Vintagestory.API.Common;

namespace ExpandedLib.FastForwarding;

/// <summary>How a production machine takes part in the fast-forward of the game time its real ticks did not cover.</summary>
public enum FastForwardMode {
  /// <summary>The machine is a member of its group: held while the group replays, stepped by the replay, frozen with the group. The default.</summary>
  Replay,

  /// <summary>The machine is no member of any group and keeps the span its own process measures from the calendar.</summary>
  Off,

  /// <summary>The machine is no member of any group and works only on the seconds its real ticks cover, at the calendar's speed: nothing for the time before its chunk loaded or for a jump of the calendar. It keeps no stamp and saves no key.</summary>
  Loaded,
}

internal static class FastForwardModes {
  /// <summary>The mode a block declares in its <c>fastForward</c> attribute, <c>"replay"</c>, <c>"off"</c> or <c>"loaded"</c>; absent or unrecognised, <see cref="FastForwardMode.Loaded"/> for a block of ppex or smex and <see cref="FastForwardMode.Replay"/> for any other.</summary>
  internal static FastForwardMode Of(Block? block) =>
    block?.Attributes?["fastForward"]?.AsString() switch {
      "replay" => FastForwardMode.Replay,
      "off" => FastForwardMode.Off,
      "loaded" => FastForwardMode.Loaded,
      _ => block?.Code?.Domain is "ppex" or "smex"
        ? FastForwardMode.Loaded
        : FastForwardMode.Replay,
    };
}
