using System.Collections.Generic;
using ExpandedLib.Registries;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Text.MetalNaming;

/// <summary>
/// Whether iron and steel things read as the game names them (<c>vanilla</c>: "Iron plate", "Steel pickaxe") or by
/// their period names (<c>period</c>: "Wrought iron plate", "Shear steel pickaxe"), for the game's items and ours
/// alike. The period names are <c>assets/iiex/config/metalnames/&lt;language&gt;.json</c>.
/// </summary>
[PreferenceRegister]
internal sealed class MetalNamesPreference : IExPreference {
  public const string KeyName = "metalnames";

  /// <summary>The client the names are read through; set when the client side starts.</summary>
  public static ICoreClientAPI? Api { get; set; }

  public string Key => KeyName;

  public IReadOnlyList<string> Options { get; } = ["vanilla", "period"];

  public string Default => "vanilla";

  public void Apply(string value) {
    if (Api is not { } capi)
      return;

    string locale = Lang.CurrentLocale;
    if (
      !Lang.AvailableLanguages.TryGetValue(
        locale,
        out ITranslationService? service
      )
    )
      return;

    Dictionary<string, string>? set =
      value == "period" ? Read(capi, locale) : null;
    if (set == null)
      MetalNames.Restore(service);
    else
      MetalNames.Apply(
        service,
        set,
        text => capi.Logger.Warning("[iiex] " + text)
      );
  }

  /// <summary>Rebuilds the survival handbook's pages so their titles and search text read the names now in the service.
  /// Does nothing when the handbook is not there.</summary>
  public static void RebuildHandbook(ICoreClientAPI capi) {
    try {
      var handbook = capi.ModLoader.GetModSystem<ModSystemSurvivalHandbook>();
      object? dialog =
        handbook == null
          ? null
          : Traverse.Create(handbook).Field("dialog").GetValue();
      if (dialog != null)
        Traverse.Create(dialog).Method("loadEntries").GetValue();
    } catch {
      // A display refresh must not break the command.
    }
  }

  private static Dictionary<string, string>? Read(
    ICoreClientAPI capi,
    string locale
  ) =>
    capi
      .Assets.TryGet(
        new AssetLocation("iiex", "config/metalnames/" + locale + ".json")
      )
      ?.ToObject<Dictionary<string, string>>();
}
