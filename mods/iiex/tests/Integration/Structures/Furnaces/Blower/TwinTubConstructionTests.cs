using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The twin-tub blower's fourteen build stages and the frame recipe its first stage is cut from.
/// </summary>
public class TwinTubConstructionTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockTwinTubMPBlower.Definitions("iiex").First());

  private static string[] Added(JToken stage) =>
    stage["addElements"]?.Select(e => (string)e!).ToArray() ?? [];

  private static JToken FrameRecipe() =>
    FurnaceRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => Recipes(d.ToJson()))
      .Single(r => (string?)r["name"] == "Twin Tub Blower Frame");

  private static IEnumerable<JToken> Recipes(JToken json) {
    if (json is JArray array)
      return array;
    return [json];
  }

  private static string[] Required(int stage) =>
    ((JArray?)Stages()[stage]["requireStacks"])
      ?.Select(r => $"{(string)r["code"]!}:{(int)r["quantity"]!}")
      .ToArray()
    ?? [];

  [Fact]
  public void The_sills_stage_is_the_first_and_takes_nothing() {
    Assert.Equal(14, Stages().Count);
    Assert.Equal(new[] { "Sills" }, Added(Stages()[0]));
    Assert.Null(Stages()[0]["requireStacks"]);
  }

  /// <summary>
  /// The groups the stages raise, in order, one a stage after the free sills. Fails with two groups swapped or a
  /// group left out.
  /// </summary>
  [Fact]
  public void The_stages_raise_the_drawings_groups_in_order() {
    Assert.Equal(
      new[]
      {
        "Sills",
        "Beam",
        "Drive",
        "StagingLow",
        "StagingHigh",
        "TubsLow",
        "Pistons",
        "TubsHigh",
        "ReceiverLow",
        "ReceiverHigh",
        "Regulator",
        "Blast",
        "Blast",
        "Blast",
      },
      Stages().Select(s => Added(s).First().Split('/')[0]).ToArray()
    );
  }

  /// <summary>
  /// Each stage's bill from the drawn volumes: planks by volume, resin for the glued segments, rods by wrought
  /// volume, leather by area, plates by sheet volume over 81 (the blast run's by the two riveted straights it stands for), stones by volume over 1024, the blast parts' rivets at a pile for each sixteen drawn heads and the port flange at 2 bolt bundles.
  /// Fails with any count changed.
  /// </summary>
  [Theory]
  [InlineData(1, "game:plank-*:1", "game:rod-iron:1")]
  [InlineData(2, "game:plank-{wood}:2", "game:woodenaxle-ud:2")]
  [InlineData(3, "game:plank-{wood}:5")]
  [InlineData(4, "game:plank-{wood}:4")]
  [InlineData(5, "game:plank-{wood}:1", "game:resin:1", "game:rod-iron:1")]
  [InlineData(
    6,
    "game:plank-{wood}:2",
    "game:resin:2",
    "game:leather-normal-plain:2",
    "game:rod-iron:4"
  )]
  [InlineData(
    7,
    "game:plank-{wood}:2",
    "game:resin:2",
    "game:leather-normal-plain:1",
    "game:rod-iron:1"
  )]
  [InlineData(8, "game:plank-{wood}:1", "game:resin:1", "game:rod-iron:1")]
  [InlineData(
    9,
    "game:plank-{wood}:2",
    "game:resin:2",
    "game:leather-normal-plain:1",
    "game:ingot-brass:1",
    "game:rod-iron:3"
  )]
  [InlineData(10, "game:plank-{wood}:1", "game:stone-*:2", "game:rod-iron:1")]
  [InlineData(11, "game:metalplate-iron:1", "iiex:rivet:13")]
  [InlineData(12, "game:metalplate-iron:2", "iiex:rivet:20")]
  [InlineData(
    13,
    "game:metalplate-iron:2",
    "iiex:rivet:4",
    "iiex:bolt:2",
    "game:rod-iron:1"
  )]
  public void Each_stage_pays_its_bill(int stage, params string[] bill) {
    Assert.Equal(bill.OrderBy(b => b), Required(stage).OrderBy(b => b));
  }

  private static double SheetVolume(JObject shape, string part) =>
    Flatten(
        ((JArray)shape["elements"]!)
          .SelectMany(Flatten)
          .Single(e => (string)e["name"]! == part)
      )
      .Where(e => !((string)e["name"]!).Contains("Bolt"))
      .Sum(e => {
        JArray from = (JArray)e["from"]!,
          to = (JArray)e["to"]!;
        return Math.Abs(
          ((double)to[0] - (double)from[0])
            * ((double)to[1] - (double)from[1])
            * ((double)to[2] - (double)from[2])
        );
      });

  private static IEnumerable<JToken> Flatten(JToken element) =>
    new[] { element }.Concat(
      ((JArray?)element["children"] ?? []).SelectMany(Flatten)
    );

  /// <summary>
  /// The blast stages are the drawing's three parts, each adding its own elements: the boxes riveted with the hammer
  /// at their sheet volume over 81, the run bolted with the wrench at 2 plates and 1 rivet. Fails with the head box
  /// in the air box stage, a swapped tool, a box plate count off the drawn volumes, or the run priced by sheet volume.
  /// </summary>
  [Fact]
  public void Each_blast_part_pays_for_its_own_elements() {
    Assert.Equal(new[] { "Blast/AirBox" }, Added(Stages()[11]));
    Assert.Equal(new[] { "Blast/HeadBox" }, Added(Stages()[12]));
    Assert.Equal(
      new[]
      {
        "Blast/Run/Inlet",
        "Blast/Run/Riser",
        "Blast/Run/Feed",
        "Blast/PortFlangeN",
        "Blast/PortBoltsN",
      },
      Added(Stages()[13])
    );
    Assert.Equal("game:hammer-*", (string)Stages()[11]["tool"]!);
    Assert.Equal("game:hammer-*", (string)Stages()[12]["tool"]!);
    Assert.Equal("game:wrench-*", (string)Stages()[13]["tool"]!);

    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "twintubblower.json"
        )
      )
    );
    int[] plates =
    [
      (int)Math.Ceiling(SheetVolume(shape, "AirBox") / 81),
      (int)Math.Ceiling(SheetVolume(shape, "HeadBox") / 81),
      2,
    ];
    Assert.Equal(plates, new[] { 1, 2, 2 });
    Assert.Equal(
      plates.Select(n => $"game:metalplate-iron:{n}"),
      new[] { 11, 12, 13 }.Select(i =>
        Required(i).Single(r => r.StartsWith("game:metalplate-iron:"))
      )
    );
  }

  /// <summary>
  /// The blast stages pay a pile of rivets for each sixteen rivet heads their elements draw: 52 rivets on the air
  /// box and 80 on the head box, and the port flange's 8 heads pay 2 bolt bundles. Fails with a stage billing a bundle
  /// for every eight rivets, or a drawn head added or lost.
  /// </summary>
  [Fact]
  public void The_blast_stages_pay_piles_and_bundles_for_their_drawn_heads() {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "twintubblower.json"
        )
      )
    );
    int Heads(string group, string part) =>
      ((JArray)shape["elements"]!)
        .SelectMany(Flatten)
        .Where(e => (string)e["name"]! == group)
        .SelectMany(Flatten)
        .Count(e =>
          ((string)e["name"]!).StartsWith(part) && (string)e["name"]! != group
        );

    int Paid(int stage) =>
      int.Parse(
        Required(stage)
          .Single(r => r.StartsWith(stage == 13 ? "iiex:bolt:" : "iiex:"))
          .Split(':')[^1]
      );

    int[] drawn =
    [
      Heads("AirBox", "AirBoxBolt"),
      Heads("HeadBox", "HeadBoxBolt"),
      Heads("PortBoltsN", "PortBolt"),
    ];

    Assert.Equal(new[] { 52, 80, 8 }, drawn);
    Assert.Equal(
      new[]
      {
        BoltBundles.RivetPiles(drawn[0]),
        BoltBundles.RivetPiles(drawn[1]),
        2,
      },
      new[] { 11, 12, 13 }.Select(Paid)
    );
  }

  /// <summary>
  /// The axle's parts are named one by one, with the counter's axle ends and wiper and the counter group last.
  /// Replacing the list with the whole <c>Drive</c> group fails here.
  /// </summary>
  [Fact]
  public void The_drive_stage_names_the_axle_parts_the_wiper_and_the_counter() {
    Assert.Equal(
      new[]
      {
        "Drive/StandW_s0",
        "Drive/StandW_s1",
        "Drive/StandE_s0",
        "Drive/StandE_s1",
        "Drive/Pitman",
        "Drive/Axle/AxleBarWA_s0",
        "Drive/Axle/AxleBarWA_s1",
        "Drive/Axle/AxleBarWB_s0",
        "Drive/Axle/AxleBarWB_s1",
        "Drive/Axle/AxleBarEA",
        "Drive/Axle/AxleBarEB",
        "Drive/Axle/ArmW",
        "Drive/Axle/ArmE",
        "Drive/Axle/Peg",
        "Drive/Axle/CounterAxleA",
        "Drive/Axle/CounterAxleB",
        "Drive/Axle/CounterWiper",
        "Counter",
      },
      Added(Stages()[2])
    );
  }

  /// <summary>
  /// The counter group is built with the axle, and the counter behaviour hides what only a fitted counter shows.
  /// No stage names the whole <c>Drive</c> group.
  /// </summary>
  [Fact]
  public void The_counter_group_is_built_with_the_axle_and_never_the_whole_drive() {
    var added = Stages().SelectMany(Added).ToList();

    Assert.Contains("Counter", Added(Stages()[2]));
    Assert.DoesNotContain("Drive", added);
    Assert.DoesNotContain("Drive/Axle", added);
  }

  [Fact]
  public void The_frame_recipe_cuts_the_frame_from_its_diagram_planks_and_nails() {
    JToken recipe = FrameRecipe();
    JToken ingredients = recipe["ingredients"]!;

    Assert.Equal("PN", (string)recipe["ingredientPattern"]!);
    Assert.Equal(2, (int)recipe["width"]!);
    Assert.Equal(1, (int)recipe["height"]!);
    Assert.Equal(
      "iiex:furnace-twintubblower-n",
      (string)recipe["output"]!["code"]!
    );

    Assert.Equal(
      "iiex:diagram-furnace-twintubblower",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal("game:plank-*", (string)ingredients["P"]!["code"]!);
    Assert.Equal(3, (int)ingredients["P"]!["quantity"]!);
    Assert.Equal(1, (int)ingredients["N"]!["quantity"]!);
  }

  private static int BoxCount(JToken cell) =>
    ((JArray?)cell["collisionBoxes"])?.Count
    ?? (cell["collisionBox"] != null ? 1 : 0);

  /// <summary>
  /// Every reserved footprint cell holds drawn volume at rest. Fails when a filler is reserved
  /// over air the drawing leaves empty.
  /// </summary>
  [Fact]
  public void Every_reserved_cell_holds_drawn_volume() {
    var offsets = (JArray)
      DefinitionLayouts.Resolved(
        BlockTwinTubMPBlower.Definitions("iiex").First()
      )["attributes"]!["fillerOffsets"]!;

    List<string> empty = DrawnFootprint.Underfilled(
      MegablockFrames.ShapeFile("iiex:furnace/twintubblower"),
      offsets
    );

    Assert.True(
      empty.Count == 0,
      $"Reserved cells with under {DrawnFootprint.MinDrawnVolume} cubic voxels drawn: {string.Join("; ", empty)}"
    );
  }

  // Fails when the blower drops BlockEntityInteract, loses a stage's help line or bill ingredient, builds a stage empty-handed,
  // turns away a stage's own tool (the blast main's wrench among them), or the finished blower still takes the click.
  [Fact]
  public void Clicks_on_the_placed_blower_build_stages_1_to_13_with_what_each_takes() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    foreach (
      ExBlockDef def in BlockTwinTubMPBlower
        .Definitions("iiex")
        .Prepend(
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single()
        )
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    TwinTubPayment.Register(world, Stages());
    var pos = new BlockPos(64, 64, 64);
    BlockPos upper = pos.UpCopy();
    var block = (BlockTwinTubMPBlower)
      world.World.GetBlock(new AssetLocation("iiex:furnace-twintubblower-n"));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        world.GetBlockEntity(pos)!.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    Block filler = world.World.BlockAccessor.GetBlock(upper);
    Assert.IsType<BlockStructureFiller>(filler);
    var principalSel = new BlockSelection { Position = pos.Copy() };
    var fillerSel = new BlockSelection {
      Position = upper.Copy(),
      Face = BlockFacing.UP,
    };

    Item hammer = world.RegisterItem("game:hammer-iron");
    hammer.Durability = 100;
    var held = new ItemStack(hammer);

    WorldInteraction[] Help(BlockSelection sel, string code) =>
      (sel == fillerSel ? filler : block)
        .GetPlacedBlockInteractionHelp(world.World, sel, player.Player)
        .Where(w => w.ActionLangCode == code)
        .ToArray();

    player.Hotbar[0].Itemstack = null;
    Assert.True(
      block.OnBlockInteractStart(world.World, player.Player, principalSel)
    );
    Assert.Equal(0, rcc.CurrentCompletedStage);

    var completed = new List<int>();
    for (int i = 1; i <= 13; i++) {
      BlockSelection sel = i % 2 == 0 ? principalSel : fillerSel;
      Assert.Single(Help(sel, "exlib:rcc-hold-tool"));
      Assert.NotEmpty(Help(sel, "rollers-construct"));
      TwinTubPayment.Stock(world, player, Stages()[i]);
      Assert.True(
        player.Interact(
          i % 2 == 0 ? pos : upper,
          TwinTubPayment.Tool(world, Stages()[i], held),
          seconds: 3f
        )
      );
      for (int slot = 1; slot < 10; slot++)
        Assert.True(player.Hotbar[slot].Empty, $"stage {i} left slot {slot}");
      completed.Add(rcc.CurrentCompletedStage);
    }

    Assert.Equal(Enumerable.Range(1, 13), completed);
    Assert.Empty(Help(fillerSel, "rollers-construct"));
    Assert.Empty(Help(principalSel, "exlib:rcc-hold-tool"));
    Assert.Equal(88, hammer.GetRemainingDurability(held));
    Assert.False(
      block.OnBlockInteractStart(world.World, player.Player, principalSel)
    );
    Assert.False(
      filler.OnBlockInteractStart(world.World, player.Player, fillerSel)
    );
  }
}

