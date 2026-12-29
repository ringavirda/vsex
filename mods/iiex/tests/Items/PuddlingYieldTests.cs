using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// What one heat is worth, and that nothing is minted or lost on the way through. Every case is stated
/// as arithmetic, not as a literal number.
/// </summary>
[Collection(SharedIiex.Name)]
public class PuddlingYieldTests(SharedIiex shared) {
  #region Harness

  private static PuddlingHearth FullMeltedBed() =>
    MeltedBed(PuddlingHearthLayout.PigCapacity);

  private static PuddlingHearth MeltedBed(int pigs) {
    PuddlingHearth bed = PuddlingBed.Bare();

    bed.TryFettle();
    for (int n = 0; n < pigs; n++)
      Assert.True(bed.TryChargePig(n % PuddlingHearthLayout.Rows));
    bed.MeltDown(1f);
    PuddlingBoil.ToNature(bed);
    return bed;
  }

  #endregion

  #region The heat balances

  /// <summary>The charge is whole balls plus the bath's metal under one ball; the cinder is that remainder on top of the spent fettling.</summary>
  [Fact]
  public void Balls_plus_the_cinder_remainder_are_the_charge_that_went_in() {
    PuddlingHearth bed = FullMeltedBed();

    int charged = PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits;
    Assert.Equal(charged, bed.BathUnits);
    Assert.Equal(
      charged,
      bed.BallsRemaining * WroughtBallItemDefinitions.BallUnits
        + bed.CinderUnits
        - PuddlingHearthLayout.HeatCinderUnits
    );
  }

  /// <summary>The metal that runs off with the cinder must be smaller than one ball.</summary>
  [Fact]
  public void The_cinder_remainder_is_less_than_one_ball() {
    PuddlingHearth bed = FullMeltedBed();

    Assert.InRange(
      bed.CinderUnits - PuddlingHearthLayout.HeatCinderUnits,
      0,
      WroughtBallItemDefinitions.BallUnits - 1
    );
  }

  /// <summary>Four pigs of 75 u are 300 u: six 50 u balls and no iron left. Mutant: PigCapacity 3.</summary>
  [Fact]
  public void Full_heat_gives_six_balls_and_no_iron_left() {
    PuddlingHearth bed = FullMeltedBed();

    Assert.Equal(300, bed.BathUnits);
    Assert.Equal(6, bed.BallsRemaining);
    int gathered = 0;
    while (bed.TryRabble())
      gathered++;
    Assert.Equal(6, gathered);
    Assert.Equal(0, bed.BathUnits % WroughtBallItemDefinitions.BallUnits);
  }

  /// <summary>The cinder is the whole bed's 75 u of spent fettling. Mutant: CinderUnits back to the remainder, 0 u.</summary>
  [Fact]
  public void Cinder_is_the_spent_fettling() {
    PuddlingHearth bed = FullMeltedBed();

    Assert.Equal(75, bed.CinderUnits);
  }

  /// <summary>Three pigs are 225 u: four whole balls, and the 25 u over runs off with the 75 u cinder.</summary>
  [Fact]
  public void A_three_pig_heat_makes_its_whole_balls_and_the_rest_as_cinder() {
    PuddlingHearth bed = MeltedBed(3);
    int charged = 3 * ItemPig.PigUnits;

    Assert.Equal(
      charged / WroughtBallItemDefinitions.BallUnits,
      bed.BallsRemaining
    );
    Assert.Equal(
      PuddlingHearthLayout.HeatCinderUnits
        + charged % WroughtBallItemDefinitions.BallUnits,
      bed.CinderUnits
    );
  }

  /// <summary>Three pigs of 75 u are 225 u: four 50 u balls and 100 u of cinder. Mutant: BallUnits 60.</summary>
  [Fact]
  public void A_three_pig_heat_makes_four_balls_and_100_cinder() {
    PuddlingHearth bed = MeltedBed(3);

    Assert.Equal(4, bed.BallsRemaining);
    Assert.Equal(100, bed.CinderUnits);
  }

  /// <summary>A heat takes two pigs a bed row, four in all.</summary>
  [Fact]
  public void A_heat_takes_two_pigs_a_row() {
    Assert.Equal(2, PuddlingHearthLayout.PigsPerRow);
    Assert.Equal(
      PuddlingHearthLayout.Rows * PuddlingHearthLayout.PigsPerRow,
      PuddlingHearthLayout.PigCapacity
    );
  }

