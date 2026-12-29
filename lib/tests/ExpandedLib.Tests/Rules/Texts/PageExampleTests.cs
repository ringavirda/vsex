using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The examples of the Extending, Handbook-Pages, Definition-Files and Building-a-Furnace pages
/// against the files they quote.</summary>
public class PageExampleTests {
  private static readonly string[] Sources =
  [
    "mods/bbm/src/BlockEntities/BlockEntityBaggeBlower.cs",
    "lib/samples/RivetedPipes/src/RivetedPipesModSystem.cs",
    "lib/samples/WasherPunch/src/BlockEntities/BlockEntityWasherPunch.cs",
    "lib/samples/TwinTubBlower/src/BlockEntities/BlockEntityTwinTubBlower.cs",
    "lib/src/ExpandedLib.Industry/IndustryModule.cs",
    "lib/src/ExpandedLib/Structures/Multiblock/BEBehaviorMultiblockLayout.cs",
    "mods/iiex/src/BlockNetworkEnergy/BlockEntities/BlockEntityCastIronShaft.cs",
    "mods/iiex/src/BlockNetworkEnergy/BlockEntities/BlockEntityFlywheel.cs",
    "mods/iiex/src/BlockNetworkMolten/Blocks/BlockShankLadle.cs",
    "mods/iiex/src/BlockStructures/Forming/Blocks/BlockShaper.cs",
    "mods/iiex/src/Items/ScrewPlateBillSource.cs",
    "mods/iiex/src/IronIndustryExpandedModSystem.cs",
    "mods/iiex/src/Text/IiexProcessText.cs",
  ];

  private static string Read(string path) =>
    File.ReadAllText(Path.Combine(RepoPaths.Root, path));

  private static string[] Examples(string page, string language) =>
    [
      .. Regex
        .Matches(
          File.ReadAllText(Path.Combine(RepoPaths.Wiki("exlib"), page)),
          $"^```{language}\r?\n(.*?)^```",
          RegexOptions.Multiline | RegexOptions.Singleline
        )
        .Select(m => m.Groups[1].Value),
    ];

  // A page dedents what it quotes, so lines compare without their indentation.
  private static string Lines(string code) =>
    "\n"
    + string.Join("\n", code.Trim().Split('\n').Select(line => line.Trim()))
    + "\n";

  [Fact]
  public void Every_Extending_example_is_a_part_of_a_source_file() {
    string[] files = [.. Sources.Select(path => Lines(Read(path)))];
    string[] examples = Examples("Extending.md", "csharp");

    Assert.NotEmpty(examples);
    Assert.All(
      examples,
      example =>
        Assert.True(
          files.Any(file => file.Contains(Lines(example))),
          "no source file holds:\n" + example
        )
    );
  }

  // Fails when a section of the page loses its example.
  [Fact]
  public void Every_Extending_section_has_an_example() {
    string[] sections = File.ReadAllText(
        Path.Combine(RepoPaths.Wiki("exlib"), "Extending.md")
      )
      .Split("\n## ")[1..];

    Assert.NotEmpty(sections);
    Assert.All(
      sections,
      section =>
        Assert.True(
          section.Contains("\n```csharp"),
          "no example in: " + section.Split('\n')[0]
        )
    );
  }

  // Fails when a line of the page is not the kit furnace's.
  [Fact]
  public void Every_furnace_example_is_a_part_of_the_kit_furnace() {
    string file = Lines(
      Read("lib/tests/ExpandedLib.Tests/Support/Rigs/KitFurnace.cs")
    );
    string[] examples = Examples("Building-a-Furnace.md", "csharp");

    Assert.NotEmpty(examples);
    Assert.All(
      examples,
      example =>
        Assert.True(
          file.Contains(Lines(example)),
          "the kit furnace does not hold:\n" + example
        )
    );
  }

  [Fact]
  public void The_handbook_examples_are_the_sandcasting_page() {
    const string Assets = "mods/iiex/assets/iiex";

    Assert.True(
      JToken.DeepEquals(
        JObject.Parse(Assert.Single(Examples("Handbook-Pages.md", "json"))),
        JObject.Parse(Read($"{Assets}/config/handbook/09-sandcasting.json"))
      )
    );
    Assert.Contains(
      Lines(Assert.Single(Examples("Handbook-Pages.md", "html"))),
      Lines(Read($"{Assets}/handbook/en/09-sandcasting.vtml"))
    );
  }

  [Fact]
  public void The_definition_examples_are_parts_of_the_hematite_files() {
    const string Defs = "mods/iiex/defs";
    string[] examples = Examples("Definition-Files.md", "json");
    string[] files =
    [
      $"{Defs}/archetypes/looseheap.json",
      $"{Defs}/ore/hematite-massive-crushed.json",
    ];

    Assert.Equal(files.Length, examples.Length);
    Assert.All(
      examples.Zip(files),
      pair => AssertPart(JObject.Parse(pair.First), Read(pair.Second))
    );
  }

  private static void AssertPart(JObject example, string file) {
    var whole = JObject.Parse(file);
    foreach (var leaf in example.Descendants().OfType<JValue>())
      Assert.True(
        JToken.DeepEquals(leaf, whole.SelectToken(leaf.Path)),
        $"{leaf.Path} is not {leaf} in the file"
      );
  }
}
