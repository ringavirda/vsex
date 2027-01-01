using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// One block entity as a server running the published mods saved it. <see cref="From"/> names the
/// recorded world and the cell; <see cref="Tree"/> is the saved tree in base64, its own position
/// zero and a position it holds the offset from it; <see cref="Ids"/> maps each stack's class and
/// recorded id (<c>Item 1366</c>) to a code; <see cref="Moves"/> maps each key a load and a save
/// change to <c>old -&gt; new</c>, <c>none</c> for a key that is absent or at its zero value.
/// </summary>
internal sealed record RecordedCell(
  string From,
  string Block,
  string SavedKey,
  string Tree,
  Dictionary<string, string> Ids,
  Dictionary<string, string>? Moves
);

/// <summary>
/// The recorded cells of a mod, under its <c>tests/Data/recorded</c>, and one world of the loaded
/// line to load them in, each at a place of its own.
/// </summary>
internal sealed class RecordedCells : IDisposable {
  /// <summary>The hour of the game the recorded worlds were saved at, rounded up.</summary>
  private const double SavedAtHours = 875;

  private const int Apart = 64;

  /// <summary>The harness's own line for a class registered under two names, as ppex's pipes are;
  /// the game writes none.</summary>
  private const string HarnessAliasWarning = "names entity class";

  private static readonly string[] Positions = ["pos", "c", "ctrl"];

  /// <summary>The keys a load and a save may change, and why.</summary>
  private static readonly Dictionary<string, string> Meant = new() {
    ["/pm_lastHours"] =
      "a machine that works only while loaded keeps no hour of its last work",
    ["/possibleOrientations"] =
      "a list of strings, no more its JSON text in a string",
    ["/intakeCrowded"] =
      "read from the cells around, and the cell stands alone",
    ["/intakeHasWater"] =
      "read from the cells around, and the cell stands alone",
    ["/wildcards/metal"] =
      "a machine that recorded no metal gives back iron when broken",
    ["/wildcards/wood"] =
      "a machine that recorded no wood gives back oak when broken",
    ["/turnDirFromFacing"] =
      "the network that turns the port finds it again at each load",
    ["/lastStatus"] = "worked out from the stove's state",
    ["/blastHeld"] = "a new key: a bath that was refining is held by the blast",
  };

  private int _placed;

  /// <summary>The world the cells load in: the loaded line, the saved class names of
  /// <see cref="SaveRegistry"/>, the pipe network and vanilla's mechanical power.</summary>
  public TestWorld World { get; } = LoadedLine.Load(LoadedLine.Mods);

  public RecordedCells() {
    SaveRegistry.Instance.Wire(World);
    World.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var power = new MechanicalPowerMod();
    World.Mods.Register(power);
    power.Start(World.Api);
    World.AdvanceHours(SavedAtHours - World.Calendar.TotalHours);
  }

  /// <summary>The cells of <paramref name="mod"/>'s <c>tests/Data/recorded/&lt;file&gt;.json</c>, by
  /// <see cref="RecordedCell.From"/>.</summary>
  public static IReadOnlyDictionary<string, RecordedCell> Of(
    string mod,
    string file = "cells"
  ) =>
    JsonSerializer
      .Deserialize<RecordedCell[]>(
        File.ReadAllText(
          Path.Combine(ModTree.Data(mod, "recorded"), file + ".json")
        ),
        new JsonSerializerOptions {
          PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        }
      )!
      .ToDictionary(c => c.From);

  /// <summary>
  /// Loads <paramref name="cell"/> in the game's order and saves it again. Fails when the load
  /// writes a warning or an error, a stack's code is not loaded, or the saved tree differs from the
  /// recorded one by anything but <see cref="RecordedCell.Moves"/>.
  /// </summary>
  /// <returns>The loaded block entity.</returns>
  public BlockEntity Hold(RecordedCell cell) {
    TreeAttribute tree = Place(cell);
    SortedDictionary<string, string> recorded = Flat(tree);
    World.Log.Clear();
    BlockEntity be = Load(cell, tree);

    Assert.Equal(
      "",
      string.Join(
        "\n",
        World.Log.Errors.Concat(
          World.Log.Warnings.Where(w => !w.Contains(HarnessAliasWarning))
        )
      )
    );
    var saved = new TreeAttribute();
    be.ToTreeAttributes(saved);
    Assert.Empty((cell.Moves ?? []).Keys.Except(Meant.Keys));
    string expected = Lines(cell.Moves ?? []);
    string moved = Lines(Moves(recorded, Flat(saved)));
    Assert.True(
      expected == moved,
      $"{cell.From} moves\n{moved}\ninstead of\n{expected}"
    );
    return be;
  }

  /// <summary>Loads <paramref name="cell"/> at the place its tree holds.</summary>
  public BlockEntity Load(RecordedCell cell, TreeAttribute tree) {
    Block? block = World.World.GetBlock(new AssetLocation(cell.Block));
    Assert.True(block != null, $"{cell.Block} is not loaded");
    return SaveGoldens.Load(
      new SaveGolden(
        cell.Block,
        cell.SavedKey,
        Convert.ToBase64String(tree.ToBytes())
      ),
      World,
      block!
    );
  }

