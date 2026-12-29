using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every held-tool machine names the shape elements of its tool, and each is an element of its shape, so the
/// tool slot decides whether it is drawn.</summary>
public class ToolDrawGuards {
  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  private static bool HasElement(JToken elements, string name) =>
    elements.Any(e =>
      (string?)e["name"] == name
      || HasElement(e["children"] ?? new JArray(), name)
    );

  /// <summary>What is wrong with the tool elements a machine names against its shape.</summary>
  /// <param name="location">The block def the lines name.</param>
  /// <param name="tool">The element names the machine draws for its tool.</param>
  /// <param name="elements">The shape's top-level elements.</param>
  /// <returns>One line for no tool element, and one for each name the shape lacks; empty when the tool is drawn.</returns>
  public static IReadOnlyList<string> Faults(
    object location,
    string[] tool,
    JToken elements
  ) =>
    [
      .. tool.Length == 0 ? new[] { $"{location}: names no tool element" } : [],
      .. tool.Where(name => !HasElement(elements, name))
        .Select(name => $"{location}: shape has no element {name}"),
    ];

  private static IEnumerable<Type> Registered(string key) =>
    new[] { Iiex, typeof(EntityRegistry).Assembly }
      .SelectMany(ReflectionScan.GetCandidateTypes)
      .Where(t => EntityRegistry.KeyFor("iiex", t) == key);

  // Fails when a held-tool entity names no tool element or one its shape lacks (mutant: BlockEntityDrillingPress
  // names no tool element).
  [Fact]
  public void Every_held_tool_machine_names_a_tool_element_of_its_shape() {
    IReadOnlyList<IExDef> defs = DefinitionGoldens.Collect("iiex", Iiex);
    var machines = defs.OfType<ExBlockDef>()
      .Select(d => (d.Location, Json: d.ToJson()))
      .Select(d =>
        (
          d.Location,
          d.Json,
          Type: Registered((string?)d.Json["entityClass"] ?? "")
            .FirstOrDefault(t =>
              typeof(BlockEntityHeldTool).IsAssignableFrom(t) && !t.IsAbstract
            )
        )
      )
      .Where(d => d.Type is not null)
      .ToList();
    Premise.NotEmpty(machines, "held-tool block defs");

    var findings = new List<string>();
    foreach (var (location, json, type) in machines) {
      var machine = (BlockEntityHeldTool)Activator.CreateInstance(type!, true)!;
      string[] tool = (string[])
        typeof(BlockEntityHeldTool)
          .GetProperty(
            "ToolElements",
            BindingFlags.Instance | BindingFlags.NonPublic
          )!
          .GetValue(machine)!;
      string path = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        ((string)json["shape"]!["base"]!).Split(':')[1] + ".json"
      );
      JToken elements = JObject.Parse(File.ReadAllText(path))["elements"]!;
      findings.AddRange(Faults(location, tool, elements));
    }

    Assert.Empty(findings);
  }

  // Fails when a machine that names no tool element, or one its shape lacks, passes (mutant: Faults returns an empty
  // list).
  [Fact]
  [PlantedDefect(typeof(ToolDrawGuards), nameof(Faults))]
  public void A_tool_the_shape_does_not_draw_is_named() {
    JToken shape = JArray.Parse(
      """[{"name":"Frame","children":[{"name":"Chuck"}]}]"""
    );

    Assert.Empty(Faults("m", ["Chuck"], shape));
    Assert.Equal(["m: names no tool element"], Faults("m", [], shape));
    Assert.Equal(
      ["m: shape has no element Drill"],
      Faults("m", ["Chuck", "Drill"], shape)
    );
  }
}
