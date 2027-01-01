using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>A break a block behaviour refuses changes nothing: a filled block struck by a player under a
/// reinforcement, or under another behaviour that stops the break, drops nothing and keeps its contents, its cells
/// and its network, and once nothing refuses it breaks with the drops of a twin never struck before.</summary>
public static class RefusedBreakLaw {
  internal const string Name = "refused break";

  private const string UnpaidDrop =
    "Failed resolving crafting recipe ingredient with code ";

  /// <summary>Stands each block of <paramref name="domain"/> in one facing twice, fills both alike, strikes the
  /// first at its principal and at one filler, with an empty hand and with a shovel, once under a behaviour that
  /// answers <see cref="EnumHandling.PreventSubsequent"/> and once under a reinforcement, then breaks both.</summary>
  /// <remarks>A block a player builds in stages is judged as placed and again with its last stage done. A fill is
  /// each click the block's help names with an item, in rounds until one changes nothing, one item or block
  /// of each kind where a line of that help names none, then solid metal under slag in every
  /// <see cref="MoltenHold"/> left empty, fuel in every <see cref="BEBehaviorFuelBed"/> and a cap on a hand-assembled
  /// part. A block the game lets nobody reinforce meets the first behaviour alone.
  /// The world's random rolls 0 throughout, so a drop that is rolled comes out alike of both.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged, the items their help names and a
  /// started <see cref="ModSystemBlockReinforcement"/> (<see cref="BlockLaws.Run"/> stands one).</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The law's blocktypes, variants and findings, each keyed by the variant's code;
  /// <see cref="BlockLaws.Law.Structures"/> names what each variant dropped once it broke.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    Random rand = world.World.Rand;
    world.World.Rand.Returns(new BlockLaws.EntityCase.LowRoll());
    try {
      return Judged(world, domain);
    } finally {
      world.World.Rand.Returns(rand);
    }
  }

  private static BlockLaws.Law Judged(TestWorld world, string domain) {
    var findings = new List<string>();
    var dropped = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0,
      cases = 0;
    Block solid = BlockLaws.Solid(world);
    TestPlayer player = InteractionLaw.User(world);
    if (world.World.GetItem(new AssetLocation(Metal)) == null)
      world.RegisterItem(Metal, 1500f);
    if (world.World.GetItem(new AssetLocation("game:metalbit-iron")) == null)
      world.RegisterItem("game:metalbit-iron");
    Item? shovel = world.World.Items.FirstOrDefault(i =>
      i?.Tool == EnumTool.Shovel
    );
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      bool judged = false;
      foreach (
        Block block in MultiblockLaw.FirstFacing(
          type.Where(b =>
            b is not Structures.BlockStructureFiller
            && !InteractionLaw.Unplaceable(b)
          )
        )
      ) {
        foreach (bool finished in new[] { false, true }) {
          BlockLaws.EntityCase? Stood() =>
            Filled(world, player, block, sites.Next(), solid, finished);
          if (Stood() is not { } struck)
            continue;
          judged = true;
          cases++;
          string who = $"{block.Code}{(finished ? " built" : "")}";
          int before = findings.Count;
          Strike(world, player, struck, shovel, findings, who);
          if (findings.Count > before) {
            world.Free(struck.At, InteractionLaw.SiteReach);
            struck = Stood()!;
          }
          string drops = Broken(world, player, struck, findings, who);
          if (
            Stood() is { } twin
            && Broken(world, player, twin, findings, who) is var plain
            && plain != drops
          )
            findings.Add(
              $"{who} once refused broke for [{drops}], never refused for [{plain}]"
            );
          dropped.Add($"{who} dropped [{drops}]");
        }
      }
      if (judged)
        blocks++;
    }
    return new BlockLaws.Law(Name, blocks, cases, findings) {
      Structures = dropped,
    };
  }

  private static void Strike(
    TestWorld world,
    TestPlayer player,
    BlockLaws.EntityCase step,
    Item? shovel,
    List<string> findings,
    string who
  ) {
    Block block = world.GetBlock(step.At);
    BlockBehavior[] own = block.BlockBehaviors;
    CollectibleBehavior[] ownCollectible = block.CollectibleBehaviors;
    BlockPos[] struck =
    [
      step.At,
      .. BlockLaws.FillersOf(world, step.At).Take(1),
    ];
    var refuser = new Refuser(block);
    var record = new Reinforcement(world, step.At, 100);
    BlockBehavior[] refusals = Reinforcable(block)
      ? [refuser, new BlockBehaviorReinforcable(block)]
      : [refuser];
    try {
      foreach (BlockBehavior refusal in refusals)
        foreach (BlockPos cell in struck)
          foreach (Item? tool in new[] { null, shovel }.Distinct()) {
            block.BlockBehaviors = [.. own, refusal];
            block.CollectibleBehaviors = [.. ownCollectible, refusal];
            InteractionLaw.Hand(player).Itemstack =
              tool == null ? null : new ItemStack(tool);
            player.LookAt(InteractionLaw.Selection(cell));
            string how =
              $"{who} struck at {(cell.Equals(step.At) ? "its principal" : "a filler")} with "
              + $"{(tool == null ? "an empty hand" : "a shovel")} under {refusal.GetType().Name}";
            int strength = record.Strength;
            int calls = refuser.Asked;
            string[] stood = Standing(world, step);
            int from = world.Drops.Count;
            try {
              world.Accessor.BreakBlock(cell, player.Player, 1f);
            } catch (Exception e) {
              findings.Add(
                $"{how} threw {e.GetType().Name}: {e.Message.Split('\n')[0]}"
              );
              return;
            }
            string drops = Drops(world, from);
            string[] now = Standing(world, step);
            int asked =
              refusal == refuser
                ? refuser.Asked - calls
                : strength - record.Strength;
            if (drops != "")
              findings.Add($"{how} dropped [{drops}]");
            if (asked != 1)
              findings.Add($"{how} was refused {asked} times for one strike");
            if (!stood.SequenceEqual(now)) {
              string[] gone = [.. stood.Except(now)];
              findings.Add(
                $"{how} changed: {string.Join(" | ", gone.Take(2)).Left(240)} -> "
                  + string.Join(" | ", now.Except(stood).Take(2)).Left(240)
              );
              return;
            }
          }
    } finally {
      block.BlockBehaviors = own;
      block.CollectibleBehaviors = ownCollectible;
      InteractionLaw.Hand(player).Itemstack = null;
      player.LookAway();
    }
  }

  private static string Left(this string text, int most) =>
    text.Length <= most ? text : text[..most] + "...";

  // What the break dropped, once, in ordinal order.
  private static string Broken(
    TestWorld world,
    TestPlayer player,
    BlockLaws.EntityCase step,
    List<string> findings,
    string who
  ) {
    int from = world.Drops.Count,
      logged = world.Log.Entries.Count;
    player.LookAt(InteractionLaw.Selection(step.At));
    try {
      world.Accessor.BreakBlock(step.At, player.Player, 1f);
    } catch (Exception e) {
      findings.Add($"{who} broken threw {e.GetType().Name}: {e.Message}");
    }
    player.LookAway();
    // A stage nobody paid stored no material for the drop its wildcard names.
    foreach (
      (EnumLogType type, string message) in world
        .Log.Entries.Skip(logged)
        .Where(e => e.Item2.StartsWith(UnpaidDrop, StringComparison.Ordinal))
        .ToList()
    )
      world.Log.Expect(type, message);
    string drops = Drops(world, from);
    world.Free(step.At, InteractionLaw.SiteReach);
    return drops;
  }

  private static string Drops(TestWorld world, int from) =>
    string.Join(
      ", ",
      world
        .Drops.Skip(from)
        .GroupBy(d => d.Collectible.Code.ToString())
        .OrderBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => $"{g.Sum(d => d.StackSize)} {g.Key}")
    );

  /// <summary>One line for each cell of the block and beside it: its code, its entity's tree and the nodes of its
  /// network.</summary>
  private static string[] Standing(TestWorld world, BlockLaws.EntityCase step) {
    BlockPos[] own = [step.At, .. BlockLaws.FillersOf(world, step.At)];
    return
    [
      .. own.Concat(
          own.SelectMany(c => BlockFacing.ALLFACES.Select(f => c.AddCopy(f)))
        )
        .Distinct()
        .Select(cell =>
        {
          string nodes = string.Join(
            " ",
            (world.NetworkAt(cell)?.Nodes ?? [])
              .Select(n => (n - step.At).ToString())
              .OrderBy(n => n, StringComparer.Ordinal)
          );
          return $"{cell - step.At} {world.GetBlock(cell).Code} net[{nodes}] {Tree(world, cell)}";
        }),
    ];
  }

  internal static BlockLaws.EntityCase? Filled(
    TestWorld world,
    TestPlayer player,
    Block block,
    BlockPos site,
    Block solid,
    bool finished
  ) {
    if (
      InteractionLaw.StandUp(world, block, site, solid, null, null)
      is not { } step
    )
      return null;
    if (finished && !Finish(step))
      return null;
    var left = new HashSet<string>();
    while (
      (Press(world, player, step, left) ?? Offer(world, player, step, left))
        is { } turning
    ) {
      // A click that turned the block into another is left out of its fill.
      left.Add(turning);
      world.Free(step.At, InteractionLaw.SiteReach);
      step = InteractionLaw.StandUp(world, block, site, solid, null, null)!;
      if (finished)
        Finish(step);
    }
    Item? fuel = world.World.Items.FirstOrDefault(i =>
      i?.Code != null && BEBehaviorFuelBed.IsFuel(new ItemStack(i))
    );
    foreach (
      BlockPos cell in BlockLaws
        .FillersOf(world, step.At)
        .Prepend(step.At)
        .ToArray()
    ) {
      if (world.GetBlockEntity(cell) is not { } entity)
        continue;
      foreach (MoltenHold hold in Holds(entity)) {
        if (
          hold.Units > 0
          || MoltenMetal.CreateStack(world.World, Metal, 20f) is not { } metal
        )
          continue;
        hold.Hold(metal, 60, 20);
        hold.IsSet = true;
      }
      foreach (
        BEBehaviorFuelBed bed in entity.Behaviors.OfType<BEBehaviorFuelBed>()
      )
        if (fuel != null)
          bed.TryAdd(new ItemStack(fuel, 8), 8);
      if (entity.GetBehavior<BEBehaviorAssembled>() is { } part) {
        part.Fixed = true;
        part.SetCap(BlockFacing.UP, new ItemStack(solid), null);
      }
    }
    return world.GetBlock(step.At).Id == 0 ? null : step;
  }

  /// <summary>Clicks the block in rounds until one leaves it as it was, each round first with what no round before
  /// it pressed.</summary>
  /// <returns>The click that turned the block into another, which ends the clicking; null for none.</returns>
  private static string? Press(
    TestWorld world,
    TestPlayer player,
    BlockLaws.EntityCase step,
    HashSet<string> left
  ) {
    string code = world.GetBlock(step.At).Code.ToString();
    var pressed = new HashSet<string>();
    for (int round = 0; round < 8; round++) {
      string stood = Tree(world, step.At);
      EmptyHands(player);
      foreach (
        InteractionLaw.Click click in InteractionLaw
          .Clicks(world, player.Player, step)
          .Where(c =>
            c.Item is { Tool: null }
            && !FlameLaw.IsFlame(c.Item)
            && !left.Contains(c.Describe())
          )
          .OrderBy(c => pressed.Contains(c.Describe()))
          .Take(24)
          .ToArray()
      ) {
        InteractionLaw.Press(world, player, step, click, judged: false);
        pressed.Add(click.Describe());
        if (world.GetBlock(step.At).Code.ToString() != code)
          return click.Describe();
      }
      EmptyHands(player);
      if (Tree(world, step.At) == stood)
        break;
    }
    return null;
  }

  /// <summary>Presses one item or block of each class and first two code parts on a block whose help has a right click that names none,
  /// twice over: what it takes the second time may rest on what it took the first.</summary>
  /// <returns>The click that turned the block into another, which ends the offering; null for none.</returns>
  private static string? Offer(
    TestWorld world,
    TestPlayer player,
    BlockLaws.EntityCase step,
    HashSet<string> left
  ) {
    EmptyHands(player);
    Block block = world.GetBlock(step.At);
    if (
      !(
        block.GetPlacedBlockInteractionHelp(
          world.World,
          InteractionLaw.Selection(step.At),
          player.Player
        ) ?? []
      ).Any(h =>
        h
          is {
            MouseButton: EnumMouseButton.Right,
            HotKeyCode: null,
            Itemstacks: not { Length: > 0 },
            GetMatchingStacks: null
          }
      )
    )
      return null;
    CollectibleObject[] offered =
    [
      .. world
        .World.Items.Concat<CollectibleObject>(world.World.Blocks)
        .Where(c =>
          c is { Code: not null, Tool: null }
          && c.Id != 0
          && !FlameLaw.IsFlame(c)
        )
        .DistinctBy(c =>
          (c.GetType(), c.Code.Domain, c.FirstCodePart(), c.FirstCodePart(1))
        ),
    ];
    for (int pass = 0; pass < 2; pass++)
      foreach (CollectibleObject thing in offered) {
        var click = new InteractionLaw.Click(
          new Vec3i(),
          InteractionLaw.Keys.None,
          thing,
          1,
          null
        );
        if (left.Contains(click.Describe()))
          continue;
        InteractionLaw.Press(world, player, step, click, judged: false);
        if (world.GetBlock(step.At) != block)
          return click.Describe();
      }
    EmptyHands(player);
    return null;
  }

  // A click may leave in the hand what the block gave back.
  private static void EmptyHands(TestPlayer player) {
    foreach (ItemSlot slot in player.Hotbar)
      slot.Itemstack = null;
  }

  // Sets the staged parts of the block to their last stage, no player paying; false for a block with none.
  internal static bool Finish(BlockLaws.EntityCase step) {
    if (
      step.Entity?.GetBehavior<ExRightClickConstructable>()
      is not { IsComplete: false } part
    )
      return false;
    part.Construction.CurrentCompletedStage =
      part.Construction.Stages.Length - 1;
    return true;
  }

  internal static string Tree(TestWorld world, BlockPos cell) {
    var tree = new TreeAttribute();
    world.GetBlockEntity(cell)?.ToTreeAttributes(tree);
    return tree.ToJsonToken();
  }

  private static string Metal => MetalRegistry.MoltenItemOf("iron").ToString();

  // The metal holds the entity and its behaviours keep in fields of their own.
  private static IEnumerable<MoltenHold> Holds(BlockEntity entity) {
    foreach (object owner in entity.Behaviors.Cast<object>().Prepend(entity))
      for (Type? t = owner.GetType(); t != null; t = t.BaseType)
        foreach (
          FieldInfo field in t.GetFields(
              BindingFlags.Instance
                | BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.DeclaredOnly
            )
            .Where(f => f.FieldType == typeof(MoltenHold))
        )
          if (field.GetValue(owner) is MoltenHold hold)
            yield return hold;
  }

  // ModSystemBlockReinforcement.IsReinforcable under its default config.
  internal static bool Reinforcable(Block block) =>
    block.BlockMaterial
      is EnumBlockMaterial.Plant
        or EnumBlockMaterial.Water
        or EnumBlockMaterial.Snow
        or EnumBlockMaterial.Leaves
        or EnumBlockMaterial.Lava
        or EnumBlockMaterial.Sand
        or EnumBlockMaterial.Gravel
      ? block.Attributes?["reinforcable"].AsBool(false) == true
      : block.Attributes?["reinforcable"].AsBool(true) != false;

  /// <summary>Stops every break the way a claim mod's behaviour may: with
  /// <see cref="EnumHandling.PreventSubsequent"/>, which ends <see cref="Block.OnBlockBroken"/> at once.</summary>
  private sealed class Refuser(Block block) : BlockBehavior(block) {
    public int Asked { get; private set; }

    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier,
      ref EnumHandling handling
    ) {
      Asked++;
      handling = EnumHandling.PreventSubsequent;
    }
  }

  /// <summary>The game's reinforcement record of one cell, kept as the chunk's mod data.</summary>
  internal sealed class Reinforcement {
    private readonly int _index;
    private byte[] _data;

    public Reinforcement(
      TestWorld world,
      BlockPos pos,
      int strength,
      bool padlock = false
    ) {
      _index = (pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32);
      _data = SerializerUtil.Serialize(
        new Dictionary<int, BlockReinforcement> {
          [_index] = new() {
            PlayerUID = "owner",
            Strength = strength,
            Locked = padlock,
            LockedByItemCode = padlock ? "game:padlock-iron" : null,
          },
        }
      );
      IWorldChunk chunk = Substitute.For<IWorldChunk>();
      chunk.GetModdata("reinforcements").Returns(_ => _data);
      chunk
        .When(c => c.SetModdata("reinforcements", Arg.Any<byte[]>()))
        .Do(call => _data = call.ArgAt<byte[]>(1));
      world
        .Accessor.GetChunkAtBlockPos(Arg.Is<BlockPos>(p => p.Equals(pos)))
        .Returns(chunk);
      world
        .Accessor.GetChunk(pos.X / 32, pos.Y / 32, pos.Z / 32)
        .Returns(chunk);
    }

    public int Strength =>
      SerializerUtil
        .Deserialize<Dictionary<int, BlockReinforcement>>(_data)
        .GetValueOrDefault(_index)
        ?.Strength
      ?? 0;
  }
}
