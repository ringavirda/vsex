using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Behavioural checks on iiex's code-first defs, beyond the golden oracle in <see cref="IiexDefinitionGoldenTests"/>.</summary>
public class IiexDefinitionBehaviorTests {
  private static readonly System.Reflection.Assembly Mod =
    typeof(IiexConfig).Assembly;

  private static string Text(IExDef def) =>
    (
      def is ExBlockDef block ? DefinitionLayouts.Resolved(block) : def.ToJson()
    ).ToString();

  [Fact]
  public void Hearth_multiblock_covers_all_409_cells() {
    JObject def = BlockColdBlastHearth.Definitions("iiex").Single().ToJson();
    var offsets = (JArray)
      def["attributes"]!["multiblockStructure"]!["offsets"]!;
    Assert.Equal(409, offsets.Count);
  }

  [Fact]
  public void No_definition_names_a_code_from_a_mod_iiex_does_not_depend_on() {
    string[] upstream = ["smex:", "hpex:", "iwex:", "lpex:", "ppex:"];
    var offenders = new List<string>();
    foreach (var def in DefinitionGoldens.Collect("iiex", Mod)) {
      string json = Text(def);
      foreach (string prefix in upstream)
        if (json.Contains(prefix))
          offenders.Add($"{def.Location}: names {prefix}");
    }

    Assert.True(offenders.Count == 0, string.Join("\n  ", offenders));
  }

  // Fails when any definition, a recipe included, names the retired tall hopper's code.
  [Fact]
  public void No_definition_names_the_tall_hopper() {
    var offenders = new List<string>();
    foreach (var def in DefinitionGoldens.Collect("iiex", Mod))
      if (Text(def).Contains("hopper-tall"))
        offenders.Add(def.Location.ToString());

    Assert.True(offenders.Count == 0, string.Join("\n  ", offenders));
  }

  [Fact]
  public void Parity_catches_a_wrong_filler_port_face() {
    JObject original = BlockTwinTubMPBlower
      .Definitions("iiex")
      .First()
      .ToJson();
    var mutated = (JObject)original.DeepClone();
    JToken? cell = (
      (JArray)mutated["attributes"]!["fillerOffsets"]!
    ).FirstOrDefault(c => c["behaviors"] is JArray);

    Assert.NotNull(cell);
    cell["behaviors"]![0]!["face"] = "east";

    Assert.False(DefinitionParity.Equal(original, mutated));
  }
}
