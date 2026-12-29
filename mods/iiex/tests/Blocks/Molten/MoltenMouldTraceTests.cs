using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// One script of pours, ticks, take-outs, reloads and schematic mappings against a cast-iron mold,
/// a shank ladle, standing and carried, and the two-man ladle, their traces spelled out. A line is the step and its answer, what the mold holds (stack instance, code,
/// units+slag, stamped temperature and cooling rate), the dirty marks with those that redraw, and the saved tree.
/// </summary>
[Collection("MetalRegistry")] // MoltenMetal.SlagCode reads the process-wide registry
public class MoltenMouldTraceTests {
  public MoltenMouldTraceTests() => MetalRegistry.Clear();

  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";
  private const string Slag = "game:ingot-slag";

  private abstract class MouldTrace {
    protected readonly TestWorld World = new();
    private readonly StringBuilder _lines = new();
    private readonly List<ItemStack> _seen = [];
    private int _dirty;
    private int _redrawn;

    internal IWorldAccessor Accessor => World.World;

    internal void ExpectLostStack() =>
      World.Log.Expect(EnumLogType.Warning, "Cannot fix itemstack mapping");

    internal string Text => _lines.ToString();

    protected MouldTrace() {
      World.RegisterItem(Iron, 1500f);
      World.RegisterItem(Copper, 1084f);
      World.RegisterItem(Slag, 720f);
      World.RegisterItem("game:metalbit-iron");
      World.RegisterItem("game:metalbit-copper");
      World.RegisterItem("game:metalbit-slag");
      World
        .Accessor.When(a => a.MarkBlockEntityDirty(Arg.Any<BlockPos>()))
        .Do(_ => _dirty++);
      World
        .Accessor.When(a =>
          a.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<IPlayer>())
        )
        .Do(_ => _redrawn++);
    }

    internal ItemStack Metal(string code, float temperature) =>
      MoltenMetal.CreateStack(World.World, code, temperature)!;

    protected abstract string State();

    internal void Step(string label, Func<object?> act) {
      _dirty = _redrawn = 0;
      object? answer = act();
      int dirty = _dirty;
      int redrawn = _redrawn;
      _lines.Append(
        $"{label}{(answer == null ? "" : $" = {Word(answer)}")} | {State()} | {dirty}/{redrawn}\n"
      );
    }

    internal void Do(string label, Action act) =>
      Step(
        label,
        () => {
          act();
          return null;
        }
      );

    internal static string Word(object? value) =>
      Convert.ToString(value, CultureInfo.InvariantCulture)!;

    private static string Short(AssetLocation code) =>
      code.Path.Replace("ingot-", "").Replace("metalbit-", "bit-");

    /// <summary>A stack as the order it was first seen in, its code, and its stamped heat.</summary>
    protected string Stack(ItemStack? stack) {
      if (stack == null)
        return "-";
      int index = _seen.FindIndex(s => ReferenceEquals(s, stack));
      if (index < 0) {
        index = _seen.Count;
        _seen.Add(stack);
      }
      return $"#{index} {Described(stack)}";
    }

    protected static string Described(ItemStack? stack) {
      if (stack == null)
        return "null";
      if (stack.Collectible == null)
        return "unresolved";
      var text = new StringBuilder(Short(stack.Collectible.Code));
      if (stack.Attributes["temperature"] is ITreeAttribute heat)
        text.Append(
          $" {Word(heat.GetFloat("temperature"))}/{Word(heat.GetFloat("cooldownSpeed"))}"
        );
      if (stack.Attributes.HasAttribute("mark"))
        text.Append(" marked");
      return text.ToString();
    }

    protected string Saved(ITreeAttribute tree, params string[] keys) =>
      string.Join(
        " ",
        keys.Where(tree.HasAttribute)
          .Select(key => {
            object? value = tree[key].GetValue();
            string word = value switch {
              null => "null",
              ItemStack stack => Described(Resolved(stack)),
              _ => Word(value),
            };
            return $"{key}={word}";
          })
      );

    private ItemStack Resolved(ItemStack stack) {
      stack.ResolveBlockOrItem(World.World);
      return stack;
    }

