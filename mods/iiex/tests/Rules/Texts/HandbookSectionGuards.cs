using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every staged iiex machine names an iiex text page for its Guide line and has a Built in
/// place section on its handbook page, and the machine placed off its page variant opens a page of its
/// own family from every cell.</summary>
[Collection(IiexWorldCollection.Name)]
public class HandbookSectionGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string RccName = "ExRightClickConstructable";
  private const int Stride = 16;
  private const int Reach = 8;
  private const int CellsPerLayer = 16;
  private const int LayerHeight = 12;

  private static readonly string[] NotAlpha = ["engine/watt", "boiler/cornish"];

  private readonly TestWorld _world = shared.World;

  private static IEnumerable<JToken> BehaviorLists(JObject json) {
    if (json["entityBehaviors"] is JToken plain)
      yield return plain;
    else if (json["entityBehaviorsByType"] is JObject byType)
      foreach (JProperty entry in byType.Properties())
        yield return entry.Value;
  }

  private static IEnumerable<ExBlockDef> StagedDefs() =>
    DefinitionGoldens
      .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .OfType<ExBlockDef>()
      .Where(def =>
        BehaviorLists(def.ToJson())
          .Any(list => list.Any(b => (string?)b["name"] == RccName))
      );

  private static HashSet<string> TextPageCodes() =>
    [
      .. Directory
        .GetFiles(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "handbook"),
          "*.json"
        )
        .Select(f => (string?)JObject.Parse(File.ReadAllText(f))["pageCode"])
        .OfType<string>(),
    ];

  // A machine of one stage is placed whole and has no Built in place rows.
  private static int StageCount(ExBlockDef def) =>
    BehaviorLists(def.ToJson())
      .SelectMany(list => list)
      .First(b => (string?)b["name"] == RccName)["properties"]![
      "stages"
    ]!.Count();

  private static string Name(ExBlockDef def) =>
    DefinitionGoldens.RelativePath(def)[
      "iiex/blocktypes/".Length..^".json".Length
    ];

  /// <summary>One case per staged def that is not on the non-alpha list.</summary>
  public static IEnumerable<object[]> Cases() =>
    StagedDefs()
      .Where(d => d.ToJson()["attributes"]?["handbook"]?["exclude"] is null)
      .Select(Name)
      .Except(NotAlpha)
      .Select(n => new object[] { n });

  // Fails when no staged def is guarded, or the list of non-alpha machines names a def that is not staged.
  [Fact]
  public void The_guarded_set_is_the_staged_machines_less_the_non_alpha_ones() {
    string[] staged = [.. StagedDefs().Select(Name)];
    Assert.NotEmpty(Cases());
    Assert.All(NotAlpha, name => Assert.Contains(name, staged));
  }

  // Fails when a loaded block falls in the families of two staged machines, as the two bedding floors would by
  // their shared code alone.
  [Fact]
  public void Each_loaded_block_belongs_to_one_staged_machine_at_most() {
    ExBlockDef[] defs = [.. StagedDefs()];
    string[] shared =
    [
      .. _world
        .World.Blocks.Where(b => b.Code != null)
        .Where(b => defs.Count(d => Of(d, b)) > 1)
        .Select(b => b.Code.ToString()),
    ];
    Assert.Empty(shared);
  }

  private static bool Of(ExBlockDef def, Block block) =>
    block.Code.Domain == "iiex"
    && WildcardUtil.Match(new AssetLocation(def.Any), block.Code)
    && def.VariantGroups.All(g =>
      block.Variant.TryGetValue(g.Name, out string? state)
      && g.States.Contains(state)
    );

  private Block PlacedVariant(string name, Block[] family) =>
    name switch {
      "mpenergy/breastwheel"
      or "mpenergy/breastwheellarge"
      or "mpenergy/breastwheelmirror"
      or "mpenergy/breastwheellargemirror" => family.First(b =>
        b.Variant["brick"] != "cream"
      ),
      "forming/boltcutter" => family.First(b =>
        b.Variant["orientation"] == "e"
      ),
      "forming/rollingmill" => family.First(b =>
        b.Variant["orientation"] == "e"
      ),
      "ore/beddingfloor" => family.First(b => b.Variant["brick"] != "cream"),
      "ore/beddingfloortimber" => family.First(b => b.Variant["wood"] != "oak"),
      _ => family.FirstOrDefault(b =>
        !HandbookText.HasPage(
          _world.ClientApi,
          GuiHandbookItemStackPage.PageCodeForStack(new ItemStack(b))
        )
      ) ?? family[^1],
    };

  // Fails when a staged machine names no iiex text page, a machine of several stages has no Built in place section, or a cell
  // of the machine placed off its page variant opens a page the handbook lacks, or one of another family, or any page when hidden.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_staged_machine_has_a_guide_and_a_built_in_place_section_and_opens_a_page_of_its_family(
    string name
  ) {
    ExBlockDef def = StagedDefs().Single(d => Name(d) == name);
    Block[] family =
    [
      .. _world
        .World.Blocks.Where(b => b.Code != null && Of(def, b))
        .OrderBy(b => b.BlockId),
    ];
    Assert.NotEmpty(family);
    ClearUnresolvedStacks();
    StartPower();
    var capi = _world.ClientApi;

    string[] lines = HandbookText.Lines(capi, new ItemStack(family[0]));
    string? textPage = (string?)
      def.ToJson()["attributes"]?["handbook"]?["page"];
    Assert.False(
      string.IsNullOrEmpty(textPage),
      $"{name}: names no handbook text page"
    );
    Assert.True(
      TextPageCodes().Contains(textPage!),
      $"{name}: names {textPage}, which no iiex config/handbook page has"
    );
    if (StageCount(def) > 1) {
      int heading = Array.IndexOf(
        lines,
        Lang.Get(ExlibLang.HandbookBuiltinplace)
      );
      Assert.True(
        heading >= 0,
        $"{name}: no Built in place heading in {string.Join(" | ", lines)}"
      );
      Assert.True(
        heading + 1 < lines.Length,
        $"{name}: Built in place has no row"
      );
      Assert.StartsWith(
        Lang.Get(ExlibLang.HandbookBuiltinplaceStage, 1),
        lines[heading + 1]
      );
    }

    Block block = PlacedVariant(name, family);
    BlockPos pos = Place(name, block);
    int reserved = ReservedCount(block, pos);
    int found = Cells(pos).Count();
    Assert.True(
      found == reserved + 1,
      $"{block.Code}: {found} cells found for {reserved} filler cells"
    );
    // A mirrored hand's cells open the drawn hand's page.
    HashSet<string> familyPages =
    [
      .. family
        .Concat(
          family.Select(b =>
            b.GetBehavior<BlockBehaviorExSideChoice>()?.DrawnHand(_world.World)
            ?? b
          )
        )
        .Select(b =>
          GuiHandbookItemStackPage.PageCodeForStack(new ItemStack(b))
        ),
    ];
    bool listed = familyPages.Any(p => HandbookText.HasPage(capi, p));
    var wrong = new List<string>();
    foreach (BlockPos cell in Cells(pos)) {
      string? page = HandbookText.PickPage(capi, cell);
      if (
        listed
          ? page == null
            || !HandbookText.HasPage(capi, page)
            || !familyPages.Contains(page)
          : page != null && HandbookText.HasPage(capi, page)
      )
        wrong.Add(
          $"{_world.World.BlockAccessor.GetBlock(cell).Code} at {cell.X - pos.X},{cell.Y - pos.Y},{cell.Z - pos.Z}: {page ?? "null"}"
        );
    }
    Assert.True(
      wrong.Count == 0,
      $"{block.Code}: cells that open no page of a listed family, or any page of a hidden one:\n  "
        + string.Join("\n  ", wrong)
    );
  }

  private static readonly string[] Locales = ["en", "ru", "uk"];

  private HandbookControl[] Controls() =>
    [
      .. _world
        .World.Blocks.Where(b => b.Code?.Domain == "iiex")
        .Select(b => b.GetCollectibleInterface<IHandbookOperatingHelp>())
        .OfType<IHandbookOperatingHelp>()
        .SelectMany(h => h.GetHandbookOperatingHelp(_world.ClientApi)),
    ];

  // Fails when a control has no name code, or its code has no value in a locale of iiex.
  [Fact]
  public void Every_named_control_resolves_in_en_ru_and_uk() {
    HandbookControl[] controls = Controls();
    Assert.NotEmpty(controls);
    Assert.All(controls, c => Assert.NotNull(c.NameLangCode));
    string[] codes = [.. controls.Select(c => c.NameLangCode!).Distinct()];
    var missing = new List<string>();
    foreach (string locale in Locales) {
      var lang = JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{locale}.json")
        )
      );
      foreach (string code in codes)
        if (string.IsNullOrWhiteSpace((string?)lang[code["iiex:".Length..]]))
          missing.Add($"{locale}: {code}");
    }
    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when the hollow fire's mouth is dropped from the controls its handbook page lists, or lists more than
  // its two lines.
  [Fact]
  public void The_hollow_fire_lists_its_mouth_with_the_lay_and_take_lines() {
    HandbookControl mouth = Controls()
      .First(c => c.NameLangCode == "iiex:handbook-control-hollowfire-mouth");
    Assert.Equal(
      ["iiex:blockhelp-hollowfire-lay", "iiex:blockhelp-hollowfire-take"],
      mouth.Interactions.Select(i => i.ActionLangCode)
    );
  }

  // Fails when the hollow fire's coke heap is dropped from the controls its handbook page lists.
  [Fact]
  public void The_hollow_fire_lists_its_coke_heap_with_the_coke_light_and_rake_lines() {
    HandbookControl fuel = Controls()
      .First(c => c.NameLangCode == "iiex:handbook-control-hollowfire-fuel");
    Assert.Equal(
      [
        "iiex:blockhelp-hollowfire-coke",
        "iiex:blockhelp-hollowfire-light",
        "iiex:blockhelp-hollowfire-rake",
      ],
      fuel.Interactions.Select(i => i.ActionLangCode)
    );
  }

  private int ReservedCount(Block block, BlockPos pos) =>
    block
      .GetType()
      .GetMethod(
        "ReservedCells",
        BindingFlags.Instance | BindingFlags.NonPublic
      )
      ?.Invoke(block, [_world.World, pos])
      is ICollection<FillerCell> cells
      ? cells.Count
      : BlockLayouts.FillerOffsets(block)?.AsArray()?.Length ?? 0;

  private void StartPower() {
    if (_world.Mods.GetModSystem<MechanicalPowerMod>() != null)
      return;
    var power = new MechanicalPowerMod();
    _world.Mods.Register(power);
    power.Start(_world.Api);
  }

  private void ClearUnresolvedStacks() {
    var capi = _world.ClientApi;
    foreach (CollectibleObject c in capi.World.Collectibles)
      try {
        c.GetHandBookStacks(capi);
      } catch (NullReferenceException) {
        c.CreativeInventoryStacks = null;
      }
  }

  private BlockPos Place(string name, Block block) {
    int n = Array.IndexOf([.. Cases().Select(c => (string)c[0])], name);
    int slot = n % CellsPerLayer;
    var pos = new BlockPos(
      slot % 4 * Stride + Stride / 2,
      5 + n / CellsPerLayer * LayerHeight,
      slot / 4 * Stride + Stride / 2
    );
    BlockEntity principal = _world.World.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    principal.CreateBehaviors(block, _world.World);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, principal);
    _world.Initialize(principal);
    principal.OnBlockPlaced(null);
    BlockEntity[] fillers =
    [
      .. Cells(pos).Skip(1).Select(p => _world.GetBlockEntity(p)!),
    ];
    ClientTwin.Stand(_world, fillers);
    return pos;
  }

  private IEnumerable<BlockPos> Cells(BlockPos pos) {
    yield return pos;
    for (int dx = -Reach; dx <= Reach; dx++)
      for (int dy = -9; dy <= 8; dy++)
        for (int dz = -Reach; dz <= Reach; dz++) {
          var p = new BlockPos(pos.X + dx, pos.Y + dy, pos.Z + dz);
          if (
            _world.GetBlockEntity(p) is BlockEntityStructureFiller f
            && f.Principal != null
            && f.Principal.Equals(pos)
          )
            yield return p;
        }
  }
}
