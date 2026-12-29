using ExpandedLib.Events;
using Vintagestory.API.Server;

namespace ExpandedLib.DevTools;

/// <summary>Writes the hand-assembly gestures of the event hub into the recording of the player who did them;
/// nothing when that player is not recording.</summary>
internal static class ExlibRecordingGestures {
  /// <summary>Subscribes to the hub, once however often it is called.</summary>
  public static void Listen() {
    ExEvents.HandAssembly -= Write;
    ExEvents.HandAssembly += Write;
  }

  private static void Write(HandAssemblyGesture done) {
    if (
      done.Player is IServerPlayer player
      && done.World.Api.ModLoader.GetModSystem<PlayRecorderModSystem>()
        is { } recorder
    )
      recorder.Assembled(
        player,
        done.Gesture,
        done.Cell,
        done.Code,
        done.Refusal ?? "ok"
      );
  }
}
