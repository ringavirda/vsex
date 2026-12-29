using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>The casting line: a molten canal run carrying iron cell to cell to a fitting at the
/// far end that casts it, into a tool mold or a parked ladle. The molten network flows the
/// metal; the fitting drains it each server tick.</summary>
internal sealed class CastingLine : MachineRig {
  private const string Iron = "game:ingot-iron";

  public readonly BlockEntityMoltenCanal Head;
  public readonly BlockEntityMoltenCanalTap Tap;

  private readonly Scene _scene;
  private readonly BlockEntityMoltenCanal[] _cells;

  /// <summary>Builds a <paramref name="length"/>-cell ns canal run at <paramref name="origin"/>;
  /// the last cell is a canal tap, the rest are straights.</summary>
  public CastingLine(Scene scene, BlockPos origin, int length)
    : base(scene.World) {
    _scene = scene;
    scene.World.RegisterItem(Iron, 1500f);

    _cells = new BlockEntityMoltenCanal[length];
    for (int i = 0; i < length; i++) {
      BlockPos pos = origin.AddCopy(0, 0, i);
      var block = CanalBlock(scene, i + 1);
      BlockEntityMoltenCanal cell =
        i == length - 1
          ? new BlockEntityMoltenCanalTap()
          : new BlockEntityMoltenCanal();
      cell.Pos = pos.Copy();
      cell.Block = block;
      scene.Node(pos, block, cell, "molten");
      _cells[i] = cell;
    }
    Head = _cells[0];
    Tap = (BlockEntityMoltenCanalTap)_cells[^1];
  }

  private static BlockMoltenCanal CanalBlock(Scene scene, int id) {
    var item = new Item { Code = new AssetLocation("game:ingot-iron") };
    scene.World.World.GetItem(Arg.Any<AssetLocation>()).Returns(item);

    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "smex:moltencanal-straight-ns",
      id,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  /// <summary>Pours <paramref name="units"/> of hot molten iron into the head cell (the furnace tap).</summary>
  public CastingLine PourIn(int units, float temp = 1700f) {
    var metal = MoltenMetal.CreateStack(_scene.World.World, Iron, temp)!;
    Head.PushMetal(units, metal, _scene.World.World);
    return this;
  }

  /// <summary>Casts a parked ladle onto the tap at the given drain speed (units/tick).</summary>
  public CastingLine ParkLadle(float drainSpeed) {
    Tap.IsLadle = true;
    // The tap reads drain speed live from the block's "drainSpeed" attribute.
    Tap.Block.Attributes = new JsonObject(
      new JObject { ["drainSpeed"] = drainSpeed }
    );
    return this;
  }

  /// <summary>Sets an empty mold on the tap.</summary>
  public CastingLine SetMold() {
    Tap.IsMold = true;
    return this;
  }

  /// <summary>Advances the line each tick: the network flows metal toward the fitting, then the
  /// fitting drains its cell into the mold or ladle.</summary>
  public CastingLine Run(int ticks) {
    // molten network flow + cooling, then the fitting drains its own cell
    RunLive(ticks, _ => ReflectionHelpers.Invoke(Tap, "OnServerTick", 1f));
    return this;
  }

  /// <summary>Total liquid metal still standing in the canal cells, excluding what has been cast.</summary>
  public int TotalInRun {
    get {
      int t = 0;
      foreach (var c in _cells)
        t += c.CellAmount;
      return t;
    }
  }
}

/// <summary>A casting yard: one furnace tap feeding a canal that forks at a T-junction to two
/// stations.</summary>
internal sealed class CastingYard : MachineRig {
  private const string Iron = "game:ingot-iron";

  public readonly BlockEntityMoltenCanal Head;
  public readonly BlockEntityMoltenCanalTap MoldTap;
  public readonly BlockEntityMoltenCanalTap Tap;

  private readonly Scene _scene;
  private readonly List<BlockEntityMoltenCanal> _cells = [];

