using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Tests;

/// <summary>The construction stages of a definition, with what its layout draws at each read into them.</summary>
internal static class DefinitionStages {
  private static readonly ConcurrentDictionary<
    Func<string, IEnumerable<ExBlockDef>>,
    List<string?>
  > _names = new();

  /// <summary>The stage names of the first block <paramref name="definitions"/> gives, in order.</summary>
  internal static List<string?> Names(
    Func<string, IEnumerable<ExBlockDef>> definitions
  ) =>
    _names.GetOrAdd(
      definitions,
      d => [.. Of(d("iiex").First()).Select(s => (string?)s["name"])]
    );

  /// <summary>The <c>stages</c> of <paramref name="def"/>'s construction.</summary>
  /// <exception cref="System.InvalidOperationException">The definition has no construction.</exception>
  internal static JArray Of(ExBlockDef def) =>
    (JArray)
      DefinitionLayouts.Resolved(def)["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )["properties"]!["stages"]!;

  /// <summary>The index of stage <paramref name="name"/> among the stages of the one block
  /// <paramref name="definitions"/> gives.</summary>
  /// <exception cref="System.InvalidOperationException">No stage has that name.</exception>
  internal static int Index(
    Func<string, IEnumerable<ExBlockDef>> definitions,
    string name
  ) {
    int index = Names(definitions).IndexOf(name);
    return index >= 0
      ? index
      : throw new InvalidOperationException($"no stage '{name}'");
  }

  /// <summary>The index of the last stage of the one block <paramref name="definitions"/> gives.</summary>
  internal static int Last(Func<string, IEnumerable<ExBlockDef>> definitions) =>
    Names(definitions).Count - 1;

  /// <summary>The element paths stage <paramref name="name"/> of <paramref name="def"/> adds, in layout order.</summary>
  /// <exception cref="System.InvalidOperationException">No stage has that name.</exception>
  internal static string[] Elements(ExBlockDef def, string name) =>
    [
      .. Of(def).Single(s => (string?)s["name"] == name)["addElements"]!.Select(
        e => (string)e!
      ),
    ];
}
