using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Definitions read from a domain's asset files beside the code-first ones:
/// <see cref="DefinitionGoldens.Collect"/> over planted files and an emitted mod assembly,
/// <see cref="AssetCheckSource.BlockDefinitions"/> over a loaded world's assets.</summary>
[Collection("ExDefinitions")]
public sealed class DefinitionFilesTests : IDisposable {
  private const string PressFile = """
    { "code": "press", "variantgroups": [{ "code": "side", "states": ["north", "south"] }] }
    """;

  private readonly string _domain = $"planteddefs{Guid.NewGuid():N}";
  private readonly PlantedFiles _files = new();
  private readonly ILogger? _logger = EntityRegistry.Logger;

  public DefinitionFilesTests() {
    // A world another test started leaves its logger here, which the Tests assembly's lookups warn into.
    EntityRegistry.Logger = null;
    ExDefinitions.Clear();
    RepoPaths.Register(_domain, _files.Root);
  }

  public void Dispose() {
    EntityRegistry.Logger = _logger;
    ExDefinitions.Clear();
    _files.Dispose();
  }

  // An assembly of _domain, with one provider of the block "press" when asked.
  private Assembly ModAssembly(
    bool providesPress = false,
    string? release = null,
    bool built = false
  ) {
    var asm = AssemblyBuilder.DefineDynamicAssembly(
      new AssemblyName(_domain),
      AssemblyBuilderAccess.Run
    );
    asm.SetCustomAttribute(
      new CustomAttributeBuilder(
        typeof(ExDomainAttribute).GetConstructor([typeof(string)])!,
        [_domain]
      )
    );
    if (built)
      asm.SetCustomAttribute(
        new CustomAttributeBuilder(
          typeof(AssemblyMetadataAttribute).GetConstructor([
            typeof(string),
            typeof(string),
          ])!,
          [ExDefinitions.BuiltDefinitionsKey, _domain]
        )
      );
    ModuleBuilder module = asm.DefineDynamicModule(_domain);
    if (!providesPress)
      return asm;
    TypeBuilder type = module.DefineType(
      "Planted.Press",
      TypeAttributes.Public | TypeAttributes.Class,
      typeof(object),
      [typeof(IExBlockDefProvider)]
    );
    MethodInfo declared = typeof(IExBlockDefProvider).GetMethod(
      nameof(IExBlockDefProvider.Definitions)
    )!;
    MethodBuilder method = type.DefineMethod(
      declared.Name,
      MethodAttributes.Public | MethodAttributes.Static,
      declared.ReturnType,
      [typeof(string)]
    );
    ILGenerator il = method.GetILGenerator();
    il.Emit(OpCodes.Ldc_I4_1);
    il.Emit(OpCodes.Newarr, typeof(ExBlockDef));
    il.Emit(OpCodes.Dup);
    il.Emit(OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldstr, "press");
    il.Emit(
      OpCodes.Call,
      typeof(ExBlockDef).GetMethod(
        nameof(ExBlockDef.Create),
        [typeof(string), typeof(string)]
      )!
    );
    if (release != null) {
      il.Emit(OpCodes.Ldstr, release);
      il.Emit(
        OpCodes.Callvirt,
        typeof(ExBlockDef).GetMethod(
          nameof(ExBlockDef.Release),
          [typeof(string)]
        )!
      );
    }
    il.Emit(OpCodes.Stelem_Ref);
    il.Emit(OpCodes.Ret);
    type.DefineMethodOverride(method, declared);
    type.CreateType();
    return asm;
  }

  private void Plant(string relative, string text) =>
    _files.Write($"assets/{_domain}/{relative}", text);

