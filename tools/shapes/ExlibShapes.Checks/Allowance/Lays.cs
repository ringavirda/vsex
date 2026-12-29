using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Checks;

/// <summary>The offsets a cast item's kit groups were laid apart by, in the item's frame, in the part record's
/// <see cref="PartRecord.Carried"/> slot <see cref="Slot"/>. A group with no row sits where the source drew it. A
/// group laid under a lie turned from the first group's carries a <c>turn</c> as well: the nine entries, row by row,
/// of the signed permutation taking a source point to the item before the offset is added.</summary>
public static class Lays {
  /// <summary>The record slot the offsets are kept in.</summary>
  public const string Slot = "lays";

  /// <summary>The offset of each element <paramref name="record"/> names, by element name; none when it is null or
  /// has no slot.</summary>
  public static Dictionary<string, Vec3> Read(PartRecord? record) {
    var lays = new Dictionary<string, Vec3>();
    if (record == null || record.Carried[Slot] is not JArray rows)
      return lays;
    foreach (JObject r in rows.OfType<JObject>())
      if (r["offset"] is JArray o && o.Count == 3)
        lays[r.Value<string>("element") ?? ""] = new Vec3(
          o[0].Value<double>(),
          o[1].Value<double>(),
          o[2].Value<double>()
        );
    return lays;
  }

  /// <summary>The turn of each element <paramref name="record"/> names one for, by element name, nine entries row by
  /// row; none when it is null or has no slot.</summary>
  public static Dictionary<string, int[]> ReadTurns(PartRecord? record) {
    var turns = new Dictionary<string, int[]>();
    if (record == null || record.Carried[Slot] is not JArray rows)
      return turns;
    foreach (JObject r in rows.OfType<JObject>())
      if (r["turn"] is JArray t && t.Count == 9)
        turns[r.Value<string>("element") ?? ""] =
        [
          .. t.Select(v => v.Value<int>()),
        ];
    return turns;
  }

  /// <summary>Replaces the offsets <paramref name="record"/> carries with <paramref name="lays"/> and the turns with
  /// <paramref name="turns"/>; an empty <paramref name="lays"/> removes the slot.</summary>
  public static void Write(
    PartRecord record,
    IReadOnlyDictionary<string, Vec3> lays,
    IReadOnlyDictionary<string, int[]>? turns = null
  ) {
    if (lays.Count == 0) {
      record.Carried.Remove(Slot);
      return;
    }
    var rows = new JArray();
    foreach (
      (string element, Vec3 v) in lays.OrderBy(
        k => k.Key,
        System.StringComparer.Ordinal
      )
    ) {
      var row = new JObject {
        ["element"] = element,
        ["offset"] = new JArray(v.X, v.Y, v.Z),
      };
      if (turns != null && turns.TryGetValue(element, out int[]? turn))
        row["turn"] = new JArray(turn);
      rows.Add(row);
    }
    record.Carried[Slot] = rows;
  }
}
