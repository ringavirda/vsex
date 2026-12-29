using System;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Boiler;

// Client side of the boiler: the water-surface renderer, particle effects, the gauges and the fuel-texture resolver.
public abstract partial class BlockEntityBoiler : ITexPositionSource {
  #region Client rendering + particles

  // Turns by StructureAngle, the footprint's own angle, not by Shape.rotateY.
  private float StructureRotationRad =>
    (float)((BoilerBlock?.StructureAngle ?? 0) * Math.PI / 180.0);

  /// <summary>In-vessel water-surface footprint (0-16 pixel space, block-local), read from the block's <c>waterRendererBox</c> attribute.</summary>
  protected virtual Cuboidf[] WaterRendererBoxes {
    get {
      var node = (Block as IBoilerGeometry)?.WaterRendererBox;
      if (node == null || !node.Exists)
        return [new Cuboidf(-16f, 0f, 0f, 16f, 16f, 48f)];

      return
      [
        new Cuboidf(
          node["x1"].AsFloat(-16f),
          node["y1"].AsFloat(0f),
          node["z1"].AsFloat(0f),
          node["x2"].AsFloat(16f),
          node["y2"].AsFloat(16f),
          node["z2"].AsFloat(48f)
        ),
      ];
    }
  }

  private void InitWaterRenderer(ICoreClientAPI capi) {
    // The box supplies the horizontal footprint and UV; height is driven separately by SurfaceLevel.
    _waterRenderer = new BoilerWaterRenderer(
      Pos,
      capi,
      WaterRendererBoxes,
      StructureRotationRad
    );
    capi.Event.RegisterRenderer(_waterRenderer, EnumRenderStage.Opaque);
  }

  private void OnClientTick(float dt) {
    if (_waterRenderer != null) {
      _waterRenderer.SurfaceLevel =
        _waterVolume <= 0.01f ? 0f
        : _waterVolume < MinBoilWater ? IiexValues.BoilerWaterSurfaceLowLevel
        : IiexValues.BoilerWaterSurfaceHighLevel;
      _waterRenderer.Temperature = DisplayWaterTemperature();
    }

    PoseGauges();

    _boilHum.Update(
      Api,
      BoilerBlock?.ManHatchWorldPos(Pos) ?? Pos,
      _state == BoilerState.Boiling
    );

    if (InDangerZone)
      SpawnDangerSteam();

    if (ManHatchOpen && _steamVolume > 0f)
      SpawnManHatchSteam();

    if (_steamLeaking)
      SpawnOutletLeakSteam();

    if (_safetyValveRate > 0f && BoilerBlock != null)
      EmitSteamPlume(BoilerBlock.SafetyValveWorldPos(Pos), 8);
  }

  /// <summary>Warning steam erupting from the man-hatch cell while in the danger zone.</summary>
  private void SpawnDangerSteam() {
    if (Api is not ICoreClientAPI || BoilerBlock == null)
      return;
    EmitSteamPlume(BoilerBlock.ManHatchWorldPos(Pos), 4);
  }

  /// <summary>Water surface temperature for the renderer glow, derived from the operating phase.</summary>
  private float DisplayWaterTemperature() =>
    _state switch {
      BoilerState.Boiling => IiexValues.BoilingPoint,
      BoilerState.Heating => ExlibValues.AmbientTemperature
        + (IiexValues.BoilingPoint - ExlibValues.AmbientTemperature)
          * HeatProgress,
      _ => ExlibValues.AmbientTemperature,
    };

  /// <summary>Steam billowing out of the open man hatch (see
  /// <see cref="BlockBoiler.ManHatchWorldPos"/>).</summary>
  private void SpawnManHatchSteam() {
    if (BoilerBlock != null)
      EmitSteamPlume(BoilerBlock.ManHatchWorldPos(Pos), 6);
  }

  /// <summary>Steam jetting out of the outlet neck when no pipe is attached above it
  /// (see <see cref="BlockBoiler.SteamPipeWorldPos"/>).</summary>
  private void SpawnOutletLeakSteam() {
    if (BoilerBlock != null)
      EmitSteamPlume(BoilerBlock.SteamPipeWorldPos(Pos), 8);
  }

  /// <summary>Spawns a short-lived steam plume rising out of the top of <paramref name="cell"/>.</summary>
  private void EmitSteamPlume(BlockPos cell, int count) {
    if (Api is ICoreClientAPI) {
      ExParticles.SteamPlume(Api.World, cell, count);
      ExSounds.HissSound(Api.World, cell);
    }
  }

  #endregion

  #region Gauges

  /// <summary>Clip whose frame reads <see cref="InternalPressure"/> on the pressure gauge: frame 0 at
  /// 0 atm, the last frame at <see cref="MaxOutputPressure"/>.</summary>
  internal const string PressureGaugeAnimation = "pressure";

  /// <summary>Clip whose frame reads the water held against <see cref="Capacity"/> in the gauge
  /// glass: frame 0 empty, the last frame full.</summary>
  internal const string WaterGaugeAnimation = "waterlevel";

  /// <summary>Speed a gauge clip runs at. Vanilla skips a zero-speed clip's easing and blend weight,
  /// so it never shows; at this speed a clip drifts under a hundredth of a frame between client
  /// ticks.</summary>
  private const float GaugeClipSpeed = 0.001f;

