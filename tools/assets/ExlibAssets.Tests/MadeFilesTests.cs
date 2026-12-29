using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class MadeFilesTests {
  private static string? Why(TempMod mod, AssetKind kind, string path) {
    var index = AssetIndex.Open(mod.Root);
    return new MadeFiles(mod.Root, index).Why(
      index.Find(kind, "demo", path)!,
      true
    );
  }

  // Mutation: the provenance guard is out.
  [Fact]
  public void AShapeWithAProvenanceRowIsTheGenerators() {
    using var mod = new TempMod();
    mod.Add("assets/demo/shapes/cast/a.json", "{}");
    mod.Add("assets/demo/shapes/cast/b.json", "{}");
    mod.Add(
      "castings/runtime-provenance.jsonl",
      "{\"path\": \"cast/a.json\"}\n\n"
    );
    Assert.StartsWith(
      "made by the casting generator",
      Why(mod, AssetKind.Shape, "cast/a.json")
    );
    Assert.Null(Why(mod, AssetKind.Shape, "cast/b.json"));
  }

  // Mutation: the def guard is out.
  [Fact]
  public void AFileADefExpandsToNamesItsDef() {
    using var mod = new TempMod();
    mod.Add("assets/demo/itemtypes/ingot.json", """{ "code": "ingot" }""");
    mod.Add("assets/demo/itemtypes/other.json", """{ "code": "other" }""");
    mod.Add("defs/ingot.json", """{ "kind": "item" }""");
    mod.Add("defs/archetypes/other.json", """{ "kind": "item" }""");
    Assert.Equal(
      "made by defs/ingot.json",
      Why(mod, AssetKind.ItemType, "ingot.json")
    );
    Assert.Null(Why(mod, AssetKind.ItemType, "other.json"));
    var index = AssetIndex.Open(mod.Root);
    Assert.Equal(
      ["assets/demo/itemtypes/ingot.json"],
      new MadeFiles(mod.Root, index).BuiltFrom(
        index
          .OfKind(AssetKind.CompactDefinition)
          .Single(e => e.Path == "ingot.json")
      )
    );
  }

  // Mutation: the project property guard is out.
  [Fact]
  public void AProjectThatExpandsProvidersMakesItsDefinitions() {
    using var mod = new TempMod();
    mod.Add("assets/demo/blocktypes/lathe.json", """{ "code": "lathe" }""");
    mod.Add("assets/demo/blocktypes/hand.json", "{}");
    mod.Add("assets/demo/lang/en.json", "{}");
    mod.Add(
      "src/Demo.csproj",
      "<ExpandProviderDefinitions>true</ExpandProviderDefinitions>"
    );
    mod.Add("src/Lathe.cs", "class L { string C = \"lathe\"; }");
    const string built = "written by the build from the mod's C# definitions";
    Assert.Equal(
      built + ": src/Lathe.cs",
      Why(mod, AssetKind.BlockType, "lathe.json")
    );
    Assert.Equal(built, Why(mod, AssetKind.BlockType, "hand.json"));
    Assert.Null(Why(mod, AssetKind.Lang, "en.json"));
  }
}
