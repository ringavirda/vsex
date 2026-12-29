using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Checks;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>What every machine of a domain answers to a right click, one text per blocktype, and
/// per <c>type</c> variant where the types differ in class or shape.</summary>
/// <remarks>A machine overrides <see cref="Block.OnBlockInteractStart"/> outside the game's
/// assemblies, implements <see cref="IFillerInteractionTarget"/> or has a construction behaviour.
/// Its first facing is stood placed, or unbuilt, half built and built, with its doors clicked open
/// where it has a door control, and formed when it anchors a layout. Each cell is clicked on its top
/// face and on each control, with no key, sneak, ctrl and both, holding nothing, one item of each
/// family the cell's help names, a wrench, a hammer, a stick and a placeable block. Stages are paid
/// by clicks on the block. The block is asked before the held item whatever the keys, while the
/// game asks an item held on a sneak click first. A client click that opens a station's window is
/// recorded as <c>opens a window</c>. States reached only while a machine works are left out.</remarks>
internal static class ClickDump {
  private static readonly InteractionLaw.Keys[] AllKeys =
  [
    InteractionLaw.Keys.None,
    InteractionLaw.Keys.Sneak,
    InteractionLaw.Keys.Ctrl,
    InteractionLaw.Keys.Sneak | InteractionLaw.Keys.Ctrl,
  ];

  /// <summary>The environment variable naming the machines to walk, comma separated parts of the
  /// names <see cref="Run"/> keys its result by; unset or empty walks every machine.</summary>
  internal const string OnlyVariable = "EXLIB_CLICK_DUMP_ONLY";

  /// <summary>The parts <see cref="OnlyVariable"/> names; empty when it names none.</summary>
  internal static string[] Only =>
    Environment
      .GetEnvironmentVariable(OnlyVariable)
      ?.Split(',', StringSplitOptions.RemoveEmptyEntries)
    ?? [];

  /// <summary>Blocktypes walked in one world before it is disposed.</summary>
  private const int PerWorld = 3;

  /// <summary>The dump of every machine of <paramref name="domain"/>.</summary>
  /// <param name="stand">Builds a world for <paramref name="domain"/>'s machines, one a group of blocktypes.</param>
  /// <param name="everyCell">Blocktypes, as keyed in the result, clicked on every cell; another is clicked
  /// on one cell for each distinct pair of block and selection boxes.</param>
  /// <param name="byControls">The blocktypes, as keyed in the result, clicked only on the cells
  /// that bring a block and control id no earlier cell has, whatever the size of the boxes.</param>
  /// <param name="openHeld">Item codes clicked as well on a machine stood with its doors open.</param>
  /// <param name="held">Per blocktype, as keyed in the result, codes of items or blocks also held for a
  /// click in every state.</param>
  /// <param name="unread">Gets the code of each block whose client side threw, or could not be
  /// stood.</param>
  /// <returns>The lines of each machine, keyed by its code path less its variants, with its
  /// <c>type</c> variant unless the blocktype's types are all one class and shape. Blocktypes that
  /// share a key add the variant group names they do not share.</returns>
  /// <exception cref="ArgumentException">Two blocktypes have one key, or a code of
  /// <paramref name="openHeld"/> names no item, or one of <paramref name="held"/> none of either.</exception>
  internal static SortedDictionary<string, string[]> Run(
    Func<TestWorld> stand,
    string domain,
    IReadOnlyCollection<string> everyCell,
    IReadOnlyCollection<string> byControls,
    IReadOnlyCollection<string> openHeld,
    SortedSet<string> unread,
    IReadOnlyDictionary<string, string[]>? held = null
  ) {
    var dump = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
    int walked = 0,
      machines;
    do {
      using TestWorld world = stand();
      BlockLaws.ClearRoomRegistryAccessor();
      (string Name, Block Block)[] all = Machines(world, domain);
      machines = all.Length;
      Walk(
        world,
        all.Skip(walked).Take(PerWorld),
        everyCell,
        byControls,
        openHeld,
        unread,
        held,
        dump
      );
      walked += PerWorld;
    } while (walked < machines);
    return dump;
  }