  /// <summary>The pressure gauge's frame in a clip of <paramref name="quantityFrames"/> frames.</summary>
  internal float PressureGaugeFrame(int quantityFrames) =>
    GaugeFrame(InternalPressure / MaxOutputPressure, quantityFrames);

  /// <summary>The water gauge's frame in a clip of <paramref name="quantityFrames"/> frames.</summary>
  internal float WaterGaugeFrame(int quantityFrames) =>
    GaugeFrame(_waterVolume / Capacity, quantityFrames);

  /// <summary>Maps <paramref name="fraction"/>, clamped to 0..1, onto frames 0 to
  /// <paramref name="quantityFrames"/> - 1.</summary>
  private static float GaugeFrame(float fraction, int quantityFrames) =>
    GameMath.Clamp(fraction, 0f, 1f) * (quantityFrames - 1);

  /// <summary>Starts <paramref name="code"/> at <see cref="GaugeClipSpeed"/> when the shape carries
  /// it; its frame is then set by <see cref="PoseGauges"/>.</summary>
  private static void HoldGauge(BlockEntityAnimationUtil util, string code) {
    if (util.animator?.GetAnimationState(code) == null)
      return;
    util.StartAnimation(
      new AnimationMetaData {
        Animation = code,
        Code = code,
        AnimationSpeed = GaugeClipSpeed,
        EaseInSpeed = 6f / GaugeClipSpeed,
        EaseOutSpeed = 6f / GaugeClipSpeed,
      }.Init()
    );
  }

  /// <summary>Sets both gauge clips' frames from the synced water and steam. Client only; a no-op
  /// before the animator is built.</summary>
  private void PoseGauges() {
    if (_animator?.AnimUtil?.animator is not { } animator)
      return;
    SetGaugeFrame(animator, PressureGaugeAnimation, PressureGaugeFrame);
    SetGaugeFrame(animator, WaterGaugeAnimation, WaterGaugeFrame);
  }

  private static void SetGaugeFrame(
    AnimatorBase animator,
    string code,
    System.Func<int, float> frameOf
  ) {
    if (animator.GetAnimationState(code) is { Animation: { } clip } state)
      state.CurrentFrame = frameOf(clip.QuantityFrames);
  }

  #endregion

  #region Fuel texture

  /// <summary>The internal fuel bed, or null on a vessel with no <see cref="BEBehaviorFuelBed"/> behavior.</summary>
  public BEBehaviorFuelBed? Bed => GetBehavior<BEBehaviorFuelBed>();

  /// <summary>The charged fuel's own first declared texture path, resolved off its collectible; null when there is no bed or charge.</summary>
  internal AssetLocation? FuelTexturePath() {
    if (Bed?.FuelCode is not { } code)
      return null;
    var loc = new AssetLocation(code);
    CollectibleObject? collectible =
      Api?.World.GetItem(loc) ?? (CollectibleObject?)Api?.World.GetBlock(loc);
    return FirstTextureOf(collectible);
  }

  /// <summary>Resolves the first texture off either an item's or a block's own texture dictionary.</summary>
  private static AssetLocation? FirstTextureOf(CollectibleObject? collectible) {
    var textures = collectible switch {
      Item item => item.Textures,
      Block block => block.Textures,
      _ => null,
    };
    CompositeTexture? first = textures?.Values.FirstOrDefault();
    return first?.Baked?.BakedName ?? first?.Base;
  }

  #endregion

  #region ITexPositionSource

  // Only the coal-layer elements resolve against this texture code; everything else passes through to the block.

  /// <summary>Shape texture code the fuel-layer elements are authored against.</summary>
  internal const string FuelTextureCode = "bituminous";

  /// <summary>The shape's own baked-in fuel texture; the bed's last-resort default when no charge resolves.</summary>
  private static readonly AssetLocation DefaultFuelTexture = new(
    "game:block/coal/bituminous"
  );

  /// <inheritdoc/>
  public Size2i AtlasSize =>
    (Api as ICoreClientAPI)?.BlockTextureAtlas.Size ?? new Size2i();

  /// <inheritdoc/>
  public TextureAtlasPosition this[string textureCode] {
    get {
      if (Api is not ICoreClientAPI capi)
        return new TextureAtlasPosition();
      if (
        !string.Equals(textureCode, FuelTextureCode, StringComparison.Ordinal)
      )
        return capi.Tesselator.GetTextureSource(Block)[textureCode]
          ?? new TextureAtlasPosition();

      AssetLocation path = FuelTexturePath() ?? DefaultFuelTexture;
      return AtlasPositionOf(capi, path)
        ?? AtlasPositionOf(capi, DefaultFuelTexture)
        ?? capi.BlockTextureAtlas.UnknownTexturePosition;
    }
  }

  /// <summary>The atlas position of <paramref name="path"/>, inserted on first use if not already present.</summary>
  private static TextureAtlasPosition? AtlasPositionOf(
    ICoreClientAPI capi,
    AssetLocation path
  ) {
    TextureAtlasPosition? pos = capi.BlockTextureAtlas[path];
    if (pos != null)
      return pos;
    return capi.BlockTextureAtlas.GetOrInsertTexture(path, out _, out pos, null)
      ? pos
      : null;
  }

  #endregion
}
