using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Blocks;

// The rows of the construction's "stagesGone", written by ConstructionStages.Gone, and its "stagesNumbered",
// written by ConstructionStages.Numbered.
internal static class StagesGone {
  private const string Stage = "currentStage";
  private const string StageName = "currentStageName";
  private const string Wildcards = "wildcards";

  /// <summary>Rewrites, in place, a tree saved on a stage that <paramref name="properties"/> names as gone: the
  /// row's keys under <c>wildcards</c>, its paid values and marks, then the stage it is read as. A tree with no
  /// stage name first takes the one its number has in <c>stagesNumbered</c>, if the properties list it. A tree
  /// whose stage name has no row, or whose row reads as no stage of the list, is otherwise left as it is.</summary>
  /// <param name="tree">The tree being loaded, before the construction reads it.</param>
  /// <param name="properties">The behavior's properties; null for none.</param>
  internal static void Rewrite(ITreeAttribute tree, JsonObject? properties) {
    NameByNumber(tree, properties?["stagesNumbered"].Token as JArray);
    if (
      properties?["stagesGone"].Token is not JObject gone
      || tree.GetString(StageName) is not { } name
      || gone[name] is not JObject row
      || (string?)row["readAs"] is not { } readAs
    )
      return;
    int index = IndexOf(properties["stages"].Token as JArray, readAs);
    if (index < 0)
      return;
    MoveKeys(tree, row["keys"] as JObject);
    if (row["paid"] is JObject paid) {
      ITreeAttribute wildcards = tree.GetOrAddTreeAttribute(Wildcards);
      foreach ((string key, JToken? value) in paid)
        wildcards.SetString(key, (string)value!);
    }
    if (row["marks"] is JObject marks)
      foreach ((string key, JToken? value) in marks)
        tree.SetInt(key, (int)value!);
    if (row["flags"] is JArray flags)
      foreach (JToken flag in flags)
        tree.SetBool((string)flag!, true);
    tree.SetString(StageName, readAs);
    tree.SetInt(Stage, index);
  }

  private static void NameByNumber(ITreeAttribute tree, JArray? numbered) {
    if (numbered is not { Count: > 0 } || tree.GetString(StageName) != null)
      return;
    int number = Math.Clamp(tree.GetInt(Stage), 0, numbered.Count - 1);
    tree.SetString(StageName, (string)numbered[number]!);
  }

  private static int IndexOf(JArray? stages, string name) {
    for (int i = 0; i < (stages?.Count ?? 0); i++)
      if ((string?)stages![i]["name"] == name)
        return i;
    return -1;
  }

  // Every source is read and taken out before a target is written, so keys may move into one another.
  private static void MoveKeys(ITreeAttribute tree, JObject? keys) {
    if (keys == null || tree.GetTreeAttribute(Wildcards) is not { } wildcards)
      return;
    var moved = new List<(string To, IAttribute Value)>();
    foreach ((string from, JToken? to) in keys)
      if (wildcards[from] is { } value && (string?)to is { } target)
        moved.Add((target, value));
    foreach ((string from, _) in keys)
      wildcards.RemoveAttribute(from);
    foreach ((string to, IAttribute value) in moved)
      wildcards[to] = value;
  }
}
