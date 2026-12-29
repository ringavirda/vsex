using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Scenarios;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>An any-of key an earlier stage has stored holds every later stage to that code.</summary>
public class SharedAnyOfKeyStageTests {
  private static readonly BlockPos Machine = new(10, 1, 10, 0);
  private static readonly string[] Codes =
  [
    "test:brick-black",
    "test:brick-red",
  ];

  private sealed class HostEntity : BlockEntity;

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly Item Black;
    public readonly Item Red;
    public readonly ExRightClickConstructable Host;

    // Stage 1 asks 2 of either brick; stage 2 asks each of the counts in second, under the same key.
    public Site(params int[] second) {
      Black = World.RegisterItem(Codes[0]);
      Red = World.RegisterItem(Codes[1]);
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;

      var entity = new HostEntity();
      World.Place(
        Machine,
        TestBlocks.Configure(new Block(), "test:brickhost", 741),
        entity
      );
      World.Initialize(entity);
      Host = new ExRightClickConstructable(entity);
      entity.Behaviors.Add(Host);
      JObject properties = new ConstructionStages()
        .Stage(_ => { })
        .Stage(s => s.RequireAnyOf(Codes, 2, storeAs: "common"))
        .Stage(s => {
          foreach (int quantity in second)
            s.RequireAnyOf(Codes, quantity, storeAs: "common");
        })
        .Build();
      Host.Initialize(World.Api, new JsonObject(properties));
    }

    public void Carry(params (Item Item, int Count)[] stacks) {
      for (int i = 0; i < Player.Hotbar.Count; i++)
        Player.Hotbar[i].Itemstack =
          i < stacks.Length
            ? new ItemStack(stacks[i].Item, stacks[i].Count)
            : null;
    }

    public int Click() {
      EnumHandling handling = EnumHandling.PassThrough;
      Host.OnBlockInteractStart(
        World.World,
        Player.Player,
        new BlockSelection { Position = Machine.Copy() },
        ref handling
      );
      return Host.Construction.CurrentCompletedStage;
    }

    // Stage 1 paid in red.
    public Site Red1() {
      Carry((Red, 2));
      Assert.Equal(1, Click());
      return this;
    }

    public int Carried(Item item) =>
      Player
        .Hotbar.Where(s => s.Itemstack?.Collectible == item)
        .Sum(s => s.StackSize);
  }

  // Fails when ExConstructionIngredient.Fill leaves an any-of's code as written.
  [Fact]
  public void A_later_stage_refuses_the_other_code() {
    Site site = new Site(3).Red1();
    site.Carry((site.Black, 3));

    Assert.False(site.Host.HotbarPaysNextStage(site.Player.Player));
    Assert.False(
      site.Host.Construction.NextStageTakes(site.Player.Hotbar[0].Itemstack!)
    );
    Assert.Equal(1, site.Click());
    Assert.Equal(3, site.Carried(site.Black));
  }

  // Fails when ExConstructionIngredient.Fill leaves an any-of's code as written.
  [Fact]
  public void A_mixed_pack_pays_in_the_stored_code() {
    Site site = new Site(3).Red1();
    site.Carry((site.Black, 3), (site.Red, 4));

    Assert.Equal(2, site.Click());
    Assert.Equal((3, 1), (site.Carried(site.Black), site.Carried(site.Red)));
  }

  // Fails when AdmitsOneMaterial fills the placeholders only, without narrowing the any-of.
  [Fact]
  public void Two_bills_of_one_key_are_not_read_as_two_materials() {
    Site site = new Site(2, 2).Red1();
    site.Carry((site.Black, 2), (site.Red, 4));

    Assert.Equal(2, site.Click());
    Assert.Equal((2, 0), (site.Carried(site.Black), site.Carried(site.Red)));
  }

  // Fails when a later stage takes and stores another code, so the break gives one kind for both.
  [Fact]
  public void A_break_gives_both_stages_back_in_the_one_code() {
    Site site = new Site(3).Red1();
    site.Carry((site.Black, 3), (site.Red, 3));
    Assert.Equal(2, site.Click());

    ItemStack[] drops = site.Host.GetWreckDrops(1f, new System.Random(0));

    Assert.All(drops, stack => Assert.Same(site.Red, stack.Collectible));
    Assert.Equal(5, drops.Sum(stack => stack.StackSize));
  }

  // Fails when the help or the info fills the placeholders only: both then name more than the red.
  [Fact]
  public void The_help_and_the_info_ask_the_stored_code() {
    Site site = new Site(3).Red1();
    TestLang.Init();
    Lang.AvailableLanguages["en"]!.ClearReceivedCalls();

    var help = site.Host.GetConstructionInteractionHelp()!;
    site.Host.Construction.AppendStageInfo(
      site.World.World,
      new StringBuilder()
    );

    Assert.Equal(
      [site.Red],
      help.SelectMany(h => h.Itemstacks).Select(s => s.Collectible)
    );
    object[] line = Assert.Single(
      Lang.AvailableLanguages["en"]!
        .ReceivedCalls()
        .Select(c => c.GetArguments())
        .Where(a =>
          a.Length == 2 && (string?)a[0] == ExlibLang.ConstructionInfoStack
        )
        .Select(a => (object[])a[1]!)
    );
    Assert.Contains("brick-red", (string)line[1]);
  }

  // Fails when SetupConstruction.Supply fills the placeholders only and picks the first alternative.
  [Fact]
  public void A_setup_supplies_the_stored_code() {
    Site site = new Site(3).Red1();

    ItemStack supplied = Assert.Single(
      SetupConstruction.Supply(
        site.World.World,
        site.Host.Construction,
        2,
        new Dictionary<string, string>()
      )
    );

    Assert.Same(site.Red, supplied.Collectible);
  }
}