/// <summary>The blower's payments for tests that pay it stage by stage: every ingredient registered in the world
/// before the block is placed, and one stage's bill put into the player's hotbar, slots 1 upward.</summary>
internal static class TwinTubPayment {
  internal static string Concrete(JToken need) =>
    ((string)need["code"]!)
      .Replace("plank-*", "plank-oak")
      .Replace("plank-{wood}", "plank-oak")
      .Replace("stone-*", "stone-granite");

  private static bool IsBlock(JToken need) => (string?)need["type"] == "block";

  public static void Register(TestWorld world, JArray stages) {
    int blockId = 9000;
    foreach (
      JToken need in stages.SelectMany(s => (JArray?)s["requireStacks"] ?? [])
    ) {
      if (IsBlock(need))
        world.Register(
          TestBlocks.Configure(new Block(), Concrete(need), blockId++)
        );
      else if (world.GetItem(new AssetLocation(Concrete(need))) == null) {
        Item item = world.RegisterItem(Concrete(need));
        if (Concrete(need).Contains("plank-oak"))
          item.VariantStrict["wood"] = "oak";
      }
    }
  }

  /// <summary>The stack that sets the stage: the held hammer for a hammer stage, else a fresh tool of the stage's
  /// kind, the wrench a vanilla ItemWrench.</summary>
  public static ItemStack Tool(TestWorld world, JToken stage, ItemStack hammer) {
    string tool = (string)stage["tool"]!;
    if (tool == "game:hammer-*")
      return hammer;
    string code = tool.Replace("*", "iron");
    if (tool == "game:wrench-*") {
      var wrench = new ItemWrench {
        Code = new AssetLocation(code),
        ItemId = world.RegisterItem(code).ItemId,
        Durability = 300,
      };
      world.Register(wrench);
      return new ItemStack(wrench);
    }
    Item item =
      world.GetItem(new AssetLocation(code)) ?? world.RegisterItem(code);
    item.Durability = 300;
    return new ItemStack(item);
  }

  public static void Stock(TestWorld world, TestPlayer player, JToken stage) {
    for (int slot = 1; slot < 10; slot++)
      player.Hotbar[slot].Itemstack = null;
    int next = 1;
    foreach (JToken need in (JArray?)stage["requireStacks"] ?? []) {
      var code = new AssetLocation(Concrete(need));
      player.Hotbar[next++].Itemstack = IsBlock(need)
        ? new ItemStack(world.World.GetBlock(code), (int)need["quantity"]!)
        : new ItemStack(world.GetItem(code)!, (int)need["quantity"]!);
    }
  }
}
