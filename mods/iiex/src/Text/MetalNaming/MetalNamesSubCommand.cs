using System.Linq;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Text.MetalNaming;

/// <summary>
/// Attaches <c>.exmod metalnames [vanilla|period]</c> to the shared <c>.exmod</c> root: shows or sets how iron and steel
/// things are named, persisted through <see cref="ExPreferences"/>. Client-only.
/// </summary>
[SubCommandRegister(Side = EnumAppSide.Client)]
internal sealed class MetalNamesSubCommand : IExSubCommand {
  public string ParentName => "exmod";

  public void Register(ICoreAPI api, Mod mod, IChatCommand parent) {
    var capi = (ICoreClientAPI)api;
    var pref =
      ExPreferences.Find(MetalNamesPreference.KeyName)
      ?? new MetalNamesPreference();

    parent
      .BeginSubCommand(pref.Key)
      .WithDescription(Lang.Get("iiex:command-metalnames-desc"))
      .WithArgs(capi.ChatCommands.Parsers.OptionalWord("value"))
      .HandleWith(args => Dispatch(capi, pref, args[0] as string))
      .EndSubCommand();
  }

  /// <summary>The command's logic with fluent arg parsing stripped, callable directly by a test.</summary>
  internal static TextCommandResult Dispatch(
    ICoreClientAPI api,
    IExPreference pref,
    string? rawWord
  ) {
    string uid = api.World.Player.PlayerUID;
    string? word = rawWord?.ToLowerInvariant();
    string label = Lang.Get("iiex:pref-metalnames-label");

    if (string.IsNullOrEmpty(word))
      return TextCommandResult.Success(
        Lang.Get(
          "exlib:command-pref-current",
          label,
          ValueLabel(ExPreferences.GetForPlayer(uid, pref.Key))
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

    string previous = ExPreferences.GetForPlayer(uid, pref.Key);
    ExPreferences.SetForPlayer(uid, pref.Key, word);
    if (previous != word)
      MetalNamesPreference.RebuildHandbook(api);

    return TextCommandResult.Success(
      Lang.Get("exlib:command-pref-set", label, ValueLabel(word))
    );
  }

  private static string ValueLabel(string value) =>
    Lang.Get("iiex:pref-metalnames-" + value);
}
