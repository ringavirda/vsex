using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>
/// The tank and drip both charging hoppers share: a burden tank that drips into the furnace shaft below while
/// <see cref="Dripping"/>. It holds one stack, or at a door that queues metal a line of stacks, one a form of scrap.
/// </summary>
public abstract class BlockEntityChargeHopper
  : ExBlockEntity,
    IMultiblockComponent {
  // The stack dripping now (item identity = family, attributes = grade). Null when empty.
  [Persist]
  private ItemStack? _tank;

  // The stacks that drip after _tank, first in first out; only metal at a door that queues it.
  private readonly List<ItemStack> _queue = [];

  // The hopper surfaces the furnace's burden slice: loaded charge and any wrong-family warning.
  private MultiblockAnchorLink<BlockEntityFurnaceCore>? _anchor;

  /// <summary>The furnace this hopper charges, resolved by scanning down to the owning core.</summary>
  private MultiblockAnchorLink<BlockEntityFurnaceCore> Anchor =>
    _anchor ??= new MultiblockAnchorLink<BlockEntityFurnaceCore>(
      this,
      BlockEntityFurnaceCore.ComponentScanHorizontal,
      BlockEntityFurnaceCore.ComponentScanBelow,
      BlockEntityFurnaceCore.ComponentScanAbove
    );

  /// <inheritdoc/>
  public BlockEntityMultiblockStructure? ResolveOwningAnchor() =>
    Anchor.Resolve();

  // No offset table or drip rotation: columns are keyed structure-local on the core.

  /// <summary>The stem of this hopper's lang keys: <c>iiex:{stem}-empty</c>, <c>iiex:{stem}-holds</c>.</summary>
  protected abstract string LangStem { get; }

  /// <summary>Items currently held in the tank across its stacks (0 when empty); serialized for the client HUD.</summary>
  public int TankCount =>
    (_tank?.StackSize ?? 0) + _queue.Sum(q => q.StackSize);

  /// <summary>The stack dripping now (or null when the tank is empty), for the block's break drops. The
  /// caller must not mutate it - clone first.</summary>
  public ItemStack? TankContents => _tank;

  /// <summary>Every stack the tank holds, the one dripping now first; empty when the tank is. The caller must not
  /// mutate them - clone first.</summary>
  public IReadOnlyList<ItemStack> TankLoads =>
    _tank == null ? [] : [_tank, .. _queue];

  /// <summary>Maximum items the tank holds; a hopper that counts column units holds <see cref="CapacityUnits"/>. Live config.</summary>
  public abstract int Capacity { get; }

  /// <summary>Maximum <see cref="TankUnits"/> the tank holds; <see cref="Capacity"/> unless a hopper counts column units.</summary>
  public virtual int CapacityUnits => Capacity;

  /// <summary>Units one item of <paramref name="stack"/> counts against <see cref="CapacityUnits"/> and against the drip
  /// rate: one by default.</summary>
  public virtual int UnitsOf(ItemStack stack) => 1;

  /// <summary>Units the tank holds across its stacks.</summary>
  public int TankUnits => TankLoads.Sum(t => t.StackSize * UnitsOf(t));

  /// <summary>Whether the tank is at capacity.</summary>
  public bool IsFull => TankUnits >= CapacityUnits;

  /// <summary>Whether this hopper queues a stack of scrap behind one of another form; false by default.</summary>
  protected virtual bool QueuesMetal => false;

  #region Lifecycle

  protected BlockEntityChargeHopper() {
    if (!DripsByGameTime)
      Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // Autonomous drip, server side only; the base drops the listener handle on removal and chunk unload.
    if (api.Side == EnumAppSide.Server) {
      _lastDripHours = GameTime.NowHours(api.World);
      if (DripsByGameTime)
        RegisterGameTickListener(OnServerTick, 1000);
    }
  }

  #endregion

  #region Deposit / withdraw (driven from the filler)

  /// <summary>The furnace whose layout holds this hopper, or null when it stands over none.</summary>
  public BlockEntityFurnaceCore? Furnace => Anchor.Resolve();

  /// <summary>Whether the furnace below charges <paramref name="stack"/>; false when the hopper
  /// stands over no furnace.</summary>
  public bool IsChargeItem(ItemStack? stack) =>
    Furnace is { } core && core.IsChargeItem(stack);

  /// <summary>The in-game error code for a deposit this hopper turns away whatever the stack, or null while it
  /// takes deposits. Its text is under <c>game:ingameerror-{code}</c>.</summary>
  protected virtual string? DepositRefusal => null;

  /// <summary>Whether the hopper takes its charge only as a full <see cref="ItemChargingBox"/> tipped in whole, and
  /// refuses loose stock. False by default.</summary>
  protected virtual bool TakesBoxesOnly => false;

  /// <summary>Called on the server before a full box's load is offered to the tank, with the tank as it stands. Does
  /// nothing by default.</summary>
  /// <param name="load">The load about to be tipped in.</param>
  protected virtual void BeforeBoxTipped(ItemStack load) { }

  /// <summary>Called on the server after a box's load has been tipped into the tank. Does nothing by default.</summary>
  /// <param name="load">The load tipped in.</param>
  protected virtual void OnBoxTipped(ItemStack load) { }

  /// <summary>Whether a click takes one item of <paramref name="stack"/> from the hand, at a hopper that otherwise
  /// takes only boxes. False by default.</summary>
  protected virtual bool TakesByHand(ItemStack stack) => false;

  /// <summary>Called on the server after one item has gone into the tank from the hand. Does nothing by default.</summary>
  /// <param name="item">The stack of one that went in.</param>
  protected virtual void OnTakenByHand(ItemStack item) { }

  /// <summary>Called on the server before a load enters the tank, with the tank as it stands. Does nothing by default.</summary>
  /// <param name="items">Items about to enter.</param>
  protected virtual void BeforeDeposit(int items) { }

  /// <summary>Whether the item dripping next is the furnace's bed, which burns at the crucible's round. False by default.</summary>
  protected virtual bool LaysBed => false;

  /// <summary>Whether the tank drips into the shaft; false holds the load where it is. True by default.</summary>
  protected virtual bool Dripping => true;

  /// <summary>Whether <paramref name="stack"/> can enter the tank: the hopper takes deposits, the stack is chargeable by the furnace below and matches the tank's held grade.</summary>
  public bool Accepts(ItemStack? stack) =>
    DepositRefusal == null && IsChargeItem(stack) && Follows(Tail, stack!);

  private ItemStack? Tail => _queue.Count > 0 ? _queue[^1] : _tank;

  // Whether a stack may lie behind the tail: the same stack, or at a door that queues metal one form of scrap after another.
  private bool Follows(ItemStack? tail, ItemStack stack) =>
    tail == null
    || SameStack(tail, stack)
    || (
      QueuesMetal
      && ItemChargingBox.UnitsPerItem(tail) > 0
      && ItemChargingBox.UnitsPerItem(stack) > 0
    );

  /// <summary>Moves burden from <paramref name="fromSlot"/> into the tank, capped by remaining room; server side.</summary>
  /// <returns>True when anything moved.</returns>
  public bool TryDeposit(ItemSlot fromSlot, bool wholeStack) {
    ItemStack? incoming = fromSlot.Itemstack;
    if (!Accepts(incoming))
      return false;

    int room = (CapacityUnits - TankUnits) / Math.Max(1, UnitsOf(incoming!));
    int take = Math.Min(wholeStack ? fromSlot.StackSize : 1, room);
    if (take <= 0)
      return false;

    BeforeDeposit(take);
    ItemStack added = incoming!.Clone();
    added.StackSize = take;
    Add(added);

    fromSlot.TakeOut(take);
    fromSlot.MarkDirty();
    MarkDirty();
    return true;
  }

  /// <summary>Tips <paramref name="load"/> into the tank whole; server side. Nothing moves unless the whole
  /// load is accepted and fits the room.</summary>
  /// <returns>True when the load went in.</returns>
  public bool TryDeposit(ItemStack load) => TryDeposit([load]);

  /// <summary>Tips <paramref name="loads"/>, the stacks of one box, into the tank whole, in order; server side.
  /// Nothing moves unless every stack is accepted behind the one before it and all of them fit the room.</summary>
  /// <returns>True when the loads went in.</returns>
  public bool TryDeposit(IReadOnlyList<ItemStack> loads) {
    if (loads.Count == 0 || !FitsWhole(loads))
      return false;

    BeforeDeposit(loads.Sum(load => load.StackSize));
    foreach (ItemStack load in loads)
      Add(load.Clone());
    return true;
  }

  /// <summary>Whether <see cref="TryDeposit(IReadOnlyList{ItemStack})"/> would take <paramref name="loads"/>.</summary>
  public bool FitsWhole(IReadOnlyList<ItemStack> loads) {
    int units = 0;
    ItemStack? tail = Tail;
    foreach (ItemStack load in loads) {
      if (
        load.StackSize <= 0
        || DepositRefusal != null
        || !IsChargeItem(load)
        || !Follows(tail, load)
      )
        return false;
      units += load.StackSize * UnitsOf(load);
      tail = load;
    }
    return units <= CapacityUnits - TankUnits;
  }

  // Lays a stack at the end of the tank, merged into the last stack when it is the same.
  private void Add(ItemStack stack) {
    if (_tank == null) {
      _tank = stack;
    } else {
      ItemStack tail = Tail!;
      if (SameStack(tail, stack)) {
        if (Burden.Is(tail))
          Burden.Blend(tail, tail.StackSize, stack, stack.StackSize);
        tail.StackSize += stack.StackSize;
      } else
        _queue.Add(stack);
    }
    MarkDirty();
  }

  /// <summary>Empties the tank, handing back every stack it held, the one dripping first (none when already empty).</summary>
  public List<ItemStack> TryWithdraw() {
    List<ItemStack> taken = [.. TankLoads];
    _tank = null;
    _queue.Clear();
    if (taken.Count > 0)
      MarkDirty();
    return taken;
  }

  // Same item, grade band and stamped ore; another band, family or ore stays a separate stack.
  private static bool SameStack(ItemStack? held, ItemStack? stack) =>
    held != null
    && stack?.Collectible == held.Collectible
    && Burden.SameGrade(stack, held)
    && KilnCharge.OreCode(stack) == KilnCharge.OreCode(held);

  #endregion

  #region Interaction

  /// <summary>The in-game error code for a stack <paramref name="furnace"/> does not charge, naming
  /// what it does; its text is under <c>game:ingameerror-{code}</c>. <paramref name="stem"/> is the
  /// hopper's <see cref="LangStem"/>.</summary>
  public static string RefusalOf(BlockEntityFurnaceCore furnace, string stem) =>
    furnace switch {
      BlockEntityCokeOven => $"iiex-{stem}-cokeoven-refuses",
      BlockEntityCupolaFurnace => $"iiex-{stem}-cupola-refuses",
      BlockEntityCalciningKiln => $"iiex-{stem}-kiln-refuses",
      _ => $"iiex-{stem}-blastfurnace-refuses",
    };

  /// <summary>One right-click on the hopper, run on both sides: a held stack is deposited (<paramref name="whole"/>
  /// for the whole stack), or for a box-only hopper a held box is tipped in, and a stack it takes by hand gives one
  /// item whatever <paramref name="whole"/> says; an empty hand does nothing. The client only swings the hand and
  /// plays the sound for a click the server will take; the server moves the stock.</summary>
  /// <remarks>A hopper with a <see cref="DepositRefusal"/> sends it and takes nothing. Over no furnace a held stack does nothing; a stack the furnace does not charge is refused
  /// by name, a mismatched grade reported, and a full tank passes silently (shown by block info). An item taken by
  /// hand goes into an empty tank whatever its units; a tank holding a load refuses one it has not the room
  /// for.</remarks>
  public void Use(IPlayer byPlayer, bool whole) {
    ItemSlot? active = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (Api.Side == EnumAppSide.Client) {
      if (active?.Itemstack is { } carried && TakesOnClient(carried))
        HandFeedback.Play(
          Api.World,
          byPlayer,
          TakesByHand(carried)
            ? IiexSounds.Tumble
            : ItemChargingBox.FillSound(carried),
          Pos
        );
      return;
    }
    if (active?.Itemstack is { } part && TakesByHand(part)) {
      UseByHand(byPlayer, active);
      return;
    }
    if (active?.Empty == false && TakesBoxesOnly) {
      UseBox(byPlayer, active);
      return;
    }
    if (active?.Empty == false) {
      BlockEntityFurnaceCore? furnace = Furnace;
      AssetLocation sound = ItemChargingBox.FillSound(active.Itemstack!);
      if (DepositRefusal is { } refusal)
        (byPlayer as IServerPlayer)?.SendIngameError(refusal);
      else if (furnace != null && !furnace.IsChargeItem(active.Itemstack))
        (byPlayer as IServerPlayer)?.SendIngameError(
          RefusalOf(furnace, LangStem)
        );
      else if (furnace != null && TryDeposit(active, whole))
        HandFeedback.Play(Api.World, byPlayer, sound, Pos);
      else if (furnace != null && !IsFull)
        (byPlayer as IServerPlayer)?.SendIngameError(
          $"iiex-{LangStem}-wronggrade"
        );
      return;
    }
  }

  // What the client expects the server to take from the hand: one item the hopper takes by hand, a full box the
  // tank has room for at a boxes-only hopper, else a chargeable stack.
  private bool TakesOnClient(ItemStack held) =>
    TakesByHand(held)
      ? HandRefusal(held) == null
      : DepositRefusal == null
        && Furnace != null
        && (
          TakesBoxesOnly
            ? ItemChargingBox.FullLoads(Api.World, held) is { } loads
              && FitsWhole(loads)
            : Accepts(held) && !IsFull
        );

  // The error code that turns a hand item away, or null when it goes in.
  private string? HandRefusal(ItemStack held) =>
    DepositRefusal
    ?? (
      _tank == null ? null
      : !Follows(Tail, held) ? $"iiex-{LangStem}-wronggrade"
      : TankUnits + UnitsOf(held) > CapacityUnits ? $"iiex-{LangStem}-noroom"
      : null
    );

  private void UseByHand(IPlayer byPlayer, ItemSlot active) {
    ItemStack item = active.Itemstack!.Clone();
    item.StackSize = 1;
    if (HandRefusal(item) is { } refusal) {
      (byPlayer as IServerPlayer)?.SendIngameError(refusal);
      return;
    }
    BeforeDeposit(1);
    Add(item.Clone());
    active.TakeOut(1);
    active.MarkDirty();
    OnTakenByHand(item);
    HandFeedback.Play(Api.World, byPlayer, IiexSounds.Tumble, Pos);
  }

  // A box held at a boxes-only hopper: a full one tips in whole and goes empty; loose stock and a part-full box are refused by name.
  private void UseBox(IPlayer byPlayer, ItemSlot active) {
    var server = byPlayer as IServerPlayer;
    ItemStack? held = active.Itemstack;
    BlockEntityFurnaceCore? furnace = Furnace;
    if (DepositRefusal is { } refusal)
      server?.SendIngameError(refusal);
    else if (!ItemChargingBox.IsBox(held))
      server?.SendIngameError(
        furnace is BlockEntityCupolaFurnace
          ? RefusalOf(furnace, LangStem)
          : $"iiex-{LangStem}-loose"
      );
    else if (furnace == null)
      return;
    else if (ItemChargingBox.FullLoads(Api.World, held) is not { } loads)
      server?.SendIngameError($"iiex-{LangStem}-boxpart");
    else if (!loads.All(furnace.IsChargeItem))
      server?.SendIngameError(RefusalOf(furnace, LangStem));
    else if (!FitsAnyOrder(loads))
      server?.SendIngameError($"iiex-{LangStem}-wronggrade");
    else if (!BeforeAndDeposit(loads))
      server?.SendIngameError($"iiex-{LangStem}-boxroom");
    else {
      ItemChargingBox.Empty(held!);
      active.MarkDirty();
      OnBoxTipped(loads[0]);
      HandFeedback.Play(
        Api.World,
        byPlayer,
        ItemChargingBox.FillSound(loads[0]),
        Pos
      );
    }
  }

  // Whether the stacks mix with the tank's tail; false is a grade the tank holds apart.
  private bool FitsAnyOrder(IReadOnlyList<ItemStack> loads) {
    ItemStack? tail = Tail;
    foreach (ItemStack load in loads) {
      if (!Follows(tail, load))
        return false;
      tail = load;
    }
    return true;
  }

  private bool BeforeAndDeposit(IReadOnlyList<ItemStack> loads) {
    BeforeBoxTipped(loads[0]);
    return TryDeposit(loads);
  }

  /// <summary>The right-click hints: tip a box, or pour in one and the stack; and drop in a part where the hopper
  /// takes one by hand. The furnace's
  /// charge stacks are resolved once per furnace kind into <paramref name="chargeStacks"/>.</summary>
  public List<WorldInteraction> InteractionHelp(
    IWorldAccessor world,
    Dictionary<Type, ItemStack[]> chargeStacks
  ) {
    var help = new List<WorldInteraction>();
    if (Furnace is { } furnace) {
      Type kind = furnace.GetType();
      if (!chargeStacks.TryGetValue(kind, out ItemStack[]? stacks))
        chargeStacks[kind] = stacks = [
          .. world
            .Items.Where(item => item?.Code != null)
            .Select(item => new ItemStack(item))
            .Where(furnace.IsChargeItem),
          .. world
            .Blocks.Where(block => block?.Code != null)
            .Select(block => new ItemStack(block))
            .Where(TakesByHand),
        ];
      ItemStack[] parts = [.. stacks.Where(TakesByHand)];
      if (parts.Length > 0)
        help.Add(
          new WorldInteraction {
            ActionLangCode = $"iiex:{LangStem}-help-part",
            MouseButton = EnumMouseButton.Right,
            Itemstacks = parts,
          }
        );
      if (stacks.Length > 0 && TakesBoxesOnly)
        help.Add(
          new WorldInteraction {
            ActionLangCode = $"iiex:{LangStem}-help-tip",
            MouseButton = EnumMouseButton.Right,
            Itemstacks =
            [
              .. world
                .Items.Where(ItemChargingBox.IsBoxItem)
                .Select(i => new ItemStack(i)),
            ],
          }
        );
      else if (stacks.Length > 0) {
        help.Add(
          new WorldInteraction {
            ActionLangCode = $"iiex:{LangStem}-help-add",
            MouseButton = EnumMouseButton.Right,
            Itemstacks = stacks,
          }
        );
        help.Add(
          new WorldInteraction {
            ActionLangCode = $"iiex:{LangStem}-help-addstack",
            MouseButton = EnumMouseButton.Right,
            HotKeyCode = "ctrl",
            Itemstacks = stacks,
          }
        );
      }
    }

    return help;
  }

  #endregion

  #region Continuous drip

  /// <summary>The column a drip of <paramref name="material"/> is laid on and the room left in it, or null;
  /// the furnace's lowest column unless a hopper narrows it.</summary>
  protected virtual ChargeColumn? NextColumn(
    BlockEntityFurnaceCore core,
    string material,
    out int room
  ) => core.NextChargeColumn(material, null, FuelOnFuel, out room);

  /// <summary>Whether fuel may lie on a column topped with fuel; false by default.</summary>
  protected virtual bool FuelOnFuel => false;

  /// <summary>Calendar time of the previous drip tick, in game hours; not saved.</summary>
  private double _lastDripHours;

  /// <summary>Units owed to the shaft from earlier drip ticks; negative while an item laid on credit is paid for.</summary>
  private double _dripOwed;

  /// <summary>Whether the drip counts calendar time, so a charged furnace fills through a sleep, rather than real seconds. True by default.</summary>
  protected virtual bool DripsByGameTime => true;

  /// <summary>Drip units a second the tank earns: <c>ChargeDropPerSecond</c> by default.</summary>
  protected virtual int DripUnitsPerSecond =>
    Math.Max(1, IiexValues.ChargeDropPerSecond);

  /// <summary>Drip units one item of <paramref name="stack"/> costs: a share of a box's drip time, so a full box of
  /// <see cref="ItemChargingBox.ItemMeasure"/> items drips in <c>ChargeBurdenBoxSeconds</c> as burden and
  /// <c>ChargeFuelBoxSeconds</c> as fuel, whatever the items.</summary>
  protected virtual double DripCostOf(ItemStack stack) =>
    DripUnitsPerSecond
    * (
      BlockEntityFurnaceCore.IsFuelStack(stack)
        ? IiexValues.ChargeFuelBoxSeconds
        : IiexValues.ChargeBurdenBoxSeconds
    )
    / ItemChargingBox.ItemMeasure;

  /// <summary>One drip: lays <see cref="DripUnitsPerSecond"/> units a second, an item at a time at <see cref="UnitsOf"/> units, each onto the shaft column the furnace nominates at that moment, then reconciles blocks. A item laid on credit leaves the tick in debt that the next ticks pay before another lays. A game-time drip earns its units for the calendar hours since the last tick, a real-time one for each tick; the tank, the room or the units owed end it.</summary>
  protected void OnServerTick(float dt) {
    double now = GameTime.NowHours(Api.World);
    double hours = Math.Max(0.0, now - _lastDripHours);
    _lastDripHours = now;

    if (!Dripping)
      return;
    if (_tank == null || _tank.StackSize <= 0) {
      _dripOwed = 0;
      return;
    }
    if (Anchor.Resolve() is not { IsPartlyUnloaded: false } core)
      return;

    _dripOwed +=
      DripUnitsPerSecond
      * (DripsByGameTime ? hours * GameTime.MachineSecondsPerHour : 1.0);
    bool dripped = false;
    bool stalled = false;
    while (_dripOwed >= 1 - 1e-6 && _tank != null) {
      // The column stores a code string; an unresolved item reads null here and the drip holds.
      string? material = _tank.Collectible?.Code?.ToShortString();
      if (string.IsNullOrEmpty(material) || !core.IsChargeCode(material)) {
        stalled = true;
        break;
      }
      ChargeColumn? column = NextColumn(core, material, out int room);
      if (column == null || room <= 0) {
        stalled = true;
        break; // shaft full, or the band order refuses this material anywhere
      }

      int perItem = Math.Max(1, core.ChargeUnitsOf(_tank));
      if (room < perItem) {
        stalled = true;
        break;
      }

      // The mix rides along, read off the tank: burden's flux ratio must reach the raceway intact.
      column.Push(
        material,
        perItem,
        core.ChargeTemperature,
        Burden.Read(_tank),
        core.RoundFor(material, column, LaysBed),
        KilnCharge.Is(_tank) ? KilnCharge.OreCode(_tank) ?? "" : ""
      );

      _dripOwed -= DripCostOf(_tank);
      _tank.StackSize -= 1;
      if (_tank.StackSize <= 0)
        _tank = TakeNextStack();
      dripped = true;
    }

    if (stalled || _tank == null)
      _dripOwed = Math.Min(_dripOwed, 1.0);
    if (!dripped)
      return;

    // Blocks appear as a column crosses a boundary; every surviving pile republishes its mesh snapshot.
    core.SyncChargeBlocks();
    // The shaft total is the core's, and this hopper's HUD reads it; the piles redraw themselves.
    core.MarkDirty();

    ExParticles.FallingDust(Api.World, Pos.DownCopy());
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.4f, 16f);
    MarkDirty();
  }

  // The stack after the one that has just run out, moved up to drip; null when the tank is empty.
  private ItemStack? TakeNextStack() {
    if (_queue.Count == 0)
      return null;
    ItemStack next = _queue[0];
    _queue.RemoveAt(0);
    return next;
  }

  #endregion

  #region Heap

  /// <summary>The surface the tank's load is drawn on as a heap; null draws none.</summary>
  protected virtual ChargeHeap.Surface? HeapSurface => null;

  // What the heap draws: the tank's stock and height step; null when no heap is drawn.
  private string? HeapDrawn =>
    HeapSurface == null || _tank?.Collectible is not { } stock
      ? null
      : $"{stock.Code}|{ChargeHeap.StepOf(TankUnits, CapacityUnits)}";

  internal int HeapSeed =>
    unchecked(Pos.X * 7919 + Pos.Y * 104729 + Pos.Z * 1299709);

  private MeshData? _heapMesh;
  private string? _heapKey;

  /// <summary>How many times the heap's mesh has been built on this client; it changes only with the tank's
  /// stock or height step, not with each drip.</summary>
  internal int HeapBuilds { get; private set; }

  /// <summary>Adds the tank's heap to the chunk mesh when <see cref="HeapSurface"/> is set; the block's own
  /// drawing is the base's.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool skip = base.OnTesselation(mesher, tesselator);
    if (
      Api is not ICoreClientAPI capi
      || HeapSurface is not { } surface
      || _tank is not { Collectible: { } collectible } tank
    )
      return skip;

    int step = ChargeHeap.StepOf(TankUnits, CapacityUnits);
    string code = collectible.Code.ToString();
    var positions = new Dictionary<string, TextureAtlasPosition> {
      [code] = BedStockTextures.PositionOf(capi, collectible),
    };
    string key = $"{code}|{step}|{Pos}";
    if (key != _heapKey) {
      _heapMesh = BuildHeap(tesselator, tank, code, step, positions, surface);
      _heapKey = key;
      HeapBuilds++;
    }
    if (_heapMesh != null)
      mesher.AddMeshData(_heapMesh);
    return skip;
  }

  /// <inheritdoc/>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _heapMesh = null;
    _heapKey = null;
  }

  private MeshData? BuildHeap(
    ITesselatorAPI tesselator,
    ItemStack tank,
    string code,
    int step,
    Dictionary<string, TextureAtlasPosition> positions,
    ChargeHeap.Surface surface
  ) {
    BedRole role = ChargeHeap.RoleOf(tank);
    int seed = HeapSeed;
    ShapeElement[] elements = ChargeHeap.Elements(
      ChargeHeap.Pieces(code, role, step, seed, surface),
      code,
      role,
      positions,
      surface
    );
    if (elements.Length == 0)
      return null;

    tesselator.TesselateShape(
      "chargeheap",
      new Shape { Elements = elements, Textures = [] },
      out MeshData mesh,
      new BlockEntityBeddingFloor.LayerTextures(positions)
    );
    if (surface.TiltX != 0f)
      mesh.Rotate(
        new Vec3f(
          (float)(surface.X / 16),
          (float)(surface.TopY / 16),
          (float)(surface.PivotZ / 16)
        ),
        surface.TiltX * GameMath.DEG2RAD,
        0,
        0
      );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  #endregion

  #region Serialization

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    var queue = new TreeAttribute();
    for (int i = 0; i < _queue.Count; i++)
      queue.SetItemstack(i.ToString(), _queue[i]);
    tree["queue"] = queue;
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    foreach (ItemStack stack in _queue)
      stack.Collectible?.OnStoreCollectibleMappings(
        Api.World,
        new DummySlot(stack),
        blockIdMapping,
        itemIdMapping
      );
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    _queue.RemoveAll(s =>
      !s.FixMapping(oldBlockIdMapping, oldItemIdMapping, worldForResolve)
    );
    foreach (ItemStack stack in _queue)
      stack.Collectible?.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(stack),
        oldBlockIdMapping,
        oldItemIdMapping,
        resolveImports
      );
    // The world lacks the dripping stack's item: the line moves up.
    _tank ??= TakeNextStack();
  }

  /// <summary>Reads the tank. The server syncs the tank without a redraw packet; the client redraws itself here
  /// when the heap it draws changed.</summary>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    string? drawnBefore = HeapDrawn;
    base.FromTreeAttributes(tree, worldForResolving);
    // An unresolved stack (a missing item) or a zero stack reads as empty.
    if (_tank?.Collectible == null || _tank.StackSize <= 0)
      _tank = null;
    _queue.Clear();
    if (_tank != null && tree.GetTreeAttribute("queue") is { } queue)
      foreach (var (_, attribute) in queue) {
        ItemStack? stack = (attribute as ItemstackAttribute)
          ?.value?.Clone()
          .ResolvedOrDropped(worldForResolving, "queue");
        if (stack != null && stack.StackSize > 0)
          _queue.Add(stack);
      }
    if (Api?.Side == EnumAppSide.Client && HeapDrawn != drawnBefore)
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region HUD

  /// <summary>Appends the lines a hopper adds under the tank line for the load it holds; none by default.</summary>
  /// <param name="dsc">The block-info text being built.</param>
  /// <param name="tank">The held load, never empty.</param>
  protected virtual void AppendLoadInfo(StringBuilder dsc, ItemStack tank) { }

  /// <summary>Whether block info lists the box's working lines (the tank, the shaft's charge); false while the
  /// part is unbuilt.</summary>
  protected virtual bool ShowsWorkingInfo => true;

  /// <summary>Whether block info lists the shaft's charge lines for the player looking at the part.</summary>
  /// <param name="forPlayer">The player reading the info; null when none is.</param>
  protected virtual bool ShowsShaftChargeInfo(IPlayer? forPlayer) => true;

  /// <summary>Whether the tank line is left out of block info because a subclass joins <see cref="TankLine"/> onto
  /// another line.</summary>
  protected virtual bool FoldsTankLine => false;

  /// <summary>The line of what the tank holds, or that it is empty.</summary>
  protected string TankLine() =>
    _tank == null || _tank.StackSize <= 0
      ? Lang.Get($"iiex:{LangStem}-empty")
      : Lang.Get(
        $"iiex:{LangStem}-holds",
        TankUnits,
        CapacityUnits,
        _queue.Count > 0 ? Lang.Get("iiex:tunneldoor-mixed") : _tank.GetName()
      );

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!ShowsWorkingInfo)
      return;
    if (!FoldsTankLine)
      dsc.AppendLine(TankLine());
    if (_tank is { StackSize: > 0 })
      AppendLoadInfo(dsc, _tank);
    // No "which furnace this burden is for" line: one burden item means a hopper cannot be mis-loaded.

    // The shaft may hold burden with the tank empty; this runs regardless of the tank lines above.
    if (ShowsShaftChargeInfo(forPlayer))
      Anchor.Resolve()?.AppendShaftChargeInfo(dsc);
  }

  #endregion
}
