using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.CastIron;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins that every pattern parses and every pattern output names an item or block that exists.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastPartCatalogueTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  #region Every pattern parses

  [Theory]
  [MemberData(nameof(PatternTypes))]
  public void Every_pattern_has_a_spec_from_its_jobs(string type) {
    Assert.True(
      CastingJobSeeds.TryAll(
        type,
        out IReadOnlyList<MoldSpec> specs,
        out string? error
      ),
      $"{type}: {error}"
    );
    Assert.NotEmpty(specs);
    Assert.All(specs, spec => Assert.True(spec.Capacity > 0));
  }

  public static TheoryData<string> PatternTypes() {
    var data = new TheoryData<string>();
    foreach (string t in PatternItemDefinitions.PatternTypes)
      data.Add(t);
    return data;
  }

  #endregion

  #region Every output names something real

  /// <summary>What <paramref name="spec"/> names that no item or block of iiex is: its output and its core.</summary>
  private static IEnumerable<string> Unresolved(string type, MoldSpec spec) {
    if (!DefinitionCatalogue.Resolves(spec.Output, "iiex", Iiex))
      yield return $"{type} -> {spec.Output.Type} {spec.Output.Code}";
    if (
      spec.Core is { } core
      && !DefinitionCatalogue.Resolves(
        new JsonItemStack {
          Type = EnumItemClass.Item,
          Code = new AssetLocation(core),
        },
        "iiex",
        Iiex
      )
    )
      yield return $"{type} -> core {core}";
  }

  [Fact]
  public void Every_pattern_output_names_a_real_item_or_block() {
    var missing = new List<string>();

    foreach (string type in PatternItemDefinitions.PatternTypes) {
      Assert.True(
        CastingJobSeeds.TryAll(
          type,
          out IReadOnlyList<MoldSpec> specs,
          out string? err
        ),
        err
      );
      foreach (MoldSpec spec in specs)
        missing.AddRange(Unresolved(type, spec));
    }

    Assert.True(
      missing.Count == 0,
      "pattern outputs naming nothing:\n  " + string.Join("\n  ", missing)
    );
  }

  // Fails when the catalogue check stops reading a spec's core: a core naming no item passes.
  [Fact]
  public void Core_naming_no_item_rejected() {
    var spec = new MoldSpec(
      1,
      "pitflask",
      "iiex:casting/pitflask-filling-x",
      1,
      100,
      [new Cuboidf(0, 0, 0, 1, 1, 1)],
      FillOrder.Chain,
      new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("game:ingot-iron"),
      },
      0f,
      Core: "iiex:drysandcore-no-such-kind"
    );

    Assert.Equal(
      ["castx -> core iiex:drysandcore-no-such-kind"],
      Unresolved("castx", spec)
    );
  }

  // Fails when iiex's catalogue stops declaring a station its patterns name, or drops the closed mould the long flask takes.
  [Fact]
  public void Every_pattern_passes_the_Industry_validation_against_the_four_stations() {
    using var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("iiex")]);
    Assert.Equal(
      ["iiex:floorflask", "iiex:longflask", "iiex:pitflask", "iiex:smallflask"],
      CastingWork.Stations.Select(k => k.Code).Order().ToArray()
    );
    Assert.NotEmpty(PatternItemDefinitions.PatternTypes);
    foreach (string type in PatternItemDefinitions.PatternTypes)
      Assert.Equal(
        CastingJobSpecs.Casts().Count(c => c.Type == type),
        CastingWork
          .SpecsOf(
            new Item { Code = new AssetLocation("iiex", $"pattern-{type}") }
          )
          .Count
      );
  }

  [Fact]
  public void The_catalogue_check_can_actually_fail() {
    var bogus = new JsonItemStack {
      Type = EnumItemClass.Item,
      Code = new AssetLocation("iiex:no-such-thing-anywhere"),
    };

    Assert.False(DefinitionCatalogue.Resolves(bogus, "iiex", Iiex));
  }

  [Fact]
  public void An_outside_domain_is_treated_as_resolvable() {
    // Codes outside the mod's own domain are treated as resolvable.
    var vanilla = new JsonItemStack {
      Type = EnumItemClass.Item,
      Code = new AssetLocation("game:ingot-iron"),
    };

    Assert.True(DefinitionCatalogue.Resolves(vanilla, "iiex", Iiex));
  }

  #endregion

  #region Patterns by station

  private static MoldSpec SpecAt(string type, string size) {
    Assert.True(
      CastingJobSeeds.TryFor(type, size, out MoldSpec? spec, out string? error),
      $"{type} at {size}: {error}"
    );
    return spec!;
  }

  // Fails when the newels are poured on the floor, a pour yields other than six, or a piece's metal is other than the
  // record's 467 u.
  [Fact]
  public void A_newel_pour_stands_six_in_the_pit_and_has_no_floor_route() {
    MoldSpec spec = SpecAt("castnewels", "pitflask");

    Assert.Equal(
      (6, 6, 467),
      (
        spec.Pieces,
        spec.Cavity.Length,
        StructuralCastItemDefinitions.NewelUnits
      )
    );
    Assert.Equal(6, spec.Output.Quantity);
    Assert.False(
      CastingJobSeeds.TryFor("castnewels", "floorflask", out _, out _)
    );
  }

  // Fails when a newel's box on either canal side is shallower or deeper than the post is tall.
  [Fact]
  public void A_newel_mould_holds_the_whole_post() {
    double tall = Length(
      (JArray)
        JObject.Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "shapes",
              "castiron",
              "item",
              "castnewel.json"
            )
          )
        )["elements"]!,
      1
    );
    MoldSpec spec = SpecAt("castnewels", "pitflask");

    foreach (FeedSide side in new[] { FeedSide.Left, FeedSide.Right })
      Assert.All(
        spec.ForSide(side).Cavity,
        box => Assert.Equal(tall, (double)box.Y2 - box.Y1, 3)
      );
  }

  // Fails when a part loses its pit entry or a canal side of it, pours another count there, or loses the flask it is also cast at.
  [Theory]
  [InlineData("castbellyhelvestandard", 1, 1, "longflask", 3)]
  [InlineData("castbeam", 1, 1, "longflask", 1)]
  [InlineData("castrollingmillapron", 4, 2, "longflask", 2)]
  [InlineData("casttakeoffstandard", 1, 1, "longflask", 1)]
  [InlineData("castwallbox", 2, 2, "longflask", 10)]
  [InlineData("castwallboxmain", 2, 2, "floorflask", 2)]
  [InlineData("castbellyhelvestock", 1, 1, "floorflask", 1)]
  [InlineData("castbellyhelveanvil", 1, 1, "floorflask", 1)]
  public void A_part_stood_in_the_pit_keeps_its_other_flask(
    string type,
    int leftPieces,
    int rightPieces,
    string size,
    int pieces
  ) {
    MoldSpec atPit = SpecAt(type, "pitflask");
    MoldSpec other = SpecAt(type, size);

    Assert.Equal(
      (leftPieces, leftPieces, pieces),
      (atPit.Pieces, atPit.Cavity.Length, other.Pieces)
    );
    Assert.Equal(rightPieces, atPit.ForSide(FeedSide.Right).Cavity.Length);
    Assert.Equal(other.Output.Code, atPit.Output.Code);
  }

  // Fails when a pattern gains or loses a station: the sets are listed, not derived.
  [Fact]
  public void Each_stations_pattern_set_is_pinned() {
    Assert.Equal(
      [
        "castcanalplate",
        "castingotmold",
        "castshankladle",
        "castgearblankpinion",
        "castcountercase",
        "castbreastwheelcentre",
        "casthandwheel",
        "bushblankbrass",
        "castpipecap",
        "castvalveframe",
        "castvalvegate",
        "castdrillpressheadcone",
        "castdrillpressbasecone",
        "castdrillpressbrackets",
        "castrollingmillchock",
      ],
      CastingJobSpecs.PatternTypesAt("smallflask")
    );
    Assert.Equal(
      [
        "castflywheelstandardsole",
        "castflywheelspoke",
        "castflywheelboss",
        "castflywheellargepedestal",
        "castflywheellargebearer",
        "castflywheellargeendframe",
        "castflywheellargearm",
        "castflywheellargerim",
        "castbillets",
        "castblooms",
        "castslab",
        "castchequerplates",
        "castwallbox",
        "castlongflaskcopesideeast",
        "castlongflaskcopewest",
        "castbellyhelvehelve",
        "castbellyhelvestandard",
        "castbellyhelvecamring",
        "castbeam",
        "castanvil",
        "castpuddlinghearthsides",
        "castpuddlingchimneytop",
        "castbellyhelvepropstand",
        "castbreastwheelshroud",
        "castbreastwheellargeshroud",
        "castbreastwheellargemiddlering",
        "castbreastwheellargestays",
        "castbreastwheellargeshuttle",
        "castpulley2half",
        "casttakeoffstandard",
        "castkilnfloorplate",
        "castladlestandard",
        "castladlesupportstandard",
        "castshearsoleplates",
        "castshearbladestandard",
        "castshearsideframes",
        "castshearlever",
        "castbedsection",
        "castlathesaddle",
        "castlatheheadstock",
        "castlathepoppet",
        "castlathefaceplate",
        "castshaperframe",
        "castshaperways",
        "castshaperrocker",
        "castshaperram",
        "castshapertoolhead",
        "castdrillpresstie",
        "castdrillpresscolumn",
        "castdrillpresstable",
        "castdrillpresssleeve",
        "castsoleplatehalf",
        "castrollingmillbed",
        "castrollingmillapron",
        "castnailmachinebasewalls",
        "castnailmachinebasedeck",
        "castboltcutterbed",
        "castboltcutterhead",
        "castrivetmachinebed",
        "castrivetmachineframen",
        "castrivetmachineframes",
        "casthollowfireupright",
        "casthollowfireframe",
        "casthollowfireroofplate",
        "casthollowfirefront",
        "casthollowfiredoorpost",
      ],
      CastingJobSpecs.PatternTypesAt("longflask")
    );
    Assert.Equal(
      [
        "castflywheelspoke",
        "castflywheelboss",
        "castflywheellargeboss",
        "castgearblankspur",
        "castgearblankbevel",
        "castchequerplates",
        "castwallbox",
        "castbearingblock",
        "castwallboxmain",
        "castbuckstay",
        "castgratebars",
        "castendplates",
        "castroundflanges",
        "castsquareflanges",
        "castbracket",
        "castcasingplates",
        "castladlesupportlaunder",
        "castgrating",
        "caststanchions",
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopehinge",
        "castlongflaskcopeanchor",
        "castlongflaskdragside",
        "castlongflaskdragcornerl",
        "castlongflaskdragcornerr",
        "castlongflaskdragendnorth",
        "castlongflaskdragendsouth",
        "castlongflaskdragbar",
        "castbellyhelvestock",
        "castbellyhelvepropstand",
        "castbellyhelveanvil",
        "castbreastwheelringshroud",
        "castbreastwheelbeam",
        "castbreastwheellargeringshroud",
        "castbreastwheellargebeam",
        "castbreastwheellargestays",
        "castpulley1",
        "castlinegearblank16",
        "castlinegearblank21",
        "castlinegearblank11",
        "castcouplingbox",
        "castsoleplatefull",
        "castkilneyedoor",
        "castkilnringsegment",
        "casttakeoffpitwheel",
        "castdrillpressheadfittings",
        "castlathebrackets",
        "castslide",
        "castnailmachinewheel",
        "castnailmachinecutter",
        "castnailmachineramlever",
        "castnailmachineheadingram",
        "castboltcutterlegs",
        "castboltcutterdiecarriage",
        "castboltcuttertapcarriage",
        "castrivetmachinerivetblock",
        "castrivetmachineheadgear",
        "casthollowfirehearthplates",
      ],
      CastingJobSpecs.PatternTypesAt("floorflask")
    );
    Assert.Equal(
      [
        "castshaft",
        "castrollerblanks",
        "castchequerplates",
        "castwallbox",
        "castwallboxmain",
        "castgratebars",
        "castendplates",
        "castsquareflanges",
        "castcolumnbaseround",
        "castcolumnshaftround",
        "castcolumnheadround",
        "castcolumnbasesquare",
        "castcolumnshaftsquare",
        "castcolumnheadsquare",
        "castcasingplates",
        "castgrating",
        "castnewels",
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopeanchor",
        "castlongflaskdragside",
        "castlongflaskdragendnorth",
        "castlongflaskdragendsouth",
        "castlongflaskdragbar",
        "castbellyhelvestandard",
        "castbeam",
        "castbellyhelvestock",
        "castbellyhelveanvil",
        "castbreastwheelbeam",
        "castbreastwheelshuttle",
        "castbreastwheellargebeam",
        "castbreastwheellargestays",
        "castlinegearblank11",
        "casttakeoffstandard",
        "castkilncone",
        "castkilnhead",
        "castkilneyeframe",
        "castpipestraight",
        "castpipebend",
        "castpipetjunction",
        "castpipexjunction",
        "castpipejunction",
        "castpipecorner",
        "castvalvebodymain",
        "castshaperstandard",
        "castshapertable",
        "castdrillpresshead",
        "castlathebrackets",
        "castrollingmillstandard",
        "castrollingmillapron",
        "castrollingmillpinionstand",
        "casthollowfirereducer",
        "casthollowfirenozzle",
        "casthollowfiretueiron",
        "casthollowfirecock",
        "casttuyere",
      ],
      CastingJobSpecs.PatternTypesAt("pitflask")
    );
    Assert.Equal(
      CastingJobSpecs.PatternTypesAt("longflask"),
      CastingJobSpecs.LongFlaskPatternTypes
    );
  }

  [Fact]
  public void The_cast_stock_route_is_all_cast_at_the_long_flask() {
    Assert.All(
      Items.Stock.CastStockItemDefinitions.Forms.Select(f => f.Pattern),
      type => Assert.Contains(type, CastingJobSpecs.LongFlaskPatternTypes)
    );
  }

  [Fact]
  // Fails when the cast ladle bowl's units leave 700 (the barrel's 200 returning, say), or it is cast at another station.
  public void The_cast_ladle_bowl_is_seven_hundred_units_at_the_small_flask() {
    Assert.Equal(700, SpecAt("castshankladle", "smallflask").Capacity);
    Assert.Equal(
      CastPartItemDefinitions.CastShankLadleUnits,
      SpecAt("castshankladle", "smallflask").Capacity
    );
  }

  [Fact]
  // Fails when the cast pipe cap is poured at another station than the small flask, or one pour makes other than one cap.
  public void PipeCap_PouredInSmallFlask() {
    Assert.Contains(
      "castpipecap",
      CastingJobSpecs.PatternTypesAt("smallflask")
    );
    Assert.DoesNotContain(
      "castpipecap",
      CastingJobSpecs.PatternTypesAt("pitflask")
    );
    Assert.DoesNotContain(
      "castpipecap",
      CastingJobSpecs.PatternTypesAt("floorflask")
    );
    Assert.Contains(
      CastingJobSpecs.Casts(),
      c =>
        c.Type == "castpipecap"
        && c.Code == "iiex:pipecap-cast"
        && c.Size == "smallflask"
    );
    Assert.Equal(1, SpecAt("castpipecap", "smallflask").Pieces);
  }

  [Fact]
  // Fails when the cap's units leave the drawing's 49.6 voxels cubed at 2.5 u each (124), in the mold or on the item.
  public void PipeCap_UnitsMatchDrawing() {
    Assert.Equal(
      (int)System.Math.Round(49.6 * 2.5),
      CastPartItemDefinitions.PipeCapCastUnits
    );
    Assert.Equal(124, SpecAt("castpipecap", "smallflask").Capacity);
    Assert.Equal(
      CastPartItemDefinitions.PipeCapCastUnits,
      (int)
        DefinitionGoldens
          .Collect("iiex", Iiex)
          .OfType<ExpandedLib.Definitions.ExItemDef>()
          .Single(d => d.Code == "pipecap-cast")
          .ToJson()["attributes"]!["materialUnits"]!
    );
  }

  [Fact]
  // Fails when a mold constant leaves the units the blank pours.
  public void The_gear_blanks_and_the_ingot_mold_are_declared_at_the_units_they_pour() {
    Assert.Equal(391, SpecAt("castgearblankpinion", "smallflask").Capacity);
    Assert.Equal(1214, SpecAt("castgearblankspur", "floorflask").Capacity);
    Assert.Equal(550, SpecAt("castingotmold", "smallflask").Capacity);
  }

  [Fact]
  // Fails when the shaft keeps a floor flask or long flask entry, or loses its pit flask one.
  public void The_shaft_is_cast_at_the_pit_flask_only() {
    Assert.Equal(
      [("castshaft", "iiex:castshaft", "pitflask")],
      CastingJobSpecs.Casts().Where(c => c.Type == "castshaft")
    );
  }

  [Fact]
  // Fails when the pit flask's shaft pieces are declared at 3, or its units are not the blank's 615.
  public void The_shaft_yields_four_a_pour_at_the_pit_flask() {
    MoldSpec pit = SpecAt("castshaft", "pitflask");
    int shaft = Items.Castings.CastBlankItemDefinitions.ShaftUnits;

    Assert.Equal(615, shaft);
    Assert.Equal((4, 2460, 4), (pit.Pieces, pit.Capacity, pit.Cavity.Length));
    Assert.Equal(4 * shaft, pit.Capacity);
    Assert.Equal(4, pit.Output.Quantity);
    Assert.Equal("iiex:castshaft", pit.Output.Code.ToString());
  }

  // Fails when the main wall box's floor flask entry pours one casting, or leaves a glow box for it, or lets a box
  // out of the flask's sand.
  [Fact]
  public void Wall_box_main_pours_two_a_pour_in_the_floor_flask() {
    MoldSpec spec = SpecAt("castwallboxmain", "floorflask");

    Assert.Equal(2, spec.Output.Quantity);
    Assert.Equal("iiex:cast-wallbox-main", spec.Output.Code.ToString());
    Assert.Equal(
      2 * StructuralCastItemDefinitions.WallBoxMainUnits,
      spec.Capacity
    );
    Assert.Equal(2, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  // Fails when a line gear blank's units drift from its drawing's 2.5 u a vx3, or a mold pours
  // more than one casting, or a box leaves the floor flask's sand.
  [Theory]
  [InlineData("castlinegearblank16", "castlinegearblank-16", 2732, 1)]
  [InlineData("castlinegearblank21", "castlinegearblank-21", 3654, 1)]
  [InlineData("castlinegearblank11", "castlinegearblank-11", 1752, 1)]
  public void Line_gear_blanks_pour_their_drawing_units(
    string type,
    string code,
    int units,
    int pieces
  ) {
    MoldSpec spec = SpecAt(type, "floorflask");

    Assert.Equal($"iiex:{code}", spec.Output.Code.ToString());
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  // Fails when a line gear blank's item carries units other than its mold's.
  [Theory]
  [InlineData(
    "castlinegearblank-16",
    CastPartItemDefinitions.CastLineGearBlank16Units
  )]
  [InlineData(
    "castlinegearblank-21",
    CastPartItemDefinitions.CastLineGearBlank21Units
  )]
  [InlineData(
    "castlinegearblank-11",
    CastPartItemDefinitions.CastLineGearBlank11Units
  )]
  public void Line_gear_blank_items_carry_the_mold_units(string code, int units) {
    ExpandedLib.Definitions.ExItemDef def = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExpandedLib.Definitions.ExItemDef>()
      .Single(d => d.Code == code);

    Assert.Equal(units, (int)def.ToJson()["attributes"]!["materialUnits"]!);
  }

  // Fails when the coupling box's floor flask entry pours other than two castings, or lets the box out of the flask's sand.
  [Fact]
  public void Coupling_box_pours_two_in_the_floor_flask() {
    MoldSpec spec = SpecAt("castcouplingbox", "floorflask");

    Assert.Equal(2, spec.Output.Quantity);
    Assert.Equal("iiex:castcouplingbox", spec.Output.Code.ToString());
    Assert.Equal(
      2 * StructuralCastItemDefinitions.CouplingBoxUnits,
      spec.Capacity
    );
    Assert.Equal(2, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  // Fails when the bearing block's floor flask entry pours more than one casting, or lets a box
  // out of the flask's sand.
  [Fact]
  public void Bearing_block_pours_one_a_pour_in_the_floor_flask() {
    MoldSpec spec = SpecAt("castbearingblock", "floorflask");

    Assert.Equal(1, spec.Output.Quantity);
    Assert.Equal("iiex:castbearingblock", spec.Output.Code.ToString());
    Assert.Equal(
      StructuralCastItemDefinitions.BearingBlockUnits,
      spec.Capacity
    );
    Assert.All(
      Assert.Single(spec.BoxesPerPiece),
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  // Fails when the bevel blank's pattern drops its floor flask filling, pours another item or a quantity other than
  // one, or leaves a cavity box out of the flask's sand.
  [Fact]
  public void Bevel_blank_pours_from_its_pattern() {
    MoldSpec spec = SpecAt("castgearblankbevel", "floorflask");

    Assert.Equal(
      [("castgearblankbevel", "iiex:castgearblankbevel", "floorflask")],
      CastingJobSpecs.Casts().Where(c => c.Type == "castgearblankbevel")
    );
    Assert.Equal("iiex:castgearblankbevel", spec.Output.Code.ToString());
    Assert.Equal(
      (1, Items.Castings.CastBlankItemDefinitions.GearBlankBevelUnits),
      (spec.Pieces, spec.Capacity)
    );
    Assert.Equal(860, spec.Capacity);
    Cuboidf box = Assert.Single(spec.Cavity);
    Assert.InRange(box.X1, 2f, 30f);
    Assert.InRange(box.X2, 2f, 30f);
    Assert.InRange(box.Z1, -14f, 14f);
    Assert.InRange(box.Z2, -14f, 14f);
  }

  [Fact]
  // Fails when a shaft lane runs past the pit flask's sand (x 2 to 30, z -14 to 14), or two lanes overlap.
  public void Every_shaft_lane_lies_within_the_pits_sand_and_clear_of_the_others() {
    Cuboidf[] pit = SpecAt("castshaft", "pitflask").Cavity;

    Assert.All(
      pit,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
    for (int i = 0; i < pit.Length; i++)
      for (int j = i + 1; j < pit.Length; j++)
        Assert.False(
          pit[i].X1 < pit[j].X2
            && pit[j].X1 < pit[i].X2
            && pit[i].Z1 < pit[j].Z2
            && pit[j].Z1 < pit[i].Z2,
          $"lanes {i} and {j} overlap"
        );
  }

  private static (double Low, double High) Range(
    Newtonsoft.Json.Linq.JToken element,
    int axis,
    double offset = 0
  ) {
    double from = (double)element["from"]![axis]! + offset;
    double low = from;
    double high = (double)element["to"]![axis]! + offset;
    foreach (
      var child in element["children"] ?? new Newtonsoft.Json.Linq.JArray()
    ) {
      var (l, h) = Range(child, axis, from);
      low = System.Math.Min(low, l);
      high = System.Math.Max(high, h);
    }
    return (low, high);
  }

  private static double Length(
    Newtonsoft.Json.Linq.JArray elements,
    int axis
  ) =>
    elements.Max(e => Range(e, axis).High)
    - elements.Min(e => Range(e, axis).Low);

  [Fact]
  // Fails when the shaft blank is not 22.25 long, the faced blank is shorter than the blank or its lap cuts are not
  // the 6.125 of the lips, or the finished shaft's 22 is longer than the faced blank or its 4 across than the blank's.
  public void The_shaft_stages_lie_each_inside_the_last() {
    Newtonsoft.Json.Linq.JArray Elements(string path) =>
      (Newtonsoft.Json.Linq.JArray)
        Newtonsoft.Json.Linq.JObject.Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets("iiex"), "shapes", path + ".json")
          )
        )["elements"]!;
    var blank = Elements("item/castshaft");
    var faced = Elements("item/castshaft-faced");
    var finished = Elements("mpenergy/shaft");

    Assert.InRange(Length(blank, 1), 22.25, 22.28);
    Assert.Equal(Length(blank, 1), Length(faced, 1), 2);
    Assert.InRange(Length(finished, 2), 21.99, Length(faced, 1));
    JToken core = finished[0]["children"]!.Single(c =>
      (string)c["name"]! == "Core"
    );
    Assert.InRange(
      (double)core["to"]![0]! - (double)core["from"]![0]!,
      3.99,
      Length(faced, 0)
    );
    Assert.Equal(
      [6.125, 6.125],
      faced
        .Where(e => ((string)e["name"]!).EndsWith("Lap"))
        .Select(e =>
          System.Math.Round((double)e["to"]![1]! - (double)e["from"]![1]!, 3)
        )
    );
  }

  [Theory]
  [InlineData("castshaft", "pitflask", "pitflask-filling-castshaft")]
  [InlineData(
    "castgearblankspur",
    "floorflask",
    "floorflask-filling-castgearblankspur"
  )]
  [InlineData(
    "castgearblankbevel",
    "floorflask",
    "floorflask-filling-castgearblankbevel"
  )]
  [InlineData(
    "castgearblankpinion",
    "smallflask",
    "smallflask-filling-castgearblankpinion"
  )]
  [InlineData("castrollerblanks", "pitflask", "pitflask-filling-rollerblanks")]
  // Fails when a station entry names a filling the mod does not ship.
  public void A_station_entry_names_a_shipped_filling(
    string type,
    string size,
    string filling
  ) {
    MoldSpec spec = SpecAt(type, size);

    Assert.Equal($"iiex:casting/{filling}", spec.Shape);
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"{spec.Shape["iiex:casting/".Length..]}.json"
        )
      ),
      spec.Shape
    );
  }

  [Theory]
  [InlineData("billet", 8)]
  [InlineData("bloom", 6)]
  [InlineData("slab", 1)]
  public void A_long_flask_patterns_capacity_is_its_piece_count_times_the_piece(
    string form,
    int lanes
  ) {
    // Capacity is the whole impression, not one lane.
    (string _, int piece, string type) =
      Items.Stock.CastStockItemDefinitions.Forms.Single(f => f.Form == form);

    MoldSpec spec = SpecAt(type, "longflask");
    Assert.Equal(lanes * piece, spec.Capacity);
    Assert.Equal(lanes, spec.Pieces);
    Assert.Equal(lanes, spec.Cavity.Length);
  }

  [Fact]
  // Fails when castbillets is declared at 6 pieces, or castslab keeps its old mass.
  public void The_stock_pours_eight_billets_six_blooms_and_one_slab() {
    MoldSpec billets = SpecAt("castbillets", "longflask");
    MoldSpec blooms = SpecAt("castblooms", "longflask");
    MoldSpec slabs = SpecAt("castslab", "longflask");

    Assert.Equal(
      (8, 4800, 8),
      (billets.Pieces, billets.Capacity, billets.Output.Quantity)
    );
    Assert.Equal(
      (6, 6000, 6),
      (blooms.Pieces, blooms.Capacity, blooms.Output.Quantity)
    );
    Assert.Equal(
      (1, 5400, 1),
      (slabs.Pieces, slabs.Capacity, slabs.Output.Quantity)
    );
  }

  [Theory]
  [InlineData("castbillets")]
  [InlineData("castblooms")]
  [InlineData("castslab")]
  // Fails when MaxLaneLength drops to 24, under the slab's 45 and the billets' 27.
  public void Every_stock_lane_fits_the_long_flasks_sand(string type) {
    Cuboidf[] cavity = SpecAt(type, "longflask").Cavity;

    Assert.All(
      cavity,
      c => {
        Assert.True(c.Z2 - c.Z1 <= LongFlaskLayout.MaxLaneLength);
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -62f, 14f);
        Assert.InRange(c.Z2, -62f, 14f);
      }
    );
  }

  [Fact]
  // Fails when the blank's units drift from its drawing's 1472 vx3 at 2.5 u a vx3.
  public void Roller_blank_units_are_the_drawing_s() {
    Assert.Equal(
      3680,
      Items.Castings.CastBlankItemDefinitions.RollerBlankUnits
    );
    Assert.Equal(
      Items.Castings.CastBlankItemDefinitions.RollerBlankUnits,
      (int)(1472 * 2.5)
    );
  }

  [Fact]
  // Fails when the roller blanks are declared at one a pour or their boxes leave the pit's sand.
  public void The_roller_blanks_stand_two_to_a_pour_in_the_pit() {
    MoldSpec blanks = SpecAt("castrollerblanks", "pitflask");

    Assert.Equal(
      (2, 2 * Items.Castings.CastBlankItemDefinitions.RollerBlankUnits, 2),
      (blanks.Pieces, blanks.Capacity, blanks.Cavity.Length)
    );
    Assert.Equal(2, blanks.Output.Quantity);
    Assert.All(
      blanks.Cavity,
      c => {
        Assert.Equal((8f, 44f, 8f), (c.X2 - c.X1, c.Y2 - c.Y1, c.Z2 - c.Z1));
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  #endregion

  #region The long flask's cope

  /// <summary>The cope's parts with the pieces one pour yields at the long, floor and pit flask (0: not cast there).</summary>
  public static TheoryData<string, int, int, int> CopeParts() =>
    new()
    {
      { "sideeast", 2, 0, 0 },
      { "west", 1, 0, 0 },
      { "sidemiddle", 0, 2, 2 },
      { "endnorth", 0, 1, 1 },
      { "endsouth", 0, 1, 1 },
      { "bar", 0, 4, 4 },
      { "hinge", 0, 2, 0 },
      { "anchor", 0, 2, 2 },
    };

  /// <summary>The filling a cope part presses at a flask.</summary>
  private static string CopeFilling(string flask, string part) =>
    $"{flask}-filling-castlongflaskcope{part}";

  [Fact]
  // Fails when a cope pattern is dropped or gains a station: the set is listed, not derived.
  public void The_cope_set_is_nine_patterns_three_at_the_long_flask_six_at_the_floor_and_four_at_the_pit() {
    string[] types =
    [
      .. CopeParts().Select(r => $"castlongflaskcope{(string)r[0]}"),
    ];

    Assert.Equal(
      types,
      PatternItemDefinitions.PatternTypes.Where(t =>
        t.StartsWith("castlongflaskcope")
      )
    );
    Assert.Equal(
      ["castlongflaskcopesideeast", "castlongflaskcopewest"],
      CastingJobSpecs
        .PatternTypesAt("longflask")
        .Where(t => t.StartsWith("castlongflaskcope"))
    );
    Assert.Equal(
      [
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopehinge",
        "castlongflaskcopeanchor",
      ],
      CastingJobSpecs
        .PatternTypesAt("floorflask")
        .Where(t => t.StartsWith("castlongflaskcope"))
    );
    Assert.Equal(
      [
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopeanchor",
      ],
      CastingJobSpecs
        .PatternTypesAt("pitflask")
        .Where(t => t.StartsWith("castlongflaskcope"))
    );
  }

  [Theory]
  [MemberData(nameof(CopeParts))]
  // Fails when a cope pattern yields another count than its filling presses, or names a filling the mod does not ship.
  public void A_cope_part_presses_the_pieces_its_filling_draws(
    string part,
    int longPieces,
    int floorPieces,
    int pitPieces
  ) {
    string type = $"castlongflaskcope{part}";
    foreach (
      (string size, string flask, int pieces) in new[]
      {
        ("longflask", "longflask", longPieces),
        ("floorflask", "floorflask", floorPieces),
        ("pitflask", "pitflask", pitPieces),
      }
    ) {
      if (pieces == 0) {
        Assert.False(
          CastingJobSeeds.TryFor(type, size, out _, out _),
          $"{type} is cast at {size}"
        );
        continue;
      }

      MoldSpec spec = SpecAt(type, size);
      Assert.Equal(pieces, spec.Pieces);
      Assert.Equal(pieces, spec.Cavity.Length);
      Assert.Equal($"iiex:casting/{CopeFilling(flask, part)}", spec.Shape);
      Assert.Equal(
        $"iiex:cast-longflask-cope{part}",
        spec.Output.Code.ToString()
      );

      string path = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "casting",
        $"{CopeFilling(flask, part)}.json"
      );
      var elements = (Newtonsoft.Json.Linq.JArray)
        Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))["elements"]!;
      Assert.Equal(
        pieces > 1
          ? Enumerable.Range(1, pieces).Select(k => $"Piece{k}")
          : Enumerable.Empty<string>(),
        elements
          .Select(e => (string)e["name"]!)
          .Where(n => n.StartsWith("Piece"))
      );
    }
  }

  [Fact]
  // Fails when the middle side's pattern casts another item or other units at the floor or pit flask.
  public void The_middle_side_is_poured_two_to_a_pour_at_the_floor_and_pit_flask() {
    foreach (string size in new[] { "floorflask", "pitflask" }) {
      MoldSpec spec = SpecAt("castlongflaskcopesidemiddle", size);

      Assert.Equal(
        "iiex:cast-longflask-copesidemiddle",
        spec.Output.Code.ToString()
      );
      Assert.Equal(CopeCastItemDefinitions.SideMiddleUnits, spec.UnitsPerPiece);
      Assert.Equal(2 * CopeCastItemDefinitions.SideMiddleUnits, spec.Capacity);
      Assert.Equal(2, spec.Pieces);
    }
    Assert.False(
      CastingJobSeeds.TryFor(
        "castlongflaskcopesidemiddle",
        "longflask",
        out _,
        out _
      )
    );
  }

  private static string[] DrawnParts(string folder, string code) =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            folder,
            $"{code}.json"
          )
        )
      )["elements"]!
        .Select(e => (string)e["name"]!)
        .Order(),
    ];

  [Fact]
  // Fails when the cope's west kit loses the west half or the staple half from its drawing or its fill boxes, or is not
  // poured open in the long flask as one piece of both.
  public void The_cope_west_kit_is_one_open_pour_of_two_halves() {
    MoldSpec spec = SpecAt("castlongflaskcopewest", "longflask");

    Assert.Equal("iiex:cast-longflask-copewest", spec.Output.Code.ToString());
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(CopeCastItemDefinitions.WestUnits, spec.Capacity);
    Assert.Equal(2, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["Staple", "West"],
      DrawnParts("castiron/item", "cast-longflask-copewest")
    );
  }

  [Fact]
  // Fails when the flywheel kit loses the standard or the sole from its drawing or its fill boxes, or is not poured closed
  // in the long flask as one piece of both.
  public void The_flywheel_kit_is_one_closed_pour_of_standard_and_sole() {
    MoldSpec spec = SpecAt("castflywheelstandardsole", "longflask");

    Assert.Equal(
      "iiex:cast-flywheel-standardsole",
      spec.Output.Code.ToString()
    );
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(
      CastPartItemDefinitions.FlywheelStandardSoleUnits,
      spec.Capacity
    );
    Assert.Equal(2, spec.PieceBoxes![0].Length);
    Assert.Equal(
      ["Sole", "Standard"],
      DrawnParts("item", "cast-flywheel-standardsole")
    );
  }

  [Theory]
  [InlineData(
    "castlongflaskcopewest",
    "longflask",
    "3,-4,-55,11,-2,-25;3,-4,-23,11,-2,7"
  )]
  [InlineData(
    "castchequerplates",
    "longflask",
    "10,-3,-59.875,17.5,-2,-44.375;10,-3,-42.125,17.5,-2,-26.625;10,-3,-24.375,17.5,-2,-8.875;10,-3,-6.625,17.5,-2,8.875;21.5,-3,-59.875,29,-2,-44.375;21.5,-3,-42.125,29,-2,-26.625;21.5,-3,-24.375,29,-2,-8.875;21.5,-3,-6.625,29,-2,8.875"
  )]
  [InlineData(
    "castwallbox",
    "longflask",
    "4,-8,-56.25,14,-2,-46.25;4,-8,-42.625,14,-2,-32.625;4,-8,-29,14,-2,-19;4,-8,-15.4375,14,-2,-5.4375;4,-8,-1.8125,14,-2,8.1875;18,-8,-56.25,28,-2,-46.25;18,-8,-42.625,28,-2,-32.625;18,-8,-29,28,-2,-19;18,-8,-15.4375,28,-2,-5.4375;18,-8,-1.8125,28,-2,8.1875"
  )]
  [InlineData(
    "castshapertoolhead",
    "longflask",
    "12.1875,-9.2976,-17.1875,19.6876,-7.2476,-8.3125;12.1875,-9.1115,-5.8125,18.9375,-6.2615,1.2875;12.1875,-8.5,3.7875,13.5625,-3,8.8875"
  )]
  [InlineData(
    "castdrillpressheadfittings",
    "floorflask",
    "10,9,-8.0625,24.5558,14,-0.0625;10,8,1.9375,23,14,7.9775"
  )]
  [InlineData(
    "castflywheelstandardsole",
    "longflask",
    "10.0625,-10.5,-50.5,27.0625,-5.5,-2.5;10.0625,-8.086,0,22.0625,-6.086,12"
  )]
  // Fails when a kit's or a long pour's fill box moves off its drawn piece, or one is dropped: the boxes are listed, not derived.
  public void The_fill_boxes_of_the_kits_and_the_long_pours_lie_on_their_drawings(
    string type,
    string station,
    string boxes
  ) {
    MoldSpec spec = SpecAt(type, station);

    Assert.Equal(
      boxes,
      string.Join(
        ";",
        (spec.PieceBoxes ?? [.. spec.Cavity.Select(box => new[] { box })])
          .SelectMany(piece => piece)
          .Select(b =>
            string.Join(
              ",",
              new[] { b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2 }.Select(v =>
                System
                  .Math.Round((double)v, 4)
                  .ToString(System.Globalization.CultureInfo.InvariantCulture)
              )
            )
          )
      )
    );
  }

  [Theory]
  [MemberData(nameof(CopeParts))]
  // Fails when a cavity box leaves its station's sand, as when a bedding is moved a voxel past the wall.
  public void Every_cope_cavity_lies_within_its_stations_sand(
    string part,
    int longPieces,
    int floorPieces,
    int pitPieces
  ) {
    foreach (
      (string size, int pieces) in new[]
      {
        ("longflask", longPieces),
        ("floorflask", floorPieces),
        ("pitflask", pitPieces),
      }
    ) {
      if (pieces == 0)
        continue;
      float north = size == "longflask" ? -62f : -14f;
      (float floor, float top) = (size, part) switch {
        ("longflask", _) => (-14f, -2f),
        ("pitflask", _) => (-14f, 14f),
        _ => (2f, 14f),
      };
      foreach (Cuboidf box in SpecAt($"castlongflaskcope{part}", size).Cavity) {
        Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"{part} {size} x {box}");
        Assert.True(box.Y1 >= floor && box.Y2 <= top, $"{part} {size} y {box}");
        Assert.True(box.Z1 >= north && box.Z2 <= 14f, $"{part} {size} z {box}");
      }
    }
  }

  #endregion

  #region The belly helve's closed castings

  /// <summary>The belly helve's parts with the pieces one pour yields and the filling files each draws.</summary>
  public static TheoryData<string, int> BellyHelveParts() =>
    new()
    {
      { "helve", 1 },
      { "standard", 3 },
      { "camring", 5 },
    };

  [Fact]
  // Fails when a flywheel frame casting, a belly helve pattern, the beam or a ladle standard is dropped from the closed set or turned open: the set is listed, not derived.
  public void The_long_flasks_closed_set_is_the_flywheel_frame_castings_the_belly_helve_castings_the_beam_and_the_ladles_standards() {
    Assert.Equal(
      [
        "castflywheelstandardsole",
        "castflywheellargepedestal",
        "castflywheellargebearer",
        "castflywheellargeendframe",
        "castbellyhelvehelve",
        "castbellyhelvestandard",
        "castbellyhelvecamring",
        "castbeam",
        "castpuddlingchimneytop",
        "castpulley2half",
        "castladlestandard",
        "castladlesupportstandard",
        "castbedsection",
        "castlathesaddle",
        "castlathepoppet",
        "castlathefaceplate",
        "castshaperframe",
        "castshaperways",
        "castshaperrocker",
        "castshaperram",
        "castshapertoolhead",
        "castdrillpresstie",
        "castdrillpresscolumn",
        "castdrillpresstable",
        "castdrillpresssleeve",
        "casthollowfiredoorpost",
      ],
      CastingJobSpecs
        .PatternTypesAt("longflask")
        .Where(t => SpecAt(t, "longflask").Mould == MouldKind.Closed)
    );
  }

  [Theory]
  [MemberData(nameof(BellyHelveParts))]
  // Fails when a belly helve pattern is also cast at the small or floor flask (or at the pit, but for the standard), yields another count than its filling presses, or names a shape or output the mod does not ship.
  public void A_belly_helve_part_is_cast_closed_at_the_long_flask(
    string part,
    int pieces
  ) {
    string type = $"castbellyhelve{part}";
    foreach (
      string size in part == "standard"
        ? new[] { "smallflask", "floorflask" }
        : new[] { "smallflask", "floorflask", "pitflask" }
    )
      Assert.False(
        CastingJobSeeds.TryFor(type, size, out _, out _),
        $"{type} is cast at {size}"
      );

    MoldSpec spec = SpecAt(type, "longflask");
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.Equal(
      $"iiex:casting/longflask-filling-castbellyhelve{part}",
      spec.Shape
    );
    Assert.Equal($"iiex:cast-bellyhelve-{part}", spec.Output.Code.ToString());

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        $"casting/longflask-filling-castbellyhelve{part}.json",
        $"casting/longflask-cope-filling-castbellyhelve{part}.json",
        $"item/pattern-castbellyhelve{part}.json",
        $"item/cast-bellyhelve-{part}.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  [Theory]
  [MemberData(nameof(BellyHelveParts))]
  // Fails when a cavity box leaves the long flask's sand, as when a bedding is moved a voxel past the wall.
  public void Every_belly_helve_cavity_lies_within_the_long_flasks_sand(
    string part,
    int pieces
  ) {
    Cuboidf[] cavity = SpecAt($"castbellyhelve{part}", "longflask").Cavity;
    Assert.Equal(pieces, cavity.Length);
    foreach (Cuboidf box in cavity) {
      Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"{part} x {box}");
      Assert.True(box.Y1 >= -14f && box.Y2 <= -2f, $"{part} y {box}");
      Assert.True(box.Z1 >= -62f && box.Z2 <= 14f, $"{part} z {box}");
    }
  }

  [Fact]
  // Fails when the beam is also cast at the small or floor flask, presses more than one, or names a shape or output the mod does not ship.
  public void The_beam_is_cast_closed_one_a_pour_at_the_long_flask() {
    foreach (string size in new[] { "smallflask", "floorflask" })
      Assert.False(
        CastingJobSeeds.TryFor("castbeam", size, out _, out _),
        $"castbeam is cast at {size}"
      );

    MoldSpec spec = SpecAt("castbeam", "longflask");
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Single(spec.Cavity);
    Assert.Equal("iiex:casting/longflask-filling-castbeam", spec.Shape);
    Assert.Equal("iiex:castbeam", spec.Output.Code.ToString());
    foreach (Cuboidf box in spec.Cavity) {
      Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"x {box}");
      Assert.True(box.Y1 >= -14f && box.Y2 <= -2f, $"y {box}");
      Assert.True(box.Z1 >= -62f && box.Z2 <= 14f, $"z {box}");
    }

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        "casting/longflask-filling-castbeam.json",
        "casting/longflask-cope-filling-castbeam.json",
        "item/pattern-castbeam.json",
        "castiron/item/castbeam.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  [Fact]
  // Fails when the castanvil entry is set to another flask size, the output is not the rough item, or the open pour holds other than one rough of 1849.
  public void The_castanvil_mold_row_is_a_longflask_rough_item_output_with_the_measured_capacity() {
    MoldSpec spec = SpecAt("castanvil", "longflask");
    Assert.Equal("iiex:longflask", spec.Station);
    Assert.Equal(EnumItemClass.Item, spec.Output.Type);
    Assert.Equal("iiex:castanvil-rough", spec.Output.Code.ToString());
    Assert.Equal(1849, spec.Capacity);
    Assert.Equal(0, spec.Share);
    Assert.Equal(1300f, spec.MinPourTemp);
  }

  [Fact]
  // Fails when the long flask's filling is dropped or cast at another flask too, is closed under the cope or presses more than one, or names a shape the mod does not ship.
  public void The_long_flask_fills_a_castanvil_rough_casting() {
    foreach (string size in new[] { "smallflask", "floorflask", "pitflask" })
      Assert.False(
        CastingJobSeeds.TryFor("castanvil", size, out _, out _),
        $"castanvil is cast at {size}"
      );

    MoldSpec spec = SpecAt("castanvil", "longflask");
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(1, spec.Pieces);
    Assert.Single(spec.BoxesPerPiece);
    Assert.Equal("iiex:casting/longflask-filling-castanvil", spec.Shape);
    foreach (Cuboidf box in spec.BoxesPerPiece[0]) {
      Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"x {box}");
      Assert.True(box.Y1 >= -14f && box.Y2 <= -2f, $"y {box}");
      Assert.True(box.Z1 >= -62f && box.Z2 <= 14f, $"z {box}");
    }

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        "casting/longflask-filling-castanvil.json",
        "item/pattern-castanvil.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  #endregion

  #region The plate castings' boxes

  public static TheoryData<string, string> PlateCastingBoxTypes() =>
    new()
    {
      { "castbreastwheelcentre", "smallflask" },
      { "castladlesupportlaunder", "floorflask" },
    };

  [Theory]
  [MemberData(nameof(PlateCastingBoxTypes))]
  // Fails when a mold box of one of these patterns leaves its flask's interior or overlaps another box of the mold.
  public void A_plate_casting_mold_fits_its_flask_without_overlap(
    string type,
    string flask
  ) {
    Assert.True(
      CastingJobSeeds.TryFor(
        type,
        flask,
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    Cuboidf[] boxes = [.. spec!.BoxesPerPiece.SelectMany(b => b)];
    Cuboidf interior =
      flask == "smallflask"
        ? new Cuboidf(2, 2, 2, 14, 14, 14)
        : new Cuboidf(2, 2, -14, 30, 14, 14);

    foreach (Cuboidf b in boxes) {
      Assert.True(
        b.X1 >= interior.X1
          && b.X2 <= interior.X2
          && b.Y1 >= interior.Y1
          && b.Y2 <= interior.Y2
          && b.Z1 >= interior.Z1
          && b.Z2 <= interior.Z2,
        $"{type}: box {b} leaves the {flask}"
      );
    }
    for (int i = 0; i < boxes.Length; i++)
      for (int j = i + 1; j < boxes.Length; j++) {
        Cuboidf a = boxes[i],
          c = boxes[j];
        bool overlap =
          a.X1 < c.X2
          && c.X1 < a.X2
          && a.Y1 < c.Y2
          && c.Y1 < a.Y2
          && a.Z1 < c.Z2
          && c.Z1 < a.Z2;
        Assert.False(overlap, $"{type}: boxes {a} and {c} overlap");
      }
  }

  #endregion

  #region The take-off's own castings

  public static TheoryData<
    string,
    string,
    string,
    string,
    int,
    int
  > TakeoffParts() =>
    new()
    {
      {
        "castsoleplatefull",
        "iiex:castsoleplate-full",
        "floorflask",
        "soleplatefull",
        1,
        960
      },
      {
        "casttakeoffstandard",
        "iiex:cast-takeoff-standard",
        "longflask",
        "casttakeoffstandard",
        1,
        1665
      },
      {
        "casttakeoffpitwheel",
        "iiex:cast-takeoff-pitwheel",
        "floorflask",
        "casttakeoffpitwheel",
        1,
        927
      },
    };

  [Theory]
  [MemberData(nameof(TakeoffParts))]
  // Fails when a take-off pattern is cast at another flask too (the standard also stands in the pit), yields another count or capacity than its drawing, presses its boxes outside the lane, or names a shape or output the mod does not ship.
  public void A_takeoff_part_is_cast_at_the_flask_its_drawing_fills(
    string type,
    string output,
    string size,
    string filling,
    int pieces,
    int capacity
  ) {
    foreach (
      string other in new[]
      {
        "smallflask",
        "floorflask",
        "pitflask",
        "longflask",
      }.Where(z =>
        z != size && !(type == "casttakeoffstandard" && z == "pitflask")
      )
    )
      Assert.False(
        CastingJobSeeds.TryFor(type, other, out _, out _),
        $"{type} is cast at {other}"
      );

    MoldSpec spec = SpecAt(type, size);
    Assert.Equal(EnumItemClass.Item, spec.Output.Type);
    Assert.Equal(output, spec.Output.Code.ToString());
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.Equal(capacity, spec.Capacity);
    Assert.Equal($"iiex:casting/{size}-filling-{filling}", spec.Shape);
    foreach (Cuboidf box in spec.Cavity) {
      Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"x {box}");
      Assert.True(
        size == "longflask"
          ? box.Y1 >= -14f && box.Y2 <= -2f
          : box.Y1 >= 2f && box.Y2 <= 14f,
        $"y {box}"
      );
      Assert.True(
        size == "longflask"
          ? box.Z1 >= -62f && box.Z2 <= 14f
          : box.Z1 >= -14f && box.Z2 <= 14f,
        $"z {box}"
      );
    }

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        $"casting/{size}-filling-{filling}.json",
        $"item/pattern-{type}.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  #endregion

  #region The ladle's cast standards

  /// <summary>The ladle's two cast standards: pattern type, output, filling, pieces, units and share.</summary>
  public static TheoryData<
    string,
    string,
    string,
    int,
    int,
    int
  > LadleStandards() =>
    new()
    {
      {
        "castladlestandard",
        "iiex:cast-ladle-standard",
        "castladlestandard",
        2,
        1039,
        312
      },
      {
        "castladlesupportstandard",
        "iiex:cast-ladlesupport-standard",
        "castladlesupportstandard",
        1,
        1349,
        113
      },
    };

  [Theory]
  [MemberData(nameof(LadleStandards))]
  // Fails when a ladle standard pattern is also cast at another flask, is open, yields another count, capacity or share than its drawing, presses its box outside the long flask's sand, or names a shape or output the mod does not ship.
  public void A_ladle_standard_is_cast_closed_alone_at_the_long_flask(
    string type,
    string output,
    string filling,
    int pieces,
    int units,
    int share
  ) {
    foreach (string size in new[] { "smallflask", "floorflask", "pitflask" })
      Assert.False(
        CastingJobSeeds.TryFor(type, size, out _, out _),
        $"{type} is cast at {size}"
      );

    MoldSpec spec = SpecAt(type, "longflask");
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
    Assert.Equal($"iiex:casting/longflask-filling-{filling}", spec.Shape);
    Assert.Equal(output, spec.Output.Code.ToString());

    foreach (Cuboidf box in spec.Cavity) {
      Assert.True(box.X1 >= 2f && box.X2 <= 30f, $"x {box}");
      Assert.True(box.Y1 >= -14f && box.Y2 <= -2f, $"y {box}");
      Assert.True(box.Z1 >= -62f && box.Z2 <= 14f, $"z {box}");
    }

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        $"casting/longflask-filling-{filling}.json",
        $"casting/longflask-cope-filling-{filling}.json",
        $"item/pattern-{type}.json",
        $"item/{output.Split(':')[1]}.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  #endregion

  #region The puddling hearth's sides

  // Fails when the kit's pattern is unregistered or its station entry dropped: the sides then come out of no pour.
  [Fact]
  public void The_sides_kit_is_cast_from_one_pattern_in_the_long_flask() {
    Assert.Contains(
      (
        "castpuddlinghearthsides",
        "iiex:cast-puddlinghearth-sides",
        "longflask"
      ),
      CastingJobSpecs.Casts()
    );
    Assert.DoesNotContain(
      PatternItemDefinitions.PatternTypes,
      t => t.StartsWith("castpuddlinghearth") && t != "castpuddlinghearthsides"
    );
    MoldSpec spec = SpecAt("castpuddlinghearthsides", "longflask");

    Assert.Equal("iiex:cast-puddlinghearth-sides", spec.Output.Code.ToString());
    Assert.Equal(
      "iiex:casting/longflask-filling-castpuddlinghearthsides",
      spec.Shape
    );
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        "casting/longflask-filling-castpuddlinghearthsides.json",
        "item/pattern-castpuddlinghearthsides.json",
        "item/cast-puddlinghearth-sides.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  // Fails when the station entry presses two pieces again: one pour then yields two kits, or a second pressing is wanted.
  [Fact]
  public void A_pour_gives_one_sides_kit_for_the_one_pressing() {
    MoldSpec spec = SpecAt("castpuddlinghearthsides", "longflask");

    Assert.Equal(
      (1, CastPartItemDefinitions.PuddlingHearthSidesUnits, 1),
      (spec.Pieces, spec.Capacity, spec.Cavity.Length)
    );
    Assert.Equal(1, spec.Output.Quantity);
    IReadOnlyList<int[]> batches = SandStationLogic.FillBatches(
      spec.Fill,
      spec.Pieces,
      1
    );

    Assert.Equal(
      new SandStationYield(1, 0),
      SandStationLogic.YieldOf(
        false,
        CastPartItemDefinitions.PuddlingHearthSidesUnits,
        CastPartItemDefinitions.PuddlingHearthSidesUnits,
        batches
      )
    );
  }

  #endregion

  #region The puddling chimney top

  // Fails when the chimney top's units differ by more than one from the volume of its item shape at 2.5 units a cubic voxel.
  [Fact]
  public void The_chimney_top_pays_its_drawn_volume() {
    float drawn =
      2.5f
      * DrawnFootprint.UnionVolume(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          "cast-puddlingchimneytop.json"
        ),
        0.05f
      );

    Assert.InRange(
      CastPartItemDefinitions.PuddlingChimneyTopUnits,
      drawn - 1f,
      drawn + 1f
    );
  }

  // Fails when the kit's pattern is unregistered or its station entry dropped: the chimney top then comes out of no pour.
  [Fact]
  public void The_chimney_top_kit_is_cast_from_one_pattern_in_the_long_flask() {
    Assert.Contains(
      ("castpuddlingchimneytop", "iiex:cast-puddlingchimneytop", "longflask"),
      CastingJobSpecs.Casts()
    );
    Assert.DoesNotContain(
      PatternItemDefinitions.PatternTypes,
      t => t.StartsWith("castpuddlingchimney") && t != "castpuddlingchimneytop"
    );
    MoldSpec spec = SpecAt("castpuddlingchimneytop", "longflask");

    Assert.Equal("iiex:cast-puddlingchimneytop", spec.Output.Code.ToString());
    Assert.Equal(
      "iiex:casting/longflask-filling-castpuddlingchimneytop",
      spec.Shape
    );
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    foreach (
      string file in new[]
      {
        "casting/longflask-filling-castpuddlingchimneytop.json",
        "casting/longflask-cope-filling-castpuddlingchimneytop.json",
        "item/pattern-castpuddlingchimneytop.json",
        "item/cast-puddlingchimneytop.json",
        "item/cast-puddlingchimneytop-held.json",
      }
    )
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  // Fails when the station entry presses two pieces again: one pour then yields two kits, or a second pressing is wanted.
  [Fact]
  public void A_pour_gives_one_chimney_top_kit_for_the_one_pressing() {
    MoldSpec spec = SpecAt("castpuddlingchimneytop", "longflask");

    Assert.Equal(
      (1, CastPartItemDefinitions.PuddlingChimneyTopUnits, 1),
      (spec.Pieces, spec.Capacity, spec.Cavity.Length)
    );
    Assert.Equal(1, spec.Output.Quantity);
    IReadOnlyList<int[]> batches = SandStationLogic.FillBatches(
      spec.Fill,
      spec.Pieces,
      1
    );

    Assert.Equal(
      new SandStationYield(1, 0),
      SandStationLogic.YieldOf(
        false,
        CastPartItemDefinitions.PuddlingChimneyTopUnits,
        CastPartItemDefinitions.PuddlingChimneyTopUnits,
        batches
      )
    );
  }

  #endregion

  #region Retired generic castings

  // Fails when PatternItemDefinitions.Types gains, loses or reorders a pattern type, castframe
  // and castshell included.
  [Fact]
  public void The_pattern_types_are_the_ones_that_ship() {
    Assert.Equal(
      new[]
      {
        "castcanalplate",
        "castingotmold",
        "castshankladle",
        "castflywheelstandardsole",
        "castflywheelspoke",
        "castflywheelboss",
        "castflywheellargepedestal",
        "castflywheellargebearer",
        "castflywheellargeendframe",
        "castflywheellargearm",
        "castflywheellargerim",
        "castflywheellargeboss",
        "castbillets",
        "castblooms",
        "castslab",
        "castshaft",
        "castgearblankpinion",
        "castgearblankspur",
        "castgearblankbevel",
        "castrollerblanks",
        "castcountercase",
        "castchequerplates",
        "castwallbox",
        "castbearingblock",
        "castwallboxmain",
        "castbuckstay",
        "castgratebars",
        "castendplates",
        "castroundflanges",
        "castsquareflanges",
        "castcolumnbaseround",
        "castcolumnshaftround",
        "castcolumnheadround",
        "castcolumnbasesquare",
        "castcolumnshaftsquare",
        "castcolumnheadsquare",
        "castbracket",
        "castcasingplates",
        "castbreastwheelcentre",
        "castladlesupportlaunder",
        "castgrating",
        "caststanchions",
        "castnewels",
        "castlongflaskcopesideeast",
        "castlongflaskcopewest",
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopehinge",
        "castlongflaskcopeanchor",
        "castlongflaskdragside",
        "castlongflaskdragcornerl",
        "castlongflaskdragcornerr",
        "castlongflaskdragendnorth",
        "castlongflaskdragendsouth",
        "castlongflaskdragbar",
        "castbellyhelvehelve",
        "castbellyhelvestandard",
        "castbellyhelvecamring",
        "castbeam",
        "castanvil",
        "castpuddlinghearthsides",
        "castpuddlingchimneytop",
        "castbellyhelvestock",
        "castbellyhelvepropstand",
        "castbellyhelveanvil",
        "castbreastwheelshroud",
        "castbreastwheelringshroud",
        "castbreastwheelbeam",
        "castbreastwheelshuttle",
        "castbreastwheellargeshroud",
        "castbreastwheellargeringshroud",
        "castbreastwheellargebeam",
        "castbreastwheellargemiddlering",
        "castbreastwheellargestays",
        "castbreastwheellargeshuttle",
        "casthandwheel",
        "bushblankbrass",
        "castpulley1",
        "castpulley2half",
        "castlinegearblank16",
        "castlinegearblank21",
        "castlinegearblank11",
        "castcouplingbox",
        "castsoleplatefull",
        "casttakeoffstandard",
        "castkilncone",
        "castkilnhead",
        "castkilneyeframe",
        "castkilneyedoor",
        "castkilnringsegment",
        "castkilnfloorplate",
        "casttakeoffpitwheel",
        "castladlestandard",
        "castladlesupportstandard",
        "castpipestraight",
        "castpipebend",
        "castpipetjunction",
        "castpipexjunction",
        "castpipejunction",
        "castpipecorner",
        "castpipecap",
        "castvalveframe",
        "castvalvegate",
        "castvalvebodymain",
        "castshearsoleplates",
        "castshearbladestandard",
        "castshearsideframes",
        "castshearlever",
        "castbedsection",
        "castlathesaddle",
        "castlatheheadstock",
        "castlathepoppet",
        "castlathefaceplate",
        "castshaperframe",
        "castshaperways",
        "castshaperrocker",
        "castshaperram",
        "castshapertoolhead",
        "castshaperstandard",
        "castshapertable",
        "castdrillpresstie",
        "castdrillpresscolumn",
        "castdrillpresstable",
        "castdrillpresshead",
        "castdrillpressheadfittings",
        "castdrillpresssleeve",
        "castdrillpressheadcone",
        "castdrillpressbasecone",
        "castdrillpressbrackets",
        "castlathebrackets",
        "castslide",
        "castsoleplatehalf",
        "castrollingmillbed",
        "castrollingmillstandard",
        "castrollingmillchock",
        "castrollingmillapron",
        "castrollingmillpinionstand",
        "castnailmachinebasewalls",
        "castnailmachinebasedeck",
        "castnailmachinewheel",
        "castnailmachinecutter",
        "castnailmachineramlever",
        "castnailmachineheadingram",
        "castboltcutterbed",
        "castboltcutterhead",
        "castboltcutterlegs",
        "castboltcutterdiecarriage",
        "castboltcuttertapcarriage",
        "castrivetmachinebed",
        "castrivetmachineframen",
        "castrivetmachineframes",
        "castrivetmachinerivetblock",
        "castrivetmachineheadgear",
        "casthollowfireupright",
        "casthollowfireframe",
        "casthollowfireroofplate",
        "casthollowfirehearthplates",
        "casthollowfirefront",
        "casthollowfiredoorpost",
        "casthollowfirereducer",
        "casthollowfirenozzle",
        "casthollowfiretueiron",
        "casthollowfirecock",
        "casttuyere",
      },
      PatternItemDefinitions.PatternTypes
    );
  }

  // Fails when a castframe or castshell itemtype is defined again.
  [Theory]
  [InlineData("castframe")]
  [InlineData("castshell")]
  public void The_generic_frame_and_shell_resolve_to_no_item(string code) {
    Assert.False(
      DefinitionCatalogue.Resolves(
        new JsonItemStack {
          Type = EnumItemClass.Item,
          Code = new AssetLocation("iiex:" + code),
        },
        "iiex",
        Iiex
      )
    );
  }

  #endregion

  #region The pulley castings

  public static TheoryData<
    string,
    string,
    string,
    string,
    int
  > PulleyCastings() =>
    new()
    {
      {
        "castpulley1",
        "floorflask",
        "floorflask-filling-castpulley1",
        "castpulley-1",
        CastPartItemDefinitions.CastPulley1Units
      },
      {
        "castpulley2half",
        "longflask",
        "longflask-filling-castpulley2half",
        "castpulley-2-half",
        CastPartItemDefinitions.CastPulley2HalfUnits
      },
    };

  [Theory]
  [MemberData(nameof(PulleyCastings))]
  // Fails when a pulley pattern names a filling the mod does not ship, or the half's cope filling or either pattern or item shape is missing (mutant: delete longflask-cope-filling-castpulley2half.json, or point a station at another filling).
  public void Each_pulley_casting_has_a_filling(
    string type,
    string flask,
    string filling,
    string item,
    int units
  ) {
    MoldSpec spec = SpecAt(type, flask);
    Assert.Equal($"iiex:casting/{filling}", spec.Shape);
    Assert.Equal($"iiex:{item}", spec.Output.Code.ToString());
    Assert.Equal(units, spec.UnitsPerPiece);
    Assert.Equal(flask == "longflask", spec.Mould == MouldKind.Closed);

    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    var files = new List<string>
    {
      $"casting/{filling}.json",
      $"item/pattern-{type}.json",
      $"item/{item}.json",
    };
    if (spec.Mould == MouldKind.Closed)
      files.Add(
        $"casting/{filling.Replace("longflask-filling-", "longflask-cope-filling-")}.json"
      );
    foreach (string file in files)
      Assert.True(File.Exists(Path.Combine(shapes, file)), file);
  }

  [Theory]
  [MemberData(nameof(PulleyCastings))]
  // Fails when a pulley casting is no cast iron part, so the cupola cannot remelt it into cast iron, or its item weighs other than its pour (mutant: drop the castings from Derive).
  public void Pulley_casting_scraps_to_cast_iron(
    string type,
    string flask,
    string filling,
    string item,
    int units
  ) {
    Assert.True(CastIronParts.UnitsOf($"iiex:{item}") > 0);

    JToken def = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExpandedLib.Definitions.ExItemDef>()
      .Single(d => d.Code == item)
      .ToJson();
    Assert.Equal(units, (int)def["attributes"]!["materialUnits"]!);
  }

  #endregion
}
