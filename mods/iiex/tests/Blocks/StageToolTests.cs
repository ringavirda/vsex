using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The tool each stage of an iiex structure is paid with,
/// and a real structure's stage refusing without the tool and paying with it.</summary>
public class StageToolTests {
  private sealed class StubBlockEntity : BlockEntity;

  private const string Chisel = "game:chisel-*";
  private const string Hammer = "game:hammer-*";
  private const string Wrench = "game:wrench-*";
  private const string Trowel = "iiex:trowel-*";

  private static JObject Properties(ExBlockDef def) =>
    (JObject)
      (
        def.ToJson()["entityBehaviors"]
        ?? def.ToJson()["entityBehaviorsByType"]!.First().First()
      ).Single(b => (string?)b["name"] == "ExRightClickConstructable")[
        "properties"
      ]!;

  private static IEnumerable<JToken> BehaviorLists(ExBlockDef def) {
    JObject json = def.ToJson();
    if (json["entityBehaviors"] is JToken plain)
      yield return plain;
    else if (json["entityBehaviorsByType"] is JObject byType)
      foreach (JProperty entry in byType.Properties())
        yield return entry.Value;
  }

  private static string[] Tools(IEnumerable<ExBlockDef> defs) =>
    [
      .. defs.SelectMany(BehaviorLists)
        .Select(list =>
          list.SingleOrDefault(b =>
            (string?)b["name"] == "ExRightClickConstructable"
          )?["properties"]
        )
        .OfType<JToken>()
        .Select(properties =>
          string.Join(
            ",",
            ((JArray)properties["stages"]!).Select(s =>
              (string?)s["tool"] ?? "-"
            )
          )
        ),
    ];

  // Fails when a stage names another tool than its page does, or a stage the page gives no tool
  // names one.
  [Fact]
  public void Every_stage_names_the_tool_its_page_gives() {
    Assert.Equal(
      [$"-,{Trowel}", $"-,{Hammer}"],
      Tools(BlockBeddingFloor.Definitions("iiex"))
    );
    Assert.Equal(["-"], Tools(BlockSandCastingBed.Definitions("iiex")));
    Assert.Equal(
      ["-,-,-,-,-,-,-,-"],
      Tools(BlockSandCastingLongFlask.Definitions("iiex"))
    );
    Assert.Equal(["-"], Tools(BlockBoilerCornish.Definitions("iiex")));
    // The tub blast machine, drawn and mirrored.
    ExBlockDef[] blowers = [.. BlockTwinTubMPBlower.Definitions("iiex")];
    Assert.Equal(2, blowers.Length);
    Assert.All(
      blowers,
      hand =>
        Assert.Equal(
          [
            $"-,{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Hammer},{Wrench}",
          ],
          Tools([hand])
        )
    );
    Assert.Equal(
      [$"-,{Trowel},{Trowel},{Trowel},{Wrench},{Trowel},{Trowel},-,-,-"],
      Tools(BlockCupolaHearth.Definitions("iiex"))
    );
    Assert.Equal(
      [
        $"-,{Trowel},{Trowel},-,-,{Wrench},{Wrench},{Trowel},{Trowel},{Wrench},{Trowel},{Hammer},{Trowel},{Wrench}",
      ],
      Tools(BlockColdBlastHearth.Definitions("iiex"))
    );
    Assert.Equal(
      [$"-,{Trowel},{Trowel},{Trowel},{Trowel},{Wrench}"],
      Tools(BlockCupolaTop.Definitions("iiex"))
    );
    Assert.Equal(["-"], Tools(BlockEngineWatt.Definitions("iiex")));
  }

  // Fails when a structure whose page names no tool for its stages gains one.
  [Fact]
  public void Stages_whose_page_names_no_tool_name_none() {
    foreach (
      IEnumerable<ExBlockDef> defs in new[]
      {
        BlockWorkbench.Definitions("iiex"),
        BlockDesignTable.Definitions("iiex"),
      }
    )
      foreach (string stages in Tools(defs))
        Assert.All(stages.Split(','), t => Assert.Equal("-", t));
  }

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly ExRightClickConstructable Behavior;
    public readonly TestPlayer Payer;

    public Site(
      ExBlockDef def,
      string code,
      params (string Code, int Count)[] bill
    ) {
      // A riveted stage resolves this tool when it loads.
      World.RegisterItem("iiex:rivetingset-iron");
      var be = new StubBlockEntity {
        Block = TestBlocks.Configure(new Block(), code, 5201),
        Pos = new BlockPos(0, 0, 0, 0),
      };
      be.Initialize(World.Api);
      Behavior = new ExRightClickConstructable(be);
      Behavior.Initialize(
        World.Api,
        new JsonObject(
          JObject.Parse(Properties(def).ToString().Replace("{brick}", "red"))
        )
      );
      Payer = World.Player();
      Payer.GameMode = EnumGameMode.Survival;
      for (int i = 0; i < bill.Length; i++)
        Payer.Hotbar[i + 1].Itemstack = new ItemStack(
          World.RegisterItem(bill[i].Code),
          bill[i].Count
        );
    }

    public int Stage => Behavior.CurrentCompletedStage;

    public ItemStack Tool(string code, int durability, EnumTool? kind = null) {
      Item item = World.RegisterItem(code);
      item.Durability = durability;
      item.Tool = kind;
      item.StorageFlags |= EnumItemStorageFlags.Offhand;
      return new ItemStack(item);
    }

    public bool Click(ItemStack? tool, ItemStack? offHand = null) {
      Payer.Hold(tool);
      Payer.HoldOffHand(offHand);
      var selection = new BlockSelection {
        Position = new BlockPos(0, 0, 0, 0),
      };
      EnumHandling handling = EnumHandling.PassThrough;
      return Behavior.OnBlockInteractStart(
        World.World,
        Payer.Player,
        selection,
        ref handling
      );
    }

