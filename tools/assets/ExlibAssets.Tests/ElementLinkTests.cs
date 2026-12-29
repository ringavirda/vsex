using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class ElementLinkTests {
  private static TempMod Fixture() {
    var mod = new TempMod("demo");
    mod.Add(
      "assets/demo/blocktypes/lathe.json",
      """{ "code": "lathe", "shapeByType": { "*": { "base": "demo:lathe", "selectiveElements": ["-Base/Foot", "Base/*", "Wing/Foot"] } }, "attributes": { "layout": "demo:lathe" } }"""
    );
    mod.Add(
      "assets/demo/blocktypes/lathe2.json",
      """{ "code": "lathe2", "shape": { "base": "demo:extra", "ignoreElements": ["Lid"] }, "attributes": { "layout": "demo:lathe" } }"""
    );
    mod.Add(
      "assets/demo/layouts/lathe.json",
      """{ "stages": [{ "elements": ["Base", "Lid", "Base/Lid"] }] }"""
    );
    mod.Add(
      "assets/demo/surfaces/lathe.json",
      """{ "fill": { "steps": ["Foot", "Base/Foot"] } }"""
    );
    mod.Add("assets/demo/surfaces/bed.json", """{ "elements": ["Sand"] }""");
    mod.Add(
      "assets/demo/shapes/lathe.json",
      """{ "elements": [{ "name": "Base", "children": [{ "name": "Foot" }] }] }"""
    );
    mod.Add(
      "assets/demo/shapes/extra.json",
      """{ "elements": [{ "name": "Lid" }], "animations": [{ "keyframes": [{ "elements": { "Lid": {}, "Gone": {} } }] }] }"""
    );
    return mod;
  }

  private static Resolution At(AssetIndex index, string file, string pointer) =>
    index
      .ReferencesFrom(
        index.Entries.Single(e => e.FullPath.Replace('\\', '/').EndsWith(file))
      )
      .First(r => r.Kind == ReferenceKind.Element && r.Pointer == pointer)
      .Resolution;

  // Mutations: the targets are compared as text; another shape's pattern is taken; a name the
  // shape shares between two elements is passed over.
  [Fact]
  public void RefsOfAnElementHoldThePatternsThatNameIt() {
    using var mod = new TempMod("demo");
    mod.Add(
      "assets/demo/blocktypes/lathe.json",
      """{ "code": "lathe", "shape": { "base": "demo:lathe", "selectiveElements": ["Base/S{n}"] } }"""
    );
    mod.Add(
      "assets/demo/blocktypes/saw.json",
      """{ "code": "saw", "shape": { "base": "demo:saw", "selectiveElements": ["Base/S{n}"] } }"""
    );
    mod.Add(
      "assets/demo/shapes/lathe.json",
      """{ "elements": [{ "name": "Base", "children": [{ "name": "S1" }] }, { "name": "Wing", "children": [{ "name": "S1" }] }], "animations": [{ "keyframes": [{ "elements": { "S1": {} } }] }] }"""
    );
    mod.Add(
      "assets/demo/shapes/saw.json",
      """{ "elements": [{ "name": "Base", "children": [{ "name": "S1" }] }] }"""
    );
    var index = AssetIndex.Open(mod.Root);
    var shape = index.Find(AssetKind.Shape, "demo", "lathe.json")!;

    Assert.Equal(
      ["blocktypes/lathe.json", "shapes/lathe.json"],
      AssetRefs
        .ToElement(index, mod.Root, shape, "Base/S1")
        .Select(h =>
          System
            .IO.Path.GetRelativePath(
              System.IO.Path.Combine(mod.Root, "assets", "demo"),
              h.File
            )
            .Replace('\\', '/')
        )
        .Order()
    );
  }

  // Mutation: the leaf names are compared.
  [Fact]
  public void AnElementIsFoundByItsFullPathOnly() {
    using var mod = Fixture();
    var index = AssetIndex.Open(mod.Root);
    Assert.Equal(
      Resolution.Missing,
      At(index, "blocktypes/lathe.json", "/shapeByType/*/selectiveElements/2")
    );
    Assert.Equal(
      Resolution.Missing,
      At(index, "surfaces/lathe.json", "/fill/steps/0")
    );
    Assert.Equal(
      Resolution.Resolved,
      At(index, "surfaces/lathe.json", "/fill/steps/1")
    );
  }

  // Mutation: the leading '-' or the trailing "/*" is left on for the lookup.
  [Fact]
  public void ASelectionDropsItsMinusAndItsStar() {
    using var mod = Fixture();
    var index = AssetIndex.Open(mod.Root);
    Assert.Equal(
      Resolution.Resolved,
      At(index, "blocktypes/lathe.json", "/shapeByType/*/selectiveElements/0")
    );
    Assert.Equal(
      Resolution.Resolved,
      At(index, "blocktypes/lathe.json", "/shapeByType/*/selectiveElements/1")
    );
  }

  // Mutation: only the first shape of a layout is looked in.
  [Fact]
  public void AStageElementResolvesInAnyShapeOfTheLayout() {
    using var mod = Fixture();
    var index = AssetIndex.Open(mod.Root);
    var layout = index.Find(AssetKind.Layout, "demo", "lathe.json")!;
    Assert.Equal(
      ["extra.json", "lathe.json"],
      index.ShapesOf(layout).Select(s => s.Path).Order()
    );
    Assert.Equal(
      Resolution.Resolved,
      At(index, "layouts/lathe.json", "/stages/0/elements/0")
    );
    Assert.Equal(
      Resolution.Resolved,
      At(index, "layouts/lathe.json", "/stages/0/elements/1")
    );
    Assert.Equal(
      Resolution.Missing,
      At(index, "layouts/lathe.json", "/stages/0/elements/2")
    );
  }

  // Mutation: a surface without a shape reports its elements as missing.
  [Fact]
  public void ASurfaceWithoutAShapeIsNotChecked() {
    using var mod = Fixture();
    var index = AssetIndex.Open(mod.Root);
    Assert.Equal(
      "lathe.json",
      index.ShapeOf(index.Find(AssetKind.Surface, "demo", "lathe.json")!)!.Path
    );
    Assert.Null(
      index.ShapeOf(index.Find(AssetKind.Surface, "demo", "bed.json")!)
    );
    Assert.Equal(
      Resolution.Unchecked,
      At(index, "surfaces/bed.json", "/elements/0")
    );
  }

  // Mutation: the recipe's own code is a reference, or a game code is missing because the mod
  // has assets in the game domain.
  [Fact]
  public void ARecipeNameAndAGameCodeAreNotMissing() {
    using var mod = Fixture();
    mod.Add("assets/game/lang/en.json", "{}");
    mod.Add(
      "assets/demo/recipes/smithing/a.json",
      """[{ "code": "demoshingle", "output": { "code": "game:rod-iron" } }]"""
    );
    var codes = AssetIndex
      .Open(mod.Root)
      .References.Where(r => r.Kind == ReferenceKind.Code)
      .ToList();
    var code = Assert.Single(codes);
    Assert.Equal("/0/output/code", code.Pointer);
    Assert.Equal(Resolution.External, code.Resolution);
  }

  // Mutation: the shapes are parsed when the mod is opened.
  [Fact]
  public void AShapeIsReadWhenItIsAskedFor() {
    using var mod = Fixture();
    mod.Add("assets/demo/shapes/broken.json", "{ \"elements\": ");
    var index = AssetIndex.Open(mod.Root);
    Assert.Empty(index.Problems);
    Assert.Empty(index.ElementPaths("demo", "broken"));
    Assert.EndsWith(
      "broken.json",
      Assert.Single(index.Problems).Entry.FullPath
    );
  }
}
