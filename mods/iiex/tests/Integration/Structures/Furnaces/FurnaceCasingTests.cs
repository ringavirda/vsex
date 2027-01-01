using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The furnace casing kinds: the iron each kind pays as drawn, what each fit state shows, the totals of the two parts and of the stack foot, and the stack foot blocks.</summary>
public class FurnaceCasingTests {
  private static readonly Regex PlateName = new("^(Side)?Plate(Lower|Upper)$");

  private static JArray Elements(string path) =>
    (JArray)
      JObject.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Assets("iiex"), path))
      )["elements"]!;

  public static IEnumerable<object[]> Kinds() =>
    FurnaceCasing
      .Kinds.Concat(StackFoot.Kinds)
      .Select(k => new object[] { k.Code });

  private static FurnaceCasing.Kind Find(string code) =>
    FurnaceCasing.Kinds.Concat(StackFoot.Kinds).Single(k => k.Code == code);

  [Fact]
  // Fails when Fits is reordered: a save holds a fit by its place, so fitted cells would turn into other fits.
  public void The_fits_stand_in_the_order_the_saves_hold() =>
    Assert.Equal(["plates", "stay", "rod"], FurnaceCasing.Fits);

  [Fact]
  // Fails when a digit past the last fit, or one below the first, indexes Fits: the read throws, and the game drops the hearth.
  public void A_saved_digit_no_fit_has_is_an_unfitted_cell() {
    var casing = new PartCasing(PuddlingCasingLayout.HearthPart);
    var state = new ExBlockState();
    casing.Declare(state);
    var tree = new TreeAttribute();
    tree.SetString("casingfits", "3/4x1");

    state.FromTree(tree, null!);

    Assert.Equal(
      [FurnaceCasing.RodFit, "", "", "", FurnaceCasing.PlatesFit, ""],
      casing.Rows.Take(6).Select(casing.FitOf)
    );
  }

  [Theory]
  [MemberData(nameof(Kinds))]
  // Fails when a kind's plate, stay or rod count leaves the drawn count, casingcornere's plates set to 3.
  public void Each_kind_pays_its_drawn_iron(string code) {
    FurnaceCasing.Kind kind = Find(code);
    string[] names =
    [
      .. Elements($"shapes/furnace/{code}.json")
        .Select(e => (string)e["name"]!),
    ];

    Assert.Equal(kind.Plates, names.Count(n => PlateName.IsMatch(n)));
    Assert.Equal(
      kind.Stay ? 1 : 0,
      names.Count(n => n == FurnaceCasing.BuckstayElement)
    );
    Assert.Equal(
      kind.Rod ? 1 : 0,
      names.Count(n => n == FurnaceCasing.TieRodElement)
    );
    Assert.Equal([.. names.Order()], [.. kind.Elements.Order()]);
  }

  [Fact]
  // Fails when the castbuckstay mold pours a count of pieces other than the filling drawing's Piece groups, one piece short.
  public void Buckstay_pattern_pours_its_drawn_count() {
    JToken station = CastingJobSpecs.Mold("castbuckstay")["stations"]!.Single();

    int drawn = Elements("shapes/casting/floorflask-filling-castbuckstay.json")
      .Count(e => Regex.IsMatch((string)e["name"]!, "^Piece[0-9]+$"));

    Assert.Equal(drawn, (int)station["pieces"]!);
    Assert.Equal(
      drawn,
      FillingShapes.For((string)station["shape"]!, out _)!.Pieces.Count
    );
  }

  [Theory]
  [MemberData(nameof(Kinds))]
  // Fails when a state before the last lists the buckstay before its stay is fitted or the tie-rod at all, the plates state of casingtop given `Buckstay`.
  public void A_part_fitted_cell_shows_only_what_it_was_given(string code) {
    FurnaceCasing.Kind kind = Find(code);

    foreach (string fit in kind.ReachableFits[..^1]) {
      string[] shown = kind.ShownAt(fit)!;
      Assert.Equal(
        kind.HasStay(fit),
        shown.Contains(FurnaceCasing.BuckstayElement)
      );
      Assert.DoesNotContain(FurnaceCasing.TieRodElement, shown);
    }
    Assert.Null(kind.ShownAt(kind.LastFit));
  }

  [Fact]
  // Fails when a kind's iron or bolt count drifts from the drawing: casingcornere's plate bolts set to 0, or casingend's stay bolts set to 4.
  public void Totals_match_the_drawing() {
    var total = new Dictionary<string, int>();
    foreach (
      string part in new[]
      {
        PuddlingCasingLayout.FirePart,
        PuddlingCasingLayout.HearthPart,
      }
    ) {
      var casing = new PartCasing(part);
      foreach (PuddlingCasingLayout.Row row in casing.Rows)
        casing.Set(row, FurnaceCasing.KindOf(row.Kind).LastFit);
      foreach ((string code, int count) in casing.Paid())
        total[code] = total.GetValueOrDefault(code) + count;
    }

    Assert.Equal(62, total["iiex:castplate-casing"]);
    Assert.Equal(25, total["iiex:castbuckstay"]);
    Assert.Equal(9, total["iiex:band"]);
    Assert.Equal(10, total[CasingFit.BoltCode]);
  }

  [Fact]
  // Fails when a stackfoot row's kind changes: one stackfoot row given the frame's kind.
  public void Foot_rows_count_by_kind() {
    Dictionary<string, int> counts = StackFoot
      .Rows.GroupBy(r =>
        Regex.Replace(r.Kind, "(column(base|top|topcorner)?)[ew]$", "$1")
      )
      .ToDictionary(g => g.Key, g => g.Count());

    Assert.Equal(23, StackFoot.Rows.Length);
    Assert.Equal(8, counts["stackfoot"]);
    Assert.Equal(3, counts["stackfootframe"]);
    Assert.Equal(4, counts["stackfootcolumnbase"]);
    Assert.Equal(4, counts["stackfootcolumn"]);
    Assert.Equal(2, counts["stackfootcolumntop"]);
    Assert.Equal(2, counts["stackfootcolumntopcorner"]);
    Assert.Equal(6, counts.Count);
  }

  [Fact]
  // Fails when a foot kind's iron drifts from the drawing: the top kinds' plate bolts set to 4 items, not through BoltBundles.Of.
  public void Foot_totals_match_the_drawing() {
    FurnaceCasing.Kind[] kinds =
    [
      .. StackFoot.Rows.Select(r => StackFoot.KindOf(r.Kind)),
    ];

    Assert.Equal(9, kinds.Sum(k => k.Plates));
    Assert.Equal(12, kinds.Count(k => k.Stay));
    Assert.Equal(7, kinds.Sum(k => k.PlateBolts + k.StayBolts + k.RodBolts));
    Assert.Equal(0, kinds.Count(k => k.Rod));
  }

  [Collection(SharedIiex.Name)]
  public class InTheLoadedGame(SharedIiex shared) {
    private TestWorld World => shared.World;

    private string[] FitsOf(string kind) =>
      [
        .. World
          .World.Blocks.Where(b =>
            b?.Code?.Path.StartsWith($"furnace-{kind}-") == true
          )
          .Select(b => ((BlockStackFoot)b).Fit)
          .Distinct()
          .Order(),
      ];

    [Fact]
    // Fails when the plates-only term is dropped from ReachableFits: stackfoot has no state and no block.
    public void Only_reachable_fit_states_are_blocks() {
      Assert.Equal(["plates"], FitsOf("stackfoot"));
      Assert.Equal(["plates"], FitsOf("stackfootframe"));
      Assert.Equal(["stay"], FitsOf("stackfootcolumnbasee"));
      Assert.Equal(["plates", "stay"], FitsOf("stackfootcolumntopcornerw"));
      Assert.Equal(
        752,
        World.World.Blocks.Count(b =>
          b?.Code?.Path.StartsWith("furnace-stackfoot") == true
        )
      );
    }

    [Theory]
    [InlineData(
      "iiex:furnace-stackfootcolumntopcornere-n-stay-fire",
      "game:claybricks-good-fire",
      "iiex:castplate-casing:2",
      "iiex:castbuckstay:1",
      "iiex:bolt:1"
    )]
    [InlineData(
      "iiex:furnace-stackfootcolumntopcornerw-s-plates-tier1",
      "game:refractorybricks-good-tier1",
      "iiex:castplate-casing:2",
      "iiex:bolt:1"
    )]
    [InlineData(
      "iiex:furnace-stackfootframe-e-plates-tier1",
      "game:refractorybricks-good-tier1",
      "iiex:castplate-casing:1",
      "iiex:bolt:1"
    )]
    [InlineData(
      "iiex:furnace-stackfootcolumne-n-stay-fire",
      "game:claybricks-good-fire",
      "iiex:castbuckstay:1"
    )]
    [InlineData(
      "iiex:furnace-stackfoot-n-plates-tier1",
      "game:refractorybricks-good-tier1"
    )]
    // Fails when a broken foot cell gives back less than its brick and the irons paid up to its fit, GetDrops returning only the brick.
    public void A_foot_cell_drops_its_brick_and_its_irons(
      string code,
      string brick,
      params string[] irons
    ) {
      Block block = World.World.GetBlock(new AssetLocation(code));

      ItemStack[] drops = block.GetDrops(
        World.World,
        new BlockPos(0, 0, 0),
        World.Player().Player
      );

      Assert.Equal(
        [brick + ":1", .. irons],
        [.. drops.Select(d => $"{d.Collectible.Code}:{d.StackSize}")]
      );
      Assert.Equal(
        brick,
        block
          .OnPickBlock(World.World, new BlockPos(0, 0, 0))
          .Block.Code.ToString()
      );
    }
  }
}
