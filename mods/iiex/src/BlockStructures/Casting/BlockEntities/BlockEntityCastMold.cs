using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Casting.BlockEntities;

/// <summary>The cast-iron casting mold: reusable, a heat sink whose body temperature drives its block light.</summary>
[BlockEntityRegister]
public class BlockEntityCastMold : ExBlockEntity, ILiquidMetalSink {
  private readonly MoltenHold _hold = new(
    ArrivalHeat.Incoming,
    static () => { }
  );

  private static readonly MoltenHoldKeys ContentKeys = MoltenHoldKeys.OfStack(
    "contents",
    MoltenContents.MoldUnitsKey
  );

  /// <summary>The metal cast in the mold, or null when empty.</summary>
  public ItemStack? MetalContent {
    get => _hold.Carrier;
    set => _hold.Hold(value, _hold.Units);
  }

  /// <summary>Units of metal currently held.</summary>
  public int CurrentUnitAmount {
    get => _hold.Units;
    set => _hold.Units = value;
  }

  /// <summary>Units this mold takes for a full cast (the <c>requiredUnits</c> block attribute).</summary>
  public int MaxUnitAmount = 200;

  // The mold body's own temperature (C), source of the heat-sink glow; raised by a pour, decayed each tick.
  private float _moldTemperature;

  private byte _lastGlow;

  // Calendar hours at the last server tick; in memory, stamped at Initialize.
  private double _lastTickHours;
  private MoltenRenderer? _renderer;

  private static float ContentCooldownSpeed => IiexValues.MoltenCooldownSpeed;

  /// <summary>Temperature (C) of the cast metal, or 0 when empty.</summary>
  public float MetalTemperature =>
    MetalContent == null
      ? 0f
      : MoltenMetal.GetTemperature(Api.World, MetalContent);

  /// <summary>Whether the cast metal has cooled past its hardened threshold (ready to take out).</summary>
  public bool IsHardened =>
    MetalContent != null && MoltenMetal.IsHardened(Api.World, MetalContent);

  /// <summary>Whether the mold is filled to its required units.</summary>
  public bool IsFull => CurrentUnitAmount >= MaxUnitAmount;

  #region ILiquidMetalSink (pour in)

  /// <inheritdoc/>
  public bool CanReceiveAny => !IsFull;

  /// <inheritdoc/>
  public bool CanReceive(ItemStack metal) {
    if (IsFull)
      return false;
    if (
      MetalContent != null
      && !MetalContent.Collectible.Equals(
        MetalContent,
        metal,
        GlobalConstants.IgnoredStackAttributes
      )
    )
      return false;
    return GetMoldedStacks(metal) is { Length: > 0 };
  }

  /// <inheritdoc/>
  public void BeginFill(Vec3d hitPosition) { }

  /// <inheritdoc/>
  public void ReceiveLiquidMetal(
    ItemStack metal,
    ref int amount,
    float temperature
  ) {
    if (IsFull)
      return;
    if (
      MetalContent != null
      && !MetalContent.Collectible.Equals(
        MetalContent,
        metal,
        GlobalConstants.IgnoredStackAttributes
      )
    )
      return;

    amount -= _hold.RunIn(
      Api.World,
      amount,
      metal,
      temperature,
      MaxUnitAmount,
      ContentCooldownSpeed
    );

    // Heat sink: the body reaches a fraction of the poured metal's temperature, keeping whichever of
    // the two is hotter.
    float reached = temperature * IiexValues.CastMoldHeatSinkFraction;
    if (reached > _moldTemperature)
      _moldTemperature = reached;

    UpdateRenderer();
    UpdateGlow();
    MarkDirty();
  }

  /// <inheritdoc/>
  public void OnPourOver() => MarkDirty();

  #endregion

  #region Heat-sink glow

  /// <summary>Block-light value (0-24) from the hotter of the cast metal and the glowing mold body, in
  /// <see cref="HeatGlow.Light"/>'s steps.</summary>
  public byte GlowLightLevel {
    get {
      if (Api?.World == null)
        return 0;
      float hot = Math.Max(_moldTemperature, MetalTemperature);
      return HeatGlow.Light(hot, _lastGlow);
    }
  }

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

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

  #region Lifecycle + tick

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    MaxUnitAmount = Block.Attributes?["requiredUnits"].AsInt(200) ?? 200;