  public CastingYard(Scene scene, BlockPos origin)
    : base(scene.World) {
    _scene = scene;
    scene.World.RegisterItem(Iron, 1500f);

    // Placed through the legend below; captured as the diagram lays each one.
    BlockEntityMoltenCanal? head = null;
    BlockEntityMoltenCanalTap? moldTap = null;
    BlockEntityMoltenCanalTap? tap = null;
    int nextId = 40;

    new SceneDiagram()
      .On('T', p => head = Straight(p, nextId++, orientation: "we"))
      .On('-', p => Straight(p, nextId++, orientation: "we"))
      .On('|', p => Straight(p, nextId++, orientation: "ns"))
      .On('+', p => Straight(p, nextId++, orientation: "nswe"))
      .On(
        'P',
        p => {
          moldTap = new BlockEntityMoltenCanalTap {
            Pos = p.Copy(),
            Block = Block(nextId++, "we"),
          };
          scene.Node(p, moldTap.Block, moldTap, "molten");
          _cells.Add(moldTap);
        }
      )
      .On(
        'B',
        p => {
          tap = new BlockEntityMoltenCanalTap {
            Pos = p.Copy(),
            Block = Block(nextId++),
          };
          scene.Node(p, tap.Block, tap, "molten");
          _cells.Add(tap);
        }
      )
      .Layer(
        """
        T--+--P
           |
           B
        """,
        y: origin.Y,
        originX: origin.X,
        originZ: origin.Z
      );

    Head = head!;
    MoldTap = moldTap!;
    Tap = tap!;
  }

  private BlockEntityMoltenCanal Straight(
    BlockPos pos,
    int id,
    string orientation = "ns"
  ) {
    var cell = new BlockEntityMoltenCanal {
      Pos = pos.Copy(),
      Block = Block(id, orientation),
    };
    _scene.Node(pos, cell.Block, cell, "molten");
    _cells.Add(cell);
    return cell;
  }