  // Fails when Collect or CollectOwned leaves the file definitions out, or reads them for an
  // assembly of another domain.
  [Fact]
  public void Collect_reads_the_definition_files_of_the_domains_own_assembly() {
    Plant("blocktypes/forming/press.json", PressFile);
    Plant("itemtypes/ore/lump.json", """{ "code": "lump" }""");
    Plant("recipes/grid/press.json", """[{ "name": "a" }, { "name": "b" }]""");
    Assembly asm = ModAssembly();

    foreach (
      var defs in new[]
      {
        DefinitionGoldens.Collect(_domain, asm),
        DefinitionGoldens.CollectOwned(_domain, asm),
      }
    ) {
      Assert.Equal(
        [
          "blocktypes/forming/press.json",
          "itemtypes/ore/lump.json",
          "recipes/grid/press.json",
        ],
        defs.Select(d => d.Location.Path)
      );
      ExBlockDef press = Assert.Single(defs.OfType<ExBlockDef>());
      Assert.Equal($"{_domain}:press-*", press.Any);
      Assert.True(JToken.DeepEquals(JToken.Parse(PressFile), press.ToJson()));
      Assert.Equal("lump", Assert.Single(defs.OfType<ExItemDef>()).Code);
      ExRecipeDef recipes = Assert.Single(defs.OfType<ExRecipeDef>());
      Assert.Equal(("grid", 2), (recipes.Category, recipes.Count));
    }
    Assert.DoesNotContain(
      DefinitionGoldens.Collect(_domain, GetType().Assembly),
      d => d.Location.Path == "itemtypes/ore/lump.json"
    );
  }

  // Fails when a golden check reads Collect's list, the file definitions with it.
  [Fact]
  public void The_golden_checks_leave_file_definitions_out() {
    Plant("blocktypes/press.json", PressFile);
    Assembly asm = ModAssembly();
    using var goldens = new PlantedFiles();

    Assert.NotEmpty(DefinitionGoldens.Collect(_domain, asm));
    Assert.Empty(DefinitionGoldens.Cases(_domain, asm));
    Assert.Empty(
      DefinitionGoldens.CheckCompleteness(_domain, asm, goldens.Root).missing
    );
    DefinitionGoldens.WriteAll(_domain, asm, goldens.Root, "1");
    Assert.False(
      System.IO.File.Exists(goldens.Path($"{_domain}/blocktypes/press.json"))
    );
  }

  // Fails when Collect takes both definitions of one location.
  [Fact]
  public void A_code_first_definition_and_a_file_of_one_location_throw() {
    Plant("blocktypes/press.json", PressFile);
    Assembly asm = ModAssembly(providesPress: true);

    var ex = Assert.Throws<InvalidOperationException>(() =>
      DefinitionGoldens.CollectOwned(_domain, asm)
    );

    Assert.StartsWith(
      $"{_domain}:blocktypes/press.json is both a code-first definition and the file",
      ex.Message
    );
  }

  // Fails when Collect throws for a file that states what the def builds, or takes it as a second def.
  [Fact]
  public void A_file_that_states_what_the_code_first_definition_builds_adds_nothing() {
    Assembly asm = ModAssembly(providesPress: true);
    IExDef built = Assert.Single(DefinitionGoldens.CollectOwned(_domain, asm));
    Plant("blocktypes/press.json", built.ToJson().ToString());

    IExDef held = Assert.Single(DefinitionGoldens.CollectOwned(_domain, asm));

    Assert.IsType<ExBlockDef>(held);
    Assert.True(JToken.DeepEquals(built.ToJson(), held.ToJson()));
  }

  // Fails when the build step's run writes nothing, reports a file that already matched as written,
  // or an existing file as created.
  [Fact]
  public void The_build_run_writes_a_definition_once_and_reports_what_it_changed() {
    using var scope = new ReleaseScope();
    Assembly asm = ModAssembly(providesPress: true);
    string assets = _files.Path("assets");
    string file = _files.Path($"assets/{_domain}/blocktypes/press.json");
    string[] press = [$"{_domain}/blocktypes/press.json"];

    var first = DefinitionBuild.Run(
      asm,
      _domain,
      assets,
      _files.Path("shipped")
    );
    string text = System.IO.File.ReadAllText(file);
    var second = DefinitionBuild.Run(
      asm,
      _domain,
      assets,
      _files.Path("shipped")
    );
    System.IO.File.WriteAllText(file, PressFile);
    var third = DefinitionBuild.Run(
      asm,
      _domain,
      assets,
      _files.Path("shipped")
    );

    Assert.Equal(press, first.Written);
    Assert.Equal(press, first.Created);
    Assert.Empty(first.LeftOut);
    Assert.Empty(second.Written);
    Assert.Empty(second.Created);
    Assert.Equal(press, third.Written);
    Assert.Empty(third.Created);
    Assert.Equal(text, System.IO.File.ReadAllText(file));
    Assert.DoesNotContain('\r', text);
  }

