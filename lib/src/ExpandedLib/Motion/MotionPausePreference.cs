using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using ExpandedLib.Registries;

namespace ExpandedLib.Motion;

/// <summary>How far from the player, in blocks, the moving parts of machines stand still; 0 for never. Read by
/// <see cref="MotionView.Paused"/> when it is asked.</summary>
[PreferenceRegister]
[EditorBrowsable(EditorBrowsableState.Never)]
internal sealed class MotionPausePreference : IExPreference {
  private const string Name = "motionpause";
  private const int DefaultBlocks = 0;

  public string Key => Name;

  public IReadOnlyList<string> Options { get; } =
  ["0", "16", "32", "48", "64", "96", "128"];

  public string Default => "0";

  public void Apply(string value) { }

  /// <summary>The distance a player has chosen, in blocks.</summary>
  internal static int BlocksFor(string playerUid) =>
    int.TryParse(
      ExPreferences.GetForPlayer(playerUid, Name),
      NumberStyles.None,
      CultureInfo.InvariantCulture,
      out int blocks
    )
      ? blocks
      : DefaultBlocks;
}
