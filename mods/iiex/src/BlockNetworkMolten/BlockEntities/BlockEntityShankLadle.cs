using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>
/// Block entity for the shank ladle. Stores up to <see cref="MaxUnitAmount"/> units
/// of a single liquid metal with slag floating over it as an <see cref="ILiquidMetalSink"/>, tracks its
/// temperature/hardening, and yields cast or chiselled metal and slag when emptied.
/// </summary>
[BlockEntityRegister]
public class BlockEntityShankLadle
  : ExBlockEntity,
    ILiquidMetalSink,
    IMoltenSurface,
    IMoltenHeld,
    IChiselableMolten {
  // The stack is the saved thing: "contents" and its units, slag beside them when any stands.
  private static readonly MoltenHoldKeys HoldKeys = MoltenHoldKeys.OfStack(
    "contents",
    "currentUnitAmount",
    SlagKey
  );

  private readonly MoltenHold _hold;

  /// <inheritdoc/>
  public IReadOnlyList<MoltenHold> MoltenHolds => [_hold];

  // Set from BeginFill to OnPourOver.
  private bool _pourAccepted;

  /// <summary>The metal currently stored, or <c>null</c> when empty.</summary>
  public ItemStack? MetalContent {
    get => _hold.Carrier;
    set => _hold.Hold(value, _hold.Units, _hold.Slag);
  }

  /// <summary>Units of metal currently held.</summary>
  public int CurrentUnitAmount {
    get => _hold.Units;
    set => _hold.Units = value;
  }

  /// <summary>Units of slag floating over <see cref="MetalContent"/>; 0 when none or when the ladle holds slag
  /// alone, which is <see cref="MetalContent"/> itself.</summary>
  public int SlagUnits {
    get => _hold.Slag;
    set => _hold.Hold(_hold.Carrier, _hold.Units, value);
  }

  /// <summary>Units held, metal and slag together; the capacity, cooling and surface count by it.</summary>
  public int Held => CurrentUnitAmount + SlagUnits;

  /// <summary>Tree key of the slag units, beside the metal's unit count in the entity and in a carried stack.</summary>
  public const string SlagKey = "slagUnits";

  /// <summary>Maximum units this ladle can hold. Set from the block's <c>maxUnits</c> attribute in
  /// <see cref="Initialize"/>; the config default covers the pre-init window.</summary>
  public int MaxUnitAmount = IiexValues.ShankLadleMaxUnits;

  private ShankLadleSurfaceRenderer? _renderer;

  /// <summary>The fuel of the cover laid on the bath (<see cref="LadleCover.Charcoal"/> or
  /// <see cref="LadleCover.Coke"/>), or <c>null</c> for a bare bath; cleared when the ladle is emptied.</summary>
  public string? Cover;

  // Cooldown rate for the stored metal, from the bath the units fill and the cover.
  private float ContentCooldownSpeed => LadleCooling.ShankRate(Held, Cover);

  /// <summary>Temperature (deg C) of the stored metal, or 0 when empty.</summary>
  public float Temperature =>
    MetalContent == null
      ? 0f
      : MoltenMetal.GetTemperature(Api.World, MetalContent);

  /// <summary>The stored metal's temperature, liquid or set; null when empty.</summary>
  public float? SurfaceTemperature =>
    MetalContent != null && CurrentUnitAmount > 0 ? Temperature : null;

  /// <summary>Whether the ladle holds metal at or above its melting point; below it the metal is set.</summary>
  public bool SurfaceLiquid =>
    MetalContent != null && CurrentUnitAmount > 0 && !IsSet;

  /// <summary>Whether the stored metal has cooled below its hardened threshold.</summary>
  public bool IsHardened =>
    MetalContent != null && MoltenMetal.IsHardened(Api.World, MetalContent);

  /// <summary>Whether the ladle is filled to capacity.</summary>
  public bool IsFull => Held >= MaxUnitAmount;

  #region Incandescent block light
  private byte _lastGlow;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  /// <summary>Block-light value (0-24) emitted from the hot metal, in <see cref="HeatGlow.Light"/>'s steps; 0
  /// when empty or cool.</summary>
  public byte GlowLightLevel {
    get {
      if (Api?.World == null || MetalContent == null || CurrentUnitAmount <= 0)
        return 0;
      return HeatGlow.Light(
        MoltenMetal.GetTemperature(Api.World, MetalContent),
        _lastGlow
      );
    }
  }

  /// <summary>Takes the old light out and re-lights the block when the glow level shifts.</summary>
  private void UpdateGlow() {
    byte old = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, old, RecheckGlow);
    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, old, _lastGlow, Pos);
  }

  private void RecheckGlow() {
    byte old = _lastGlow;
    UpdateGlow();
    if (_lastGlow != old)
      MarkDirty();
  }

  private readonly GlowHold _glow = new();
  private bool _glowSaved;
  #endregion

  /// <summary>Whether the ladle still carries its wet daubing; a wet ladle takes no metal.</summary>
  public bool IsWet => BlockShankLadle.IsWet(Block);

  /// <inheritdoc/>
  // Hardened contents are allowed: fresh molten metal of the same type tops up the ladle, and re-melts it once the
  // mean reaches the melting point.
  public bool CanReceiveAny => !IsFull && !IsWet;

  /// <inheritdoc/>
  /// <remarks>Slag floats over any metal and a metal goes in under slag; two metals refuse each other, and so do
  /// slag and puddling cinder.</remarks>
  public bool CanReceive(ItemStack metal) {
    if (IsFull || IsWet)
      return false;
    if (MetalContent == null || CurrentUnitAmount <= 0)
      return true;
    BathNow.Add(
      metal.Collectible.Code.ToString(),
      1,
      0f,
      MaxUnitAmount,
      out int taken
    );
    return taken > 0;
  }

  private MoltenBath BathNow =>
    MetalContent == null || CurrentUnitAmount <= 0
      ? MoltenBath.Empty
      : new MoltenBath(
        MetalContent.Collectible.Code.ToString(),
        CurrentUnitAmount,
        SlagUnits,
        Temperature
      );

  /// <summary>Whether a ladle holding <paramref name="content"/> in <paramref name="units"/> units is of another
  /// metal than <paramref name="metalCode"/>; false when it holds none. Slag is no metal here: it floats on any
  /// metal and a metal goes under it. Slag and puddling cinder are of other metals to each other.</summary>
  /// <param name="content">The carrier stack of the ladle's metal; may be null.</param>
  /// <param name="units">Units held.</param>
  /// <param name="metalCode">Item code of the incoming metal.</param>
  public static bool HoldsOtherMetal(
    ItemStack? content,
    int units,
    string metalCode
  ) =>
    content != null
    && units > 0
    && content.Collectible.Code.ToString() != metalCode
    && (
      MoltenMetal.IsSeparateSlag(metalCode)
      || MoltenMetal.IsSeparateSlag(content.Collectible.Code.ToString())
      || !MoltenMetal.IsSlag(metalCode)
        && !MoltenMetal.IsSlag(content.Collectible.Code.ToString())
    );

  /// <summary>Whether this ladle refuses <paramref name="metalCode"/> for the metal it holds; a wet ladle is not
  /// asked, and a full ladle of the same metal refuses for room, not for the metal.</summary>
  /// <param name="metalCode">Item code of the incoming metal.</param>
  public bool RefusesMetal(string metalCode) =>
    !IsWet && HoldsOtherMetal(MetalContent, CurrentUnitAmount, metalCode);

  /// <inheritdoc/>
  public void BeginFill(Vec3d hitPosition) =>
    _pourAccepted = InPrincipalCell(hitPosition);

  // Whether a hit, in the principal cell's frame, lies over that cell rather than over a filler's.
  internal static bool InPrincipalCell(Vec3d hit) =>
    hit.X is >= 0 and <= 1 && hit.Z is >= 0 and <= 1;

  /// <inheritdoc/>
  /// <remarks>Takes nothing unless the pour began over the bowl.</remarks>
  public void ReceiveLiquidMetal(
    ItemStack metal,
    ref int amount,
    float temperature
  ) {
    if (!_pourAccepted || amount <= 0 || !CanReceive(metal))
      return;

    // Units with no metal, as a schematic paste that lost the item leaves them, give way to what arrives.
    if (MetalContent == null)
      _hold.Clear();
    _hold.ReadCarrier(Api.World);
    amount -= _hold.RunIn(
      Api.World,
      amount,
      metal,
      temperature,
      MaxUnitAmount,
      LadleCooling.ShankRate(Math.Min(Held + amount, MaxUnitAmount), Cover)
    );
  }

  /// <summary>Lays the cover of the fuel the player holds on the bath, taking <c>IiexConfig.ShankLadleCoverItems</c>
  /// pieces; the stored metal cools at the covered rate from then on.</summary>
  /// <param name="byPlayer">The player; the click is theirs only when they hold a fuel.</param>
  /// <returns>True when the click is a cover's: the ladle holds metal, bare, and the player holds charcoal, coke or
  /// another fuel, which is refused.
  /// The cover is laid on the server only, and only when the held stack covers its cost.</returns>
  public bool TryCover(IPlayer byPlayer) {
    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (MetalContent == null || CurrentUnitAmount <= 0 || Cover != null)
      return false;
    if (LadleCover.FuelOf(slot?.Itemstack) is not { } fuel)
      return LadleCover.Refuse(
        byPlayer,
        slot?.Itemstack,
        IiexValues.ShankLadleCoverItems
      );
    if (
      Api.Side == EnumAppSide.Server
      && LadleCover.Pay(byPlayer, slot!, IiexValues.ShankLadleCoverItems)
    ) {
      Cover = fuel;
      MoltenMetal.SyncCooldownSpeed(
        Api.World,
        MetalContent,
        ContentCooldownSpeed
      );
      UpdateRenderer();
      MarkDirty();
    }
    return true;
  }

  /// <inheritdoc/>
  public void OnPourOver() {
    _pourAccepted = false;
    MarkDirty();
  }

  public BlockEntityShankLadle() {
    _hold = new MoltenHold(ArrivalHeat.Mean, OnMetalIn);
    Behaviors.Add(new BEBehaviorFastForward(this, _ => OnServerTick(), 1000));
  }

  private void OnMetalIn() {
    UpdateRenderer();
    UpdateGlow();
    MarkDirty();
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    // Adopts the ladle's authored capacity from the injected def's attributes.
    if (Block is BlockShankLadle ladle)
      MaxUnitAmount = ladle.MaxUnits;

    if (api.Side == EnumAppSide.Client) {
      InitRenderer((ICoreClientAPI)api);
      UpdateRenderer();
      // Refreshes the surface from the stack's live temperature between syncs.
      RegisterGameTickListener(_ => UpdateRenderer(), 1000);
    }
  }

  // Server tick: keeps the stored metal's cooldown rate in step with the live config, then fades the
  // incandescent glow as it cools.
  private void OnServerTick() {
    if (MetalContent != null && CurrentUnitAmount > 0)
      MoltenMetal.SyncCooldownSpeed(
        Api.World,
        MetalContent,
        ContentCooldownSpeed
      );
    UpdateGlow();
  }

  private void InitRenderer(ICoreClientAPI capi) {
    if (this.IsOverAir())
      return;
    _renderer = new ShankLadleSurfaceRenderer(
      Pos,
      capi,
      Block,
      BlockShankLadle.ConstructionOf(Block)
    );
    capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
  }

  private void UpdateRenderer() {
    if (_renderer == null)
      return;

    if (MetalContent == null || CurrentUnitAmount <= 0) {
      _renderer.Units = 0;
      return;
    }

    _renderer.Units = Held;
    _renderer.Cover = Cover;
    _renderer.MaxUnits = MaxUnitAmount;
    _renderer.Temperature = MetalContent.Collectible.GetTemperature(
      Api.World,
      MetalContent
    );
    _renderer.MetalStack =
      SlagUnits > 0
        ? MoltenMetal.CreateStack(
          Api.World,
          MetalRegistry.MoltenItemOf("slag").ToString(),
          _renderer.Temperature
        )
        : MetalContent;
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    _renderer?.Dispose();
    _renderer = null;
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _renderer?.Dispose();
    _renderer = null;
    base.OnBlockUnloaded();
  }

  #region Chisel-out (IChiselableMolten)

  bool IChiselableMolten.HasChiselableContent =>
    MetalContent != null && CurrentUnitAmount > 0 && IsHardened;

  bool IChiselableMolten.CanChiselOut =>
    ((IChiselableMolten)this).HasChiselableContent;

  // Set is below the metal's melting point, however hot.
  bool IChiselableMolten.CanBreakOut => IsSet;

  string? IChiselableMolten.ChiselBlockedError => null;

  private bool IsSet =>
    MetalContent != null
    && CurrentUnitAmount > 0
    && IsSetMetal(Api.World, MetalContent);

  /// <summary>Whether ladle metal is below its melting point, the line a ladle's metal is set at wherever the ladle is held, placed or parked.</summary>
  public static bool IsSetMetal(IWorldAccessor world, ItemStack metal) =>
    MoltenMetal.GetTemperature(world, metal)
    < MoltenMetal.MeltingPointOf(world, metal);

  /// <summary>Server-side: empties the ladle and returns what it held, metal as bits and slag as lumps, 5 units
  /// each.</summary>
  /// <returns>The recovery stacks, metal first; empty off the server, when the metal has not set or is empty.</returns>
  public IReadOnlyList<ItemStack> ChiselOutAll() {
    if (Api?.Side != EnumAppSide.Server || MetalContent == null || !IsSet)
      return [];

    IReadOnlyList<ItemStack> recovered = Recovery();
    _hold.Clear();
    Cover = null;
    UpdateRenderer();
    UpdateGlow();
    MarkDirty();
    return recovered;
  }

  /// <summary>As <see cref="ChiselOutAll"/>, the first stack only.</summary>
  public ItemStack? ChiselOut() => ChiselOutAll().FirstOrDefault();

  private List<ItemStack> Recovery() {
    var stacks = new List<ItemStack>();
    if (MetalContent == null || CurrentUnitAmount <= 0)
      return stacks;
    void Add(AssetLocation code, int units) {
      if (
        units > 0
        && MoltenChisel.BuildRecovery(
          Api.World,
          code,
          Temperature,
          units,
          slagFallback: MoltenMetal.IsSlag(code.ToString())
        )
          is { } stack
      )
        stacks.Add(stack);
    }
    Add(MetalContent.Collectible.Code, CurrentUnitAmount);
    Add(MetalRegistry.MoltenItemOf("slag"), SlagUnits);
    return stacks;
  }

  #endregion

  /// <summary>Drops for the bath inside the ladle when it is broken: metal bits and slag lumps at 5 units each for a
  /// set charge, tap cinder for set puddling cinder, none for a liquid one, which spills.</summary>
  public ItemStack[] GetMetalDrops() =>
    MetalContent == null || CurrentUnitAmount <= 0 || SurfaceLiquid
      ? []
      : [.. Recovery()];

  // "contents" is written unconditionally, even when empty.
  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "contents",
      tree => {
        _hold.Save(tree, HoldKeys);
        if (Cover != null)
          tree.SetString(LadleCover.Key, Cover);
      },
      (tree, world) => {
        _hold.Load(tree, HoldKeys, world);
        Cover = tree.GetString(LadleCover.Key);
      }
    );

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolve
  ) {
    base.FromTreeAttributes(tree, worldForResolve);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    }
    if (Api?.Side == EnumAppSide.Client) {
      UpdateRenderer();
      if (!_glowSaved)
        UpdateGlow();
      GlowRelight.Follow(this, before, _lastGlow, Pos);
    }
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    if (MetalContent == null || CurrentUnitAmount <= 0) {
      dsc.AppendLine(
        Lang.Get("iiex:moltenshankladle-info-empty", MaxUnitAmount)
      );
      return;
    }

    // The ladle labels its in-between state "soft": re-meltable.
    string state = Lang.Get(
      MoltenMetal.StateOf(Api.World, MetalContent) switch {
        MoltenState.Liquid => "iiex:metalstate-liquid",
        MoltenState.Hardened => "iiex:metalstate-hardened",
        _ => "iiex:metalstate-soft",
      }
    );
    string name = MoltenMetal.DisplayName(
      MetalContent.Collectible.Code.ToString()
    );
    dsc.AppendLine(
      SlagUnits > 0
        ? Lang.Get(
          IiexLang.LadleInfoBathSlag,
          name,
          CurrentUnitAmount,
          SlagUnits,
          MaxUnitAmount,
          state,
          MoltenMetal.FormatTemperature(Temperature)
        )
        : Lang.Get(
          "iiex:moltenshankladle-info-content",
          CurrentUnitAmount,
          MaxUnitAmount,
          name,
          state,
          MoltenMetal.FormatTemperature(Temperature)
        )
    );
    if (Cover != null)
      dsc.AppendLine(Lang.Get("iiex:ladle-info-cover-" + Cover));
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    _hold.StoreMapping(Api.World, blockIdMapping, itemIdMapping);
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
    _hold.LoadMapping(worldForResolve, oldBlockIdMapping, oldItemIdMapping);
    if (MetalContent == null)
      return;

    var tempTree = MetalContent.Attributes["temperature"] as ITreeAttribute;
    if (tempTree?.HasAttribute("temperatureLastUpdate") == true)
      tempTree.SetDouble(
        "temperatureLastUpdate",
        GameTime.NowHours(worldForResolve)
      );
  }
}