  // Fails when the run leaves the shipped release's withheld definition off its list.
  [Fact]
  public void The_build_run_lists_the_file_of_a_withheld_definition() {
    using var scope = new ReleaseScope();
    ExReleases.Declare(_domain, "alpha", ["alpha", "later"]);
    Assembly asm = ModAssembly(providesPress: true, release: "later");

    var run = DefinitionBuild.Run(
      asm,
      _domain,
      _files.Path("assets"),
      _files.Path("shipped")
    );

    Assert.Equal([$"{_domain}/blocktypes/press.json"], run.LeftOut);
  }

  // Fails when LeftOut passes over a recipe file whose every entry is dropped, or lists a shipped
  // definition.
  [Fact]
  public void Left_out_holds_withheld_definitions_and_emptied_recipe_files() {
    using var scope = new ReleaseScope();
    ExReleases.Declare(_domain, "alpha", ["alpha", "later"]);
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "kept"));
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "held").Release("later")
    );
    foreach (string output in new[] { "kept", "held" }) {
      ExRecipeDef recipe = ExRecipeDef.Create(_domain, "grid", output);
      recipe.Grid(g =>
        g.Name(output)
          .Pattern("A")
          .Size(1, 1)
          .Ingredient("A", i => i.Item("game:stick"))
          .OutputItem($"{_domain}:{output}")
      );
      ExDefinitions.RegisterRecipe(recipe);
    }

    Assert.Equal(
      ["itemtypes/held.json", "recipes/grid/held.json"],
      DefinitionBuild
        .LeftOut()
        .Select(l => l.Path)
        .Order(StringComparer.Ordinal)
    );
  }

  private AssetLocation At(string path) => new(_domain, path);

  // The locations the mod system injects over `files`, of the registered definitions.
  private List<AssetLocation> Injected(params string[] files) {
    var world = new TestWorld();
    var assets = files.ToDictionary(At, _ => Substitute.For<IAsset>());
    world.Api.Assets.AllAssets.Returns(assets);
    var added = new List<AssetLocation>();
    world
      .Api.Assets.When(a => a.Add(Arg.Any<AssetLocation>(), Arg.Any<IAsset>()))
      .Do(call => added.Add(call.Arg<AssetLocation>()));
    new ExDefinitionModSystem().AssetsLoaded(world.Api);
    return [.. added.Where(l => l.Domain == _domain)];
  }

  // Fails when a definition of a built domain is injected over its file (loaded twice), when one with no
  // file is left out, or when a skipped definition is not recorded as injected.
  [Fact]
  public void A_built_definition_with_a_file_is_not_injected() {
    using var scope = new ReleaseScope();
    Assembly asm = ModAssembly(built: true);
    var block = ExBlockDef.Create(_domain, "press");
    var item = ExItemDef.Create(_domain, "slag");
    var recipe = ExRecipeDef.Create(_domain, "grid", "pipes");
    ExDefinitions.RegisterBlock(block, asm);
    ExDefinitions.RegisterItem(item, asm);
    ExDefinitions.RegisterRecipe(recipe, asm);
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "filed"));
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "bare"));

    List<AssetLocation> injected = Injected(
      "blocktypes/press.json",
      "itemtypes/slag.json",
      "recipes/grid/pipes.json",
      "itemtypes/filed.json"
    );

    Assert.Equal([At("itemtypes/bare.json")], injected);
    Assert.True(ExDefinitions.WasInjected(block.Location));
    Assert.True(ExDefinitions.WasInjected(recipe.Location));
  }

  // Fails when a mod without the build step loses its injection to a file of the same location.
  [Fact]
  public void A_definition_of_an_unbuilt_mod_is_injected_over_a_file() {
    using var scope = new ReleaseScope();
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag"),
      ModAssembly()
    );

    Assert.Equal([At("itemtypes/slag.json")], Injected("itemtypes/slag.json"));
  }

  // Fails when the mod system reads the files while a release override is in force.
  [Fact]
  public void A_release_override_injects_over_the_built_files() {
    using var scope = new ReleaseScope();
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag"),
      ModAssembly(built: true)
    );
    ExReleases.Env = "all";

    Assert.Equal([At("itemtypes/slag.json")], Injected("itemtypes/slag.json"));
  }

  // Fails when another assembly's definition at a built location gives way to the file.
  [Fact]
  public void A_definition_another_assembly_replaces_is_injected() {
    using var scope = new ReleaseScope();
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag"),
      ModAssembly(built: true)
    );
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag").MaxStackSize(3)
    );

    Assert.Equal([At("itemtypes/slag.json")], Injected("itemtypes/slag.json"));
  }

  // Fails when a decorator of another assembly, found before or after the definition, leaves the file
  // standing for what it changed, or an untouched definition is injected.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_definition_another_assemblys_decorator_changes_is_injected(
    bool decoratorFirst
  ) {
    using var scope = new ReleaseScope();
    Assembly asm = ModAssembly(built: true);
    // The first registration marks the domain built.
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "plain"), asm);
    if (decoratorFirst)
      ExDefinitions.DiscoverDecorators(typeof(PlantedDecorator).Assembly);
    ExDefinitions.RegisterBlock(ExBlockDef.Create(_domain, "decorated"), asm);
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "decorated"), asm);
    if (!decoratorFirst)
      ExDefinitions.DiscoverDecorators(typeof(PlantedDecorator).Assembly);

    Assert.Equal(
      [At("blocktypes/decorated.json"), At("itemtypes/decorated.json")],
      Injected(
        "blocktypes/decorated.json",
        "itemtypes/decorated.json",
        "itemtypes/plain.json"
      )
    );
  }

  // Changes the definitions coded "decorated" of this class's planted domains only.
  private sealed class PlantedDecorator
    : IExBlockDefDecorator,
      IExItemDefDecorator {
    public void Decorate(ExBlockDef def) {
      if (Planted(def.Domain, def.Code))
        def.MaxStackSize(3);
    }

    public void Decorate(ExItemDef def) {
      if (Planted(def.Domain, def.Code))
        def.MaxStackSize(3);
    }

    private static bool Planted(string domain, string code) =>
      domain.StartsWith("planteddefs", StringComparison.Ordinal)
      && code == "decorated";
  }

  // Fails when the run misses a file the release loads otherwise (withheld variants, spread textures),
  // lists one that stands as it is, or keeps an earlier run's files.
  [Fact]
  public void The_build_run_writes_the_shipped_form_of_a_file_that_differs() {
    using var scope = new ReleaseScope();
    ExDefinitions.RegisterItem(
      ExItemDef
        .Create(_domain, "rod")
        .VariantGroup("metal", "iron", "steel")
        .ReleaseVariants("later", "rod-steel")
    );
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag").Shape("item/lump").TextureAll("a")
    );
    ExDefinitions.RegisterItem(
      ExItemDef
        .Create(_domain, "ash")
        .Shape($"{_domain}:item/lump")
        .TextureAll("a")
    );
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "kept"));
    Plant("shapes/item/lump.json", """{ "textures": { "ore": "x" } }""");
    foreach (ExItemDef def in ExDefinitions.Items)
      Plant(def.Location.Path, def.ToJson().ToString());
    _files.Write($"shipped/{_domain}/itemtypes/stale.json", "{}");
    // Declared after the planting: the tracked files hold every release.
    ExReleases.Declare(_domain, "alpha", ["alpha", "later"]);

    IReadOnlyList<string> shipped = DefinitionBuild.WriteShipped(
      _domain,
      _files.Path("assets"),
      _files.Path("shipped")
    );

    JObject Written(string code) =>
      JObject.Parse(
        System.IO.File.ReadAllText(
          _files.Path($"shipped/{_domain}/itemtypes/{code}.json")
        )
      );
    Assert.Equal(
      [$"{_domain}/itemtypes/ash.json", $"{_domain}/itemtypes/rod.json"],
      shipped
    );
    Assert.Equal("rod-steel", (string?)Written("rod")["skipVariants"]![0]);
    Assert.Equal("a", (string?)Written("ash")["textures"]!["ore"]!["base"]);
    Assert.False(
      System.IO.File.Exists(
        _files.Path($"shipped/{_domain}/itemtypes/stale.json")
      )
    );
  }

  // Fails when a shape the build cannot read passes for one with no texture keys.
  [Fact]
  public void The_build_run_refuses_a_shape_of_a_third_domain() {
    using var scope = new ReleaseScope();
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "slag").Shape("other:item/lump").TextureAll("a")
    );

    var thrown = Assert.Throws<InvalidOperationException>(() =>
      DefinitionBuild.WriteShipped(
        _domain,
        _files.Path("assets"),
        _files.Path("shipped")
      )
    );
    Assert.Contains("other:shapes/item/lump.json", thrown.Message);
  }

  // Fails when the harness keeps the file of a shipped or a withheld definition, or removes it so that
  // the next asset takes its slot instead of the end.
  [Fact]
  public void The_harness_drops_the_definition_files_and_appends_what_follows() {
    using var scope = new ReleaseScope();
    ExReleases.Declare(_domain, "alpha", ["alpha", "later"]);
    ExDefinitions.RegisterItem(ExItemDef.Create(_domain, "shipped"));
    ExDefinitions.RegisterItem(
      ExItemDef.Create(_domain, "held").Release("later")
    );
    AssetLocation Item(string code) => new(_domain, $"itemtypes/{code}.json");
    var assets = new[] { "shipped", "first", "held", "last" }.ToDictionary(
      Item,
      _ => Substitute.For<IAsset>()
    );

    TestWorld.DropDefinitionFiles(assets);
    assets.Add(Item("injected"), Substitute.For<IAsset>());

    Assert.Equal([Item("first"), Item("last"), Item("injected")], assets.Keys);
  }

  // Fails when GoldenBlocktypes lists no asset file, or Premise.Covers cuts its path at the
  // goldens folder alone.
  [Fact]
  public void The_golden_blocktypes_take_in_the_domains_blocktype_files() {
    Plant("blocktypes/forming/press.json", PressFile);

    string listed = Assert.Single(SelectorCoverage.GoldenBlocktypes(_domain));

    Assert.Equal(
      _files.Path($"assets/{_domain}/blocktypes/forming/press.json"),
      System.IO.Path.GetFullPath(System.IO.Path.Combine(RepoPaths.Root, listed))
    );
    Premise.Covers([$"{_domain}/blocktypes/forming/press.json"], _domain);
  }

  private TestWorld Loaded(params (string Path, string Text)[] blocktypes) {
    var world = new TestWorld();
    world
      .Api.Assets.GetMany("blocktypes/", _domain)
      .Returns([
        .. blocktypes.Select(t =>
          ExSyntheticAsset.Create(
            new AssetLocation(_domain, t.Path),
            Encoding.UTF8.GetBytes(t.Text),
            new ExDefinitionOrigin()
          )
        ),
      ]);
    return world;
  }

  // Fails when BlockDefinitions leaves the blocktype files out, or yields the injected asset of a
  // registered definition as a second one.
  [Fact]
  public void A_loaded_blocktype_file_is_a_definition_beside_the_registered_ones() {
    ExBlockDef crate = ExBlockDef.Create(_domain, "crate");
    ExDefinitions.RegisterBlock(crate);
    using TestWorld world = Loaded(
      ("blocktypes/crate.json", crate.ToJson().ToString()),
      ("blocktypes/forming/press.json", PressFile)
    );

    var defs = new AssetCheckSource(world.Api).BlockDefinitions(_domain);

    Assert.Equal(
      ["blocktypes/crate.json", "blocktypes/forming/press.json"],
      defs.Select(d => d.Location.Path)
    );
  }

  // Fails when ExDefFile reads a root or group key in its own case only, keeps a disabled file, or
  // DefinitionCatalogueCheck multiplies a group that is added.
  [Fact]
  public void The_catalogue_check_reads_a_file_as_the_games_loader_does() {
    using TestWorld world = Loaded(
      (
        "blocktypes/chest.json",
        """
        { "Code": "chest", "variantGroups": [{ "Code": "size", "States": ["small"] }] }
        """
      ),
      (
        "blocktypes/lamp.json",
        """
        { "code": "lamp", "variantgroups": [
          { "code": "metal", "states": ["iron"] },
          { "code": "broken", "states": ["broken"], "Combine": "Add" } ] }
        """
      ),
      ("blocktypes/off.json", """{ "code": "off", "Enabled": false }"""),
      ("blocktypes/gone.json", """{ "code": "gone" }""")
    );
    foreach (
      (string code, int id) in new[]
      {
        ("chest-small", 900),
        ("lamp-iron", 901),
        ("lamp-broken", 902),
      }
    )
      world.Register(
        new Block { Code = new AssetLocation(_domain, code), BlockId = id }
      );

    var source = new AssetCheckSource(world.Api);

    CheckResult result = DefinitionCatalogueCheck.Run(source, _domain);

    Assert.Equal(
      ["chest", "lamp", "gone"],
      source.BlockDefinitions(_domain).Select(d => d.Code)
    );
    Assert.StartsWith(
      $"{_domain}:gone registers no block",
      Assert.Single(result.Errors)
    );
  }
}
