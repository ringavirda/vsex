using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The tuyere stages of the cupola's and the cold blast furnace's hearth, paid by a click on the standing
/// block, and the tuyeres an older save keeps under keys of its own.</summary>
[Collection("RccSettings")]
public class HearthTuyereStageTests {
  private const string Riveted = "iiex:riveted-tuyere";
  private const string Cast = "iiex:cast-tuyere";

  private sealed record Site(
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos,
    bool Cupola
  ) {
    public BlockEntity Entity => World.GetBlockEntity(Pos)!;

    public int Stage =>
      Entity.GetBehavior<ExRightClickConstructable>()!.CurrentCompletedStage;

    public (string? North, string? South) Drawn =>
      Entity switch {
        BlockEntityCupolaFurnace c => (c.TuyereNorth, c.TuyereSouth),
        BlockEntityBlastFurnaceCold b => (b.TuyereNorth, b.TuyereSouth),
        _ => default,
      };

    public string Key =>
      Entity switch {
        BlockEntityCupolaFurnace c => c.MeshKey,
        BlockEntityBlastFurnaceCold b => b.MeshKey,
        _ => "",
      };

    public ItemStack Stack(string code, int count = 1) =>
      new(World.RegisterItem(code), count);

    public string[] Tuyeres() =>
      [
        .. World
          .Drops.SelectMany(d =>
            Enumerable.Repeat(d.Collectible.Code.ToString(), d.StackSize)
          )
          .Where(c => c is Riveted or Cast)
          .Order(),
      ];
  }