  private static (string Name, Block Block)[] Machines(
    TestWorld world,
    string domain
  ) =>
    [
      .. BlockLaws
        .Blocktypes(world, domain)
        .SelectMany(type => Named([.. MultiblockLaw.FirstFacing(type)]))
        .Where(m => !InteractionLaw.Unplaceable(m.Block) && IsMachine(m.Block))
        // Blocktypes of one name are told apart by the variant groups they do not share, as
        // the two bedding floors are.
        .GroupBy(m => m.Name)
        .SelectMany(g =>
        {
          string[] shared =
          [
            .. g.Select(m => m.Block.Variant.Keys)
              .Aggregate((IEnumerable<string>)[], (a, b) => a.Union(b))
              .Where(k => g.All(m => m.Block.Variant.Keys.Contains(k))),
          ];
          return g.Count() == 1
            ? g
            : g.Select(m =>
              (
                Name: string.Join(
                  "-",
                  m.Block.Variant.Keys.Except(shared).Prepend(m.Name)
                ),
                m.Block
              )
            );
        })
        .Where(m =>
          Only is not { Length: > 0 } only || only.Any(m.Name.Contains)
        ),
    ];

  // A "type" variant names a machine, as the forming machines' does, unless every type of the
  // blocktype is one class and one shape, as a wallbox's rocks are.
  private static IEnumerable<(string Name, Block Block)> Named(Block[] facing) {
    bool material =
      facing.Select(b => b.Variant?["type"]).Distinct().Count() > 1
      && facing
        .Select(b => (b.Class, b.EntityClass, b.Shape?.Base?.ToString()))
        .Distinct()
        .Count() == 1;
    return facing
      .GroupBy(b => {
        string name = BlockLaws.TypeOf(b).Split(':')[1];
        return !material && b.Variant?["type"] is { } type
          ? $"{name}-{type}"
          : name;
      })
      .Select(g => (g.Key, g.First()));
  }

  private static void Walk(
    TestWorld world,
    IEnumerable<(string Name, Block Block)> machines,
    IReadOnlyCollection<string> everyCell,
    IReadOnlyCollection<string> byControls,
    IReadOnlyCollection<string> openHeld,
    SortedSet<string> unread,
    IReadOnlyDictionary<string, string[]>? held,
    SortedDictionary<string, string[]> dump
  ) {
    Block solid = BlockLaws.Solid(world);
    if (world.World.GetItem(new AssetLocation("game:stick")) == null)
      world.RegisterItem("game:stick");
    CollectibleObject[] extras =
    [
      world.World.GetItem(new AssetLocation("game:wrench-iron")),
      world.World.GetItem(new AssetLocation("game:hammer-iron")),
      world.World.GetItem(new AssetLocation("game:stick")),
      solid,
    ];
    CollectibleObject[] opened =
    [
      .. openHeld.Select(code =>
        (CollectibleObject?)world.World.GetItem(new AssetLocation(code))
        ?? throw new ArgumentException($"no item {code}", nameof(openHeld))
      ),
    ];
    TestPlayer player = InteractionLaw.User(world);
    Block[] registered = MultiblockLaw.Registered(world);
    var sites = new BlockLaws.Sites();
    foreach ((string name, Block block) in machines) {
      var run = new Machine(
        world,
        player,
        block,
        solid,
        sites,
        registered,
        held?.GetValueOrDefault(name) is { } more
          ?
          [
            .. extras,
            .. more.Select(code =>
              (CollectibleObject?)world.World.GetItem(new AssetLocation(code))
              ?? world.World.GetBlock(new AssetLocation(code))
              ?? throw new ArgumentException(
                $"no item or block {code}",
                nameof(held)
              )
            ),
          ]
          : extras,
        opened,
        everyCell.Contains(name),
        byControls.Contains(name),
        unread
      );
      dump.Add(name, [.. run.Lines()]);
      world.ForgetCalls();
    }
  }

  private static bool IsMachine(Block block) =>
    block is IFillerInteractionTarget
    || Built(block)
    || !OfTheGame(
      block
        .GetType()
        .GetMethod(nameof(Block.OnBlockInteractStart))!
        .DeclaringType!.Assembly.GetName()
        .Name!
    );