  /// <summary>The tree of <paramref name="cell"/> at the next free place of the world, its stacks
  /// under the world's own ids.</summary>
  public TreeAttribute Place(RecordedCell cell) {
    var tree = TreeAttribute.CreateFromBytes(
      Convert.FromBase64String(cell.Tree)
    );
    var at = new BlockPos(Apart * ++_placed, 100, 0);
    foreach (string position in Positions)
      foreach (bool upper in new[] { false, true })
        foreach (EnumAxis axis in Enum.GetValues<EnumAxis>()) {
          string letter = upper ? axis.ToString() : axis.ToString().ToLower();
          if (tree.HasAttribute(position + letter))
            tree.SetInt(
              position + letter,
              tree.GetInt(position + letter) + at[(int)axis]
            );
        }
    foreach (ItemStack stack in Stacks(tree))
      stack.Id = IdHere(stack, cell.Ids);
    return tree;
  }

  private int IdHere(ItemStack stack, Dictionary<string, string> ids) {
    var code = new AssetLocation(ids[$"{stack.Class} {stack.Id}"]);
    if (stack.Class == EnumItemClass.Item)
      return (World.GetItem(code) ?? World.RegisterItem(code.ToString())).Id;
    return BlockOf(code).Id;
  }

  /// <summary>The world's block <paramref name="code"/>, a plain one registered under the next free
  /// id when none is loaded.</summary>
  public Block BlockOf(AssetLocation code) {
    if (World.World.GetBlock(code) is { } loaded)
      return loaded;
    Block block = TestBlocks.Configure(
      new Block(),
      code.ToString(),
      World.World.Blocks.Max(b => b?.Id ?? 0) + 1
    );
    World.Register(block);
    return block;
  }

  private static IEnumerable<ItemStack> Stacks(IAttribute attribute) =>
    attribute switch {
      ItemstackAttribute { value: { } stack } =>
      [
        stack,
        .. Stacks((IAttribute)stack.Attributes),
      ],
      ITreeAttribute tree => tree.SelectMany(p => Stacks(p.Value)),
      TreeArrayAttribute trees => trees.value.SelectMany(Stacks),
      _ => [],
    };

  /// <summary>Every value of <paramref name="tree"/> by its path, a stack as its size and code with
  /// its attributes below it and bytes as the text they hold; a zero, an empty and a false value are left out, and the number of the
  /// cell's network, which each run gives anew.</summary>
  private SortedDictionary<string, string> Flat(ITreeAttribute tree) {
    var flat = new SortedDictionary<string, string>(StringComparer.Ordinal);
    Add("", (IAttribute)tree);
    flat.Remove("/networkid");
    return flat;

    void Add(string path, IAttribute? value) {
      switch (value) {
        case ItemstackAttribute { value: { } stack }:
          CollectibleObject? held =
            stack.Class == EnumItemClass.Item
              ? World.GetItem(stack.Id)
              : World.World.GetBlock(stack.Id);
          flat[path] = $"{stack.StackSize} {held?.Code}";
          Add(path, (IAttribute)stack.Attributes);
          break;
        case ITreeAttribute below:
          foreach (var (key, one) in below)
            Add($"{path}/{key}", one);
          break;
        case TreeArrayAttribute { value: { } trees }:
          for (int i = 0; i < trees.Length; i++)
            Add($"{path}[{i}]", trees[i]);
          break;
        case ByteArrayAttribute { value: { Length: > 0 } bytes }:
          flat[path] = OneLine($"\"{Encoding.UTF8.GetString(bytes)}\"");
          break;
        case null:
        case ItemstackAttribute:
        case ByteArrayAttribute:
          break;
        default:
          string text = OneLine(value.ToJsonToken());
          if (text is not ("0" or "false" or "\"\"" or "[]" or ""))
            flat[path] = text;
          break;
      }
    }
  }

  private static string OneLine(string text) =>
    Regex.Replace(text, @"\s+", " ");

  private static Dictionary<string, string> Moves(
    IDictionary<string, string> old,
    IDictionary<string, string> now
  ) =>
    old
      .Keys.Union(now.Keys)
      .Select(key =>
        (
          Key: key,
          Old: old.TryGetValue(key, out string? was) ? was : "none",
          New: now.TryGetValue(key, out string? isNow) ? isNow : "none"
        )
      )
      .Where(m => m.Old != m.New)
      .ToDictionary(m => m.Key, m => $"{m.Old} -> {m.New}");

  private static string Lines(Dictionary<string, string> moves) =>
    string.Join(
      "\n",
      moves
        .OrderBy(m => m.Key, StringComparer.Ordinal)
        .Select(m => $"{m.Key}: {m.Value}")
    );

  public void Dispose() => World.Dispose();
}
