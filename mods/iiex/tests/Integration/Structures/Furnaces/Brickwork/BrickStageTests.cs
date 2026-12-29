using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A refractory stage takes any tier of fired refractory brick, a fire brick stage takes fire brick or
/// any such tier, and each names its minimum for the player.</summary>
public class BrickStageTests {
  private sealed class StubBlockEntity : BlockEntity;

  private sealed record Site(
    TestWorld World,
    ExRightClickConstructable Behavior,
    TestPlayer Payer
  );

  // Stage 1 is a refractory stage of two bricks, stage 2 a fire brick stage of two.
  private static Site Brickwork() {
    var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "game:burnedbrick-fire",
        "game:burnedbrick-blue",
        "game:refractorybrick-fired-tier1",
        "game:refractorybrick-fired-tier2",
        "game:refractorybrick-fired-tier3",
      }
    )
      if (world.RegisterItem(code) is var brick && code.Contains("tier"))
        brick.VariantStrict["type"] = code.Split('-')[^1];
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:brickwork", 5005),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new ConstructionStages()
      .Stage(_ => { })
      .Stage(s => s.RequireRefractory("iiex", 2, "brick1"))
      .Stage(s => s.RequireFireBrick("iiex", 2, "brick2"))
      .Build();
    behavior.Initialize(world.Api, new JsonObject(properties));
    return new Site(world, behavior, world.Player());
  }

  private static void Offer(Site site, string code, int count) {
    for (int i = 0; i < site.Payer.Hotbar.Count; i++)
      site.Payer.Hotbar[i].Itemstack =
        i == 0
          ? new ItemStack(site.World.GetItem(new AssetLocation(code)), count)
          : null;
  }

  private static ExRightClickConstruction Rcc(
    ExRightClickConstructable behavior
  ) => (ExRightClickConstruction)ReflectionHelpers.GetField(behavior, "rcc")!;

  private static int Interact(Site site) {
    EnumHandling handling = EnumHandling.PassThrough;
    site.Behavior.OnBlockInteractStart(
      site.World.World,
      site.Payer.Player,
      new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
      ref handling
    );
    return (int)
      ReflectionHelpers.GetField(Rcc(site.Behavior), "CurrentCompletedStage")!;
  }

  // Fails when the refractory stage takes only tier 1: RequireRefractory's allowedVariants back to one tier.
  [Theory]
  [InlineData("game:refractorybrick-fired-tier1")]
  [InlineData("game:refractorybrick-fired-tier2")]
  [InlineData("game:refractorybrick-fired-tier3")]
  public void A_refractory_stage_takes_every_tier(string code) {
    Site site = Brickwork();
    Offer(site, code, 2);

    Assert.Equal(1, Interact(site));
  }

  // Fails when the refractory stage takes fire brick: RequireRefractory's code widened to the fire brick.
  [Fact]
  public void A_refractory_stage_refuses_fire_brick() {
    Site site = Brickwork();
    Offer(site, "game:burnedbrick-fire", 2);

    Assert.Equal(0, Interact(site));
  }

  // Fails when the fire brick stage refuses a refractory tier: RequireFireBrick's alternatives cut to fire brick.
  [Theory]
  [InlineData("game:burnedbrick-fire")]
  [InlineData("game:refractorybrick-fired-tier1")]
  [InlineData("game:refractorybrick-fired-tier3")]
  public void A_fire_brick_stage_takes_fire_brick_or_any_tier(string code) {
    Site site = Brickwork();
    Offer(site, "game:refractorybrick-fired-tier1", 2);
    Assert.Equal(1, Interact(site));

    Offer(site, code, 2);

    Assert.Equal(2, Interact(site));
  }

  // Fails when the fire brick stage takes any brick: RequireFireBrick's alternatives widened to burnedbrick-*.
  [Fact]
  public void A_fire_brick_stage_refuses_a_blue_brick() {
    Site site = Brickwork();
    Offer(site, "game:refractorybrick-fired-tier1", 2);
    Assert.Equal(1, Interact(site));

    Offer(site, "game:burnedbrick-blue", 2);

    Assert.Equal(1, Interact(site));
  }

  // Fails when a brick stage is paid in two kinds, or takes a part of a refused payment (mutants: RequireRefractory
  // without storeWildCard; exlib's ConstructionPayment.Allot covering such a bill with all kinds together).
  [Theory]
  [InlineData(
    0,
    "game:refractorybrick-fired-tier1",
    "game:refractorybrick-fired-tier2"
  )]
  [InlineData(1, "game:burnedbrick-fire", "game:refractorybrick-fired-tier1")]
  public void A_brick_stage_refuses_two_kinds(
    int built,
    string held,
    string beside
  ) {
    Site site = Brickwork();
    if (built == 1) {
      Offer(site, "game:refractorybrick-fired-tier1", 2);
      Assert.Equal(1, Interact(site));
    }
    Offer(site, held, 1);
    site.Payer.Hotbar[1].Itemstack = new ItemStack(
      site.World.GetItem(new AssetLocation(beside))
    );

    Assert.Equal(built, Interact(site));
    Assert.Equal(
      (1, 1),
      (site.Payer.Hotbar[0].StackSize, site.Payer.Hotbar[1].StackSize)
    );
  }

  // Fails when the kind lying first in the hotbar is taken over the one in hand, or the kind paid is not the one
  // stored for the refund (mutant: exlib's ConstructionPayment.PayingOrder returns the hotbar as it lies).
  [Fact]
  public void The_brick_in_hand_pays_and_is_the_kind_stored() {
    Site site = Brickwork();
    Offer(site, "game:refractorybrick-fired-tier1", 4);
    site.Payer.Hotbar[3].Itemstack = new ItemStack(
      site.World.GetItem(new AssetLocation("game:refractorybrick-fired-tier3")),
      2
    );
    site.Payer.Select(3);

    Assert.Equal(1, Interact(site));
    Assert.Equal("tier3", site.Behavior.StoredVariant("brick1"));
    site.Payer.Hotbar[3].Itemstack = new ItemStack(
      site.World.GetItem(new AssetLocation("game:burnedbrick-fire")),
      2
    );
    Assert.Equal(2, Interact(site));
    Assert.Equal(
      ("tier3", "game:burnedbrick-fire"),
      (
        site.Behavior.StoredVariant("brick1"),
        site.Behavior.StoredVariant("brick2")
      )
    );
    Assert.Equal(4, site.Payer.Hotbar[0].StackSize);
  }

  // Fails when a stage's ingredient name stops saying its minimum: the lang line reworded to "Refractory Bricks"
  // or "Fire Bricks" alone.
  [Fact]
  public void The_ingredient_lines_name_the_minimum() {
    JObject lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Mod("iiex"), "assets", "iiex", "lang", "en.json")
      )
    );

    Assert.Contains(
      "tier 1 or better",
      (string)lang["iiex:rcc-ingredient-refractorybrick"]!
    );
    Assert.Contains(
      "or better",
      (string)lang["iiex:rcc-ingredient-firebrick"]!
    );
  }
}
