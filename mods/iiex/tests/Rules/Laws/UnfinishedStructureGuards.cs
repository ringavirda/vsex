using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>What every unfinished structure owes a player: the same text on a client as on the server, and a
/// construction that hears a paying click on any of its boxes.</summary>
[Collection(HarmonyCollection.Name)]
public class UnfinishedStructureGuards(ITestOutputHelper output) {
  private static TestWorld Stand() =>
    BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );

  private static BlockLaws.EntityCase? StandUp(
    TestWorld world,
    Block block,
    BlockLaws.Sites sites,
    Block solid
  ) => InteractionLaw.StandUp(world, block, sites.Next(), solid, null, null);

  private static string Info(BlockEntity entity, IPlayer player) {
    var text = new StringBuilder();
    entity.GetBlockInfo(player, text);
    return text.ToString();
  }

  /// <summary>What <paramref name="client"/>, the client's entity of an unfinished structure, counts or tells a player
  /// that <paramref name="server"/>, the server's, does not.</summary>
  /// <returns>One line per difference, and one when the server counts no cell missing; empty when both agree.</returns>
  public static IReadOnlyList<string> ReadsApart(
    BlockEntityMultiblockStructure server,
    BlockEntityMultiblockStructure client,
    IPlayer player
  ) {
    var findings = new List<string>();
    string told = Info(client, player);
    int counted = client.IncompleteBlockCount();
    int missing = server.IncompleteBlockCount();
    if (missing == 0)
      findings.Add($"{server.Block.Code}: stands whole alone");
    if (counted != missing)
      findings.Add(
        $"{server.Block.Code}: client counts {counted} of {missing}"
      );
    if (told != Info(server, player))
      findings.Add(
        $"{server.Block.Code}: client reads '{told}', server '{Info(server, player)}'"
      );
    return findings;
  }

  /// <summary>The boxes of <paramref name="block"/>, stood up at <paramref name="at"/>, whose paying click does not
  /// reach the construction, at every stage left to pay.</summary>
  /// <param name="solid">The block it stands on.</param>
  /// <param name="held">An item no stage takes, held for one of the creative clicks.</param>
  /// <param name="clicks">The clicks made.</param>
  /// <returns>One line per click not heard; null when the block does not stand or has no construction.</returns>
  public static IReadOnlyList<string>? Unheard(
    TestWorld world,
    Block block,
    BlockPos at,
    Block solid,
    Item held,
    out int clicks
  ) {
    clicks = 0;
    if (
      InteractionLaw.StandUp(world, block, at, solid, null, null)
        is not { } step
      || step.Entity?.GetBehavior<ExRightClickConstructable>()
        is not { } construction
    )
      return null;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(construction, "rcc")!;
    var findings = new List<string>();
    bool heard = false;
    construction.OnAttemptConstruct = (_, _) => {
      heard = true;
      return false;
    };
    for (int built = 0; !construction.IsFinished; built++) {
      string? tool = rcc.Stages[built + 1].Tool;
      List<(string Name, bool Creative, ItemStack? Held)> hands =
      [
        ("creative ctrl", true, null),
        ("creative ctrl with coke", true, new ItemStack(held)),
      ];
      if (tool != null)
        hands.Add(
          (
            "tool",
            false,
            new ItemStack(world.RegisterItem(tool.Replace("*", "iron")))
          )
        );
      foreach (BuiltStructure.BoxAt box in BuiltStructure.Boxes(world, step))
        foreach (var hand in hands) {
          TestPlayer player = world.Player();
          player.GameMode = hand.Creative
            ? EnumGameMode.Creative
            : EnumGameMode.Survival;
          player.Entity.Controls.CtrlKey = hand.Creative;
          player.Hold(hand.Held);
          heard = false;
          clicks++;
          world
            .GetBlock(box.Cell)
            .OnBlockInteractStart(
              world.World,
              player.Player,
              BuiltStructure.Aim(box, BlockFacing.UP)
            );
          if (!heard)
            findings.Add(
              $"{block.Code} stage {built}: {hand.Name} on {box.Name(step.At)}"
            );
        }
      rcc.CurrentCompletedStage = built + 1;
    }
    return findings;
  }

  // Fails when a layout not loaded counts as whole (mutant: EnsureStructureLoaded dropped from
  // IncompleteBlockCount).
  [Fact]
  public void A_client_that_never_clicked_reads_what_the_server_reads() {
    using var fixture = new HarmonyFixture(
      "iiex.unfinishedinfo",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    Block solid = BlockLaws.Solid(world);
    IPlayer player = world.Player().Player;
    var read = new SortedSet<string>(StringComparer.Ordinal);
    var apart = new List<string>();
    var findings = new List<string>();
    foreach (
      Block block in BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(t => t)
        .Where(b => b.Attributes?["multiblockStructure"].Exists == true)
    ) {
      if (
        StandUp(world, block, sites, solid)?.Entity
        is not BlockEntityMultiblockStructure server
      ) {
        apart.Add(block.Code.ToString());
        continue;
      }
      read.Add(server.GetType().Name);
      var client = (BlockEntityMultiblockStructure)world.NewClientTwin(server);
      world.InitializeClientTwins([client]);
      findings.AddRange(ReadsApart(server, client, player));
      world.ReleaseClientTwin(client);
    }

    output.WriteLine(string.Join(", ", read));
    output.WriteLine($"no anchor alone: {string.Join(", ", apart)}");
    Premise.NotEmpty(read, "iiex layouts");
    Assert.Empty(findings);
  }

  // Fails when a rule before the construction takes a click that pays (mutant: PaysStage dropped from an
  // Unbuilt rule).
  [Fact]
  public void A_paying_click_reaches_the_construction_on_every_box() {
    using var fixture = new HarmonyFixture(
      "iiex.unfinishedclick",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    Block solid = BlockLaws.Solid(world);
    Item coke = world.RegisterItem("game:coke");
    var asked = new SortedSet<string>(StringComparer.Ordinal);
    var findings = new SortedSet<string>(StringComparer.Ordinal);
    int clicks = 0;
    foreach (
      Block block in BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(t => t.DistinctBy(b => b.GetType()))
    ) {
      if (
        Unheard(world, block, sites.Next(), solid, coke, out int tried)
        is not { } unheard
      )
        continue;
      clicks += tried;
      asked.Add(block.GetType().Name);
      findings.UnionWith(unheard);
    }

    output.WriteLine($"{clicks} clicks: {string.Join(", ", asked)}");
    Premise.NotEmpty(asked, "iiex staged structures");
    Assert.Empty(findings);
  }

  private class ToldLayout : BlockEntityMultiblock {
    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) =>
      dsc.Append(IncompleteBlockCount());
  }

  private sealed class UnreadLayout : ToldLayout {
    protected override void UpdateStructureRotation() { }
  }

  // Fails when ReadsApart passes a client whose layout is not loaded or a server that counts nothing missing, or
  // reports a pair that agrees.
  [Fact]
  [PlantedDefect(typeof(UnfinishedStructureGuards), nameof(ReadsApart))]
  public void A_client_with_no_layout_reads_apart() {
    TestLang.Init();
    using var world = new TestWorld();
    var at = new BlockPos(0, 16, 0);
    Block block = TestBlocks.Configure(new Block(), "iiex:planted", 100);
    block.Attributes = new JsonObject(
      JToken.Parse(
        """
        { "multiblockStructure": {
          "blockNumbers": { "iiex:planted": 1, "game:rock-granite": 2 },
          "offsets": [
            { "x": 0, "y": 0, "z": 0, "w": 1 }, { "x": 1, "y": 0, "z": 0, "w": 2 }
          ] } }
        """
      )
    );
    BlockEntityMultiblock Placed(BlockEntityMultiblock entity) {
      world.Place(at, block, entity);
      entity.Api = world.Api;
      return entity;
    }
    IPlayer player = world.Player().Player;
    BlockEntityMultiblock server = Placed(new ToldLayout());
    BlockEntityMultiblock unread = Placed(new UnreadLayout());

    Assert.Empty(ReadsApart(server, Placed(new ToldLayout()), player));
    Assert.Equal(
      [
        "iiex:planted: client counts 0 of 1",
        "iiex:planted: client reads '0', server '1'",
      ],
      ReadsApart(server, unread, player)
    );
    Assert.Equal(
      ["iiex:planted: stands whole alone"],
      ReadsApart(unread, unread, player)
    );
  }

  private sealed class DeafFire : BlockHollowFire {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => true;
  }

  // Fails when Unheard passes a block that takes the paying click itself, or reports the block that does not.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  [PlantedDefect(typeof(UnfinishedStructureGuards), nameof(Unheard))]
  public void A_block_that_takes_the_paying_click_is_Unheard(bool deaf) {
    using TestWorld world = BlockLaws.Stand(
      BlockHollowFire.Definitions("iiex"),
      BlockLawGuards.Assemblies,
      w => {
        BlockLawGuards.Prepare(w);
        if (deaf)
          w.RegisterClass("iiex.BlockHollowFire", typeof(DeafFire));
      }
    );
    Block fire = world.World.GetBlock(
      new AssetLocation("iiex:furnace-hollowfire-n")
    )!;

    IReadOnlyList<string> unheard = Unheard(
      world,
      fire,
      new BlockPos(0, 16, 0),
      BlockLaws.Solid(world),
      world.RegisterItem("game:coke"),
      out int clicks
    )!;

    Assert.True(clicks > 0);
    Assert.Equal(
      deaf,
      unheard.Any(f =>
        f.StartsWith($"{fire.Code} stage 0: creative ctrl on ")
        && f.EndsWith(" in its cell")
      )
    );
    if (!deaf)
      Assert.Empty(unheard);
  }
}