  private BlockMoltenCanal Block(int id, string orientation = "ns") {
    var item = new Item { Code = new AssetLocation(Iron) };
    _scene.World.World.GetItem(Arg.Any<AssetLocation>()).Returns(item);

    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      $"iiex:molten-canal-straight-{orientation}",
      id,
      ("type", "straight"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  /// <summary>Pours up to <paramref name="units"/> of hot molten iron into the head cell and
  /// records what it actually took (a canal cell holds 50 u).</summary>
  public CastingYard PourIn(int units, float temp = 1700f) {
    int before = Head.CellAmount;
    Head.PushMetal(
      units,
      MoltenMetal.CreateStack(_scene.World.World, Iron, temp)!,
      _scene.World.World
    );
    TotalPoured += Head.CellAmount - before;
    return this;
  }

  /// <summary>Units the head cell has actually accepted across every pour.</summary>
  public int TotalPoured { get; private set; }

  /// <summary>Sets an empty mold on one tap and parks a ladle on the other.</summary>
  public CastingYard OpenBothStations(float drainSpeed = 8f) {
    MoldTap.IsMold = true;
    Tap.IsLadle = true;
    Tap.Block.Attributes = new JsonObject(
      new JObject { ["drainSpeed"] = drainSpeed }
    );
    return this;
  }

  /// <summary>Advances the yard: network flow, then each fitting drains its own cell.</summary>
  public CastingYard Run(int ticks) {
    RunLive(
      ticks,
      _ => {
        ReflectionHelpers.Invoke(MoldTap, "OnServerTick", 1f);
        ReflectionHelpers.Invoke(Tap, "OnServerTick", 1f);
      }
    );
    return this;
  }

  /// <summary>Total liquid metal still standing in the canal cells.</summary>
  public int TotalInRun => _cells.Sum(c => c.CellAmount);
}

/// <summary>A casting yard laid out from a plan: a canal start, junctions and taps on one
/// level, each initialised so its own server tick runs, with the calendar advanced one server second
/// a step so the metal cools as in play.</summary>
internal sealed class MoldYard {
  public const string Steel = "game:ingot-steel";

  public readonly Scene Scene = new Scene().Network(
    "molten",
    s => new MoltenNetwork(s)
  );

  /// <summary>The network's cells, in plan order.</summary>
  public readonly List<BlockEntityMoltenCanal> Cells = [];

  /// <summary>Builds the plan: each entry is a cell at (<c>X</c>, 0, <c>Z</c>) of
  /// <c>kind</c> <c>start</c>, <c>tap-o</c> or <c>canal-o</c>, where <c>o</c> names its
  /// connector faces, such as <c>tap-e</c> or <c>canal-nswe</c>.</summary>
  public MoldYard(params (int X, int Z, string Kind)[] plan) {
    Scene.World.RegisterItem(Steel, 1502f);
    var item = new Item { Code = new AssetLocation(Steel) };
    Scene.World.World.GetItem(Arg.Any<AssetLocation>()).Returns(item);
    for (int i = 0; i < plan.Length; i++) {
      string[] parts = plan[i].Kind.Split('-');
      (BlockMoltenCanal block, BlockEntityMoltenCanal be) = parts[0] switch {
        "start" => (
          (BlockMoltenCanal)CanalShapes.Shaped(new BlockMoltenCanalStart()),
          (BlockEntityMoltenCanal)new BlockEntityMoltenCanalStart()
        ),
        "tap" => (
          CanalShapes.Shaped(new BlockMoltenCanalTap()),
          new BlockEntityMoltenCanalTap()
        ),
        _ => (
          CanalShapes.Shaped(new BlockMoltenCanal()),
          new BlockEntityMoltenCanal()
        ),
      };
      string orientation = parts.Length > 1 ? parts[1] : "s";
      TestBlocks.Configure(
        block,
        $"iiex:molten-canal-{parts[0]}-{orientation}",
        i + 1,
        ("type", parts[0]),
        ("orientation", orientation)
      );
      block.SetNetworkTypeForTest(parts[0]);
      block.ApplyOrientationForTest(orientation);
      Scene.World.Place(new BlockPos(plan[i].X, 0, plan[i].Z), block, be);
      Cells.Add(be);
    }
    foreach (var be in Cells)
      Scene.World.Initialize(be);
    Scene.Build();
  }

  public BlockEntityMoltenCanalStart Start =>
    Cells.OfType<BlockEntityMoltenCanalStart>().Single();

  /// <summary>The taps, in plan order.</summary>
  public IEnumerable<BlockEntityMoltenCanalTap> Taps =>
    Cells.OfType<BlockEntityMoltenCanalTap>();

  /// <summary>A mold holding <paramref name="units"/>, not of clay, so no heat ceiling applies.</summary>
  public ItemStack Mold(int units) {
    var block = TestBlocks.Configure(
      new Block(),
      $"iiex:testmold-{units}",
      900 + units
    );
    block.Attributes = new JsonObject(
      new JObject { ["requiredUnits"] = units }
    );
    Scene.World.Register(block);
    return new ItemStack(block);
  }

  /// <summary>Sets a fresh 200-unit mold on every tap.</summary>
  public MoldYard SetMolds() {
    foreach (var tap in Taps)
      tap.AddMold(Mold(200));
    return this;
  }

  /// <summary>
  /// Pours <paramref name="units"/> of steel at <paramref name="temp"/> into the start as fast as it
  /// takes them, stepping once per pour, for at most 600 steps; then steps
  /// <paramref name="settle"/> more. <paramref name="observe"/> runs after every step.
  /// </summary>
  public MoldYard Cast(
    int units,
    float temp,
    int settle,
    Action? observe = null
  ) {
    int left = units;
    for (int t = 0; left > 0 && t < 600; t++) {
      left -= Start.PushMetal(
        left,
        MoltenMetal.CreateStack(Scene.World.World, Steel, temp)!,
        Scene.World.World
      );
      Step();
      observe?.Invoke();
    }
    for (int t = 0; t < settle; t++) {
      Step();
      observe?.Invoke();
    }
    return this;
  }

  /// <summary>One server second: the calendar, entity ticks, then the molten network.</summary>
  public void Step() {
    Scene.World.AdvanceHours(MoldCooling.HoursPerTick);
    Scene.Step(1);
  }

  /// <summary>How many molds are full, the units left in all cells, then each tap's mold units
  /// in plan order, such as <c>full=2/3 canals=2 molds=200,198,200</c>.</summary>
  public string Outcome() =>
    $"full={Taps.Count(p => p.MoldCurrentUnits >= p.MoldMaxUnits)}/{Taps.Count()}"
    + $" canals={Cells.Sum(c => c.CellAmount)}"
    + $" molds={string.Join(",", Taps.Select(p => p.MoldCurrentUnits))}";
}
