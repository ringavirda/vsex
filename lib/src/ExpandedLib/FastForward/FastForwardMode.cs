using System;
using System.Collections.Concurrent;
using System.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.FastForwarding;

/// <summary>How a production machine takes part in the fast-forward of the game time its real ticks did not cover.</summary>
public enum FastForwardMode {
  /// <summary>The machine is a member of its group: held while the group replays, stepped by the replay, frozen with the group. The default, but for a mod compiled against an exlib older than 0.9.0.</summary>
  Replay,

  /// <summary>The machine is no member of any group and keeps the span its own process measures from the calendar.</summary>
  Off,

  /// <summary>The machine is no member of any group and works only on the seconds its real ticks cover, at the calendar's speed: nothing for the time before its chunk loaded or for a jump of the calendar. It keeps no stamp and saves no key. The default of a mod compiled against an exlib older than 0.9.0.</summary>
  Loaded,
}

internal static class FastForwardModes {
  // exlib's AssemblyVersion is major.minor.0.0.
  private static readonly Version FirstWithReplay = new(0, 9, 0, 0);

  private static readonly ConcurrentDictionary<Type, bool> OlderTypes = [];

  /// <summary>The mode a block declares in its <c>fastForward</c> attribute, <c>"replay"</c>, <c>"off"</c> or <c>"loaded"</c>; absent or unrecognised, <see cref="FastForwardMode.Loaded"/> when <paramref name="predatesReplay"/> and <see cref="FastForwardMode.Replay"/> otherwise.</summary>
  internal static FastForwardMode Of(Block? block, bool predatesReplay) =>
    block?.Attributes?["fastForward"]?.AsString() switch {
      "replay" => FastForwardMode.Replay,
      "off" => FastForwardMode.Off,
      "loaded" => FastForwardMode.Loaded,
      _ => predatesReplay
        ? FastForwardMode.Loaded
        : FastForwardMode.Replay,
    };

  /// <summary>Whether the assembly of <paramref name="machine"/> was compiled against an exlib older than 0.9.0, which had no replay; false for one that references no exlib. The references are read once per type.</summary>
  internal static bool PredatesReplay(Type machine) =>
    OlderTypes.GetOrAdd(
      machine,
      static type =>
        type.Assembly.GetReferencedAssemblies()
          .Any(r =>
            r.Name == typeof(FastForwardModes).Assembly.GetName().Name
            && r.Version < FirstWithReplay
          )
    );
}