  // A hearth with every stage before its north tuyere built.
  private static Site Stand(bool cupola) {
    BreakReturnsTests.Register();
    ExBlockDef def = (
      cupola
        ? BlockCupolaHearth.Definitions("iiex")
        : BlockColdBlastHearth.Definitions("iiex")
    ).Single();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      cupola ? "iiex:furnace-cupolahearth-n" : "iiex:furnace-coldblasthearth-n",
      (
        cupola
          ? DefinitionStages.Index(
            BlockCupolaHearth.Definitions,
            CupolahearthLayout.Stages.NorthTuyere
          )
          : DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.NorthTuyere
          )
      ) - 1
    );
    world.World.Side.Returns(EnumAppSide.Server);
    BreakReturnsTests.RegisterPaid(
      world,
      def,
      cupola
        ? DefinitionStages.Index(
          BlockCupolaHearth.Definitions,
          CupolahearthLayout.Stages.SouthTuyere
        )
        : DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SouthTuyere
        )
    );
    world.RegisterItem(Cast);
    return new Site(world, player, pos, cupola);
  }

  // Fails when a tuyere stage refuses either tuyere, takes more than one, or is drawn as the other kind (mutant:
  // TuyereKind answers Riveted for every stored code).
  [Theory]
  [InlineData(true, Riveted, Cast)]
  [InlineData(true, Cast, Riveted)]
  [InlineData(false, Riveted, Cast)]
  [InlineData(false, Cast, Riveted)]
  public void Either_tuyere_pays_each_stage_and_is_drawn_as_paid(
    bool cupola,
    string north,
    string south
  ) {
    Site site = Stand(cupola);
    int before = site.Stage;
    ItemStack first = site.Stack(north, 2);
    ItemStack second = site.Stack(south, 2);

    site.Player.Interact(site.Pos, first);
    string northKey = site.Key;
    site.Player.Interact(site.Pos, second);

    Assert.Equal(before + 2, site.Stage);
    Assert.Equal((1, 1), (first.StackSize, second.StackSize));
    Assert.Equal(
      (
        north == Cast ? HearthPartStages.Cast : HearthPartStages.Riveted,
        south == Cast ? HearthPartStages.Cast : HearthPartStages.Riveted
      ),
      site.Drawn
    );
    Assert.NotEqual(northKey, site.Key);
  }

  // Fails when the tuyere lying first in the hotbar is taken over the one in hand (mutant: exlib's
  // ConstructionPayment.PayingOrder returns the hotbar as it lies).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_tuyere_in_hand_is_the_one_taken(bool cupola) {
    Site site = Stand(cupola);
    site.Player.Hotbar[0].Itemstack = site.Stack(Riveted);
    site.Player.Select(3);

    site.Player.Interact(site.Pos, site.Stack(Cast));

    Assert.Equal(HearthPartStages.Cast, site.Drawn.North);
    Assert.Equal(1, site.Player.Hotbar[0].StackSize);
  }

  // Fails when the stage takes the plates, the rivets or the pipe a riveted tuyere is made beside.
  [Theory]
  [InlineData(true, "game:hammer-iron")]
  [InlineData(false, "game:hammer-iron")]
  [InlineData(true, "iiex:pipe-riveted-straight-ns")]
  [InlineData(false, "iiex:pipe-riveted-straight-ns")]
  public void A_tuyere_stage_takes_nothing_but_a_tuyere(
    bool cupola,
    string held
  ) {
    Site site = Stand(cupola);
    int before = site.Stage;
    site.Player.Hotbar[1].Itemstack = site.Stack("game:metalplate-iron", 5);
    site.Player.Hotbar[2].Itemstack = site.Stack("iiex:rivet", 20);

    site.Player.Interact(site.Pos, site.Stack(held));

    Assert.Equal(before, site.Stage);
    Assert.Equal(5, site.Player.Hotbar[1].StackSize);
    Assert.Equal(20, site.Player.Hotbar[2].StackSize);
  }

  // Fails when a creative click with Ctrl wants a tuyere or a tool, takes the held stack, or leaves the nozzle
  // undrawn (mutant: TuyereKind answers null when no code is stored).
  [Theory]
  [InlineData(true, null)]
  [InlineData(true, "game:stick")]
  [InlineData(false, null)]
  [InlineData(false, "game:stick")]
  public void A_creative_click_with_ctrl_builds_with_any_hand(
    bool cupola,
    string? held
  ) {
    Site site = Stand(cupola);
    int before = site.Stage;
    site.Player.GameMode = EnumGameMode.Creative;
    ItemStack? hand = held is null ? null : site.Stack(held);

    site.Player.Interact(site.Pos, hand);
    Assert.Equal(before, site.Stage);
    site.Player.Interact(site.Pos, hand, ctrl: true);

    Assert.Equal(before + 1, site.Stage);
    Assert.Equal(HearthPartStages.Riveted, site.Drawn.North);
    Assert.Null(site.Drawn.South);
    Assert.Equal(held is null ? null : 1, hand?.StackSize);
  }

  // Fails when a tuyere paid through the stage is dropped twice, or not at all (mutant: each hearth's
  // OnBlockBroken calls the base twice).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Breaking_returns_each_tuyere_paid_once(bool cupola) {
    Site site = Stand(cupola);
    site.Player.Interact(site.Pos, site.Stack(Cast));
    site.Player.Interact(site.Pos, site.Stack(Riveted));
    site.World.Drops.Clear();

    site.Entity.OnBlockBroken(site.Player.Player);

    Assert.Equal([Cast, Riveted], site.Tuyeres());
  }

  // The hearth's own tree with its south tuyere stage built and the old keys written over it, as literals.
  private static TreeAttribute OldSave(
    Site site,
    string north,
    string northCode,
    string south,
    string southCode
  ) {
    var tree = new TreeAttribute();
    site.Entity.ToTreeAttributes(tree);
    tree.SetInt("currentStage", site.Stage + 2);
    tree.RemoveAttribute("currentStageName");
    tree.SetString("tuyereN", north);
    tree.SetString("tuyereNCode", northCode);
    tree.SetString("tuyereS", south);
    tree.SetString("tuyereSCode", southCode);
    return tree;
  }

  // A chunk load: the behaviours and the tree are there before Initialize.
  private static Site Reload(Site site, ITreeAttribute tree) {
    BlockEntity old = site.Entity;
    Block block = old.Block;
    BlockEntity fresh = site.World.Api.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    fresh.Pos = site.Pos.Copy();
    fresh.Block = block;
    fresh.CreateBehaviors(block, site.World.World);
    fresh.FromTreeAttributes(tree, site.World.World);
    site.World.Place(site.Pos, block, fresh);
    fresh.Initialize(site.World.Api);
    return site;
  }

  private static (string[] Tuyeres, string[] OldKeys) SaveAndBreak(Site site) {
    var tree = new TreeAttribute();
    site.Entity.ToTreeAttributes(tree);
    string[] oldKeys =
    [
      .. tree.Select(p => p.Key).Where(k => k.StartsWith("tuyere")),
    ];
    site = Reload(site, tree);
    site.World.Drops.Clear();
    site.Entity.OnBlockBroken(site.Player.Player);
    return (site.Tuyeres(), oldKeys);
  }

  // Fails when an old key's tuyere is drawn as another kind, given back twice or never, or written again (mutants:
  // HearthTuyereKeys.Read stores nothing or takes the kind unmapped; a hearth's OnBlockBroken calls the base twice).
  [Theory]
  [InlineData(true, "riveted", "game:metalplate-iron", "cast", Cast)]
  [InlineData(false, "riveted", "game:metalplate-iron", "cast", Cast)]
  [InlineData(true, "plated", "iiex:plated-tuyere", "cast", "")]
  [InlineData(false, "plated", "iiex:plated-tuyere", "cast", "")]
  [InlineData(true, "cast", Cast, "plated", "")]
  [InlineData(false, "cast", Cast, "plated", "")]
  public void A_hearth_saved_with_its_own_tuyeres_draws_and_returns_each_once(
    bool cupola,
    string north,
    string northCode,
    string south,
    string southCode
  ) {
    Site site = Stand(cupola);
    site.World.RegisterItem(Riveted);
    site.World.RegisterItem(Cast);
    var drawn = (
      north == "cast" ? HearthPartStages.Cast : HearthPartStages.Riveted,
      south == "cast" ? HearthPartStages.Cast : HearthPartStages.Riveted
    );

    site = Reload(site, OldSave(site, north, northCode, south, southCode));

    Assert.Equal(drawn, site.Drawn);
    (string[] tuyeres, string[] oldKeys) = SaveAndBreak(site);
    Assert.Equal(
      new[] { north, south }.Select(k => k == "cast" ? Cast : Riveted).Order(),
      tuyeres
    );
    Assert.Empty(oldKeys);
  }

  // Fails when a side saved with no tuyere is given one, as a creative build's is (mutant: HearthTuyereKeys.Read
  // stores a cast tuyere for an empty kind).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Empty_old_keys_give_no_tuyere(bool cupola) {
    Site site = Stand(cupola);
    site.World.RegisterItem(Riveted);
    site.World.RegisterItem(Cast);

    site = Reload(site, OldSave(site, "", "", "", ""));

    Assert.Empty(SaveAndBreak(site).Tuyeres);
  }

  // Fails when the old keys overwrite a tuyere the construction holds (mutant: HearthTuyereKeys.Read drops its
  // StoredVariant test).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_tuyere_the_construction_holds_outlasts_the_old_key(bool cupola) {
    Site site = Stand(cupola);
    site.World.RegisterItem(Riveted);
    site.World.RegisterItem(Cast);
    TreeAttribute tree = OldSave(site, "riveted", "", "", "");
    ((ITreeAttribute)tree["wildcards"]).SetString(
      HearthPartStages.TuyereNorthKey,
      Cast
    );

    site = Reload(site, tree);

    Assert.Equal(HearthPartStages.Cast, site.Drawn.North);
    Assert.Equal([Cast], SaveAndBreak(site).Tuyeres);
  }

  // Fails when an entity with no construction behaviour throws on the old keys (mutant: HearthTuyereKeys.Read
  // drops its null test).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_old_keys_load_without_a_construction(bool cupola) {
    Site site = Stand(cupola);
    TreeAttribute tree = OldSave(site, "riveted", "", "cast", "");
    BlockEntity bare = site.World.Api.ClassRegistry.CreateBlockEntity(
      site.Entity.Block.EntityClass
    );
    bare.Pos = site.Pos.Copy();
    bare.Block = site.Entity.Block;

    bare.FromTreeAttributes(tree, site.World.World);

    Assert.Null(bare.GetBehavior<ExRightClickConstructable>());
  }

  // Fails when the next stage's lines at a tuyere stage do not name the tuyere, or ask for a tool.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_block_info_names_the_tuyere_and_no_tool(bool cupola) {
    Site site = Stand(cupola);
    TestLang.Service.ClearReceivedCalls();
    var text = new StringBuilder();

    site.Entity.GetBlockInfo(site.Player.Player, text);

    TestLang
      .Service.Received()
      .Get(
        "exlib:construction-info-stack",
        Arg.Is<object[]>(a =>
          (int)a[0] == 1 && (string)a[1] == "iiex:rcc-ingredient-tuyere"
        )
      );
    Assert.DoesNotContain("exlib:construction-info-tool", text.ToString());
  }
}