    internal IEnumerable<string> Handed(IEnumerable<ItemStack> stacks) =>
      stacks.Select(s => $"{s.StackSize} {Short(s.Collectible.Code)}");
  }

  private sealed class CastTrace : MouldTrace {
    private readonly Block _block;

    internal BlockEntityCastMold Mold { get; private set; }

    internal CastTrace() {
      World.RegisterItem("game:ingot-gone");
      JToken attributes = BlockCastMold.Definitions("iiex").Single().ToJson()[
        "attributesByType"
      ]!["casting-mold-ingot"]!;
      _block = TestBlocks.Configure(
        new BlockCastMold(),
        "iiex:casting-mold-ingot",
        920,
        ("tooltype", "ingot")
      );
      _block.Attributes = new JsonObject(attributes);
      Mold = Place();
    }

    private BlockEntityCastMold Place() {
      var be = new BlockEntityCastMold {
        Pos = new BlockPos(0, 0, 0),
        Block = _block,
      };
      World.Place(be.Pos, _block, be);
      World.Attach(be);
      be.Initialize(World.Api);
      return be;
    }

    internal TreeAttribute Tree() {
      var tree = new TreeAttribute();
      Mold.ToTreeAttributes(tree);
      return tree;
    }

    protected override string State() =>
      $"{Stack(Mold.MetalContent)} {Mold.CurrentUnitAmount}/{Mold.MaxUnitAmount}"
      + (Mold.IsFull ? " full" : "")
      + (Mold.IsHardened ? " hard" : "")
      + $" | {Saved(Tree(), "contents", "fillLevel", "moldTemp")}";

    internal void Pour(string label, ItemStack metal, int units, float temp) =>
      Step(
        $"pour {units} {label} {Word(temp)}",
        () => {
          int left = units;
          Mold.ReceiveLiquidMetal(metal, ref left, temp);
          return left;
        }
      );

    internal void Tick(double hours) =>
      Do(
        $"tick {Word(hours)}",
        () => {
          World.AdvanceHours(hours);
          ReflectionHelpers.Invoke(Mold, "OnServerTick");
        }
      );

    internal void Load(string label, ITreeAttribute tree) {
      Mold = Place();
      Do(label, () => Mold.FromTreeAttributes(tree, World.World));
    }
  }

  private sealed class ShankTrace : MouldTrace {
    private readonly BlockShankLadle _block;

    internal BlockEntityShankLadle Ladle { get; private set; }

    internal ShankTrace() {
      World.RegisterItem("game:ingot-gone");
      World.RegisterItem("game:metalbit-gone");
      CinderMetal.Register(World);
      _block = TestBlocks.Configure(
        new BlockShankLadle(),
        "iiex:molten-shankladle-riveted-dried-n",
        930,
        ("construction", "riveted"),
        ("daub", "dried"),
        ("side", "n")
      );
      World.Register(_block);
      Ladle = Place();
    }

    private BlockEntityShankLadle Place() {
      var be = new BlockEntityShankLadle {
        Pos = new BlockPos(0, 0, 0),
        Block = _block,
      };
      World.Place(be.Pos, _block, be);
      World.Attach(be);
      be.Initialize(World.Api);
      return be;
    }

    internal TreeAttribute Tree() {
      var tree = new TreeAttribute();
      Ladle.ToTreeAttributes(tree);
      return tree;
    }

    private string Contents(ITreeAttribute tree) =>
      Saved(
        tree,
        "contents",
        "currentUnitAmount",
        BlockEntityShankLadle.SlagKey,
        LadleCover.Key
      );

    protected override string State() =>
      $"{Stack(Ladle.MetalContent)} {Ladle.CurrentUnitAmount}+{Ladle.SlagUnits}"
      + $"/{Ladle.MaxUnitAmount}"
      + (Ladle.Cover == null ? "" : $" under {Ladle.Cover}")
      + (Ladle.IsFull ? " full" : "")
      + (Ladle.IsHardened ? " hard" : "")
      + (Ladle.SurfaceLiquid ? " liquid" : "")
      + $" glow {Ladle.LitGlow} | {Contents(Tree())}";

    internal void Pour(string label, ItemStack metal, int units, float temp) =>
      Step(
        $"pour {units} {label} {Word(temp)}",
        () => {
          int left = units;
          Ladle.BeginFill(new Vec3d(0.5, 0.5, 0.5));
          Ladle.ReceiveLiquidMetal(metal, ref left, temp);
          return left;
        }
      );

    internal void Tick(double hours) =>
      Do(
        $"tick {Word(hours)}",
        () => {
          World.AdvanceHours(hours);
          ReflectionHelpers.Invoke(Ladle, "OnServerTick");
        }
      );

    internal void Load(string label, ITreeAttribute tree) {
      Ladle = Place();
      Do(label, () => Ladle.FromTreeAttributes(tree, World.World));
    }

    internal void Break() =>
      Step("drops", () => string.Join(", ", Handed(Ladle.GetMetalDrops())));

    internal void Chisel() =>
      Step("chisel", () => string.Join(", ", Handed(Ladle.ChiselOutAll())));

    internal void Cool(double hours) =>
      Do($"cool {Word(hours)}", () => World.AdvanceHours(hours));

    internal ItemStack Vessel() => new(_block);

    private string Carried(ItemStack vessel) {
      if (vessel.Attributes["blockEntityAttributes"] is not ITreeAttribute tree)
        return "empty";
      return Contents(tree);
    }

    // The vessel's own line in place of the standing ladle's.
    internal void Fill(
      string label,
      ItemStack vessel,
      ItemStack metal,
      int units
    ) =>
      Step(
        $"fill {units} {label}",
        () => {
          int taken = _block.FillHeld(World.World, vessel, metal, units);
          return $"{taken} [{Carried(vessel)}]";
        }
      );

    internal void SetDown(string label, ItemStack vessel) {
      World.Log.Expect(EnumLogType.Error, "structurefiller");
      Ladle = Place();
      Do(label, () => _block.OnBlockPlaced(World.World, Ladle.Pos, vessel));
    }
  }

  private sealed class LadleTrace : MouldTrace {
    private readonly Block _block;

    internal BlockEntityLadle Ladle { get; private set; }

    internal BlockEntityMoltenCanalStart Start { get; }

    internal LadleTrace() {
      World.RegisterItem("game:ingot-gone");
      _block = TestBlocks.Configure(new Block(), "iiex:molten-ladle-n", 940);
      World.Register(_block);
      Ladle = Place();
      Start = new BlockEntityMoltenCanalStart {
        Block = TestBlocks.Configure(
          new Block(),
          "iiex:moltencanalstart-ns",
          941,
          ("type", "start"),
          ("orientation", "ns")
        ),
      };
      World.Place(Ladle.Pos.DownCopy(), Start.Block, Start);
      World.Attach(Start);
    }

    private BlockEntityLadle Place() {
      var be = new BlockEntityLadle {
        Pos = new BlockPos(0, 4, 0),
        Block = _block,
      };
      World.Attach(be);
      RccFake.Complete(be);
      return be;
    }

    internal TreeAttribute Tree() {
      var tree = new TreeAttribute();
      Ladle.ToTreeAttributes(tree);
      return tree;
    }

    protected override string State() =>
      $"{Stack(Ladle.Metal)} {Ladle.Units}+{Ladle.Held - Ladle.Units} at {Word(Ladle.Temperature)}/{Word(Ladle.CooldownSpeed)}"
      + (Ladle.Cover == null ? "" : $" under {Ladle.Cover}")
      + (Ladle.StopperOpen ? " open" : "")
      + (Ladle.SlagOnTop ? " slagtop" : "")
      + (Ladle.IsLiquid ? " liquid" : "")
      + (Ladle.TooColdToPour ? " cold" : "")
      + (Ladle.IsSet ? " set" : "")
      + $" glow {Ladle.LitGlow}"
      + $" start {Start.CellAmount} {(Start.CellMetalType.Length == 0 ? "-" : Start.CellMetalType["game:ingot-".Length..])}"
      + $" | {Saved(Tree(), "content", "contentUnits", BlockEntityLadle.SlagKey, LadleCover.Key, "bathLevel")}";

    internal void Receive(ItemStack metal, int units, float temperature) =>
      Step(
        $"receive {units} {Described(metal).Split(' ')[0]} {Word(temperature)}",
        () => Ladle.Receive(metal, units, temperature)
      );

    internal void Tick() =>
      Do("tick", () => ReflectionHelpers.Invoke(Ladle, "OnServerTick"));

    internal void Cool(double hours) =>
      Do($"cool {Word(hours)}", () => World.AdvanceHours(hours));

    internal void Pour() => Step("pour", () => Ladle.Pour(1f));

    internal void EmptyStart() =>
      Do("empty start", () => Start.DrainMetal(100000));

    internal void Load(string label, ITreeAttribute tree) {
      Ladle = Place();
      Do(label, () => Ladle.FromTreeAttributes(tree, World.World));
    }

    internal void Break() =>
      Step("drops", () => string.Join(", ", Handed(Ladle.BreakRecovery())));

    internal void Chisel() =>
      Step("chisel", () => string.Join(", ", Handed(Ladle.ChiselOutAll())));

    internal void Cover() {
      TestPlayer player = World.Player();
      player.GameMode = EnumGameMode.Survival;
      player.Hold(new ItemStack(World.RegisterItem("game:charcoal"), 5));
      Step("cover", () => Ladle.TryCover(player.Player));
    }
  }

  private sealed class TapTrace : MouldTrace {
    private readonly BlockShankLadle _ladle;

    internal BlockEntityMoltenCanalTap Tap { get; private set; }

    internal TapTrace() {
      World.RegisterItem("game:ingot-gone");
      World.Filler.EntityClass = "StructureFiller";
      World.RegisterBlockEntityFactory(
        "StructureFiller",
        () => new BlockEntityStructureFiller()
      );
      World.Register(World.Filler);
      _ladle = TestBlocks.Configure(
        new BlockShankLadle(),
        "iiex:molten-shankladle-riveted-dried-n",
        950,
        ("construction", "riveted"),
        ("daub", "dried"),
        ("side", "n")
      );
      World.Register(_ladle);
      Tap = Place();
    }

    private BlockEntityMoltenCanalTap Place() {
      var be = new BlockEntityMoltenCanalTap {
        Pos = new BlockPos(0, 0, 0),
        Block = TestBlocks.Configure(
          new Block(),
          "iiex:moltencanaltap-ns",
          3,
          ("type", "tap"),
          ("orientation", "ns")
        ),
      };
      World.Attach(be);
      return be;
    }

    internal ItemStack Vessel(
      ItemStack? metal = null,
      int units = 0,
      int slag = 0,
      string? cover = null
    ) {
      var stack = new ItemStack(_ladle);
      BlockShankLadle.Store(stack, metal, units, slag, cover);
      return stack;
    }

    internal ItemStack Mold() {
      var block = TestBlocks.Configure(new Block(), "iiex:toolmold-anvil", 60);
      block.Attributes = new JsonObject(
        JToken.Parse("{ \"requiredUnits\": 100 }")
      );
      World.Register(block);
      return new ItemStack(block);
    }

    internal TreeAttribute Tree() {
      var tree = new TreeAttribute();
      Tap.ToTreeAttributes(tree);
      return tree;
    }

    protected override string State() =>
      (
        Tap.IsLadle
          ? $"ladle {Stack(Tap.LadleMetalContent)} {Tap.LadleCurrentUnits}+{Tap.LadleSlagUnits}/{Tap.LadleMaxUnits}"
            + (Tap.LadleCoverFuel == null ? "" : $" under {Tap.LadleCoverFuel}")
        : Tap.IsMold
          ? $"mold {Stack(Tap.MoldMetalContent)} {Tap.MoldCurrentUnits}+{Tap.MoldSlagUnits}/{Tap.MoldMaxUnits}"
        : "bare"
      )
      + $" cell {Tap.CellAmount}"
      + (Tap.IsOpenMold ? " open" : "")
      + (Tap.IsRuined ? " ruined" : "")
      + (Tap.SurfaceLiquid ? " liquid" : "")
      + " | "
      + Saved(
        Tree(),
        "isLadle",
        "ladleCode",
        "ladleContents",
        "ladleCurrentUnits",
        "ladleSlagUnits",
        "ladleMaxUnits",
        "ladleCover",
        "isMold",
        "moldStack",
        "moldContents",
        "moldCurrentUnits",
        "moldMaxUnits",
        "moldSlagUnits"
      );

    /// <summary>Replaces what the tap's own cell holds and runs one server tick.</summary>
    internal void Run(string metal, int units, float temperature) {
      Tap.DrainMetal(1000);
      Step(
        $"run {units} {metal["game:ingot-".Length..]} {Word(temperature)}",
        () => {
          Tap.PushMetalRaw(units, metal, temperature, World.World);
          Tick();
          return null;
        }
      );
    }

    internal void Tick() => ReflectionHelpers.Invoke(Tap, "OnServerTick", 1f);

    internal void Cool(double hours) =>
      Do($"cool {Word(hours)}", () => World.AdvanceHours(hours));

    internal void Load(string label, ITreeAttribute tree) {
      Tap = Place();
      Do(label, () => Tap.FromTreeAttributes(tree, World.World));
    }

    internal string Carried(ItemStack vessel, params string[] keys) {
      if (vessel.Attributes["blockEntityAttributes"] is not ITreeAttribute tree)
        return "empty";
      return Saved(tree, keys);
    }
  }

  private static void Same(string expected, string actual) =>
    Assert.True(
      expected.ReplaceLineEndings("\n").Trim() == actual.Trim(),
      $"the trace is now:\n{actual}"
    );

  // Maps every item id to the code it stored, the metal's own swapped for one the world lacks when asked.
  private static void Remap(
    BlockEntity be,
    IWorldAccessor world,
    bool lose,
    List<string> stored
  ) {
    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    be.OnStoreCollectibleMappings(blocks, items);
    stored.AddRange(
      blocks.Values.Concat(items.Values).Select(c => c.Path).Order()
    );
    if (lose)
      foreach (int id in items.Keys.ToArray())
        items[id] = new AssetLocation("game:ingot-nowhere");
    be.OnLoadCollectibleMappings(world, blocks, items, 0, false);
  }

  // Fails when the poured stack's own attributes are lost, when a pour takes the mean, or when a key of the saved
  // tree is renamed or left out at null.
  [Fact]
  public void A_cast_mold_keeps_its_trace() {
    var t = new CastTrace();
    ItemStack iron = t.Metal(Iron, 1600f);
    iron.Attributes.SetBool("mark", true);
    ItemStack other = t.Metal(Iron, 1600f);

    t.Do("place nothing", () => { });
    t.Pour("iron", iron, 20, 1600f);
    t.Tick(0.05);
    t.Pour("iron", iron, 30, 1400f);
    t.Pour("copper", t.Metal(Copper, 1200f), 10, 1200f);
    t.Pour("unmarked iron", other, 10, 1500f);
    t.Load("reload", t.Tree());
    t.Pour("iron", iron, 10, 1500f);
    t.Step("take out hot", () => t.Mold.TryTakeOut(Substitute.For<IPlayer>()));
    t.Step("drops", () => string.Join(" ", t.Handed(t.Mold.GetMetalDrops())));
    t.Pour("iron", iron, 500, 1500f);
    t.Pour("iron", iron, 5, 1900f);
    t.Tick(5);
    t.Step("drops", () => string.Join(" ", t.Handed(t.Mold.GetMetalDrops())));
    var full = t.Tree();
    t.Step("take out", () => t.Mold.TryTakeOut(Substitute.For<IPlayer>()));
    t.Load("reload full", full);
    var stored = new List<string>();
    t.Do("mapped", () => Remap(t.Mold, t.Accessor, false, stored));
    t.ExpectLostStack();
    t.Do("mapped away", () => Remap(t.Mold, t.Accessor, true, stored));
    t.Load("reload part", PartFilled(t, iron));
    t.Do("mapped away", () => Remap(t.Mold, t.Accessor, true, stored));
    t.Pour("iron", iron, 10, 1500f);

    var block = new ItemStack(t.Mold.Block);
    MoltenContents.Write(
      block,
      MoltenContents.MoldUnitsKey,
      t.Metal(Iron, 1300f),
      40
    );
    t.Load("reload empty", new TreeAttribute());
    t.Do("placed filled", () => t.Mold.OnBlockPlaced(block));
    t.Do("stored " + string.Join(",", stored), () => { });

    Same(CastLines, t.Text);
  }

  private static TreeAttribute PartFilled(CastTrace t, ItemStack iron) {
    var tree = t.Tree();
    ItemStack content = iron.Clone();
    tree.SetItemstack("contents", content);
    tree.SetInt("fillLevel", 25);
    return tree;
  }

  private const string CastLines = """
    place nothing | - 0/100 | contents=null fillLevel=0 moldTemp=0 | 0/0
    pour 20 iron 1600 = 0 | #0 iron 1600/24 marked 20/100 | contents=iron 1600/24 marked fillLevel=20 moldTemp=1120 | 1/0
    tick 0.05 | #0 iron 1590.4/24 marked 20/100 | contents=iron 1590.4/24 marked fillLevel=20 moldTemp=970 | 1/0
    pour 30 iron 1400 = 0 | #0 iron 1400/24 marked 50/100 | contents=iron 1400/24 marked fillLevel=50 moldTemp=980 | 1/0
    pour 10 copper 1200 = 10 | #0 iron 1400/24 marked 50/100 | contents=iron 1400/24 marked fillLevel=50 moldTemp=980 | 0/0
    pour 10 unmarked iron 1500 = 10 | #0 iron 1400/24 marked 50/100 | contents=iron 1400/24 marked fillLevel=50 moldTemp=980 | 0/0
    reload | #0 iron 1400/24 marked 50/100 | contents=iron 1400/24 marked fillLevel=50 moldTemp=980 | 0/0
    pour 10 iron 1500 = 0 | #0 iron 1500/24 marked 60/100 | contents=iron 1500/24 marked fillLevel=60 moldTemp=1050 | 1/0
    take out hot = True | #0 iron 1500/24 marked 60/100 | contents=iron 1500/24 marked fillLevel=60 moldTemp=1050 | 0/0
    drops = 12 bit-iron | #0 iron 1500/24 marked 60/100 | contents=iron 1500/24 marked fillLevel=60 moldTemp=1050 | 0/0
    pour 500 iron 1500 = 460 | #0 iron 1500/24 marked 100/100 full | contents=iron 1500/24 marked fillLevel=100 moldTemp=1050 | 1/0
    pour 5 iron 1900 = 5 | #0 iron 1500/24 marked 100/100 full | contents=iron 1500/24 marked fillLevel=100 moldTemp=1050 | 0/0
    tick 5 | #0 iron 600/24 marked 100/100 full | contents=iron 600/24 marked fillLevel=100 moldTemp=20 | 1/0
    drops = 20 bit-iron | #0 iron 600/24 marked 100/100 full | contents=iron 600/24 marked fillLevel=100 moldTemp=20 | 0/0
    take out = True | #0 iron 600/24 marked 100/100 full | contents=iron 600/24 marked fillLevel=100 moldTemp=20 | 0/0
    reload full | #0 iron 600/24 marked 100/100 full | contents=iron 600/24 marked fillLevel=100 moldTemp=20 | 0/0
    mapped | #0 iron 600/24 marked 100/100 full | contents=iron 600/24 marked fillLevel=100 moldTemp=20 | 0/0
    mapped away | - 100/100 full | contents=null fillLevel=100 moldTemp=20 | 0/0
    reload part | #1 iron 1600/24 marked 25/100 | contents=iron 630.39996/24 marked fillLevel=25 moldTemp=20 | 0/0
    mapped away | - 25/100 | contents=null fillLevel=25 moldTemp=20 | 0/0
    pour 10 iron 1500 = 0 | #2 iron 1500/24 marked 35/100 | contents=iron 1500/24 marked fillLevel=35 moldTemp=1050 | 1/0
    reload empty | - 0/100 | contents=null fillLevel=0 moldTemp=0 | 0/0
    placed filled | #3 iron 1300/24 40/100 | contents=iron 1300/24 fillLevel=40 moldTemp=0 | 1/0
    stored ingot-iron,ingot-iron,ingot-iron | #3 iron 1300/24 40/100 | contents=iron 1300/24 fillLevel=40 moldTemp=0 | 0/0
    """;

  // Fails when arriving metal takes the mean in a ladle with no slag or the arriving heat under slag, when the
  // cinder's code is lost with the metal's stack, or when the saved tree's null stack is left out.
  [Fact]
  public void A_shank_ladle_keeps_its_trace() {
    var t = new ShankTrace();
    t.Do("place", () => { });
    t.Pour("iron", t.Metal(Iron, 1700f), 40, 1700f);
    t.Tick(0.2);
    t.Pour("iron", t.Metal(Iron, 1700f), 40, 1550f);
    t.Pour("copper", t.Metal(Copper, 1200f), 10, 1200f);
    t.Pour("slag", t.Metal(Slag, 1500f), 30, 1500f);
    t.Pour("iron", t.Metal(Iron, 1700f), 20, 1800f);
    t.Do("cover", () => t.Ladle.Cover = LadleCover.Coke);
    t.Tick(0.1);
    t.Load("reload", t.Tree());
    t.Tick(0.1);
    var stored = new List<string>();
    t.Do("remap", () => Remap(t.Ladle, t.Accessor, false, stored));
    t.Step("stored", () => string.Join(" ", stored));
    t.Break();
    t.Chisel();
    t.Tick(40);
    t.Break();
    t.Pour("iron", t.Metal(Iron, 1700f), 10, 1700f);
    t.Tick(40);
    t.Chisel();
    t.Load("reload empty", t.Tree());

    t.Pour("slag", t.Metal(Slag, 1500f), 30, 1500f);
    t.Pour("iron", t.Metal(Iron, 1700f), 20, 1600f);
    t.Pour("iron", t.Metal(Iron, 1700f), 1000, 1650f);
    ItemStack puddled = t.Metal(CinderMetal.Code, 1500f);
    t.Ladle.MetalContent = null;
    t.Ladle.CurrentUnitAmount = 0;
    t.Ladle.SlagUnits = 0;
    t.Pour("cinder", puddled, 90, 1500f);
    t.Pour("iron on cinder", t.Metal(Iron, 1700f), 10, 1700f);
    t.Pour("slag on cinder", t.Metal(Slag, 1500f), 10, 1500f);
    t.Pour("cinder", puddled, 10, 1400f);
    t.Tick(40);
    t.Break();
    t.ExpectLostStack();
    t.Do("remap lost", () => Remap(t.Ladle, t.Accessor, true, stored));
    t.Pour("iron over lost", t.Metal(Iron, 1700f), 10, 1700f);

    ItemStack vessel = t.Vessel();
    t.Fill("iron", vessel, t.Metal(Iron, 1700f), 40);
    t.Cool(0.2);
    t.Fill("iron", vessel, t.Metal(Iron, 1550f), 40);
    t.Fill("copper", vessel, t.Metal(Copper, 1200f), 10);
    t.Fill("slag", vessel, t.Metal(Slag, 1500f), 30);
    t.Fill("iron", vessel, t.Metal(Iron, 1800f), 20);
    t.Fill("cinder", vessel, puddled, 20);
    t.Fill("iron", vessel, t.Metal(Iron, 1700f), 1000);
    t.SetDown("set down", vessel);
    ItemStack slagFirst = t.Vessel();
    t.Fill("slag", slagFirst, t.Metal(Slag, 1500f), 30);
    t.Fill("iron", slagFirst, t.Metal(Iron, 1700f), 20);
    ItemStack cindered = t.Vessel();
    t.Fill("cinder", cindered, puddled, 30);
    t.Fill("iron", cindered, t.Metal(Iron, 1700f), 10);
    t.SetDown("set down cinder", cindered);

    Same(
      """
      place | - 0+0/600 glow 0 | contents=null currentUnitAmount=0 | 0/0
      pour 40 iron 1700 = 0 | #0 iron 1700/36.128628 40+0/600 liquid glow 24 | contents=iron 1700/36.128628 currentUnitAmount=40 | 1/0
      tick 0.2 | #0 iron 1638.5813/36.128628 40+0/600 liquid glow 24 | contents=iron 1638.5813/36.128628 currentUnitAmount=40 | 0/0
      pour 40 iron 1550 = 0 | #0 iron 1594.2906/20.070772 80+0/600 liquid glow 24 | contents=iron 1594.2906/20.070772 currentUnitAmount=80 | 1/0
      pour 10 copper 1200 = 10 | #0 iron 1594.2906/20.070772 80+0/600 liquid glow 24 | contents=iron 1594.2906/20.070772 currentUnitAmount=80 | 0/0
      pour 30 slag 1500 = 0 | #0 iron 1568.575/15.684556 80+30/600 liquid glow 24 | contents=iron 1568.575/15.684556 currentUnitAmount=80 slagUnits=30 | 1/0
      pour 20 iron 1800 = 0 | #0 iron 1604.1788/13.882401 100+30/600 liquid glow 24 | contents=iron 1604.1788/13.882401 currentUnitAmount=100 slagUnits=30 | 1/0
      cover | #0 iron 1604.1788/13.882401 100+30/600 under coke liquid glow 24 | contents=iron 1604.1788/13.882401 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      tick 0.1 | #0 iron 1593.044/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1593.044/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      reload | #0 iron 1593.044/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1593.044/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      tick 0.1 | #0 iron 1587.5151/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1587.5151/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      remap | #0 iron 1587.5151/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1587.5151/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      stored = ingot-iron | #0 iron 1587.5151/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1587.5151/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      drops =  | #0 iron 1587.5151/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1587.5151/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      chisel =  | #0 iron 1587.5151/6.9412007 100+30/600 under coke liquid glow 24 | contents=iron 1587.5151/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      tick 40 | #0 iron 0/6.9412007 100+30/600 under coke hard glow 24 | contents=iron 0/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      drops = 20 bit-iron, 6 bit-slag | #0 iron 0/6.9412007 100+30/600 under coke hard glow 24 | contents=iron 0/6.9412007 currentUnitAmount=100 slagUnits=30 cover=coke | 0/0
      pour 10 iron 1700 = 0 | #0 iron 121.42857/6.5868382 110+30/600 under coke hard glow 24 | contents=iron 121.42857/6.5868382 currentUnitAmount=110 slagUnits=30 cover=coke | 1/0
      tick 40 | #0 iron 0/6.5868382 110+30/600 under coke hard glow 0 | contents=iron 0/6.5868382 currentUnitAmount=110 slagUnits=30 cover=coke | 0/0
      chisel = 22 bit-iron, 6 bit-slag | - 0+0/600 glow 0 | contents=null currentUnitAmount=0 | 1/0
      reload empty | - 0+0/600 glow 0 | contents=null currentUnitAmount=0 | 0/0
      pour 30 slag 1500 = 0 | #1 slag 1500/46.82782 30+0/600 liquid glow 24 | contents=slag 1500/46.82782 currentUnitAmount=30 | 1/0
      pour 20 iron 1600 = 0 | #2 iron 1540/29.707653 20+30/600 liquid glow 24 | contents=iron 1540/29.707653 currentUnitAmount=20 slagUnits=30 | 1/0
      pour 1000 iron 1650 = 450 | #2 iron 1640.8334/5.998456 570+30/600 full liquid glow 24 | contents=iron 1640.8334/5.998456 currentUnitAmount=570 slagUnits=30 | 1/0
      pour 90 cinder 1500 = 0 | #3 tapcinder 1500/18.284576 90+0/600 liquid glow 24 | contents=tapcinder 1500/18.284576 currentUnitAmount=90 | 1/0
      pour 10 iron on cinder 1700 = 10 | #3 tapcinder 1500/18.284576 90+0/600 liquid glow 24 | contents=tapcinder 1500/18.284576 currentUnitAmount=90 | 0/0
      pour 10 slag on cinder 1500 = 10 | #3 tapcinder 1500/18.284576 90+0/600 liquid glow 24 | contents=tapcinder 1500/18.284576 currentUnitAmount=90 | 0/0
      pour 10 cinder 1400 = 0 | #3 tapcinder 1490/16.854916 100+0/600 liquid glow 24 | contents=tapcinder 1490/16.854916 currentUnitAmount=100 | 1/0
      tick 40 | #3 tapcinder 0/16.854916 100+0/600 hard glow 24 | contents=tapcinder 0/16.854916 currentUnitAmount=100 | 0/0
      drops = 1 tapcinder | #3 tapcinder 0/16.854916 100+0/600 hard glow 24 | contents=tapcinder 0/16.854916 currentUnitAmount=100 | 0/0
      remap lost | - 100+0/600 glow 24 | contents=null currentUnitAmount=100 | 0/0
      pour 10 iron over lost 1700 = 0 | #4 iron 1700/132.39915 10+0/600 liquid glow 24 | contents=iron 1700/132.39915 currentUnitAmount=10 | 1/0
      fill 40 iron = 40 [contents=iron 1700/36.128628 currentUnitAmount=40] | #4 iron 1700/132.39915 10+0/600 liquid glow 24 | contents=iron 1700/132.39915 currentUnitAmount=10 | 0/0
      cool 0.2 | #4 iron 1700/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 40 iron = 40 [contents=iron 1594.2906/20.070772 currentUnitAmount=80] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 10 copper = 0 [contents=iron 1594.2906/20.070772 currentUnitAmount=80] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 30 slag = 30 [contents=iron 1568.575/15.684556 currentUnitAmount=80 slagUnits=30] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 20 iron = 20 [contents=iron 1604.1788/13.882401 currentUnitAmount=100 slagUnits=30] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 20 cinder = 0 [contents=iron 1604.1788/13.882401 currentUnitAmount=100 slagUnits=30] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      fill 1000 iron = 470 [contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30] | #4 iron 1474.9214/132.39915 10+0/600 glow 24 | contents=iron 1474.9214/132.39915 currentUnitAmount=10 | 0/0
      set down | #5 iron 1679.2388/5.998456 570+30/600 full liquid glow 0 | contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30 | 1/0
      fill 30 slag = 30 [contents=slag 1500/46.82782 currentUnitAmount=30] | #5 iron 1679.2388/5.998456 570+30/600 full liquid glow 0 | contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30 | 0/0
      fill 20 iron = 20 [contents=iron 1580/29.707653 currentUnitAmount=20 slagUnits=30] | #5 iron 1679.2388/5.998456 570+30/600 full liquid glow 0 | contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30 | 0/0
      fill 30 cinder = 30 [contents=tapcinder 0/46.82782 currentUnitAmount=30] | #5 iron 1679.2388/5.998456 570+30/600 full liquid glow 0 | contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30 | 0/0
      fill 10 iron = 0 [contents=tapcinder 0/46.82782 currentUnitAmount=30] | #5 iron 1679.2388/5.998456 570+30/600 full liquid glow 0 | contents=iron 1679.2388/5.998456 currentUnitAmount=570 slagUnits=30 | 0/0
      set down cinder | #6 tapcinder 0/46.82782 30+0/600 hard glow 0 | contents=tapcinder 0/46.82782 currentUnitAmount=30 | 1/0
      """,
      t.Text
    );
  }

  // Fails when metal arriving in the two-man ladle takes its own temperature instead of the mean, when the slag
  // over the metal is not loaded back, or when the units of a bath are read before its stack.
  [Fact]
  public void A_two_man_ladle_keeps_its_trace() {
    var t = new LadleTrace();
    var stored = new List<string>();
    t.Do("place", () => { });
    t.Receive(t.Metal(Iron, 1700f), 40, 1700f);
    t.Cool(0.2);
    t.Tick();
    t.Receive(t.Metal(Iron, 1550f), 40, 1550f);
    t.Receive(t.Metal(Copper, 1200f), 10, 1200f);
    t.Receive(t.Metal(Slag, 1500f), 30, 1500f);
    t.Receive(t.Metal(Iron, 1800f), 20, 1800f);
    t.Cover();
    t.Cool(0.1);
    t.Tick();
    t.Load("reload", t.Tree());
    t.Cool(0.1);
    t.Tick();
    t.Do("remap", () => Remap(t.Ladle, t.Accessor, false, stored));
    t.Step("stored", () => string.Join(" ", stored));
    t.Break();
    t.Chisel();
    t.Do("open", () => t.Ladle.SetStopper(true));
    t.Cool(0.1);
    t.Pour();
    t.Pour();
    t.Pour();
    t.Pour();
    t.EmptyStart();
    t.Pour();
    t.Pour();

    t.Receive(t.Metal(Slag, 1500f), 30, 1500f);
    t.Tick();
    t.Receive(t.Metal(Iron, 1700f), 20, 1600f);
    t.Receive(t.Metal(Iron, 1700f), 100000, 1650f);
    t.Break();
    t.Cool(40);
    t.Tick();
    t.Pour();
    t.Receive(t.Metal(Iron, 1700f), 10, 1700f);
    t.Load("reload set", t.Tree());
    t.Break();
    t.Chisel();
    t.Load("reload empty", t.Tree());

    t.Receive(t.Metal(Iron, 1700f), 40, 1700f);
    t.Receive(t.Metal(Slag, 1500f), 30, 1500f);
    t.ExpectLostStack();
    t.Do("remap lost", () => Remap(t.Ladle, t.Accessor, true, stored));
    t.Tick();
    t.Break();
    t.Receive(t.Metal(Iron, 1700f), 10, 1700f);
    var bare = t.Tree();
    bare.RemoveAttribute("contentUnits");
    t.Load("reload without units", bare);
    t.Receive(t.Metal(Copper, 1200f), 10, 1200f);
    var loose = t.Tree();
    loose.RemoveAttribute("content");
    loose.SetInt(BlockEntityLadle.SlagKey, 7);
    t.Load("reload without stack", loose);
    t.Receive(t.Metal(Iron, 1700f), 10, 1700f);

    Same(
      """
      place | - 0+0 at 0/1.7905016 glow 0 start 0 - | contentUnits=0 contentSlag=0 bathLevel=0 | 0/0
      receive 40 iron 1700 = 40 | #0 iron 1700/36.128628 40+0 at 1700/36.128628 liquid glow 24 start 0 - | content=iron 1700/36.128628 contentUnits=40 contentSlag=0 bathLevel=0.0014084507 | 1/0
      cool 0.2 | #0 iron 1700/36.128628 40+0 at 1638.5813/36.128628 liquid glow 24 start 0 - | content=iron 1638.5813/36.128628 contentUnits=40 contentSlag=0 bathLevel=0.0014084507 | 0/0
      tick | #0 iron 1638.5813/36.128628 40+0 at 1638.5813/36.128628 liquid glow 24 start 0 - | content=iron 1638.5813/36.128628 contentUnits=40 contentSlag=0 bathLevel=0.0014084507 | 1/0
      receive 40 iron 1550 = 40 | #0 iron 1594.2906/20.070772 80+0 at 1594.2906/20.070772 liquid glow 24 start 0 - | content=iron 1594.2906/20.070772 contentUnits=80 contentSlag=0 bathLevel=0.0028169013 | 1/0
      receive 10 copper 1200 = 0 | #0 iron 1594.2906/20.070772 80+0 at 1594.2906/20.070772 liquid glow 24 start 0 - | content=iron 1594.2906/20.070772 contentUnits=80 contentSlag=0 bathLevel=0.0028169013 | 0/0
      receive 30 slag 1500 = 30 | #0 iron 1568.575/15.684556 80+30 at 1568.575/15.684556 slagtop liquid glow 24 start 0 - | content=iron 1568.575/15.684556 contentUnits=80 contentSlag=30 bathLevel=0.0038732395 | 1/0
      receive 20 iron 1800 = 20 | #0 iron 1604.1788/13.882401 100+30 at 1604.1788/13.882401 slagtop liquid glow 24 start 0 - | content=iron 1604.1788/13.882401 contentUnits=100 contentSlag=30 bathLevel=0.004577465 | 1/0
      cover = True | #0 iron 1604.1788/6.9412007 100+30 at 1604.1788/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1604.1788/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 1/0
      cool 0.1 | #0 iron 1604.1788/6.9412007 100+30 at 1598.6113/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1598.6113/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      tick | #0 iron 1598.6113/6.9412007 100+30 at 1598.6113/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1598.6113/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 1/0
      reload | #0 iron 1598.6113/6.9412007 100+30 at 1598.6113/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1598.6113/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      cool 0.1 | #0 iron 1598.6113/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      tick | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 1/0
      remap | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      stored = ingot-iron | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      drops = 20 bit-iron, 6 bit-slag | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      chisel =  | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      open | #0 iron 1593.0632/6.9412007 100+30 at 1593.0632/6.9412007 under charcoal open slagtop liquid glow 24 start 0 - | content=iron 1593.0632/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 1/0
      cool 0.1 | #0 iron 1593.0632/6.9412007 100+30 at 1587.5343/6.9412007 under charcoal open slagtop liquid glow 24 start 0 - | content=iron 1587.5343/6.9412007 contentUnits=100 contentSlag=30 cover=charcoal bathLevel=0.004577465 | 0/0
      pour = 44 | #0 iron 1587.5343/6.9412007 56+30 at 1587.5343/9.474653 under charcoal open slagtop liquid glow 24 start 44 iron | content=iron 1587.5343/6.9412007 contentUnits=56 contentSlag=30 cover=charcoal bathLevel=0.003028169 | 4/0
      pour = 44 | #0 iron 1587.5343/6.9412007 12+30 at 1587.5343/17.299982 under charcoal open slagtop liquid glow 24 start 88 iron | content=iron 1587.5343/6.9412007 contentUnits=12 contentSlag=30 cover=charcoal bathLevel=0.0014788732 | 3/0
      pour = 12 | #1 slag 1587.5343/17.299982 30+0 at 1587.5343/23.41391 under charcoal open slagtop liquid glow 24 start 100 iron | content=slag 1587.5343/17.299982 contentUnits=30 contentSlag=0 cover=charcoal bathLevel=0.0010563381 | 3/0
      pour = 0 | #1 slag 1587.5343/17.299982 30+0 at 1587.5343/23.41391 under charcoal open slagtop liquid glow 24 start 100 iron | content=slag 1587.5343/17.299982 contentUnits=30 contentSlag=0 cover=charcoal bathLevel=0.0010563381 | 1/0
      empty start | #1 slag 1587.5343/17.299982 30+0 at 1587.5343/23.41391 under charcoal open slagtop liquid glow 24 start 0 - | content=slag 1587.5343/17.299982 contentUnits=30 contentSlag=0 cover=charcoal bathLevel=0.0010563381 | 1/0
      pour = 30 | - 0+0 at 0/1.7905016 open glow 24 start 30 slag | contentUnits=0 contentSlag=0 bathLevel=0 | 4/0
      pour = 0 | - 0+0 at 0/1.7905016 open glow 24 start 30 slag | contentUnits=0 contentSlag=0 bathLevel=0 | 1/0
      receive 30 slag 1500 = 30 | #2 slag 1500/46.82782 30+0 at 1500/46.82782 open slagtop liquid glow 24 start 30 slag | content=slag 1500/46.82782 contentUnits=30 contentSlag=0 bathLevel=0.0010563381 | 1/0
      tick | #2 slag 1500/46.82782 30+0 at 1500/46.82782 open slagtop liquid glow 24 start 30 slag | content=slag 1500/46.82782 contentUnits=30 contentSlag=0 bathLevel=0.0010563381 | 1/0
      receive 20 iron 1600 = 20 | #3 iron 1540/29.707653 20+30 at 1540/29.707653 open slagtop liquid glow 24 start 30 slag | content=iron 1540/29.707653 contentUnits=20 contentSlag=30 bathLevel=0.0017605633 | 1/0
      receive 100000 iron 1650 = 28350 | #3 iron 1649.8064/1.7905016 28370+30 at 1649.8064/1.7905016 open slagtop liquid glow 24 start 30 slag | content=iron 1649.8064/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 1/0
      drops = 5674 bit-iron, 6 bit-slag | #3 iron 1649.8064/1.7905016 28370+30 at 1649.8064/1.7905016 open slagtop liquid glow 24 start 30 slag | content=iron 1649.8064/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      cool 40 | #3 iron 1649.8064/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      tick | #3 iron 1059.0103/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 1/0
      pour = 0 | #3 iron 1059.0103/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      receive 10 iron 1700 = 0 | #3 iron 1059.0103/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      reload set | #3 iron 1059.0103/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      drops = 5674 bit-iron, 6 bit-slag | #3 iron 1059.0103/1.7905016 28370+30 at 1059.0103/1.7905016 open slagtop cold set glow 24 start 30 slag | content=iron 1059.0103/1.7905016 contentUnits=28370 contentSlag=30 bathLevel=1 | 0/0
      chisel = 5674 bit-iron, 6 bit-slag | - 0+0 at 0/1.7905016 open glow 24 start 30 slag | contentUnits=0 contentSlag=0 bathLevel=0 | 1/0
      reload empty | - 0+0 at 0/1.7905016 open glow 24 start 30 slag | contentUnits=0 contentSlag=0 bathLevel=0 | 0/0
      receive 40 iron 1700 = 40 | #4 iron 1700/36.128628 40+0 at 1700/36.128628 open liquid glow 24 start 30 slag | content=iron 1700/36.128628 contentUnits=40 contentSlag=0 bathLevel=0.0014084507 | 1/0
      receive 30 slag 1500 = 30 | #4 iron 1614.2858/22.366293 40+30 at 1614.2858/22.366293 open slagtop liquid glow 24 start 30 slag | content=iron 1614.2858/22.366293 contentUnits=40 contentSlag=30 bathLevel=0.0024647887 | 1/0
      remap lost | - 0+30 at 0/46.82782 open glow 24 start 30 slag | contentUnits=0 contentSlag=30 bathLevel=0.0010563381 | 0/0
      tick | - 0+30 at 0/46.82782 open glow 24 start 30 slag | contentUnits=0 contentSlag=30 bathLevel=0.0010563381 | 0/0
      drops =  | - 0+30 at 0/46.82782 open glow 24 start 30 slag | contentUnits=0 contentSlag=30 bathLevel=0.0010563381 | 0/0
      receive 10 iron 1700 = 10 | #5 iron 1700/132.39915 10+0 at 1700/132.39915 open liquid glow 24 start 30 slag | content=iron 1700/132.39915 contentUnits=10 contentSlag=0 bathLevel=0.00035211266 | 1/0
      reload without units | - 0+0 at 0/1.7905016 open glow 24 start 30 slag | content=iron 1700/132.39915 contentUnits=0 contentSlag=0 bathLevel=0 | 0/0
      receive 10 copper 1200 = 10 | #6 copper 1200/132.39915 10+0 at 1200/132.39915 open liquid glow 24 start 30 slag | content=copper 1200/132.39915 contentUnits=10 contentSlag=0 bathLevel=0.00035211266 | 1/0
      reload without stack | - 0+7 at 0/187.40565 open glow 24 start 30 slag | contentUnits=0 contentSlag=7 bathLevel=0.00024647888 | 0/0
      receive 10 iron 1700 = 10 | #7 iron 1700/132.39915 10+0 at 1700/132.39915 open liquid glow 24 start 30 slag | content=iron 1700/132.39915 contentUnits=10 contentSlag=0 bathLevel=0.00035211266 | 1/0
      """,
      t.Text
    );
  }

  // Fails when arriving metal takes the mean in a parked vessel, when the stack of the metal is rebuilt, or when a key
  // of the saved tree is renamed or left out at null.
  [Fact]
  public void A_tap_keeps_its_trace() {
    var t = new TapTrace();
    var tap = t.Tap;
    var stored = new List<string>();
    string[] vesselKeys =
    [
      "contents",
      "currentUnitAmount",
      BlockEntityShankLadle.SlagKey,
      LadleCover.Key,
    ];
    ItemStack removed = null!;
    void Unpark(string label) {
      t.Do(label, () => removed = tap.RemoveLadle());
      t.Step("vessel", () => t.Carried(removed, vesselKeys));
    }

    t.Do("park empty ladle", () => tap.AddLadle(t.Vessel(), "n"));
    t.Do("tick dry", t.Tick);
    t.Run(Iron, 30, 1700f);
    t.Run(Iron, 30, 1600f);
    t.Run(Copper, 10, 1200f);
    t.Run(Slag, 20, 1500f);
    t.Run(Iron, 10, 1650f);
    t.Run(Slag, 5, 1400f);
    t.Load("reload", t.Tree());
    tap = t.Tap;
    t.Run(Iron, 10, 1550f);
    t.Cool(3);
    t.Run(Iron, 10, 1700f);
    t.Do("lose ladle metal", () => Remap(tap, t.Accessor, true, stored));
    t.ExpectLostStack();
    t.Run(Iron, 10, 1700f);
    Unpark("lift ladle");

    t.Do(
      "park covered",
      () =>
        tap.AddLadle(
          t.Vessel(t.Metal(Iron, 1500f), 40, 5, LadleCover.Charcoal),
          "n"
        )
    );
    t.Run(Slag, 10, 1300f);
    t.Run(Iron, 10, 1600f);
    t.Run(Iron, 2000, 1700f);
    for (int i = 0; i < 200 && tap.LadleHeld < tap.LadleMaxUnits; i++) {
      tap.PushMetalRaw(10, Iron, 1700f, t.Accessor);
      t.Tick();
    }
    t.Run(Iron, 10, 1700f);
    Unpark("lift full");

    t.Do(
      "park slag alone",
      () => tap.AddLadle(t.Vessel(t.Metal(Slag, 1500f), 20), "n")
    );
    t.Run(Iron, 10, 1650f);
    Unpark("lift slagged");

    t.Do("park mold", () => tap.AddMold(t.Mold()));
    t.Do("tick dry", t.Tick);
    t.Run(Iron, 30, 1700f);
    t.Run(Iron, 10, 1600f);
    t.Run(Copper, 10, 1200f);
    t.Run(Slag, 20, 1500f);
    t.Run(Iron, 10, 1650f);
    t.Run(Slag, 5, 1400f);
    t.Load("reload", t.Tree());
    tap = t.Tap;
    t.Run(Iron, 10, 1550f);
    t.Do("mapping", () => Remap(tap, t.Accessor, false, stored));
    t.Step(
      "empty",
      () => {
        tap.EmptyCast(out var content, out int units, out int slag);
        return $"{content?.Collectible.Code.Path} {units}+{slag}";
      }
    );
    t.Run(Slag, 20, 1500f);
    t.Run(Iron, 20, 1700f);
    t.Do("lose mold metal", () => Remap(tap, t.Accessor, true, stored));
    t.ExpectLostStack();
    t.Run(Iron, 20, 1700f);
    t.Run(Iron, 500, 1700f);
    for (int i = 0; i < 12; i++) {
      tap.PushMetalRaw(10, Iron, 1700f, t.Accessor);
      t.Tick();
    }
    t.Run(Iron, 10, 1700f);
    t.Cool(10);
    t.Run(Iron, 10, 1700f);
    t.Do("remove mold", () => removed = tap.RemoveMold());
    t.Step("vessel", () => t.Carried(removed, "contents", "fillLevel"));
    t.Do("park it again", () => tap.AddMold(removed));
    t.Run(Iron, 10, 1700f);
    t.Do("mapped codes", () => { });

    Same(
      TapLines,
      t.Text + "stored " + string.Join(",", stored.Distinct().Order())
    );
  }

  private const string TapLines = """
    park empty ladle | ladle - 0+0/600 cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 2/2
    tick dry | ladle - 0+0/600 cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    run 30 iron 1700 | ladle #0 iron 1700/68.22251 20+0/600 cell 10 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1700/68.22251 ladleCurrentUnits=20 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 4/0
    run 30 iron 1600 | ladle #0 iron 1650/36.128628 40+0/600 cell 10 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1650/36.128628 ladleCurrentUnits=40 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 3/0
    run 10 copper 1200 | ladle #0 iron 1650/36.128628 40+0/600 cell 10 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1650/36.128628 ladleCurrentUnits=40 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 2/0
    run 20 slag 1500 | ladle #0 iron 1600/25.425795 40+20/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1600/25.425795 ladleCurrentUnits=40 ladleSlagUnits=20 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    run 10 iron 1650 | ladle #0 iron 1607.1428/22.366293 50+20/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1607.1428/22.366293 ladleCurrentUnits=50 ladleSlagUnits=20 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    run 5 slag 1400 | ladle #0 iron 1593.3334/21.142134 50+25/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1593.3334/21.142134 ladleCurrentUnits=50 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    reload | ladle #0 iron 1593.3334/21.142134 50+25/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1593.3334/21.142134 ladleCurrentUnits=50 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    run 10 iron 1550 | ladle #0 iron 1588.2354/19.125244 60+25/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1588.2354/19.125244 ladleCurrentUnits=60 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    cool 3 | ladle #0 iron 1588.2354/19.125244 60+25/600 cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1132.6045/19.125244 ladleCurrentUnits=60 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    run 10 iron 1700 | ladle #0 iron 1192.3303/17.532217 70+25/600 cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1192.3303/17.532217 ladleCurrentUnits=70 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 4/0
    lose ladle metal | ladle - 70+25/600 cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=null ladleCurrentUnits=70 ladleSlagUnits=25 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    run 10 iron 1700 | ladle #1 iron 1700/132.39915 10+0/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1700/132.39915 ladleCurrentUnits=10 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 4/0
    lift ladle | bare cell 0 | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    vessel = contents=iron 1700/132.39915 currentUnitAmount=10 | bare cell 0 | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    park covered | ladle #2 iron 1500/24 40+5/600 under charcoal cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1500/24 ladleCurrentUnits=40 ladleSlagUnits=5 ladleMaxUnits=600 ladleCover=charcoal isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 2/2
    run 10 slag 1300 | ladle #2 iron 1463.6364/13.68613 40+15/600 under charcoal cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1463.6364/13.68613 ladleCurrentUnits=40 ladleSlagUnits=15 ladleMaxUnits=600 ladleCover=charcoal isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    run 10 iron 1600 | ladle #2 iron 1484.6154/11.889254 50+15/600 under charcoal cell 0 | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1484.6154/11.889254 ladleCurrentUnits=50 ladleSlagUnits=15 ladleMaxUnits=600 ladleCover=charcoal isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    run 2000 iron 1700 | ladle #2 iron 1535.2941/9.562622 70+15/600 under charcoal cell 35 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1535.2941/9.562622 ladleCurrentUnits=70 ladleSlagUnits=15 ladleMaxUnits=600 ladleCover=charcoal isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 3/0
    run 10 iron 1700 | ladle #2 iron 1676.6667/2.999228 585+15/600 under charcoal cell 10 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1676.6667/2.999228 ladleCurrentUnits=585 ladleSlagUnits=15 ladleMaxUnits=600 ladleCover=charcoal isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 2/0
    lift full | bare cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    vessel = contents=iron 1676.6667/2.999228 currentUnitAmount=585 slagUnits=15 cover=charcoal | bare cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    park slag alone | ladle #3 slag 1500/24 20+0/600 cell 10 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=slag 1500/24 ladleCurrentUnits=20 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 2/2
    run 10 iron 1650 | ladle #4 iron 1550/46.82782 10+20/600 cell 0 liquid | isLadle=True ladleCode=iiex:molten-shankladle-riveted-dried-n ladleContents=iron 1550/46.82782 ladleCurrentUnits=10 ladleSlagUnits=20 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 5/0
    lift slagged | bare cell 0 | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    vessel = contents=iron 1550/46.82782 currentUnitAmount=10 slagUnits=20 | bare cell 0 | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    park mold | mold - 0+0/100 cell 0 open | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    tick dry | mold - 0+0/100 cell 0 open | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 1/0
    run 30 iron 1700 | mold #5 iron 1700/300 20+0/100 cell 10 open liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1700/300 moldCurrentUnits=20 moldMaxUnits=100 | 4/0
    run 10 iron 1600 | mold #5 iron 1600/300 30+0/100 cell 0 open liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1600/300 moldCurrentUnits=30 moldMaxUnits=100 | 4/0
    run 10 copper 1200 | mold #5 iron 1600/300 30+0/100 cell 10 open liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1600/300 moldCurrentUnits=30 moldMaxUnits=100 | 2/0
    run 20 slag 1500 | mold #5 iron 1560/300 30+20/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1560/300 moldCurrentUnits=30 moldMaxUnits=100 moldSlagUnits=20 | 5/0
    run 10 iron 1650 | mold #5 iron 1650/300 40+20/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1650/300 moldCurrentUnits=40 moldMaxUnits=100 moldSlagUnits=20 | 5/0
    run 5 slag 1400 | mold #5 iron 1630.7693/300 40+25/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1630.7693/300 moldCurrentUnits=40 moldMaxUnits=100 moldSlagUnits=25 | 5/0
    reload | mold #5 iron 1630.7693/300 40+25/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1630.7693/300 moldCurrentUnits=40 moldMaxUnits=100 moldSlagUnits=25 | 0/0
    run 10 iron 1550 | mold #5 iron 1550/300 50+25/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1550/300 moldCurrentUnits=50 moldMaxUnits=100 moldSlagUnits=25 | 5/0
    mapping | mold #5 iron 1550/300 50+25/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1550/300 moldCurrentUnits=50 moldMaxUnits=100 moldSlagUnits=25 | 0/0
    empty = ingot-iron 50+25 | mold - 0+0/100 cell 0 open | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    run 20 slag 1500 | mold #6 slag 1500/300 20+0/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=slag 1500/300 moldCurrentUnits=20 moldMaxUnits=100 | 5/0
    run 20 iron 1700 | mold #7 iron 1600/300 20+20/100 cell 0 open ruined liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1600/300 moldCurrentUnits=20 moldMaxUnits=100 moldSlagUnits=20 | 5/0
    lose mold metal | mold - 20+20/100 cell 0 open | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=null moldCurrentUnits=20 moldMaxUnits=100 moldSlagUnits=20 | 0/0
    run 20 iron 1700 | mold #8 iron 1700/300 20+0/100 cell 0 open liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1700/300 moldCurrentUnits=20 moldMaxUnits=100 | 4/0
    run 500 iron 1700 | mold #8 iron 1700/300 40+0/100 cell 35 open liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1700/300 moldCurrentUnits=40 moldMaxUnits=100 | 3/0
    run 10 iron 1700 | mold #8 iron 1700/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1700/300 moldCurrentUnits=100 moldMaxUnits=100 | 1/0
    cool 10 | mold #8 iron 1700/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 1700/300 moldCurrentUnits=100 moldMaxUnits=100 | 0/0
    run 10 iron 1700 | mold #8 iron 0/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 0/300 moldCurrentUnits=100 moldMaxUnits=100 | 1/0
    remove mold | bare cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    vessel = contents=iron 0/300 fillLevel=100 | bare cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=False moldStack=null moldContents=null moldCurrentUnits=0 moldMaxUnits=100 | 0/0
    park it again | mold #9 iron 0/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 0/300 moldCurrentUnits=100 moldMaxUnits=100 | 0/0
    run 10 iron 1700 | mold #9 iron 0/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 0/300 moldCurrentUnits=100 moldMaxUnits=100 | 1/0
    mapped codes | mold #9 iron 0/300 100+0/100 cell 10 liquid | isLadle=False ladleCode= ladleContents=null ladleCurrentUnits=0 ladleMaxUnits=600 isMold=True moldStack=toolmold-anvil moldContents=iron 0/300 moldCurrentUnits=100 moldMaxUnits=100 | 0/0
    stored ingot-iron,toolmold-anvil
    """;
}