    public int Wear(ItemStack tool) =>
      tool.Collectible.Durability
      - tool.Collectible.GetRemainingDurability(tool);
  }

  private static ExBlockDef Constructable(IEnumerable<ExBlockDef> defs) =>
    defs.First(d =>
      d.ToJson()["entityBehaviors"]
        ?.Any(b => (string?)b["name"] == "ExRightClickConstructable") == true
    );

  // Fails when a construction swallows a hand-assembled part no stage of it takes, or lets through a block that
  // is none.
  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void A_held_hand_part_no_stage_takes_passes_the_construction(
    bool part,
    bool taken
  ) {
    var site = new Site(
      Constructable(BlockBeddingFloor.Definitions("iiex")),
      "iiex:ore-beddingfloor-red-n",
      ("game:burnedbrick-red", 4),
      ("game:mortar", 1)
    );
    Block held = TestBlocks.Configure(new Block(), "test:held", 5202);
    if (part)
      held.Attributes = new JsonObject(
        JToken.Parse("""{"handAssembly":{"tool":"game:wrench-*"}}""")
      );

    Assert.Equal(taken, site.Click(new ItemStack(held)));
  }

  // Fails when the brick bedding floor's second stage is paid with an empty hand, a plain click or the
  // hammer, when the trowel takes no wear, or when the bricks and mortar are not taken.
  [Fact]
  public void The_bedding_floors_second_stage_refuses_without_the_trowel_and_pays_with_it() {
    var site = new Site(
      Constructable(BlockBeddingFloor.Definitions("iiex")),
      "iiex:ore-beddingfloor-red-n",
      ("game:burnedbrick-red", 4),
      ("game:mortar", 1)
    );
    ItemStack trowel = site.Tool("iiex:trowel-iron", 200);

    Assert.True(site.Click(null));
    Assert.True(site.Click(site.Tool("game:chisel-iron", 100)));
    Assert.Equal(0, site.Stage);
    Assert.Equal(4, site.Payer.Hotbar[1].StackSize);

    Assert.True(site.Click(trowel));

    Assert.Equal(1, site.Stage);
    Assert.True(site.Payer.Hotbar[1].Empty);
    Assert.True(site.Payer.Hotbar[2].Empty);
    Assert.Equal(1, site.Wear(trowel));
  }

  // Fails when the cupola's second course takes another common brick than the first was paid in (mutant: a
  // course stores its brick under a key of its own).
  [Fact]
  public void A_cupola_course_takes_the_brick_of_the_course_under_it() {
    var site = new Site(
      Constructable(BlockCupolaHearth.Definitions("iiex")),
      "iiex:furnace-cupolahearth-n",
      ("game:mortar", 5),
      ("game:burnedbrick-red", 18),
      ("game:burnedbrick-brown", 14)
    );
    ItemStack trowel = site.Tool("iiex:trowel-iron", 200);
    Assert.True(site.Click(trowel));
    Assert.Equal(1, site.Stage);

    Assert.True(site.Click(trowel));

    Assert.Equal(1, site.Stage);
    Assert.Equal(14, site.Payer.Hotbar[3].StackSize);
  }

  // Fails when a cupola tap course is paid with the chisel or the hammer, its plate with the trowel, the chisel or the
  // hammer, the plate takes a wrench's wear short of one use, or a click asks for the other stage's materials.
  [Fact]
  public void A_cupola_tap_is_laid_with_the_trowel_and_its_plate_set_with_the_wrench() {
    var site = new Site(
      Constructable(BlockCupolaHearth.Definitions("iiex")),
      "iiex:furnace-cupolahearth-n",
      ("game:mortar", 7),
      ("game:clay-fire", 12),
      ("game:metalplate-iron", 1),
      ("iiex:bolt", 1),
      ("game:burnedbrick-red", 46)
    );
    ItemStack trowel = site.Tool("iiex:trowel-iron", 200);
    ItemStack chisel = site.Tool("game:chisel-iron", 100, EnumTool.Chisel);
    ItemStack hammer = site.Tool("game:hammer-iron", 100, EnumTool.Hammer);
    ItemStack wrench = site.Tool("game:wrench-iron", 100);
    Assert.True(site.Click(trowel));
    Assert.True(site.Click(trowel));
    Assert.Equal(2, site.Stage);

    Assert.True(site.Click(chisel, hammer));
    Assert.True(site.Click(hammer));
    Assert.True(site.Click(wrench));
    Assert.Equal(2, site.Stage);
    Assert.True(site.Click(trowel));
    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.IronTap
      ),
      site.Stage
    );
    Assert.True(site.Payer.Hotbar[2].Empty);
    Assert.Equal(1, site.Payer.Hotbar[3].StackSize);
    Assert.True(site.Payer.Hotbar[4].Empty);

    Assert.True(site.Click(trowel));
    Assert.True(site.Click(chisel, hammer));
    Assert.True(site.Click(hammer));
    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.IronTap
      ),
      site.Stage
    );
    Assert.True(site.Click(wrench));
    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.IronTapPlate
      ),
      site.Stage
    );
    Assert.True(site.Payer.Hotbar[3].Empty);
    Assert.Equal(1, site.Wear(wrench));

    Assert.True(site.Click(wrench));
    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.IronTapPlate
      ),
      site.Stage
    );
    Assert.True(site.Click(trowel));
    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.ThirdCourse
      ),
      site.Stage
    );
    Assert.True(site.Payer.Hotbar[1].Empty);
    Assert.True(site.Payer.Hotbar[5].Empty);
    Assert.Equal(0, site.Wear(chisel));
  }
}
