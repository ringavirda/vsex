using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>A stranger changes nothing of a finished machine that a land claim, a padlock or reinforcement of its owner
/// protects, and takes nothing from it.</summary>
public static class StrangerLaw {
  internal const string Name = "stranger";

  // Seconds of a left click held on the block, and the game's step of it.
  private const float StrikeSeconds = 3f;
  private const float StrikeStep = 0.1f;

  private const string Fire = "game:fire";
  private const string CrucibleMetal = "game:ingot-iron";
  private const int CrucibleUnits = 100;
  private const float CrucibleHeat = 1700f;
  private const string Tongs = "game:tongs";

  /// <summary>Stands each block of <paramref name="domain"/> in one facing, finished and filled, and lets a stranger
  /// at it under each protection.</summary>
  /// <remarks>
  /// <para><c>claimed</c>: every cell lies in the owner's claim. <c>claim edge</c>: every cell does but the one
  /// the stranger clicks or breaks, asked at the fillers of a structure. <c>padlocked</c>: asked of blocks with the game's
  /// <c>Lockable</c>. <c>reinforced</c>: asked of blocks the game lets be reinforced.</para>
  /// <para>The stranger right-clicks every aim of every cell with an empty hand and each item the block's help names, a
  /// crucible filled and with tongs in the off hand, with no key, sneak and ctrl, holds the left button on every cell,
  /// and breaks every cell the game would let him break. Judged are the blocks and block entities of the machine and of
  /// the cells around it, and what appears in his hands. Use of a block that is only reinforced is his, as in the game:
  /// there a click may not remove a block or undo a construction stage.</para>
  /// </remarks>
  /// <param name="world">A world holding every variant of the blocks judged. Its land claims are restubbed and left
  /// open, and a <see cref="ModSystemBlockReinforcement"/> is started in one without it.</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The law's blocktypes, acts and findings: one for each block, protection and act, at its first cell.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    ArgumentNullException.ThrowIfNull(world);
    var findings = new List<string>();
    var judged = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0,
      cases = 0;
    if (world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>() == null)
      world.StartModSystem<ModSystemBlockReinforcement>();
    Block solid = BlockLaws.Solid(world);
    // What a held flame lays beside a block it does not light, what a crucible pours and what holds it.
    if (world.World.GetBlock(new AssetLocation(Fire)) == null)
      world.Register(
        TestBlocks.Configure(
          new Block(),
          Fire,
          world.World.Blocks.Max(b => b?.BlockId ?? 0) + 1
        )
      );
    if (world.World.GetItem(new AssetLocation(CrucibleMetal)) == null)
      world.RegisterItem(CrucibleMetal, 1500f);
    if (world.World.GetItem(new AssetLocation(Tongs)) == null) {
      Item tongs = world.RegisterItem(Tongs);
      tongs.StorageFlags |= EnumItemStorageFlags.Offhand;
      tongs.Attributes = new JsonObject(
        JToken.Parse("""{ "heatResistant": true }""")
      );
    }
    TestPlayer stranger = InteractionLaw.User(world);
    stranger
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership?)null);
    HashSet<BlockPos> claimed = [];
    Claim(world, stranger, claimed);
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      bool stood = false;
      foreach (
        Block block in MultiblockLaw.FirstFacing(
          type.Where(b =>
            b is not Structures.BlockStructureFiller
            && !InteractionLaw.Unplaceable(b)
          )
        )
      ) {
        var site = new Site(world, block, solid, stranger, claimed);
        if (!site.Stand(sites.Next()))
          continue;
        stood = true;
        cases += site.Judge(findings);
        judged.Add(
          $"{block.Code} in {site.Cells.Length} cells: {string.Join(", ", site.Protected.Keys)}"
        );
        site.Clear();
      }
      if (stood)
        blocks++;
    }
    return new BlockLaws.Law(Name, blocks, cases, findings) {
      Structures = judged,
    };
  }

  /// <summary>What a run found beside its known exceptions.</summary>
  /// <param name="law">The run.</param>
  /// <param name="exceptions">The start of the findings each exception covers, and its reason.</param>
  /// <returns>The findings no exception covers, then a line for each exception that covers none.</returns>
  public static IReadOnlyList<string> Unexplained(
    BlockLaws.Law law,
    IReadOnlyDictionary<string, string> exceptions
  ) =>
    [
      .. law.Findings.Where(f =>
        !exceptions.Keys.Any(k => f.StartsWith(k, StringComparison.Ordinal))
      ),
      .. exceptions
        .Keys.Where(k =>
          !law.Findings.Any(f => f.StartsWith(k, StringComparison.Ordinal))
        )
        .Select(k => $"stale exception: {k}"),
    ];

  private static void Claim(
    TestWorld world,
    TestPlayer stranger,
    HashSet<BlockPos> claimed
  ) {
    bool Shut(IPlayer player, BlockPos pos) =>
      claimed.Contains(pos) && player?.PlayerUID == stranger.Player.PlayerUID;
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(c => !Shut(c.ArgAt<IPlayer>(0), c.ArgAt<BlockPos>(1)));
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(c =>
        Shut(c.ArgAt<IPlayer>(0), c.ArgAt<BlockPos>(1))
          ? EnumWorldAccessResponse.LandClaimed
          : EnumWorldAccessResponse.Granted
      );
  }

  private sealed class Site(
    TestWorld world,
    Block block,
    Block solid,
    TestPlayer stranger,
    HashSet<BlockPos> claimed
  ) {
    private BlockPos _at = new(0);
    private BlockPos[] _around = [];
    private InteractionLaw.Click[] _clicks = [];

    internal BlockPos[] Cells { get; private set; } = [];

    // The protections the block was judged under.
    internal Dictionary<string, int> Protected { get; } = [];

    internal bool Stand(BlockPos at) {
      claimed.Clear();
      _at = at;
      if (
        (
          RefusedBreakLaw.Filled(world, stranger, block, at, solid, true)
          ?? RefusedBreakLaw.Filled(world, stranger, block, at, solid, false)
        )
        is not { } step
      )
        return false;
      Cells = InteractionLaw.Cells(world, step);
      _around =
      [
        .. Cells
          .SelectMany(c =>
            from x in Enumerable.Range(-1, 3)
            from y in Enumerable.Range(-1, 3)
            from z in Enumerable.Range(-1, 3)
            select c.AddCopy(x, y, z)
          )
          .Distinct(),
      ];
      _clicks =
      [
        .. InteractionLaw
          .Clicks(world, stranger.Player, step)
          .Where(c => c.Item != null)
          .DistinctBy(c => c.Item!.Code)
          .Prepend(
            new InteractionLaw.Click(
              new Vec3i(),
              InteractionLaw.Keys.None,
              null,
              0,
              null
            )
          ),
      ];
      EmptyHands();
      return true;
    }

    internal void Clear() {
      claimed.Clear();
      EmptyHands();
      world.Free(_at, InteractionLaw.SiteReach);
      world.World.ClearReceivedCalls();
      world.World.Claims.ClearReceivedCalls();
    }

    internal int Judge(List<string> findings) {
      // The game gives the behavior to every block it lets be reinforced once all are loaded; a block stood again may
      // turn to another variant.
      Block stands = world.GetBlock(_at);
      (Block Block, BlockBehavior[] Was, CollectibleBehavior[] Own)[] given =
      [
        .. world
          .World.Blocks.Where(b =>
            b?.Code != null
            && b.Code.Domain == stands.Code.Domain
            && b.FirstCodePart() == stands.FirstCodePart()
            && RefusedBreakLaw.Reinforcable(b)
            && !b.BlockBehaviors.Any(h => h is BlockBehaviorReinforcable)
          )
          .Select(b => (b, b.BlockBehaviors, b.CollectibleBehaviors)),
      ];
      foreach (
        (Block b, BlockBehavior[] was, CollectibleBehavior[] own) in given
      ) {
        var reinforcable = new BlockBehaviorReinforcable(b);
        b.BlockBehaviors = [.. was, reinforcable];
        b.CollectibleBehaviors = [.. own, reinforcable];
      }
      try {
        return Protections(stands, findings);
      } finally {
        foreach (
          (Block b, BlockBehavior[] was, CollectibleBehavior[] own) in given
        ) {
          b.BlockBehaviors = was;
          b.CollectibleBehaviors = own;
        }
      }
    }

    private int Protections(Block stands, List<string> findings) {
      int cases = Under("claimed", () => { }, _ => Cells, true, findings);
      if (Cells.Length > 1)
        cases += Under(
          "claim edge",
          () => { },
          cell => Cells.Where(c => !c.Equals(cell)),
          true,
          findings,
          [.. Cells.Where(c => !c.Equals(_at))]
        );
      if (stands.BlockBehaviors.Any(b => b is BlockBehaviorReinforcable)) {
        cases += Under(
          "reinforced",
          () => Reinforce(false),
          _ => [],
          false,
          findings
        );
        if (stands.BlockBehaviors.Any(b => b is BlockBehaviorLockable))
          cases += Under(
            "padlocked",
            () => Reinforce(true),
            _ => [],
            true,
            findings
          );
      }
      return cases;
    }

    private void Reinforce(bool padlock) =>
      _ = new RefusedBreakLaw.Reinforcement(world, _at, 1000, padlock);

    private int Under(
      string protection,
      Action protect,
      System.Func<BlockPos, IEnumerable<BlockPos>> shut,
      bool stopsUse,
      List<string> findings,
      BlockPos[]? at = null
    ) {
      Protected[protection] = Protected.GetValueOrDefault(protection) + 1;
      int cases = 0;
      var found = new HashSet<string>();
      protect();
      string[] stood = Snapshot();
      string[] parts = Parts();
      Dictionary<string, int> had = [];
      void Act(BlockPos cell, string act, bool uses, Action run) {
        if (found.Contains(act))
          return;
        cases++;
        claimed.Clear();
        claimed.UnionWith(shut(cell));
        had = Carried();
        string? end = null;
        try {
          run();
        } catch (Exception e) {
          end =
            $"threw {e.GetType().Name} in {e.TargetSite?.DeclaringType?.Name}.{e.TargetSite?.Name}: {e.Message.Split('\n')[0]}";
        }
        claimed.Clear();
        bool all = stopsUse || !uses;
        end ??= Change(all ? stood : parts, all ? Snapshot() : Parts());
        if (
          all
          && Carried()
            .FirstOrDefault(c => c.Value > had.GetValueOrDefault(c.Key))
            is { Key: { } gained }
        )
          end = $"gave the stranger {gained}" + (end == null ? "" : ", " + end);
        EmptyHands();
        if (end == null) {
          if (uses && !stopsUse) {
            stood = Snapshot();
            parts = Parts();
          }
          return;
        }
        found.Add(act);
        findings.Add(
          $"{block.Code} {protection}, {act} at {cell - _at}: {end}"
        );
        Clear();
        if (!Stand(_at))
          throw new InvalidOperationException($"{block.Code} stood only once");
        protect();
        stood = Snapshot();
        parts = Parts();
      }

      foreach (BlockPos cell in at ?? [.. Cells]) {
        foreach (
          InteractionLaw.Click click in _clicks
            .SelectMany(c =>
              new[]
              {
                InteractionLaw.Keys.None,
                InteractionLaw.Keys.Sneak,
                InteractionLaw.Keys.Ctrl,
              }.Select(k => c with { Keys = k })
            )
            .ToArray()
        )
          foreach (BlockSelection aim in InteractionLaw.Aimed(world, cell))
            Act(
              cell,
              $"clicked with {click.Item?.Code.ToString() ?? "an empty hand"} and {click.Keys.ToString().ToLowerInvariant()}"
                + (aim.SelectionBoxId is { } id ? $" on {id}" : ""),
              true,
              () => {
                InteractionLaw.Equip(world, stranger, click);
                FillCrucible();
                had = Carried();
                stranger.Click(
                  aim,
                  click.Keys == InteractionLaw.Keys.Sneak,
                  click.Keys == InteractionLaw.Keys.Ctrl,
                  false,
                  FlameLaw.IsFlame(click.Item)
                    ? BlockLaws.EntityCase.IgniteSeconds
                    : BlockLaws.EntityCase.UseSeconds,
                  null
                );
              }
            );
        Act(cell, "struck", false, () => Strike(cell));
        if (!shut(cell).Contains(cell))
          Act(
            cell,
            "broken",
            false,
            () => world.Accessor.BreakBlock(cell, stranger.Player, 1f)
          );
      }
      Clear();
      Stand(_at);
      return cases;
    }

    private void Strike(BlockPos cell) {
      BlockSelection aim = InteractionLaw.Selection(cell);
      int steps = (int)(StrikeSeconds / StrikeStep);
      for (int i = 1; i <= steps; i++)
        world
          .GetBlock(cell)
          .OnGettingBroken(
            stranger.Player,
            aim,
            InteractionLaw.Hand(stranger),
            1f,
            StrikeStep,
            i
          );
    }

    // The help names the crucible without its metal, a stack the game never makes. The game drops a hot one from a
    // hand without tongs beside it, in the middle of the pour.
    private void FillCrucible() {
      if (
        InteractionLaw.Hand(stranger).Itemstack
        is not { Block: BlockSmeltedContainer crucible } stack
      )
        return;
      Item ingot = world.World.GetItem(new AssetLocation(CrucibleMetal));
      var metal = new ItemStack(ingot);
      ingot.SetTemperature(world.World, metal, CrucibleHeat);
      crucible.SetContents(stack, metal, CrucibleUnits);
      crucible.SetTemperature(world.World, stack, CrucibleHeat);
      stranger.HoldOffHand(
        new ItemStack(world.World.GetItem(new AssetLocation(Tongs)))
      );
    }

    private void EmptyHands() {
      foreach (ItemSlot slot in stranger.Hotbar)
        slot.Itemstack = null;
      stranger.HoldOffHand(null);
      InteractionLaw.Unequip(stranger);
    }

    private Dictionary<string, int> Carried() =>
      stranger
        .Hotbar.Where(s => !s.Empty)
        .GroupBy(s => s.Itemstack.Collectible.Code.ToString())
        .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));

    private string[] Snapshot() =>
      [
        .. _around.Select(c =>
          $"{c - _at} {world.GetBlock(c).Code} {(world.GetBlockEntity(c) == null ? "" : RefusedBreakLaw.Tree(world, c))}"
        ),
      ];

    // The kind of block in each cell and the construction stage.
    private string[] Parts() =>
      [
        .. Cells.Select(c =>
          $"{c - _at} {world.GetBlock(c).Code.Domain}:{world.GetBlock(c).FirstCodePart()}"
        ),
        "stage "
          + world
            .GetBlockEntity(_at)
            ?.GetBehavior<ExRightClickConstructable>()
            ?.Construction.CurrentCompletedStage,
      ];

    private static string? Change(string[] was, string[] now) {
      for (int i = 0; i < was.Length; i++)
        if (was[i] != now[i]) {
          int at = was[i]
            .Zip(now[i])
            .TakeWhile(p => p.First == p.Second)
            .Count();
          int from = Math.Max(0, at - 50);
          return $"changed {Cut(was[i], from)} into {Cut(now[i], from)}";
        }
      return null;
    }

    private static string Cut(string text, int from) =>
      text.Substring(
        Math.Min(from, text.Length),
        Math.Min(100, Math.Max(0, text.Length - from))
      );
  }
}