    if (api.Side == EnumAppSide.Client) {
      InitRenderer((ICoreClientAPI)api);
      UpdateRenderer();
      RegisterGameTickListener(_ => UpdateRenderer(), 1000);
    } else {
      _lastTickHours = GameTime.NowHours(api.World);
      RegisterGameTickListener(_ => OnServerTick(), 1000);
    }
  }

  /// <summary>Restores a cast carried in on the placing stack (a filled mold set back down).</summary>
  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    if (byItemStack == null)
      return;
    var (contents, units) = MoltenContents.Read(
      byItemStack,
      MoltenContents.MoldUnitsKey,
      Api.World
    );
    if (contents?.Collectible == null || units <= 0)
      return;
    contents.ResolveBlockOrItem(Api.World);
    MoltenMetal.SetCooldownSpeed(contents, ContentCooldownSpeed);
    _hold.Hold(contents, units);
    UpdateRenderer();
    UpdateGlow();
    MarkDirty();
  }

  private void OnServerTick() {
    double now = GameTime.NowHours(Api.World);
    double hours = Math.Max(0.0, now - _lastTickHours);
    _lastTickHours = now;

    if (MetalContent != null && CurrentUnitAmount > 0)
      MoltenMetal.SyncCooldownSpeed(
        Api.World,
        MetalContent,
        ContentCooldownSpeed
      );

    // The mold body decays toward ambient with the calendar.
    if (_moldTemperature > IiexValues.MoltenAmbientTemperature) {
      _moldTemperature = Math.Max(
        IiexValues.MoltenAmbientTemperature,
        _moldTemperature
          - (float)(IiexValues.CastMoldBodyCooldownPerHour * hours)
      );
      MarkDirty();
    }
    UpdateGlow();
  }

  #endregion

  #region Take out the cast

  /// <summary>Takes the hardened casting out; the mold stays. A still-liquid cast refuses with a too-hot message.</summary>
  public bool TryTakeOut(IPlayer byPlayer) {
    ClickAnswer answer = TakeOutAnswer(byPlayer);
    if (answer.Code is { } code)
      (byPlayer as IServerPlayer)?.SendIngameError(code);
    return answer.Handled;
  }

  // TryTakeOut without sending a refusal's line.
  internal ClickAnswer TakeOutAnswer(IPlayer byPlayer) {
    if (MetalContent == null || CurrentUnitAmount <= 0)
      return ClickAnswer.Pass;
    if (Api.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    if (!IsHardened)
      return ClickAnswer.Refused("iiex-castmold-toohot");

    foreach (ItemStack stack in GetMoldedStacks(MetalContent))
      Api.World.GiveOrDrop(byPlayer, stack, Pos.ToVec3d().Add(0.5, 0.2, 0.5));

    _hold.Clear();
    UpdateRenderer();
    UpdateGlow();
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.5f);
    MarkDirty();
    return ClickAnswer.Taken;
  }

  /// <summary>Resolves the cast(s) this mold yields for <paramref name="fromMetal"/> in the metal's own cast domain; empty when it has no product.</summary>
  public ItemStack[] GetMoldedStacks(ItemStack fromMetal) {
    AssetLocation? metal = fromMetal?.Collectible?.Code;
    if (metal == null)
      return [];

    var molded = new List<ItemStack>();
    foreach (JsonItemStack template in ExMoldDrops.Templates(Block)) {
      if (template.Code == null)
        continue;
      template.Code = MetalRegistry.CastProductOf(template.Code, metal);
      if (
        !template.Resolve(
          Api.World,
          "cast mold drop",
          printWarningOnError: false
        )
      )
        continue;
      if (template.ResolvedItemstack is not { } stack)
        continue;
      if (MetalContent != null)
        stack.Collectible.SetTemperature(Api.World, stack, MetalTemperature);
      molded.Add(stack);
    }
    return molded.ToArray();
  }

  /// <summary>Drops for a broken mold: a full hardened cast yields the part; a partial or soft cast yields recovered bits.</summary>
  public ItemStack[] GetMetalDrops() {
    if (MetalContent == null || CurrentUnitAmount <= 0)
      return [];
    if (IsFull && IsHardened)
      return GetMoldedStacks(MetalContent);
    ItemStack? bits = MoltenChisel.BuildRecovery(
      Api.World,
      MetalContent.Collectible.Code,
      MetalTemperature,
      CurrentUnitAmount
    );
    return bits != null ? [bits] : [];
  }

  #endregion

  #region Rendering

  private void InitRenderer(ICoreClientAPI capi) {
    if (this.IsOverAir())
      return;
    // A shallow pool over the mold cavity: the tray footprint, one level deep starting at y = 1/16.
    var boxes = new[] { new Cuboidf(2f, 1f, 2f, 14f, 2f, 14f) };
    _renderer = new MoltenRenderer(Pos, capi, boxes, 0f, 1f / 16f, 1f);
    capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
  }

  private void UpdateRenderer() {
    if (_renderer == null)
      return;
    if (MetalContent == null || CurrentUnitAmount <= 0) {
      _renderer.FillRatio = 0f;
      _renderer.MetalStack = null;
      return;
    }
    _renderer.FillRatio =
      MaxUnitAmount > 0 ? (float)CurrentUnitAmount / MaxUnitAmount : 0f;
    _renderer.Temperature = MetalTemperature;
    _renderer.MetalStack = MetalContent;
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

  #endregion

  #region HUD + serialization

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (MetalContent == null || CurrentUnitAmount <= 0) {
      dsc.AppendLine(Lang.Get("iiex:castmold-empty", MaxUnitAmount));
      return;
    }
    string state = Lang.Get(
      MoltenMetal.StateOf(Api.World, MetalContent) switch {
        MoltenState.Liquid => "iiex:metalstate-liquid",
        MoltenState.Hardened => "iiex:metalstate-hardened",
        _ => "iiex:metalstate-soft",
      }
    );
    dsc.AppendLine(
      Lang.Get(
        "iiex:castmold-units-state",
        CurrentUnitAmount,
        MaxUnitAmount,
        state,
        MoltenMetal.FormatTemperature(MetalTemperature)
      )
    );
  }

  // Persisted under the vanilla mold key for MoltenContents round-tripping; written unconditionally via a Tree declaration.
  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "contents",
      tree => {
        _hold.Save(tree, ContentKeys);
        tree.SetFloat("moldTemp", _moldTemperature);
      },
      (tree, world) => {
        _hold.Load(tree, ContentKeys, world);
        _moldTemperature = tree.GetFloat("moldTemp");
      }
    );

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor world
  ) {
    base.FromTreeAttributes(tree, world);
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
  }

  #endregion
}
