using System.Linq;
using ExpandedLib.Motion;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Registries;

/// <summary>
/// Attaches <c>.exmod motionpause [0|16|32|48|64|96|128]</c> to the shared <c>.exmod</c> root: shows or sets how far
/// away, in blocks, the moving parts of machines stand still, persisted through <see cref="ExPreferences"/>. Client-only.
/// </summary>
[SubCommandRegister(Side = EnumAppSide.Client)]
internal sealed class MotionPauseSubCommand : IExSubCommand {
  public string ParentName => "exmod";

  public void Register(ICoreAPI api, Mod mod, IChatCommand parent) {
    var capi = (ICoreClientAPI)api;
    var pref = ExPreferences.Find("motionpause") ?? new MotionPausePreference();

    parent
      .BeginSubCommand(pref.Key)
      .WithDescription(Lang.Get("exlib:command-motionpause-desc"))
      .WithArgs(capi.ChatCommands.Parsers.OptionalWord("value"))
      .HandleWith(args =>
        Dispatch(capi.World.Player.PlayerUID, pref, args[0] as string)
      )
      .EndSubCommand();
  }

  /// <summary>The command's logic with fluent arg parsing stripped, callable directly by a test.</summary>
  internal static TextCommandResult Dispatch(
    string playerUid,
    IExPreference pref,
    string? rawWord
  ) {
    string? word = rawWord?.ToLowerInvariant();
    string label = Lang.Get("exlib:pref-motionpause-label");

    if (string.IsNullOrEmpty(word))
      return TextCommandResult.Success(
        Lang.Get(
          "exlib:command-pref-current",
          label,
          Shown(ExPreferences.GetForPlayer(playerUid, pref.Key))
        )
      );

    if (!pref.Options.Contains(word))
      return TextCommandResult.Error(
        Lang.Get(
          "exlib:command-pref-invalid",
          word,
          label,
          string.Join(", ", pref.Options)
        )
      );

    ExPreferences.SetForPlayer(playerUid, pref.Key, word);
    return TextCommandResult.Success(
      Lang.Get("exlib:command-pref-set", label, Shown(word))
    );
  }

  private static string Shown(string value) =>
    value == "0"
      ? Lang.Get("exlib:pref-motionpause-never")
      : Lang.Get("exlib:pref-motionpause-blocks", value);
}
