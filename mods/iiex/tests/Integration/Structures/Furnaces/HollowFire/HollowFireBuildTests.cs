using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.BlockStructures.Furnaces.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's build: the bench places it from the diagram and thirteen bricks, nine stages pay the
/// drawing's parts and each draws its groups, and a fire with stages left takes no stock, coke or light.</summary>
public class HollowFireBuildTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockHollowFire.Definitions("iiex").Single());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  internal static IEnumerable<string> PaidCodes() =>
    Stages().SelectMany(s => Paid(s).Keys).Distinct();

  private static int Total(string code) =>
    Stages().Sum(s => Paid(s).GetValueOrDefault(code));

  // Fails when the bench takes another count of bricks than thirteen, or lays a hammer, or drops the diagram or the output.
  [Fact]
  public void Bench_crafts_the_fire_from_the_diagram_and_13_bricks() {
    JToken recipe = FurnaceRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == "Hollow Fire");
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new SortedDictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }

    Assert.Equal(13, bill["game:refractorybrick-fired-*"]);
    Assert.DoesNotContain(bill.Keys, k => k.StartsWith("game:hammer"));
    Assert.Equal(
      "iiex:furnace-hollowfire-n",
      (string)recipe["output"]!["code"]!
    );
    Assert.Equal(
      "iiex:diagram-furnace-hollowfire",
      (string)recipe["attributes"]!["diagram"]!
    );
  }

  // Fails when a stage pays another count than the drawing's: 33 bricks with the bench's 13, four uprights, four roof
  // plates, four chains, 4 tie rods in stage 4, or other bolts than the 12 heads drawn on the port and the blast valve.
  [Fact]
  public void Stages_pay_the_drawings_bill() {
    int bricks = Total("game:refractorybrick-fired-*");

    Assert.Equal(33, bricks + HollowFireBuild.PlatformBricks);
    Assert.Equal(4, Total("iiex:cast-hollowfire-upright"));
    Assert.Equal(4, Total("iiex:cast-hollowfire-roofplate"));
    Assert.Equal(4, Total("iiex:chain-iron"));
    Assert.Equal(4, Paid(Stages()[4]).Single(p => p.Key.Contains("rod")).Value);
    Assert.Equal(9, Stages().Count);

    int heads = Drawn()
      .Count(e =>
        (e.Path.StartsWith("Tuyere/") || e.Path.StartsWith("Cock/"))
        && e.Path.Split('/')[^1].Contains("Bolt")
      );
    Assert.Equal(12, heads);
    Assert.Equal(heads, HollowFireBuild.AirBolts);
    Assert.Equal(BoltBundles.Of(heads), Paid(Stages()[1])["iiex:bolt"]);
  }

  // Fails when a stage pays a part of a kit apart again, or a kit twice, or at another stage.
  [Theory]
  [InlineData(2, new[] { "iiex:cast-hollowfire-hearthplates" })]
  [InlineData(
    4,
    new[] { "iiex:cast-hollowfire-frame", "iiex:cast-hollowfire-upright" }
  )]
  [InlineData(
    7,
    new[] { "iiex:cast-hollowfire-doorpost", "iiex:cast-hollowfire-front" }
  )]
  public void A_stage_pays_its_kit_once(int stage, string[] castings) {
    Dictionary<string, int> paid = Paid(Stages()[stage]);

    Assert.Equal(castings, paid.Keys.Where(c => c.Contains(":cast-")).Order());
    string kit = castings.Single(c =>
      !c.EndsWith("upright") && !c.EndsWith("doorpost")
    );
    Assert.Equal(1, paid[kit]);
    Assert.Equal(1, Total(kit));
  }

  // Fails when the leaf stage pays rods for the levers' arms and prongs again, or drops the two forged levers.
  [Fact]
  public void Leaf_stage_pays_two_levers_and_the_counterpoise_and_rim_rods() {
    Dictionary<string, int> paid = Paid(Stages()[8]);

    Assert.Equal(2, paid["iiex:lever"]);
    Assert.Equal(
      HollowFireBuild.LeverRods + HollowFireBuild.RimRods,
      paid["game:rod-iron"]
    );
    Assert.Equal(14, paid["game:rod-iron"]);
  }

  private static string ShapeFile() =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "hollowfire.json"
    );

  private static Shape Drawing() =>
    JsonConvert.DeserializeObject<Shape>(File.ReadAllText(ShapeFile()))!;

  private static ShapeElement? Find(ShapeElement[]? level, string[] path) {
    ShapeElement? hit = level?.FirstOrDefault(e => e.Name == path[0]);
    return hit == null || path.Length == 1
      ? hit
      : Find(hit.Children, path[1..]);
  }

  // Every drawn element of the drawing: its path and its eight corners in voxels of the shape's frame, corner i high
  // in x, y, z by bits 0, 1, 2 of i.
  internal static List<(string Path, Vector3[] Corners)> Drawn() {
    var drawn = new List<(string, Vector3[])>();
    JObject shape = JObject.Parse(File.ReadAllText(ShapeFile()));
    foreach (JToken element in shape["elements"]!)
      Walk(element, "", Matrix4x4.Identity, drawn);
    return drawn;
  }

  private static void Walk(
    JToken element,
    string parent,
    Matrix4x4 above,
    List<(string, Vector3[])> drawn
  ) {
    string path = parent + (string)element["name"]!;
    Vector3 from = Point(element["from"]),
      size = Point(element["to"]) - from,
      origin = Point(element["rotationOrigin"]);
    float Turn(string axis) =>
      ((float?)element["rotation" + axis] ?? 0f) * GameMath.DEG2RAD;
    Matrix4x4 here =
      Matrix4x4.CreateTranslation(from - origin)
      * Matrix4x4.CreateRotationZ(Turn("Z"))
      * Matrix4x4.CreateRotationY(Turn("Y"))
      * Matrix4x4.CreateRotationX(Turn("X"))
      * Matrix4x4.CreateTranslation(origin)
      * above;

    if (size != Vector3.Zero)
      drawn.Add(
        (
          path,
          [
            .. Enumerable
              .Range(0, 8)
              .Select(i =>
                Vector3.Transform(
                  size * new Vector3(i & 1, i >> 1 & 1, i >> 2 & 1),
                  here
                )
              ),
          ]
        )
      );
    foreach (JToken child in element["children"] ?? new JArray())
      Walk(child, path + "/", here, drawn);
  }

  private static Vector3 Point(JToken? at) =>
    at is JArray a ? new((float)a[0], (float)a[1], (float)a[2]) : Vector3.Zero;

  // Fails when the port's flange stands off the middle of the face it shares with a main in the cell behind.
  [Fact]
  public void The_port_flange_is_centred_on_the_face_of_a_pipe_behind() {
    Vector3[] flange =
    [
      .. Drawn()
        .Where(e => e.Path.StartsWith("Tuyere/Reducer/Flange/"))
        .SelectMany(e => e.Corners),
    ];
    Vector3 low = flange.Aggregate(Vector3.Min),
      high = flange.Aggregate(Vector3.Max);
    Vec3f behind = BlockFacing.NORTH.Normalf;
    Vector3 face =
      new Vector3(8f) + 8f * new Vector3(behind.X, behind.Y, behind.Z);

    Assert.Equal(face.X, (low.X + high.X) / 2f, 0.01f);
    Assert.Equal(face.Y, (low.Y + high.Y) / 2f, 0.01f);
    Assert.Equal(face.Z, low.Z, 0.01f);
  }

  // Fails when the back tie stands in the cells over the roof, y 32 to 48.
  [Fact]
  public void The_back_tie_stands_under_the_cells_over_the_roof() {
    var ties = Drawn()
      .Where(e => e.Path.StartsWith("Frame/Ties/TieB"))
      .ToList();

    Assert.Equal(3, ties.Count);
    Assert.All(
      ties,
      tie => Assert.True(tie.Corners.Max(c => c.Y) <= 32f, tie.Path)
    );
  }

  // Fails when a stage's groups lose an element of the drawing, a stage names a group the drawing lacks, or the first
  // stage stops drawing the platform alone: stage 1 shows the tuyere.
  [Fact]
  public void Each_stage_draws_its_groups() {
    JArray stages = Stages();
    Shape shape = Drawing();

    for (int i = 0; i < stages.Count; i++) {
      string[] drawn =
      [
        .. ((JArray)stages[i]["addElements"]!).Select(t => (string)t!),
      ];
      Assert.NotEmpty(drawn);
      foreach (string element in drawn) {
        Assert.NotNull(Find(shape.Elements, element.Split('/')));
      }
    }
    Assert.Contains(
      "Tuyere",
      ((JArray)stages[1]["addElements"]!).Select(t => (string)t!)
    );
    Assert.DoesNotContain(
      "Tuyere",
      ((JArray)stages[0]["addElements"]!).Select(t => (string)t!)
    );
    Assert.Equal(
      stages
        .SelectMany(s => ((JArray)s["addElements"]!).Select(t => (string)t!))
        .Count(),
      stages
        .SelectMany(s => ((JArray)s["addElements"]!).Select(t => (string)t!))
        .Distinct()
        .Count()
    );
  }

  // Fails when a fire with stages left takes coke, stock or a light through the entity, or answers a click at the mouth
  // with anything but the unbuilt error.
  [Fact]
  public void Unfinished_fire_refuses_stock_coke_and_light() {
    var rig = HollowFireBlockTests.Stand(0);
    Assert.False(rig.Fire.IsConstructed);

    var stock = new DummySlot(
      new ItemStack(rig.World.RegisterItem("game:coke"), 4)
    );
    Assert.Equal(Refusal.Unbuilt, rig.Fire.TryAddFuel(stock));
    Assert.Equal(Refusal.Unbuilt, rig.Fire.TryLay(stock, 0f, 10f));
    Assert.Equal(Refusal.Unbuilt, rig.Fire.TryLight());
    Assert.False(rig.Fire.CanIgnite);
    Assert.False(rig.Fire.Lit);

    rig.Player.ActiveSlot.Itemstack = stock.Itemstack;
    Assert.True(
      ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection {
          Position = HollowFireBlockTests.Origin.Copy(),
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        HollowFireBlockTests.Origin.Copy()
      )
    );
    rig.Player.ServerPlayer!.Received(1)
      .SendIngameError("iiex-hollowfire-unbuilt");
  }

  // Fails when a flame held at an unfinished fire is refused without the unbuilt error: OnTryIgniteBlock stays not
  // ignitable and sends the error to the player.
  [Fact]
  public void A_flame_at_an_unfinished_fire_is_refused_unbuilt() {
    var rig = HollowFireBlockTests.Stand(0);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      rig.Block.OnTryIgniteBlock(
        rig.Player.Entity,
        HollowFireBlockTests.Origin,
        2f
      )
    );
    rig.Player.ServerPlayer!.Received(1)
      .SendIngameError("iiex-hollowfire-unbuilt");
  }

  // Fails when a flame held at a built fire with both leaves shut is refused in silence (mutant: the doorshut Refuse
  // call removed).
  [Fact]
  public void A_flame_at_a_built_fire_with_both_leaves_shut_says_to_lift_a_leaf() {
    var rig = HollowFireBlockTests.Stand();

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      rig.Block.OnTryIgniteBlock(
        rig.Player.Entity,
        HollowFireBlockTests.Origin,
        0f
      )
    );
    rig.Player.ServerPlayer!.Received(1)
      .SendIngameError("iiex-hollowfire-doorshut");
  }

  // Fails when a toggle works on an unfinished fire: ToggleWest, ToggleEast or ToggleCock loses its !IsConstructed
  // guard and a leaf lifts or the valve opens.
  [Fact]
  public void Unfinished_fire_toggles_nothing() {
    var rig = HollowFireBlockTests.Stand(0);

    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    rig.Fire.ToggleCock();

    Assert.False(rig.Fire.WestLifted);
    Assert.False(rig.Fire.EastLifted);
    Assert.False(rig.Fire.CockOpen);
  }

  // Fails when the fire prints its own unbuilt line again beside the construction's stage line.
  [Fact]
  public void An_unfinished_fire_prints_no_machine_unbuilt_line() {
    var rig = HollowFireBlockTests.Stand(0);
    foreach (
      string code in new[]
      {
        "iiex:cast-hollowfire-reducer",
        "iiex:cast-hollowfire-cock",
        "iiex:cast-hollowfire-nozzle",
        "iiex:cast-hollowfire-tueiron",
        "game:rod-iron",
        "iiex:bolt",
      }
    )
      rig.World.RegisterItem(code);

    var info = new System.Text.StringBuilder();
    rig.Fire.GetBlockInfo(rig.Player.Player, info);

    Assert.DoesNotContain("hollowfire-unbuilt", info.ToString());
  }

  // Fails when the ControlHit branch of Unbuilt is removed: an empty hand on a leaf box lifts the leaf or goes to the
  // construction instead of the unbuilt error.
  [Fact]
  public void Empty_hand_on_a_leaf_of_an_unfinished_fire_is_refused() {
    var rig = HollowFireBlockTests.Stand(0);

    Assert.True(HollowFireBlockTests.Click(rig, "doorW"));

    Assert.False(rig.Fire.WestLifted);
    rig.Player.ServerPlayer!.Received(1)
      .SendIngameError("iiex-hollowfire-unbuilt");
  }
}
