using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>A definition with its layout file read into it, for a test or guard that reads a block's cells,
/// controls or stage elements off the definition's JSON.</summary>
public static class DefinitionLayouts {
  /// <summary>The definition's JSON with every <c>layout</c> of <c>attributes</c> and
  /// <c>attributesByType</c> replaced by the <c>fillerOffsets</c>, <c>principalCell</c>, <c>controls</c> and
  /// <c>moving</c> it stands for, and its elements written into the construction's stages
  /// and the stages of its refits. <c>moving</c> is the
  /// file's own object, its boxes in voxels.</summary>
  /// <remarks>The file is read from the repository's assets. A definition with no layout is returned as its
  /// <c>ToJson</c> gives it. A type's layout fills the construction its <c>entityBehaviorsByType</c> row holds,
  /// or the shared one when it has none; a layout of the shared attributes fills every such row too.</remarks>
  /// <param name="def">The definition; not changed.</param>
  /// <exception cref="LayoutException">The layout fails its load check.</exception>
  /// <exception cref="InvalidOperationException">Two types' layouts draw different elements at one stage,
  /// which one <c>stages</c> table cannot hold.</exception>
  public static JObject Resolved(ExBlockDef def) {
    ArgumentNullException.ThrowIfNull(def);
    return Resolved(def.ToJson());
  }

  /// <summary>A blocktype's JSON, a golden file's for one, with its layouts read into it as
  /// <see cref="Resolved(ExBlockDef)"/> does.</summary>
  /// <param name="definition">The blocktype as a definition writes it; not changed.</param>
  /// <returns>A new object, equal to <paramref name="definition"/> when it names no layout.</returns>
  /// <exception cref="LayoutException">The layout fails its load check.</exception>
  /// <exception cref="InvalidOperationException">Two types' layouts draw different elements at one stage,
  /// which one <c>stages</c> table cannot hold.</exception>
  public static JObject Resolved(JObject definition) =>
    Resolved(definition, []);

  /// <summary><see cref="Resolved(JObject)"/>, each layout read added to <paramref name="read"/>.</summary>
  internal static JObject Resolved(
    JObject definition,
    ICollection<BlockLayouts.Tables> read
  ) {
    ArgumentNullException.ThrowIfNull(definition);
    var json = (JObject)definition.DeepClone();
    var shared = json["attributes"] as JObject;
    JObject? sharedBuild = Build(json["entityBehaviors"]);
    var ownBuilds = new Dictionary<string, JObject>();
    foreach (
      JProperty row in (json["entityBehaviorsByType"] as JObject)?.Properties()
        ?? []
    )
      if (Build(row.Value) is { } own)
        ownBuilds[row.Name] = own;
    // The stages as the definition names them: Resolve refuses elements an earlier layout wrote into them.
    var named = ownBuilds
      .Values.Append(sharedBuild)
      .OfType<JObject>()
      .ToDictionary(b => b, b => (JObject)b.DeepClone());
    BlockLayouts.Tables Read(JObject attributes, JObject? build) {
      JToken? copy = build == null ? null : named[build].DeepClone();
      BlockLayouts.Tables tables = BlockLayouts.Resolve(
        attributes,
        copy?["stages"] as JArray,
        copy?["refits"] as JArray
      );
      read.Add(tables);
      return tables;
    }
    if (json["attributesByType"] is JObject byType)
      foreach (JProperty type in byType.Properties()) {
        if (type.Value is not JObject own)
          continue;
        JObject? build = ownBuilds.GetValueOrDefault(type.Name) ?? sharedBuild;
        var whole = (JObject?)shared?.DeepClone() ?? new JObject();
        // The game's own merge of a type into the shared attributes.
        whole.Merge(own);
        if (
          BlockLayouts.ReferenceOf(whole) != null
          && (own["layout"] ?? own["fillerOffsets"]) != null
        )
          Write(own, Read(whole, build), build);
      }
    if (shared != null && BlockLayouts.ReferenceOf(shared) != null) {
      BlockLayouts.Tables tables = Read(
        shared,
        sharedBuild ?? ownBuilds.Values.FirstOrDefault()
      );
      foreach (JObject own in ownBuilds.Values)
        WriteStages(Read(shared, own).Asset!, own);
      Write(shared, tables, sharedBuild);
    }
    return json;
  }

  private static void Write(
    JObject attributes,
    BlockLayouts.Tables tables,
    JObject? build
  ) {
    attributes.Remove("layout");
    attributes.Remove("fillerOffsets");
    if (tables.Fillers != null)
      attributes["fillerOffsets"] = tables.Fillers.DeepClone();
    if (tables.PrincipalFaces != null)
      attributes["principalAttachFaces"] = tables.PrincipalFaces;
    if (tables.Principal != null) {
      var row = new JObject();
      tables.Principal.WriteTo(row);
      attributes["principalCell"] = row;
    }
    if (tables.Controls.Count > 0)
      attributes["controls"] = ExBlockDef.ControlRows(tables.Controls);
    var file = new AssetLocation(tables.Asset!.File);
    if (JObject.Parse(LayoutTexts.Read(file)!)["moving"] is { } moving)
      attributes["moving"] = moving;
    if (build != null)
      WriteStages(tables.Asset!, build);
  }

  private static void WriteStages(LayoutAsset asset, JObject build) {
    foreach (LayoutStage drawn in asset.Stages) {
      string? refit = BlockLayouts.RefitOf(drawn.Name);
      JToken of =
        refit == null
          ? build
          : build["refits"]!.First(r => (string?)r["name"] == refit);
      string name =
        refit == null ? drawn.Name : drawn.Name[(refit.Length + 1)..];
      JToken stage = of["stages"]!.First(s => (string?)s["name"] == name);
      Fill(stage, "addElements", new JArray(drawn.Elements));
      if (drawn.Removes is { Count: > 0 } removes)
        Fill(stage, "removeElements", new JArray(removes));
    }
  }

  private static void Fill(JToken stage, string key, JArray elements) {
    if (stage[key] is { } other && !JToken.DeepEquals(other, elements))
      throw new InvalidOperationException(
        $"The layouts of two types give stage '{(string?)stage["name"]}' different {key}."
      );
    stage[key] = elements;
  }

  // The properties of the construction, or null when it has no stages.
  private static JObject? Build(JToken? behaviors) =>
    (behaviors as JArray)
      ?.FirstOrDefault(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )
      ?["properties"]
      is JObject { } build
    && build["stages"] is JArray
      ? build
      : null;

  /// <summary>The text of a layout file of this repository's assets, or null when there is none.</summary>
  internal static string? RepositoryText(AssetLocation location) {
    string path = Path.Combine(
      RepoPaths.Assets(location.Domain),
      location.Path
    );
    return File.Exists(path) ? File.ReadAllText(path) : null;
  }
}