  /// <summary>
  /// Every gathered ball comes out of the same metal: gathering the bath dry must leave exactly the
  /// remainder behind, not a ball's worth more or less.
  /// </summary>
  [Fact]
  public void Gathering_the_bath_dry_leaves_only_the_remainder() {
    PuddlingHearth bed = FullMeltedBed();
    int expected = bed.BallsRemaining;

    int gathered = 0;
    while (bed.TryRabble())
      gathered++;

    Assert.Equal(expected, gathered);
    Assert.True(bed.IsWorkedOut);
    Assert.Equal(
      bed.CinderUnits - PuddlingHearthLayout.HeatCinderUnits,
      bed.BathUnits % WroughtBallItemDefinitions.BallUnits
    );
  }

  /// <summary>The tap cinder closes the fettle loop: one heat's cinder fettles the next heat's rows.</summary>
  [Fact]
  public void One_heats_cinder_fettles_the_next_heats_rows() {
    Assert.Equal(
      PuddlingHearthLayout.PigCapacity,
      IiexValues.PuddlingCinderPerHeat
        * FettleRecipeDefinitions.FettlePerBatch
        / FettleRecipeDefinitions.OxidePerBatch
    );
  }

  #endregion

  #region Shingling conserves mass

  /// <summary>One ball shingles to one bloom, with the metal conserved exactly and the bloom's volume the
  /// ball's voxels. Mutant: the bloom form 2 x 2 x 4.</summary>
  [Fact]
  public void A_bloom_is_the_ball_it_was_shingled_from() {
    Assert.True(
      StockFormRegistry.Shared.All.TryGetValue("bloom", out StockForm? bloom),
      "bloom is not a registered stock form"
    );

    Assert.Equal(
      Shingling.BallVoxels,
      (int)(bloom!.BaseWidth * bloom.BaseThickness * bloom.BaseLength)
    );
    Assert.Equal(
      WroughtBallItemDefinitions.BallUnits,
      StockItemDefinitions.UnitsOf("bloom")
    );
    Assert.Equal(
      Shingling.BallVoxels * PigBreaking.UnitsPerVoxel,
      StockItemDefinitions.UnitsOf("bloom"),
      4
    );
  }

  /// <summary>The shingle pattern is the bloom filled solid.</summary>
  [Fact]
  public void The_shingle_pattern_is_the_lump_filled_solid() {
    Assert.Equal(
      Shingling.BallVoxels,
      Shingling.Width * Shingling.Depth * Shingling.Layers
    );

    JToken pattern = ShingleRecipe()["pattern"]!;
    int voxels = pattern
      .SelectMany(layer => layer!)
      .Sum(row => row!.Value<string>()!.Count(c => c == '#'));

    Assert.Equal(Shingling.BallVoxels, voxels);
    Assert.Equal(Shingling.Depth, pattern[0]!.Count());
    Assert.Equal(Shingling.Width, pattern[0]![0]!.Value<string>()!.Length);
  }

  /// <summary>The ingot, rod and plate recipes are the pad's boxes filled solid, each the metal of the blooms of the
  /// one pile it takes. Mutants: the plate pattern one row short; the ingredient back to the lone bloom.</summary>
  [Theory]
  [InlineData("shingleingot", Shingling.BloomPile2Code, 2, 4, 5, 2)]
  [InlineData("shinglerod", Shingling.BloomPileRodCode, 2, 2, 10, 2)]
  [InlineData("shingleplate", Shingling.BloomPile4Code, 4, 10, 8, 1)]
  public void A_pile_recipe_is_its_form_filled_solid(
    string name,
    string pile,
    int blooms,
    int width,
    int depth,
    int layers
  ) {
    JObject recipe = (JObject)
      DefinitionGoldens
        .Collect("iiex", Mod)
        .Single(d => d.Location.Path == $"recipes/smithing/{name}.json")
        .ToJson();
    JToken pattern = recipe["pattern"]!;
    int voxels = pattern
      .SelectMany(layer => layer!)
      .Sum(row => row!.Value<string>()!.Count(c => c == '#'));

    Assert.Equal(blooms * Shingling.BallVoxels, voxels);
    Assert.Equal(layers, pattern.Count());
    Assert.Equal(depth, pattern[0]!.Count());
    Assert.Equal(width, pattern[0]![0]!.Value<string>()!.Length);
    Assert.Equal(pile, recipe["ingredient"]!["code"]!.Value<string>());
  }

