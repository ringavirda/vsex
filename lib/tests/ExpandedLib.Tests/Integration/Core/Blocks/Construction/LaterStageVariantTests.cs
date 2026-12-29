using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Scenarios;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A stage that stores a key an earlier stage paid takes that stage's variant alone, so the break
/// gives back what was paid.</summary>
public class LaterStageVariantTests {
  private const string Iron = "test:plate-iron";
  private const string Steel = "test:plate-steel";
  private static readonly string[] Metals = ["iron", "steel"];

  private sealed class HostEntity : BlockEntity;

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly ExRightClickConstructable Host;

    // Each stage asks 2 plates of either metal, stored under the key given for it.
    public Site(params string?[] keys) {
      foreach (string metal in Metals)
        World.RegisterItem($"test:plate-{metal}").VariantStrict["metal"] =
          metal;
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;
      var entity = new HostEntity {
        Block = TestBlocks.Configure(new Block(), "test:platehost", 743),
        Pos = new BlockPos(0, 0, 0, 0),
      };
      entity.Initialize(World.Api);
      Host = new ExRightClickConstructable(entity);
      ConstructionStages stages = new ConstructionStages().Stage(_ => { });
      foreach (string? key in keys)
        stages.Stage(s =>
          s.Require(
            "test:plate-*",
            2,
            name: "test:anyplate",
            storeWildCard: "metal",
            allowedVariants: Metals,
            storeAs: key
          )
        );
      Host.Initialize(World.Api, new JsonObject(stages.Build()));
    }

    public ExRightClickConstruction Rcc => Host.Construction;

    public Site Carry(params (string Code, int Count)[] stacks) {
      for (int i = 0; i < Player.Hotbar.Count; i++)
        Player.Hotbar[i].Itemstack =
          i < stacks.Length
            ? new ItemStack(
              World.GetItem(new AssetLocation(stacks[i].Code)),
              stacks[i].Count
            )
            : null;
      return this;
    }

    public int Click() {
      EnumHandling handling = EnumHandling.PassThrough;
      Host.OnBlockInteractStart(
        World.World,
        Player.Player,
        new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
        ref handling
      );
      return Rcc.CurrentCompletedStage;
    }

    public (int Iron, int Steel) Refund() {
      ItemStack[] drops = Host.GetConstructionDrops(1f, new Random(1));
      return (Count(drops, Iron), Count(drops, Steel));
    }

    // What a machine saved before the rule holds: stage 1 paid in iron, stage 2 in steel.
    public Site SavedMixed() {
      var tree = new TreeAttribute();
      tree.SetInt("currentStage", 2);
      tree["wildcards"] = new TreeAttribute {
        ["metal"] = new StringAttribute("steel"),
      };
      Rcc.FromTreeAttributes(tree);
      return this;
    }

    private static int Count(ItemStack[] stacks, string code) =>
      stacks
        .Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
  }

  // Fails when a later stage takes the other metal: the break then gives 4 steel for 2 iron and 2 steel.
  [Fact]
  public void A_later_stage_refuses_the_other_metal() {
    var site = new Site(null, null);
    Assert.Equal(1, site.Carry((Iron, 2)).Click());

    Assert.Equal(1, site.Carry((Steel, 2)).Click());
    Assert.False(site.Host.HotbarPaysNextStage(site.Player.Player));
    Assert.False(
      site.Host.NextStageTakesBlock(site.Player.Hotbar[0].Itemstack!)
    );
    Assert.Equal((2, 0), site.Refund());
  }

  // Fails when AdmitsOneMaterial reads the later bill unbound: iron short of the count beside steel is
  // then two materials and not the missing iron.
  [Fact]
  public void A_mixed_pack_pays_in_the_first_metal() {
    var site = new Site(null, null);
    site.Carry((Iron, 2)).Click();

    Assert.Null(
      ConstructionPayment.MixedVariant(
        [site.Rcc.Filled(site.Rcc.Stages[2].RequireStacks![0])],
        site.Carry((Steel, 1), (Iron, 1)).Player.Hotbar
      )
    );
    Assert.Equal(2, site.Carry((Steel, 2), (Iron, 2)).Click());
    Assert.Equal((4, 0), site.Refund());
  }

  // Fails when the help, the info line or the setup's supply reads the later bill unbound, or the name of the
  // bill hides the metal it wants.
  [Fact]
  public void The_later_stage_asks_for_the_first_metal_by_name() {
    var site = new Site(null, null);
    Assert.Equal(
      2,
      site.Host.GetConstructionInteractionHelp()!.Single().Itemstacks.Length
    );
    site.Carry((Steel, 2)).Click();

    WorldInteraction help = site
      .Host.GetConstructionInteractionHelp()!
      .Single();
    Assert.Equal(
      [Steel],
      help.Itemstacks.Select(s => s.Collectible.Code.ToString())
    );
    TestLang.Init();
    Lang.AvailableLanguages["en"]!.ClearReceivedCalls();
    site.Rcc.AppendStageInfo(site.World.World, new StringBuilder());
    object[] asked = Lang.AvailableLanguages["en"]!
      .ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "Get")
      .Select(c => c.GetArguments())
      .Where(a => a[0] as string == ExlibLang.ConstructionInfoStack)
      .Select(a => (object[])a[1]!)
      .Single();
    Assert.Equal(help.Itemstacks[0].GetName(), asked[1]);
    Assert.Equal(
      [Steel],
      SetupConstruction
        .Supply(site.World.World, site.Rcc, 2, new Dictionary<string, string>())
        .Select(s => s.Collectible.Code.ToString())
    );
  }

  // Fails when a creative payment stores iron over the steel an earlier stage was paid in.
  [Fact]
  public void A_creative_payment_keeps_the_metal_paid_before_it() {
    var site = new Site(null, null);
    site.Carry((Steel, 2)).Click();
    site.Player.GameMode = EnumGameMode.Creative;
    site.Player.CtrlHeld = true;

    Assert.Equal(2, site.Carry((Iron, 1)).Click());
    Assert.Equal((0, 4), site.Refund());
  }

  // Fails when the stored value alone binds a stage: a creative payment stores metal as iron for a key that no
  // stage before asked for.
  [Fact]
  public void A_metal_no_stage_was_paid_in_binds_nothing() {
    var site = new Site("frame", null);
    site.Player.GameMode = EnumGameMode.Creative;
    site.Player.CtrlHeld = true;
    site.Carry((Iron, 1)).Click();
    Assert.Equal("iron", site.Rcc.StoredWildCards["metal"]);
    site.Player.GameMode = EnumGameMode.Survival;
    site.Player.CtrlHeld = false;

    Assert.Equal(2, site.Carry((Steel, 2)).Click());
  }

  // Fails when a construction mixed before the rule asks a metal it cannot be paid in.
  [Fact]
  public void A_construction_saved_in_two_metals_can_be_finished() {
    var site = new Site(null, null, null).SavedMixed();

    Assert.Equal(2, site.Carry((Iron, 2)).Click());
    Assert.Equal(3, site.Carry((Steel, 2)).Click());
    Assert.Equal((0, 6), site.Refund());
  }

  // Fails when a stage is bound by its variant group and not by the key it stores.
  [Fact]
  public void Stages_with_their_own_keys_still_take_their_own_metal() {
    var site = new Site("frame", "lining");

    Assert.Equal(1, site.Carry((Iron, 2)).Click());
    Assert.Equal(2, site.Carry((Steel, 2)).Click());
    Assert.Equal((2, 2), site.Refund());
  }
}
