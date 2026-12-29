using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Forming;

/// <summary>A mill deck admission: the code a player offers, and the stock item it enters as.</summary>
/// <param name="Offered">Full item code admitted at the deck.</param>
/// <param name="EntersAs">Full item code of the stock the offered item is converted into.</param>
public sealed record FeedstockEntry(string Offered, string EntersAs);

/// <summary>The stock forms and feedstock one catalogue file or one C# contribution declares.</summary>
/// <param name="Schema">Schema version of the declaration.</param>
/// <param name="Forms">The forms declared.</param>
/// <param name="Feedstock">The deck admissions declared.</param>
public sealed record StockFormSet(
  int Schema,
  IReadOnlyList<StockForm> Forms,
  IReadOnlyList<FeedstockEntry> Feedstock
) {
  /// <summary>The schema this parser writes and reads up to.</summary>
  public const int CurrentSchema = SpecSchema.First;

  /// <summary>Reads one <c>config/stockforms</c> file as the catalogue loader does, for a caller that needs its
  /// forms before the catalogue has loaded, as a definition provider. Registers nothing.</summary>
  /// <param name="source">The file's location, <c>&lt;domain&gt;:&lt;path&gt;</c>; a form that names no
  /// <c>item</c> takes <c>&lt;domain&gt;:stock-&lt;name&gt;</c>.</param>
  /// <param name="json">The file's text.</param>
  /// <returns>The forms and feedstock the file declares.</returns>
  /// <exception cref="System.FormatException">The text is not JSON, holds an unknown key or a malformed field;
  /// the message names it.</exception>
  public static StockFormSet Read(string source, string json) =>
    StockFormLoader.Read(source, json);

  /// <summary>Parses one <c>config/stockforms</c> file. Returns false with a human-readable
  /// <paramref name="error"/> naming the malformed field; <paramref name="set"/> is then null.</summary>
  internal static bool TryParse(
    JsonObject? node,
    out StockFormSet? set,
    out string? error
  ) {
    set = null;
    if (node is not { Exists: true }) {
      error = "missing stock form declaration";
      return false;
    }
    if (!SpecSchema.TryRead(node, CurrentSchema, out int schema, out error))
      return false;

    var forms = new List<StockForm>();
    foreach (JsonObject entry in node["forms"].AsArray() ?? []) {
      string name = entry["name"].AsString("");
      if (!BareLowercase(name)) {
        error = $"form name '{name}' must be a bare lowercase string";
        return false;
      }
      var formerNames = new List<string>();
      foreach (JsonObject former in entry["formerNames"].AsArray() ?? []) {
        string formerName = former.AsString("");
        if (!BareLowercase(formerName)) {
          error =
            $"form '{name}': former name '{formerName}' must be a bare lowercase string";
          return false;
        }
        formerNames.Add(formerName);
      }
      float[] dims = new float[4];
      string[] keys = ["baseWidth", "baseThickness", "maxWidth", "baseLength"];
      for (int i = 0; i < keys.Length; i++) {
        dims[i] = entry[keys[i]].AsFloat(0f);
        if (dims[i] <= 0f) {
          error = $"form '{name}': {keys[i]} must be above 0";
          return false;
        }
      }
      float spread = 0f;
      if (entry["spreadExponent"].Exists) {
        if (!IsNumber(entry["spreadExponent"].Token)) {
          error = $"form '{name}': spreadExponent must be a number";
          return false;
        }
        spread = entry["spreadExponent"].AsFloat();
      }
      if (spread < 0f) {
        error = $"form '{name}': spreadExponent must be 0 or more";
        return false;
      }
      var setSpread = new Dictionary<string, float>();
      if (entry["setSpread"].Exists) {
        if (entry["setSpread"].Token is not JObject families) {
          error = $"form '{name}': setSpread must be an object";
          return false;
        }
        foreach (JProperty family in families.Properties()) {
          if (!IsNumber(family.Value)) {
            error =
              $"form '{name}': setSpread '{family.Name}' must be a number";
            return false;
          }
          setSpread[family.Name] = family.Value.Value<float>();
        }
      }
      string[] broadsideOn = [];
      if (entry["broadsideOn"].Exists) {
        if (
          entry["broadsideOn"].Token is not JArray taken
          || taken.Any(family => family.Type != JTokenType.String)
        ) {
          error = $"form '{name}': broadsideOn must be an array of strings";
          return false;
        }
        broadsideOn = [.. taken.Select(family => family.Value<string>()!)];
      }
      if (
        entry["pile"].Exists
        && entry["pile"].Token?.Type != JTokenType.Boolean
      ) {
        error = $"form '{name}': pile must be true or false";
        return false;
      }
      string? item = entry["item"].AsString();
      if (item != null && !item.Contains(':')) {
        error = $"form '{name}': item '{item}' must be a full item code";
        return false;
      }
      string? shape = entry["shape"].AsString();
      string? baseElement = entry["baseElement"].AsString();
      forms.Add(
        new StockForm(
          name,
          dims[0],
          dims[1],
          dims[2],
          dims[3],
          spread,
          string.IsNullOrEmpty(shape) ? null : shape,
          string.IsNullOrEmpty(baseElement) ? null : baseElement,
          [.. formerNames],
          setSpread,
          entry["pile"].AsBool(false),
          broadsideOn,
          item
        )
      );
    }

    var feedstock = new List<FeedstockEntry>();
    foreach (JsonObject entry in node["feedstock"].AsArray() ?? []) {
      string offered = entry["offered"].AsString("");
      string entersAs = entry["entersAs"].AsString("");
      if (!offered.Contains(':') || !entersAs.Contains(':')) {
        error =
          $"feedstock '{offered}' to '{entersAs}': both must be full item codes";
        return false;
      }
      feedstock.Add(new FeedstockEntry(offered, entersAs));
    }

    error = null;
    set = new StockFormSet(schema, forms, feedstock);
    return true;
  }

  private static bool IsNumber(JToken? token) =>
    token?.Type is JTokenType.Integer or JTokenType.Float;

  private static bool BareLowercase(string code) =>
    !string.IsNullOrWhiteSpace(code)
    && code == code.ToLowerInvariant()
    && !code.Contains(':');
}