  private static bool OfTheGame(string assembly) =>
    assembly.StartsWith("VS", StringComparison.Ordinal)
    || assembly.StartsWith("Vintagestory", StringComparison.Ordinal);

  private static bool Built(Block block) =>
    block.BlockEntityBehaviors?.Any(b =>
      b.Name == BlockSignals.ConstructionBehavior
    ) == true;

  private enum State {
    Placed,
    Unbuilt,
    Mid,
    Built,
    Open,
    Formed,
  }

  private sealed record Stood(
    BlockLaws.EntityCase Step,
    BlockPos[] Cells,
    BlockPos Site,
    ClientTwin[] Twins
  );

  private sealed record Row(string Head, string Answer);

  private sealed class Machine(
    TestWorld world,
    TestPlayer player,
    Block block,
    Block solid,
    BlockLaws.Sites sites,
    Block[] registered,
    CollectibleObject[] extras,
    CollectibleObject[] opened,
    bool everyCell,
    bool byControls,
    SortedSet<string> unread
  ) {
    private Stood? _stood;

    internal IEnumerable<string> Lines() {
      var lines = new List<string>();
      foreach (State state in States()) {
        string name = state.ToString().ToLowerInvariant();
        if (Current(state) is not { } first) {
          lines.Add($"{name} | not stood");
          continue;
        }
        var rows = new List<(Row Row, string Cell)>();
        foreach (
          (InteractionLaw.Click click, string cell, string at) in Clicks(
            first,
            state == State.Open
          )
        )
          if (Current(state) is { } stood) {
            rows.Add(
              (
                new Row(
                  $"{name} | {at} | {Keyed(click)}",
                  Make(stood, click, Aimed(first, stood, click))
                ),
                cell
              )
            );
          } else
            rows.Add(
              (new Row($"{name} | {at} | {Keyed(click)}", "not stood"), cell)
            );
        Drop();
        lines.AddRange(
          rows.GroupBy(r => r.Row)
            .Select(g =>
              $"{g.Key.Head} | {g.Key.Answer} | cells: "
              + string.Join("; ", g.Select(r => r.Cell).Distinct())
            )
        );
      }
      return lines;
    }

    private IEnumerable<State> States() {
      BlockLaws.EntityCase? probe = Stand(State.Placed);
      int top = probe == null ? 0 : Stages(probe) - 1;
      bool layout = BlockLaws.Signals(world, block).Layout != null;
      Drop();
      if (top <= 0)
        yield return State.Placed;
      else {
        yield return State.Unbuilt;
        if (top / 2 > 0)
          yield return State.Mid;
        yield return State.Built;
      }
      bool doors = Stand(State.Open) != null;
      Drop();
      if (doors)
        yield return State.Open;
      if (layout)
        yield return State.Formed;
    }

    private static int Stages(BlockLaws.EntityCase step) =>
      step.Entity?.GetBehavior<ExRightClickConstructable>()?.Construction.Stages.Length
      ?? 0;

    private BlockLaws.EntityCase? Stand(State state) {
      BlockPos site = sites.Next();
      BlockLaws.EntityCase? step;
      try {
        if (state == State.Formed)
          step = MultiblockLaw.Formed(world, block, site, registered, null);
        else {
          step = InteractionLaw.StandUp(world, block, site, solid, null, null);
          if (
            step?.Entity?.GetBehavior<ExRightClickConstructable>() is { } built
            && state is State.Mid or State.Built or State.Open
          ) {
            int top = built.Construction.Stages.Length - 1;
            StructureBreaks.Pay(
              world,
              site,
              block,
              built,
              state == State.Mid ? top / 2 : top,
              StructureBreaks.Payment.CreativeWithCtrl,
              [],
              (stage, payer) =>
                StageSoundLaw.Click(world, step, built, stage, payer)
            );
          }
        }
        if (state == State.Open && step != null && !OpenDoors(step))
          step = null;
      } catch (Exception) {
        step = null;
      }
      if (step == null) {
        world.Free(site, InteractionLaw.SiteReach);
        return null;
      }
      _stood = new Stood(step, [], site, []);
      return step;
    }

    // Clicks each door control once with an empty hand; false where the machine has none.
    private bool OpenDoors(BlockLaws.EntityCase step) {
      var clicked = new HashSet<string>(StringComparer.Ordinal);
      foreach (BlockPos cell in InteractionLaw.Cells(world, step))
        foreach (BlockSelection aim in InteractionLaw.Aimed(world, cell))
          if (
            aim.SelectionBoxId is { } id
            && id.Contains("door", StringComparison.Ordinal)
            && clicked.Add(id)
          ) {
            InteractionLaw.Equip(
              world,
              player,
              new(new Vec3i(), InteractionLaw.Keys.None, null, 0, id)
            );
            Use(aim);
            InteractionLaw.Unequip(player);
          }
      return clicked.Count > 0;
    }

    private Stood? Current(State state) {
      if (_stood is { Cells.Length: > 0 })
        return _stood;
      BlockLaws.EntityCase? standing = Stand(state);
      if (standing is not { } step)
        return null;
      BlockPos[] cells =
        state == State.Formed
          ?
          [
            .. MultiblockLaw
              .FormedCells(world, step)
              .Concat(InteractionLaw.Cells(world, step))
              .Distinct()
              .Where(c =>
                c.Equals(step.At)
                || world.GetBlock(c) is BlockStructureFiller
                || IsMachine(world.GetBlock(c))
              ),
          ]
          : InteractionLaw.Cells(world, step);
      BlockEntity[] entities =
      [
        .. cells.Select(world.GetBlockEntity).OfType<BlockEntity>(),
      ];
      ClientTwin[] twins = [];
      try {
        twins = ClientTwin.Stand(world, entities);
      } catch (Exception) {
        unread.Add(block.Code.ToString());
      }
      return _stood = _stood! with { Cells = cells, Twins = twins };
    }

    private void Drop() {
      if (_stood == null)
        return;
      foreach (ClientTwin twin in _stood.Twins)
        world.ReleaseClientTwin(twin.Twin);
      world.Free(_stood.Site, InteractionLaw.SiteReach);
      _stood = null;
    }

    // Puts what a client click wrote on the twins back to the server's tree; a new twin costs
    // a hundred times as much.
    private void Reread(Stood stood) {
      foreach (ClientTwin twin in stood.Twins) {
        var tree = new TreeAttribute();
        twin.Server.ToTreeAttributes(tree);
        twin.Twin.FromTreeAttributes(tree, world.ClientApi.World);
      }
    }

    private string Where(Stood stood, BlockPos cell) =>
      BlockLaws.CellName(
        new Vec3i(
          cell.X - stood.Step.At.X,
          cell.Y - stood.Step.At.Y,
          cell.Z - stood.Step.At.Z
        )
      );

    private List<(InteractionLaw.Click, string, string)> Clicks(
      Stood stood,
      bool open
    ) {
      InteractionLaw.Click[] helped = InteractionLaw.Clicks(
        world,
        player.Player,
        stood.Step,
        null,
        stood.Cells
      );
      var clicks = new List<(InteractionLaw.Click, string, string)>();
      foreach (BlockPos cell in Distinct(stood)) {
        var offset = new Vec3i(
          cell.X - stood.Step.At.X,
          cell.Y - stood.Step.At.Y,
          cell.Z - stood.Step.At.Z
        );
        InteractionLaw.Click[] held =
        [
          new(offset, InteractionLaw.Keys.None, null, 0, null),
          .. helped
            .Where(c => c.Item != null && c.Offset.Equals(offset))
            .OrderBy(c => c.Item!.Code.ToString(), StringComparer.Ordinal)
            .DistinctBy(c => Family(c.Item!)),
          .. (open ? extras.Concat(opened) : extras).Select(
            e => new InteractionLaw.Click(
              offset,
              InteractionLaw.Keys.None,
              e,
              1,
              null
            )
          ),
        ];
        foreach (BlockSelection aim in InteractionLaw.Aimed(world, cell))
          foreach (InteractionLaw.Click hand in held)
            foreach (InteractionLaw.Keys keys in AllKeys)
              clicks.Add(
                (
                  hand with {
                    Keys = keys,
                    Control = aim.SelectionBoxId,
                    Aim = aim,
                  },
                  Where(stood, cell),
                  aim.SelectionBoxId ?? "body"
                )
              );
      }
      return clicks;
    }

    private BlockPos[] Distinct(Stood stood) {
      if (everyCell)
        return stood.Cells;
      if (!byControls)
        return [.. stood.Cells.DistinctBy(Shape)];
      var seen = new HashSet<(Block, string)>();
      return
      [
        .. stood.Cells.Where(c =>
          Boxes(c)
            .Count(b =>
              seen.Add((world.GetBlock(c), (b as CuboidfWithId)?.Id ?? ""))
            ) > 0
        ),
      ];
    }

    private Cuboidf[] Boxes(BlockPos cell) =>
      world.GetBlock(cell).GetSelectionBoxes(world.Accessor, cell) ?? [];

    private string Shape(BlockPos cell) =>
      string.Join(
        ' ',
        Boxes(cell)
          .Select(b =>
            string.Create(
              CultureInfo.InvariantCulture,
              $"{(b as CuboidfWithId)?.Id}:{b.X1},{b.Y1},{b.Z1},{b.X2},{b.Y2},{b.Z2}"
            )
          )
          .Prepend(world.GetBlock(cell).Code.ToString())
      );

    private static string Family(CollectibleObject item) =>
      item.Variant is { Count: > 0 } variant
        ? item.CodeWithoutParts(variant.Count)
        : item.Code.ToString();

    private static string Keyed(InteractionLaw.Click click) {
      string keys = click.Keys switch {
        InteractionLaw.Keys.None => "no key",
        InteractionLaw.Keys.Sneak => "shift",
        InteractionLaw.Keys.Ctrl => "ctrl",
        _ => "shift ctrl",
      };
      return $"{keys} | {click.Item?.Code.ToString() ?? "empty"}";
    }

    // The clicks are aimed at the first structure stood; each later one stands on a site of its own.
    private static BlockSelection Aimed(
      Stood first,
      Stood now,
      InteractionLaw.Click click
    ) {
      BlockSelection aim = click.Aim!.Clone();
      aim.Position = aim.Position.AddCopy(
        now.Step.At.X - first.Step.At.X,
        now.Step.At.Y - first.Step.At.Y,
        now.Step.At.Z - first.Step.At.Z
      );
      return aim;
    }

    private string Make(
      Stood stood,
      InteractionLaw.Click click,
      BlockSelection aim
    ) {
      BlockLaws.EntityCase step = stood.Step;
      // A flame's block reads what the player looks at, which the server traces every tick.
      if (FlameLaw.IsFlame(click.Item))
        player.LookAt(aim);
      string client = ClientAnswer(stood, click, aim);

      InteractionLaw.Equip(world, player, click);
      object[] listeners = [world.World, world.Api, world.Api.Network];
      foreach (
        object heard in listeners
          .Append(player.Player)
          .Append(player.Player.InventoryManager)
      )
        heard.ClearReceivedCalls();
      player.ServerPlayer?.ClearReceivedCalls();
      var before = InteractionLaw.Snapshot.Of(world, step, stood.Cells);
      string[] hand = Holding();
      (string server, string reached) = Use(aim);
      string refusal = Refusal();
      bool changed = before.Changed(
        world,
        player,
        step,
        stood.Cells,
        click,
        errorsCount: false
      );
      string slots = string.Join(
        ", ",
        hand.Zip(Holding())
          .Where(p => p.First != p.Second)
          .Select(p => $"{p.First} to {p.Second}")
      );
      InteractionLaw.Unequip(player);
      player.LookAway();
      if (changed || server == "placed") {
        Drop();
      } else {
        if (client.StartsWith("takes", StringComparison.Ordinal))
          Reread(stood);
        world.ForgetCalls();
      }
      return $"client {client} | server {server}{refusal} | hand "
        + $"{(slots.Length == 0 ? "kept" : slots)} | changed {(changed ? "yes" : "no")} "
        + $"| held {reached}";
    }

    private string[] Holding() =>
      [
        .. player.Hotbar.Select(s =>
          s.Itemstack is { } stack
            ? $"{stack.StackSize}x{stack.Collectible.Code}"
              + (stack.Attributes.Count > 0 ? " with attributes" : "")
            : "empty"
        ),
      ];

    private string ClientAnswer(
      Stood stood,
      InteractionLaw.Click click,
      BlockSelection aim
    ) {
      if (stood.Twins.Length == 0 && stood.Step.Block.EntityClass != null)
        return "?";
      IClientWorldAccessor side = world.ClientApi.World;
      InteractionLaw.Equip(world, player, click);
      world.ClientApi.ClearReceivedCalls();
      string answer;
      int windows = Windows(stood);
      try {
        Block clicked = side.BlockAccessor.GetBlock(aim.Position);
        if (ClientClick.PlacesFirst(side, player.Player, aim, out _))
          answer = "placed";
        else
          answer = clicked.OnBlockInteractStart(side, player.Player, aim)
            ? "takes"
            : "passes";
        string[] codes =
        [
          .. world
            .ClientApi.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == "TriggerIngameError")
            .Select(c => (string)c.GetArguments()[1]!)
            .Distinct(),
        ];
        if (codes.Length > 0)
          answer += $" [{string.Join(", ", codes)}]";
      } catch (Exception) when (Windows(stood) > windows) {
        // Building the dialog throws without a screen, at the font library or in the dialog.
        answer = "opens a window";
      } catch (Exception) {
        unread.Add(block.Code.ToString());
        answer = "?";
      }
      InteractionLaw.Unequip(player);
      return answer;
    }