  /// <summary>A ball's voxels are its metal at the same density the pig already sets.</summary>
  [Fact]
  public void A_balls_voxels_are_its_metal_at_the_mods_own_density() {
    Assert.Equal(
      WroughtBallItemDefinitions.BallUnits / (float)Shingling.BallVoxels,
      PigBreaking.UnitsPerVoxel,
      4
    );
  }

  /// <summary>The ball carries its own gui, ground and both hand transforms. Mutant: the gui transform dropped.</summary>
  [Fact]
  public void The_ball_carries_its_presentation_transforms() {
    JObject json = DefinitionGoldens
      .Collect("iiex", Mod)
      .OfType<ExItemDef>()
      .Single(d => d.Code == WroughtBallItemDefinitions.Code)
      .ToJson();

    Assert.Equal(3, (double)json["guiTransform"]!["scale"]!, 2);
    Assert.Equal(0, (double)json["groundTransform"]!["origin"]!["y"]!, 2);
    Assert.NotNull(json["fpHandTransform"]);
    Assert.NotNull(json["tpHandTransform"]);
  }

  private static JObject ShapeFile(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "item", name)
      )
    );

  private static int Count(JToken elements) =>
    elements.Sum(e => 1 + (e["children"] is JToken c ? Count(c) : 0));

  private static void Bounds(
    JToken elements,
    double[] origin,
    double[] lo,
    double[] hi
  ) {
    foreach (JToken e in elements) {
      double[] from = new double[3];
      double[] to = new double[3];
      for (int i = 0; i < 3; i++) {
        from[i] = origin[i] + (double)e["from"]![i]!;
        to[i] = origin[i] + (double)e["to"]![i]!;
        lo[i] = Math.Min(lo[i], from[i]);
        hi[i] = Math.Max(hi[i], to[i]);
      }
      if (e["children"] is JToken c)
        Bounds(c, from, lo, hi);
    }
  }

  /// <summary>The ball wears the drawn lump: a root lump and eleven patches under it. Mutant: the old sponge's shape
  /// file (eighteen elements) as the item's shape.</summary>
  [Fact]
  public void The_ball_wears_the_drawn_lump() {
    Assert.Equal(
      "iiex:item/puddled-ironball",
      (string)
        DefinitionGoldens
          .Collect("iiex", Mod)
          .OfType<ExItemDef>()
          .Single(d => d.Code == WroughtBallItemDefinitions.Code)
          .ToJson()["shape"]!["base"]!
    );
    JObject lump = ShapeFile("puddled-ironball.json");
    Assert.Equal(12, Count(lump["elements"]!));
    Assert.Equal("Lump", (string)lump["elements"]![0]!["name"]!);
    Assert.All(
      lump["textures"]!.Children<JProperty>(),
      t => Assert.StartsWith("game:", (string)t.Value!)
    );
  }

  /// <summary>Every face of the lump wears the iron bloom's mottled texture, and no two faces that meet show one patch
  /// of it: faces of two directions never share a rect's inside. Mutants: one face on the ingot texture; one box's
  /// north uv moved onto its up face's.</summary>
  [Fact]
  public void The_ball_is_skinned_as_the_iron_bloom() {
    JObject lump = ShapeFile("puddled-ironball.json");
    Assert.Equal(
      "game:item/resource/ironbloom",
      (string)lump["textures"]!["ironbloom"]!
    );
    List<JProperty> faces =
    [
      .. lump.Descendants()
        .OfType<JProperty>()
        .Where(p => p.Name == "faces")
        .SelectMany(p => ((JObject)p.Value).Properties()),
    ];
    Assert.Equal(12 * 6, faces.Count);
    Assert.All(
      faces,
      f => Assert.Equal("#ironbloom", (string)f.Value["texture"]!)
    );
    double[] Uv(JProperty f) => f.Value["uv"]!.ToObject<double[]>()!;
    foreach (JProperty a in faces) {
      foreach (JProperty b in faces.Where(f => f.Name != a.Name)) {
        double[] one = Uv(a);
        double[] two = Uv(b);
        Assert.False(
          one[0] < two[2]
            && two[0] < one[2]
            && one[1] < two[3]
            && two[1] < one[3],
          $"{a.Path} and {b.Path} share a patch"
        );
      }
    }
  }

  /// <summary>The slot and hand transforms turn about the lump's own centre: x and z at the middle of the cell, y at
  /// the middle of the drawn height. Mutant: the old origin y 0.19.</summary>
  [Fact]
  public void The_transforms_turn_about_the_lump() {
    double[] lo = [99, 99, 99];
    double[] hi = [-99, -99, -99];
    Bounds(ShapeFile("puddled-ironball.json")["elements"]!, [0, 0, 0], lo, hi);
    JObject json = DefinitionGoldens
      .Collect("iiex", Mod)
      .OfType<ExItemDef>()
      .Single(d => d.Code == WroughtBallItemDefinitions.Code)
      .ToJson();

    Assert.Equal(0, lo[1], 2);
    foreach (string view in new[] { "guiTransform", "tpHandTransform" }) {
      JToken origin = json[view]!["origin"]!;
      Assert.Equal((lo[0] + hi[0]) / 32, (double)origin["x"]!, 2);
      Assert.Equal((lo[1] + hi[1]) / 32, (double)origin["y"]!, 2);
      Assert.Equal((lo[2] + hi[2]) / 32, (double)origin["z"]!, 2);
    }
  }

  /// <summary>The ball is carried in both hands as vanilla's iron bloom is, its centre where the bloom's lies.
  /// Mutants: no idle clip on the item; a hand translation 0.25 block off.</summary>
  [Fact]
  public void The_ball_is_held_where_the_iron_bloom_is() {
    ViewGroup ball = ViewGates
      .Groups(shared.World, "iiex")
      .Single(g => g.Codes.Contains("iiex:puddled-ironball"));
    Item bloom = shared.World.World.GetItem(
      new AssetLocation("game:ironbloom")
    );
    Assert.Equal(bloom.HeldRightTpIdleAnimation, ball.Held);

    SeraphPose pose = SeraphPose.At(
      shared.World.Api,
      ViewGates.HeldClip(shared.World, ball.Held)
    );
    // game:shapes/item/ironbloom.json spans 4.5..11.5, 0..5, 5.5..10.5.
    Vec3d theirs = ViewMatrices
      .Hand(bloom.TpHandTransform, pose)
      .Apply(new Vec3d(8 / 16.0, 2.5 / 16, 8 / 16.0));
    double[] lo = [99, 99, 99];
    double[] hi = [-99, -99, -99];
    Bounds(ShapeFile("puddled-ironball.json")["elements"]!, [0, 0, 0], lo, hi);
    Vec3d ours = ViewMatrices
      .Hand(ball.Hand, pose)
      .Apply(
        new Vec3d(
          (lo[0] + hi[0]) / 32,
          (lo[1] + hi[1]) / 32,
          (lo[2] + hi[2]) / 32
        )
      );

    Assert.True(
      (ours - theirs).Length() < 1 / 32.0,
      $"{(ours - theirs).Length() * 16:0.00} voxels apart"
    );
  }

  /// <summary>A hot ball in tongs loses the two-handed carry, so the tongs hold it; bare or cold it keeps it.
  /// Mutant: no tong carry behaviour on the item.</summary>
  [Theory]
  [InlineData(900, true, null)]
  [InlineData(900, false, "holdbothhandslarge")]
  [InlineData(20, true, "holdbothhandslarge")]
  public void The_ball_in_tongs_has_no_two_handed_carry(
    float temperature,
    bool tongs,
    string? clip
  ) {
    var stack = new ItemStack(
      shared.World.World.GetItem(new AssetLocation("iiex:puddled-ironball"))
    );
    stack.Collectible.SetTemperature(shared.World.World, stack, temperature);
    var right = new DummySlot(stack);
    var left = new Item {
      Code = new AssetLocation("game", "tongs"),
      Attributes = new JsonObject(new JObject { ["heatResistant"] = true }),
    };
    var agent = new EntityAgent {
      World = shared.World.World,
      RightHandItemSlot = right,
      LeftHandItemSlot = new DummySlot(tongs ? new ItemStack(left) : null),
    };

    Assert.Equal(
      clip,
      stack.Collectible.GetHeldTpIdleAnimation(right, agent, EnumHand.Right)
    );
  }

  /// <summary>The lump boxes are the drawn lump's: each element of the shape, its parents' offsets added, one box, metal
  /// for the root, its body and the south nob. Mutant: one box edge moved.</summary>
  [Fact]
  public void The_lump_boxes_are_the_drawn_lump() {
    JToken root = ShapeFile("puddled-ironball.json")["elements"]![0]!;
    var drawn = new List<(float[] Box, bool Slag)>();
    void Add(JToken e, double[] origin) {
      double[] from = new double[3];
      double[] to = new double[3];
      for (int i = 0; i < 3; i++) {
        from[i] = origin[i] + (double)e["from"]![i]!;
        to[i] = origin[i] + (double)e["to"]![i]!;
      }
      drawn.Add(
        (
          [.. from.Concat(to).Select(v => (float)v)],
          (string)e["name"]! is not ("Lump" or "LumpBody" or "LumpNobS")
        )
      );
      if (e["children"] is JToken c)
        foreach (JToken child in c)
          Add(child, from);
    }
    Add(root, [0, 0, 0]);

    Assert.Equal(drawn.Count, Shingling.LumpBoxes.Length);
    for (int i = 0; i < drawn.Count; i++) {
      var b = Shingling.LumpBoxes[i];
      Assert.Equal<float[]>(
        drawn[i].Box,
        new[] { b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2 }
      );
      Assert.Equal(drawn[i].Slag, b.Slag);
    }
  }

  /// <summary>A laid ball keeps 20 metal and 10 slag, every cell reached into by a box of its own material's
  /// kind (metal by a metal box, slag by a slag box), and the slag lies on average higher than the metal. Mutants: a laid cell moved one voxel out of
  /// the silhouette; the slag ranked lowest first.</summary>
  [Fact]
  public void A_laid_ball_stays_in_the_drawn_silhouette_with_its_slag_above() {
    for (int seed = 0; seed < 20; seed++) {
      var voxels = new byte[16, 6, 16];
      Shingling.LayBall(voxels, new Random(seed));
      var metal = new List<int>();
      var slag = new List<int>();
      for (int x = 0; x < 16; x++)
        for (int y = 0; y < 6; y++)
          for (int z = 0; z < 16; z++) {
            if (voxels[x, y, z] == 0)
              continue;
            bool isSlag = voxels[x, y, z] == (byte)EnumVoxelMaterial.Slag;
            Assert.Contains(
              Shingling.LumpBoxes,
              b =>
                b.Slag == isSlag
                && x + 1 > b.X1
                && x < b.X2
                && y + 1 > b.Y1
                && y < b.Y2
                && z + 1 > b.Z1
                && z < b.Z2
            );
            (isSlag ? slag : metal).Add(y);
          }
      Assert.Equal(Shingling.BallVoxels, metal.Count);
      Assert.Equal(Shingling.CrustVoxels, slag.Count);
      Assert.True(slag.Average() > metal.Average(), $"seed {seed}");
    }
  }

  /// <summary>Whether every voxel of the grid is joined by faces to layer 0 through voxels of any material.</summary>
  internal static bool AllJoinedToLayerZero(byte[,,] voxels) {
    var seen = new HashSet<(int, int, int)>();
    var open = new Stack<(int X, int Y, int Z)>();
    for (int x = 0; x < 16; x++)
      for (int z = 0; z < 16; z++)
        if (voxels[x, 0, z] != 0) {
          seen.Add((x, 0, z));
          open.Push((x, 0, z));
        }
    while (open.Count > 0) {
      var (cx, cy, cz) = open.Pop();
      foreach (
        var (dx, dy, dz) in new[]
        {
          (1, 0, 0),
          (-1, 0, 0),
          (0, 1, 0),
          (0, -1, 0),
          (0, 0, 1),
          (0, 0, -1),
        }
      ) {
        int x = cx + dx;
        int y = cy + dy;
        int z = cz + dz;
        if (x < 0 || y < 0 || z < 0 || x >= 16 || y >= 6 || z >= 16)
          continue;
        if (voxels[x, y, z] != 0 && seen.Add((x, y, z)))
          open.Push((x, y, z));
      }
    }
    return seen.Count == voxels.Cast<byte>().Count(v => v != 0);
  }

  /// <summary>Every voxel of a laid ball is joined by faces to layer 0, and every slag cell touches a metal cell or
  /// a slag cell it rests on, over many seeds; the counts stay 20 and 10. Mutant: the slag taken without the touch
  /// rule (the ten highest slag cells).</summary>
  [Fact]
  public void A_laid_ball_has_no_voxel_floating_over_it() {
    for (int seed = 0; seed < 2000; seed++) {
      var voxels = new byte[16, 6, 16];
      Shingling.LayBall(voxels, new Random(seed));
      Assert.True(AllJoinedToLayerZero(voxels), $"seed {seed}");
      Assert.Equal(
        Shingling.BallVoxels,
        voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Metal)
      );
      Assert.Equal(
        Shingling.CrustVoxels,
        voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Slag)
      );
    }
  }

  /// <summary>A ball matches exactly one smithing recipe, the bloom's. Mutant: a second recipe taking the
  /// ball.</summary>
  [Fact]
  public void A_ball_matches_exactly_one_smithing_recipe() {
    string ball = $"iiex:{WroughtBallItemDefinitions.Code}";
    var matching = DefinitionGoldens
      .Collect("iiex", Mod)
      .Where(d =>
        d.Location.Path.StartsWith(
          "recipes/smithing/",
          StringComparison.Ordinal
        )
      )
      .Select(d => d.ToJson())
      .Where(j =>
        j is JObject o && o["ingredient"]?["code"]?.Value<string>() == ball
      )
      .Select(j => j["output"]!["code"]!.Value<string>())
      .Order()
      .ToArray();

    Assert.Equal([Shingling.BloomCode], matching);
  }

  private static readonly Assembly Mod =
    typeof(Recipes.Grid.FurnaceRecipeDefinitions).Assembly;

  private static JObject ShingleRecipe() =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Mod)
        .Single(d => d.Location.Path == "recipes/smithing/shingle.json")
        .ToJson();

  #endregion

  #region Shingling under the helve

  /// <summary>The pile's own class answers <c>TestSufficientVoxelsWorkable</c> over metal, which moves voxels and
  /// never makes or destroys them, and <c>NotWorkable</c> over none.</summary>
  [Fact]
  public void The_pile_moves_metal_and_never_changes_its_count_under_the_helve() {
    var pile = new ItemShingleWorkItem {
      Code = new AssetLocation(Shingling.WorkItemCode),
    };
    IAnvilWorkable workable = pile;
    var stack = new ItemStack(pile);
    var anvil = new BlockEntityAnvil { Voxels = new byte[16, 6, 16] };

    Assert.Equal(
      EnumHelveWorkableMode.NotWorkable,
      workable.GetHelveWorkableMode(stack, anvil)
    );

    anvil.Voxels[3, 0, 5] = (byte)EnumVoxelMaterial.Metal;
    Assert.Equal(
      EnumHelveWorkableMode.TestSufficientVoxelsWorkable,
      workable.GetHelveWorkableMode(stack, anvil)
    );
  }

  /// <summary>The ball's def code and metal variant must spell <see cref="Shingling.WorkItemCode"/>,
  /// naming the pile's own class.</summary>
  [Fact]
  public void The_ball_names_the_work_item_the_def_emits() {
    var def = (JObject)
      DefinitionGoldens
        .Collect("iiex", Mod)
        .Single(d =>
          d.Location.Path == "itemtypes/workitems/shingleworkitem.json"
        )
        .ToJson();
    string code = def["code"]!.Value<string>()!;
    string[] states =
    [
      .. def["variantgroups"]![0]!["states"]!.Values<string>()!,
    ];

    Assert.Equal(
      Shingling.WorkItemCode,
      $"iiex:{code}-{Assert.Single(states)}"
    );
    Assert.Equal(
      EntityRegistry.KeyFor("iiex", typeof(ItemShingleWorkItem)),
      def["class"]!.Value<string>()
    );
  }

  #endregion
}
