using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block whose controls table holds a door has an entity, or an entity behavior, that answers
/// <see cref="IControlStates"/> of its own, so the door's open leaves can select: the construction behavior answers only for stages.</summary>
public class DoorStateGuards {
  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  /// <summary>Doors drawn with no entity answering their state yet, keyed by block def, with the reason.</summary>
  private static readonly Dictionary<string, string> Unwired = new() {
    ["iiex:blocktypes/engine/watt.json"] =
      "the counterlid door is drawn and the Watt attaches no stroke counter behavior",
    ["iiex:blocktypes/boiler/cornish.json"] =
      "the counterlid door is drawn and the Cornish attaches no stroke counter behavior",
  };

  private static IEnumerable<Type> Registered(string key) =>
    new[] { Iiex, typeof(EntityRegistry).Assembly }
      .SelectMany(ReflectionScan.GetCandidateTypes)
      .Where(t => EntityRegistry.KeyFor("iiex", t) == key);

  private static bool Answers(JObject def) {
    var types = new List<Type>();
    if ((string?)def["entityClass"] is { } entity)
      types.AddRange(Registered(entity));
    foreach (JToken behavior in def["entityBehaviors"] as JArray ?? [])
      if ((string?)behavior["name"] is { } name)
        types.AddRange(Registered(name));
    return types.Any(t =>
      t != typeof(ExRightClickConstructable)
      && typeof(IControlStates).IsAssignableFrom(t)
    );
  }

  /// <summary>The codes of the block defs that carry a door control and no answering entity or behavior.</summary>
  /// <param name="defs">Block defs as their code and json.</param>
  /// <returns>The codes in ordinal order; empty when every door has an answering entity.</returns>
  public static List<string> Unanswered(
    IEnumerable<(string Code, JObject Json)> defs
  ) =>
    [
      .. defs.Where(d =>
          (d.Json["attributes"]?["controls"] as JArray ?? []).Any(c =>
            (string?)c["kind"] == "door"
          ) && !Answers(d.Json)
        )
        .Select(d => d.Code)
        .OrderBy(s => s, StringComparer.Ordinal),
    ];

  // Fails when a def with a door control and no entity passes, or one with no door is named (mutant: Unanswered
  // returns an empty list).
  [Fact]
  [PlantedDefect(typeof(DoorStateGuards), nameof(Unanswered))]
  public void A_door_no_entity_answers_is_named() {
    JObject Def(string controls) =>
      JObject.Parse($$$"""{"attributes":{"controls":[{{{controls}}}]}}""");

    Assert.Equal(
      ["b"],
      Unanswered([
        ("a", Def("""{"kind":"hud"}""")),
        ("b", Def("""{"kind":"door"}""")),
      ])
    );
  }

  // Fails when a block def with a door control has no entity or entity behavior implementing IControlStates (mutant:
  // BlockEntityShaper drops IControlStates), or when a listed def answers or is gone.
  [Fact]
  public void Every_door_control_has_an_entity_that_answers_its_state() {
    IReadOnlyList<IExDef> defs = DefinitionGoldens.Collect("iiex", Iiex);
    Premise.NotEmpty(
      defs.OfType<ExBlockDef>()
        .Where(d =>
          DefinitionLayouts.Resolved(d).ToString().Contains("\"door\"")
        ),
      "block defs with a door control"
    );

    List<string> found = Unanswered(
      defs.OfType<ExBlockDef>()
        .Select(d => (d.Location.ToString(), DefinitionLayouts.Resolved(d)))
    );
    Assert.Empty(found.Where(code => !Unwired.ContainsKey(code)));
    Assert.Empty(Unwired.Keys.Where(code => !found.Contains(code)));
  }
}