    private static int Windows(Stood stood) =>
      stood.Twins.Sum(t =>
        (t.Twin as BlockEntityMachineStation)?.WindowToggles ?? 0
      );

    private (string Answer, string Held) Use(BlockSelection aim) {
      const float seconds = BlockLaws.EntityCase.UseSeconds;
      IPlayer by = player.Player;
      string held = "not reached";
      try {
        if (ClientClick.PlacesFirst(world.World, by, aim, out _))
          return ("placed", held);
        Block clicked = world.GetBlock(aim.Position);
        if (clicked.OnBlockInteractStart(world.World, by, aim)) {
          clicked.OnBlockInteractStep(seconds, world.World, by, aim);
          clicked.OnBlockInteractStop(seconds, world.World, by, aim);
          return ("takes", held);
        }
        held = "reached";
        ItemSlot slot = by.InventoryManager.ActiveHotbarSlot;
        if (slot?.Itemstack?.Collectible is not { } item)
          return ("passes", held);
        var handling = EnumHandHandling.NotHandled;
        item.OnHeldInteractStart(
          slot,
          player.Entity,
          aim,
          null,
          true,
          ref handling
        );
        if (handling == EnumHandHandling.NotHandled)
          return ("passes", held);
        if (slot.Itemstack?.Collectible is { } now) {
          now.OnHeldInteractStep(seconds, slot, player.Entity, aim, null);
          now.OnHeldInteractStop(seconds, slot, player.Entity, aim, null);
        }
        return ("passes", "took");
      } catch (Exception e) {
        return ($"threw {e.GetType().Name}", held);
      }
    }

    private string Refusal() {
      string[] refused =
      [
        .. new object?[] { player.Player, player.ServerPlayer }
          .OfType<object>()
          .Distinct()
          .SelectMany(p => p.ReceivedCalls())
          .Where(c => c.GetMethodInfo().Name == "SendIngameError")
          .Select(c => c.GetArguments())
          .Select(a =>
            string.Join(
              " ",
              ((a.Length > 2 ? a[2] as object[] : null) ?? [])
                .Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))
                .Prepend((string)a[0]!)
            )
          )
          .Distinct(),
      ];
      return refused.Length == 0 ? "" : $" [{string.Join(", ", refused)}]";
    }
  }
}
