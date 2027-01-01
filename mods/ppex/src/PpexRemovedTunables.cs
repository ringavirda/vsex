using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using ExpandedLib.Config;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace PipesAndPowerExpanded;

/// <summary>
/// Pipe tunables a ppex config file can hold that <see cref="PpexConfig"/> does not carry. The pipe
/// network and the machines read exlib's copies, in the <c>exlib.industry</c> section of
/// <c>ModConfig/ex_values.json</c>, which iiex shares, so a value tuned in ppex's config has no
/// effect.
/// </summary>
public static class PpexRemovedTunables {
  /// <summary>Each removed key with the default it had in ppex, which equals exlib's default.</summary>
  public static readonly IReadOnlyList<(string Key, float Default)> Keys =
  [
    ("LitresPerPipe", 30f),
    ("GasLeakRate", 8f),
    ("LiquidLeakRate", 10f),
    ("EvaporationLitresPerDay", 50f),
    ("PipeOverpressureSeconds", 30f),
  ];

  /// <summary>
  /// Logs one Notification for each removed key that ppex's config holds at a value other than its
  /// default, naming the key, the value and exlib's section, and drops all removed keys from the
  /// <c>ppex</c> section of <see cref="PpexValues.ConfigFileName"/>. While that section is absent the
  /// first legacy flat file folds into it. Logs nothing for a key that is absent. Server side only.
  /// </summary>
  /// <remarks>Call before <see cref="PpexValues.Load"/>, which writes the section to disk.</remarks>
  public static void Report(ICoreAPI api) {
    if (api.Side != EnumAppSide.Server)
      return;
    var doc = ExConfigDocument.ForFile(api, PpexValues.ConfigFileName);
    doc.FoldLegacy(
      "ppex",
      typeof(PpexConfig)
        .GetCustomAttribute<ExConfigRegisterAttribute>()
        ?.LegacyFileNames
        ?? []
    );
    if (doc.GetSection<JObject>("ppex") is not { } held)
      return;

    foreach ((string key, float def) in Keys) {
      JToken? value = held.GetValue(key, StringComparison.OrdinalIgnoreCase);
      if (value == null || IsDefault(value, def))
        continue;
      api.Logger.Notification(
        "[ppex] Config value {0} = {1} is not read from ppex's config; the pipe network reads "
          + "{0} from the exlib.industry section of {2}.",
        key,
        value is JValue v
          ? Convert.ToString(v.Value, CultureInfo.InvariantCulture)
          : value.ToString(),
        PpexValues.ConfigFileName
      );
    }
    doc.RemoveKeys("ppex", Keys.Select(k => k.Key));
  }

  private static bool IsDefault(JToken value, float def) =>
    value.Type is JTokenType.Float or JTokenType.Integer
    && (float)value.Value<double>() == def;
}
