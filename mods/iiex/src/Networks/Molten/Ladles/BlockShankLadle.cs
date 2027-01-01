using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Patches;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>
/// The shank ladle: a hand-carried vessel for liquid metal on a two-cell footprint, the bowl in its own
/// cell and the shank in the neighbour toward the player who placed it. Wet from the workbench, it takes
/// no metal until it has dried in a firepit.
/// </summary>
[BlockRegister]
public partial class BlockShankLadle
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IMoltenFillable,
    ICrowbarVerb,
    ISurfaceSource,
    IClickPipelineHost {
  private MeshData? _baseMesh;

  // Pour interaction help, cached on load.
  private ItemStack[] _smeltedCrucibles = [];

  #region Code-first definition

  // The bowl's own cell and the shank's cell in the north frame, in cell units; the shank runs toward +z.
  private static readonly Cuboidf BowlBox = new(
    0.203125f,
    0f,
    0.140625f,
    0.875f,
    0.546875f,
    0.859375f
  );
  private static readonly Cuboidf ShankBox = new(
    0.25f,
    0.375f,
    0f,
    0.75f,
    0.46875f,
    0.875f
  );

  // Every drawn element of a construction's shape except the metal surface, which the fill renderer
  // draws; a path absent from a shape selects nothing, so each construction names its own.
  private static readonly string[] RivetedDrawnElements =
  [
    "Ladle/Bowl/BowlBottom/*",
    "Ladle/Bowl/Shell/*",
    "Ladle/Bowl/FootRing/*",
    "Ladle/Bowl/Band/*",
    "Ladle/Bowl/Socket/*",
    "Ladle/Bowl/Daub/*",
    "Ladle/Bowl/Lip/*",
    "Ladle/Shank/*",
    "Ladle/Handle/*",
  ];

  private static readonly string[] CastDrawnElements =
  [
    "Ladle/Bowl/BowlBottom/*",
    "Ladle/Bowl/Shell/*",
    "Ladle/Bowl/Lip/*",
    "Ladle/Bowl/Lugs/*",
    "Ladle/Bowl/Socket/*",
    "Ladle/Bowl/Daub/*",
    "Ladle/Shank/*",
    "Ladle/ShankGrip",
    "Ladle/Handle/*",
  ];

  /// <summary>The element paths of the <paramref name="construction"/> shape (<c>riveted</c> or <c>cast</c>) the block draws: all of it except the metal surface.</summary>
  public static IReadOnlyList<string> DrawnElements(string construction) =>
    construction == "cast" ? CastDrawnElements : RivetedDrawnElements;

  // The player clips iiex's patches/player-clips.json adds: the hold, and the pour that rolls the bowl toward the lip.
  private const string HoldClip = "iiex-ladlehold";
  private const string PourClip = "iiex-ladlepour";

  // The held pose: the shape drawn for the inventory is the north one, so every side lies the same in the hand.
  private static readonly object HandTransform = new {
    translation = new {
      x = -0.5,
      y = -0.4219,
      z = -1.5,
    },
    rotation = new {
      x = -53.67,
      y = -154.7,
      z = 114.99,
    },
    origin = new {
      x = 0.5,
      y = 0.4219,
      z = 1.5,
    },
    scale = 1,
  };

  private static readonly string[] Sides = ["n", "e", "s", "w"];
  private static readonly string[] Constructions = ["riveted", "cast"];

  // Capacity, read at runtime from the block's own attributes.
  public int MaxUnits => Attributes?["maxUnits"].AsInt(600) ?? 600;

  /// <summary>The shank ladle blocktype: a portable metal vessel on two cells, riveted or cast, wet or dried.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Ladle(domain)];

  private static ExBlockDef Ladle(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "molten-shankladle", "molten/shankladle")
      .Class<BlockShankLadle>()
      .EntityClass<BlockEntityShankLadle>()
      .VariantGroup("construction", Constructions)
      .VariantGroup("daub", "wet", "dried")
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = true })
      .Behavior("ExOrientable")
      .MaxStackSize(1)
      .Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .Handbook("molten-shankladle-*")
      .CreativeCommon("*-n")
      .RootKey("heldRightTpIdleAnimation", HoldClip)
      .RootKey("heldTpHitAnimation", HoldClip)
      .HeldTpUseAnimation(PourClip)
      .Attribute("maxUnits", 600)
      .Attribute(
        "itemViews",
        new {
          grips = new {
            right = new[] { 8.0, 6.75, 24.0 },
            left = new[] { 5.5, 6.75, 29.25 },
          },
        }
      )
      .TextureByType("*-dried-*", "daub", "game:block/clay/hardened/fire1")
      .Texture("charcoal", "game:block/coal/charcoal")
      .Texture("coke", "game:block/coal/coke")
      .PrincipalCell(new CellBoxes([BowlBox]))
      .FillerOffsets([new FillerCellSpec(0, 0, 1, CollisionBoxes: [ShankBox])])
      .RootKey("tpHandTransform", HandTransform)
      .LightAbsorption(0)
      .NonSolid();

    // One shape per construction, spun to the side; the metal surface is left out for the fill renderer.
    foreach (string construction in Constructions)
      foreach (string side in Sides)
        def = def.RootKeyByType(
          "shapebytype",
          $"*-{construction}-*-{side}",
          new {
            @base = $"{domain}:molten/shankladle-{construction}",
            rotateY = ExOrientation.AngleFromSide(side),
            selectiveElements = DrawnElements(construction),
          }
        );

    foreach (string construction in Constructions)
      def = def.RootKeyByType(
        "shapeInventoryByType",
        $"*-{construction}-*",
        new {
          @base = $"{domain}:molten/shankladle-{construction}",
          selectiveElements = DrawnElements(construction),
        }
      );

    // Vanilla's firepit cooks the wet ladle into the dried one: the fire-clay firing heat and time of the
    // raw fire-clay crucible, as the crushed lime cooks into quicklime.
    foreach (string construction in Constructions)
      foreach (string side in Sides)
        def = def.RootKeyByType(
          "combustiblePropsByType",
          $"*-{construction}-wet-{side}",
          new {
            meltingPoint = 600,
            meltingDuration = 45,
            smeltedRatio = 1,
            smeltingType = "cook",
            smeltedStack = new {
              type = "block",
              code = $"{domain}:molten-shankladle-{construction}-dried-{side}",
            },
            requiresContainer = false,
          }
        );
    return def;
  }

  #endregion

  /// <inheritdoc/>
  public IEnumerable<SurfaceUse> SurfaceUses() {
    yield return ShankLadleSurface.Use(Shape.Base);
  }

  /// <summary>Whether <paramref name="block"/> is a ladle still wet from the workbench; false for any other block.</summary>
  public static bool IsWet(Block? block) =>
    block?.Variant != null
    && block.Variant.TryGetValue("daub", out string? daub)
    && daub == "wet";

  /// <summary>The construction token (<c>riveted</c> or <c>cast</c>) of <paramref name="block"/>'s variant; <c>riveted</c> when it has none.</summary>
  public static string ConstructionOf(Block? block) =>
    block?.Variant != null
    && block.Variant.TryGetValue("construction", out string? construction)
      ? construction
      : "riveted";

  /// <summary>The side token (<c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>) of <paramref name="block"/>'s variant: the way its caster faced, the shank running opposite.</summary>
  public static string SideOf(Block? block) =>
    block?.Variant != null
    && block.Variant.TryGetValue("side", out string? side)
      ? side
      : "n";

  /// <summary>The cell the shank takes for a bowl at <paramref name="bowl"/> on <paramref name="side"/>.</summary>
  public static BlockPos ShankPos(BlockPos bowl, string side) =>
    ExOrientation.GlobalPos(bowl, 0, 0, 1, ExOrientation.AngleFromSide(side));

  /// <summary>The shank cell's collision and selection boxes for <paramref name="side"/>, in cell units.</summary>
  public static Cuboidf[] ShankBoxes(string side) =>
    ExOrientation.RotateBoxes([ShankBox], ExOrientation.AngleFromSide(side));

  /// <summary>The bowl's box for <paramref name="side"/>, in cell units: the box a ladle parked in a tap's cell draws.</summary>
  public static Cuboidf[] BowlBoxes(string side) =>
    ExOrientation.RotateBoxes([BowlBox], ExOrientation.AngleFromSide(side));

  /// <summary>This ladle's code with <paramref name="side"/> in place of its own side token.</summary>
  public AssetLocation CodeFacing(string side) =>
    this.WithVariant("side", side);

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);

    _smeltedCrucibles = MoltenMetal.SmeltedCrucibleStacks(api.World);
  }

  /// <summary>The ladle as an item for the inventory: the north-facing variant of this ladle, carrying
  /// <paramref name="metal"/> and <paramref name="units"/> when it holds any, <paramref name="slag"/> units of slag
  /// floating over them, and <paramref name="cover"/> over both.</summary>
  public ItemStack ToStack(
    IWorldAccessor world,
    ItemStack? metal,
    int units,
    string? cover = null,
    int slag = 0
  ) {
    var stack = new ItemStack(world.GetBlock(CodeFacing("n")) ?? this);
    Store(stack, metal, units, slag, cover);
    return stack;
  }

  // Writes a carried bath: the metal and its units, the slag beside them when metal stands under it, the cover last.
  internal static void Store(
    ItemStack vessel,
    ItemStack? metal,
    int units,
    int slag,
    string? cover
  ) {
    MoltenContents.Write(vessel, MoltenContents.BarrelUnitsKey, metal, units);
    if (
      slag > 0
      && units > 0
      && vessel.Attributes["blockEntityAttributes"] is ITreeAttribute carried
    )
      carried.SetInt(BlockEntityShankLadle.SlagKey, slag);
    LadleCover.Set(vessel, cover);
  }

  /// <summary>The units of slag floating over the metal a carried ladle holds; 0 when none, or when the ladle holds
  /// slag alone, which is its content stack.</summary>
  /// <param name="vessel">The carried ladle; may be null.</param>
  internal static int SlagOf(ItemStack? vessel) =>
    (vessel?.Attributes["blockEntityAttributes"] as ITreeAttribute)?.GetInt(
      BlockEntityShankLadle.SlagKey
    ) ?? 0;

  /// <inheritdoc/>
  /// <remarks>A wet ladle takes none, nor does one holding another metal; slag floats over a metal and a metal goes
  /// in under slag, but slag and puddling cinder refuse each other. The carried
  /// contents are stamped with this ladle's cooldown so they cool as a furnace-filled ladle's do.</remarks>
  public int FillHeld(
    IWorldAccessor world,
    ItemStack vessel,
    ItemStack metal,
    int units
  ) {
    if (IsWet(this))
      return 0;
    (ItemStack? content, int carried) = MoltenContents.Read(
      vessel,
      MoltenContents.BarrelUnitsKey,
      world
    );
    bool holds = content != null && carried > 0;
    var hold = new MoltenHold(ArrivalHeat.Mean, () => { });
    if (holds) {
      hold.Hold(content, carried, SlagOf(vessel));
      hold.ReadCarrier(world);
    }
    string? cover = LadleCover.Of(vessel);
    int accepted = hold.RunIn(
      world,
      units,
      metal,
      MoltenMetal.GetTemperature(world, metal),
      MaxUnits,
      LadleCooling.ShankRate(
        Math.Min(hold.Units + hold.Slag + units, MaxUnits),
        cover
      )
    );
    if (accepted > 0)
      Store(vessel, hold.Carrier, hold.Units, hold.Slag, cover);
    return accepted;
  }

  /// <summary>Emits incandescent block light scaled to the stored metal's temperature.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityShankLadle be
    ) {
      byte val = be.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  #region Held / inventory rendering
  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);

    var (metal, units) = MoltenContents.Read(
      itemstack,
      MoltenContents.BarrelUnitsKey,
      capi.World
    );
    if (units <= 0 || metal?.Collectible == null)
      return;

    int slag = SlagOf(itemstack);
    int held = units + slag;
    ItemStack shown = MoldBath.SurfaceStack(capi.World, metal, slag) ?? metal;
    int maxUnits = MaxUnits;
    float fillRatio =
      maxUnits > 0 ? GameMath.Clamp((float)held / maxUnits, 0f, 1f) : 0f;
    float temp = metal.Collectible.GetTemperature(capi.World, metal);
    int band = HeatGlow.Band(temp);

    int fillStep = (int)GameMath.Clamp(fillRatio * 16f, 0f, 16f);
    int frame = itemstack.Attributes.GetInt(PourFrameKey);
    string? cover = LadleCover.Of(itemstack);
    string key = $"{shown.Collectible.Code}|{fillStep}|{band}|{frame}|{cover}";
    renderinfo.ModelRef = ExMeshCache.GetOrCreateRef(
      capi,
      "shankLadleMeshRefs:" + Code,
      key,
      () => GenMeshWithContent(capi, shown, held, frame, band, cover)
    );
  }

  private MeshData GenMeshWithContent(
    ICoreClientAPI capi,
    ItemStack metal,
    int units,
    int frame,
    int band,
    string? cover
  ) {
    _baseMesh ??= TesselateBaseMesh(capi);
    string construction = ConstructionOf(this);
    MeshData combined = _baseMesh.Clone();
    if (frame > 0)
      combined.MatrixTransform(
        ShankLadleSurface.BodyMatrix(construction, frame)
      );

    var tex = metal.Item?.FirstTexture ?? metal.Block?.FirstTextureInventory;
    if (tex == null)
      return combined;
    capi.BlockTextureAtlas.GetOrInsertTexture(
      tex,
      out _,
      out TextureAtlasPosition texPos,
      0.005f
    );
    if (texPos == null)
      return combined;

    int glow = 0;
    if (band > 0) {
      texPos =
        HeatTextures.TextureAt(
          capi,
          tex.Baked?.BakedName ?? tex.Base,
          band,
          surface: true
        ) ?? texPos;
      glow = HeatGlow.Vertex(HeatGlow.BandTemp(band));
    }
    MeshData? surface = ShankLadleSurface.Mesh(capi, this, texPos, glow);
    if (surface == null)
      return combined;
    surface.MatrixTransform(
      ShankLadleSurface.SurfaceMatrix(units, MaxUnits, construction, frame)
    );
    combined.AddMeshData(surface);
    if (
      cover != null
      && ShankLadleSurface.CoverMesh(capi, this, cover) is { } bed
    ) {
      bed.MatrixTransform(
        ShankLadleSurface.CoverMatrix(units, MaxUnits, construction, frame)
      );
      combined.AddMeshData(bed);
    }
    return combined;
  }

  private MeshData TesselateBaseMesh(ICoreClientAPI capi) {
    capi.Tesselator.TesselateBlock(this, out MeshData mesh);
    return mesh;
  }

  public override void OnUnloaded(ICoreAPI api) {
    if (api is ICoreClientAPI)
      ExMeshCache.DisposeGroup(api, "shankLadleMeshRefs:" + Code);
    base.OnUnloaded(api);
  }
  #endregion

  #region Held pour

  /// <summary>Seconds a held ladle is tipped before metal runs; vanilla's crucible lead.</summary>
  public const float PourLeadSeconds = 1f / 1.5f;

  /// <summary>Error: a pour aimed at a sink from a ladle that carries no metal.</summary>
  public const string AimEmptyError = "iiex-ladle-aimempty";

  // The game's own code, whose line is game:ingameerror-locked.
  private const string LockedError = "locked";

  /// <summary>Error: a pour aimed at a sink while the ladle's metal is below its melting point.</summary>
  public const string AimColdError = "iiex-ladle-aimcold";

  /// <summary>Error: a pour aimed at a sink that takes no metal now (full, set, or not ready).</summary>
  public const string AimNoRoomError = "iiex-ladle-aimnoroom";

  /// <summary>Error: a pour aimed at a sink that holds another metal.</summary>
  public const string AimOtherMetalError = "iiex-ladle-aimothermetal";

  /// <summary>Lang code of the refusal of a pour of slag into a sink holding metal.</summary>
  public const string AimSlagOnMetalError = "iiex-ladle-aimslagonmetal";

  /// <summary>Error: a pour aimed at a clay mold the metal would shatter, see <see cref="ClayHeatGate"/>.</summary>
  public const string AimClayError = "iiex-clayshatter";

  // Stack attribute: units of the running pour already metered, whether or not the receiver took them.
  private const string PouredKey = "pourMetered";

  // Stack attribute: the pour clip frame the held ladle is drawn at; absent when no pour runs.
  private const string PourFrameKey = "pourFrame";

  // The cell the running pour began on, so its sink is told the pour is over wherever the aim has moved.
  private const string AimXKey = "pourAimX";
  private const string AimYKey = "pourAimY";
  private const string AimZKey = "pourAimZ";

  // Poses the held ladle for a pour held secondsUsed; the server marks the slot dirty when the frame moves.
  private static void PosePour(
    ItemSlot slot,
    EntityAgent byEntity,
    float secondsUsed
  ) {
    ITreeAttribute attributes = slot.Itemstack!.Attributes;
    int frame = ShankLadleSurface.PourFrame(secondsUsed);
    if (attributes.GetInt(PourFrameKey) == frame)
      return;
    attributes.SetInt(PourFrameKey, frame);
    if (byEntity.World.Side == EnumAppSide.Server)
      slot.MarkDirty();
  }

  // Height in blocks above the aimed point that the metal falls from.
  private const float PourFallHeight = 0.5f;

  // Server-side, so every client sees the metal fall and spark at the landing.
  private static void PourEffects(
    IWorldAccessor world,
    Vec3d landing,
    float temperature
  ) {
    ExParticles.Spawn(
      world,
      ExParticles.MetalSpark,
      landing.AddCopy(-0.02, PourFallHeight - 0.05, -0.02),
      landing.AddCopy(0.02, PourFallHeight, 0.02),
      new Vec3f(0f, -1.5f, 0f),
      new Vec3f(0f, -1.5f, 0f),
      6,
      8,
      0.25f,
      1f,
      0.2f,
      0.3f,
      EnumParticleModel.Cube,
      null,
      null,
      false,
      (byte)GameMath.Clamp((int)temperature - 770, 48, 128)
    );
    ExParticles.MetalSparks(world, landing, temperature);
  }

  /// <summary>Units a pour held for <paramref name="secondsUsed"/> seconds has metered by then at <paramref name="rate"/> units a second, none before <see cref="PourLeadSeconds"/>.</summary>
  public static int PourMetered(float secondsUsed, int rate) =>
    secondsUsed > PourLeadSeconds
      ? (int)((secondsUsed - PourLeadSeconds) * rate)
      : 0;

  /// <summary>Whether <paramref name="metal"/> is at or above its melting point and so runs from the lip.</summary>
  public static bool Runs(IWorldAccessor world, ItemStack metal) =>
    MoltenMetal.GetTemperature(world, metal)
    >= MoltenMetal.MeltingPointOf(world, metal);

  /// <summary>Brings the carried metal's temperature up to date each tick it is held and writes it back, so a long
  /// hold cools in the steps the placed ladle's tick takes and not in one straight step at the first read.</summary>
  public override void OnHeldIdle(ItemSlot slot, EntityAgent byEntity) {
    base.OnHeldIdle(slot, byEntity);
    if (
      byEntity.World.Side == EnumAppSide.Server
      && slot.Itemstack is { } vessel
      && Warm(byEntity.World, vessel)
    )
      slot.MarkDirty();
  }

  /// <summary>Reads the metal <paramref name="vessel"/> carries at the world's clock and stores it back with that
  /// temperature and stamp.</summary>
  /// <returns>True when the stamp moved and the stack was rewritten; false for a ladle that carries nothing or whose
  /// stamp is already current.</returns>
  public static bool Warm(IWorldAccessor world, ItemStack vessel) {
    (ItemStack? content, int units) = MoltenContents.Read(
      vessel,
      MoltenContents.BarrelUnitsKey,
      world
    );
    if (content == null || units <= 0)
      return false;
    content = content.Clone();
    double stamp = LastUpdate(content);
    MoltenMetal.GetTemperature(world, content);
    if (LastUpdate(content) == stamp)
      return false;
    Store(vessel, content, units, SlagOf(vessel), LadleCover.Of(vessel));
    return true;
  }

  private static double LastUpdate(ItemStack stack) =>
    (stack.Attributes["temperature"] as ITreeAttribute)?.GetDouble(
      "temperatureLastUpdate"
    ) ?? 0.0;

  // The sink under the aim and the metal and units this ladle carries, when a pour into it could run now.
  private bool TryAim(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection? blockSel,
    out ILiquidMetalSink sink,
    out ItemStack metal,
    out int units
  ) => TryAim(slot, byEntity, blockSel, out sink, out metal, out units, out _);

  // As above; refusal is the lang code of the check that failed over a sink, null when there is no sink or the
  // pour could run.
  private bool TryAim(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection? blockSel,
    out ILiquidMetalSink sink,
    out ItemStack metal,
    out int units,
    out string? refusal
  ) {
    sink = null!;
    metal = null!;
    units = 0;
    refusal = null;
    IWorldAccessor world = byEntity.World;
    if (
      blockSel == null
      || slot.Itemstack == null
      || MoltenSinks.SinkAt(world, blockSel.Position, out Vec3i offset)
        is not { } found
    )
      return false;
    if (
      byEntity is EntityPlayer { Player: { } player }
      && BlockLock.TakingRefusal(
        world,
        player,
        blockSel.Position.AddCopy(-offset.X, -offset.Y, -offset.Z)
      ) == "exlib-handassembly-locked"
    ) {
      refusal = LockedError;
      return false;
    }
    (ItemStack? content, int carried) = MoltenContents.Read(
      slot.Itemstack,
      MoltenContents.BarrelUnitsKey,
      world
    );
    refusal =
      content == null || carried <= 0 ? AimEmptyError
      : !Runs(world, content) ? AimColdError
      : !found.CanReceiveAny ? AimNoRoomError
      : found is BlockEntityToolMold mold
      && ToolMoldHeatGatePatch.Refuses(mold, content)
        ? AimClayError
      : !found.CanReceive(content)
        ? (
          MoltenMetal.IsSlag(content.Collectible.Code.ToString())
            ? AimSlagOnMetalError
            : AimOtherMetalError
        )
      : null;
    if (refusal != null)
      return false;
    sink = found;
    metal = content;
    units = carried;
    return true;
  }

  /// <summary>True over a liquid metal sink: the click pours there and never places the ladle.
  /// A sneaking player places it first, so the preview then shows the placement.</summary>
  public override bool ClaimsAim(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => MoltenSinks.SinkAt(world, selection.Position, out _) != null;

  /// <summary>True where <see cref="ClaimsAim"/> is: over a liquid metal sink.</summary>
  public override bool PoursOn(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => ClaimsAim(world, player, selection);

  /// <inheritdoc/>
  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handHandling
  ) {
    if (
      blockSel != null
      && MoltenSinks.SinkAt(byEntity.World, blockSel.Position, out Vec3i offset)
        != null
    ) {
      handHandling = EnumHandHandling.PreventDefault;
      if (
        !TryAim(
          slot,
          byEntity,
          blockSel,
          out ILiquidMetalSink sink,
          out _,
          out _,
          out string? refusal
        )
      ) {
        // Without the sneak key the client has clicked the aimed block first, and a locked one has told the player.
        bool told =
          refusal == LockedError
          && !byEntity.Controls.ShiftKey
          && offset.Equals(new Vec3i(0, 0, 0));
        if (
          refusal != null
          && !told
          && byEntity.World.Side == EnumAppSide.Server
          && (byEntity as EntityPlayer)?.Player is IServerPlayer server
        )
          server.SendIngameError(refusal);
        return;
      }
      sink.BeginFill(
        blockSel.HitPosition.AddCopy(offset.X, offset.Y, offset.Z)
      );
      ITreeAttribute attributes = slot.Itemstack!.Attributes;
      attributes.SetInt(PouredKey, 0);
      attributes.SetInt(AimXKey, blockSel.Position.X);
      attributes.SetInt(AimYKey, blockSel.Position.Y);
      attributes.SetInt(AimZKey, blockSel.Position.Z);
      if (byEntity.World.Side == EnumAppSide.Server)
        ExSounds.PlayAt(byEntity.World, blockSel.Position, ExSounds.PourMetal);
      return;
    }

    if (TryCoverHeld(slot, byEntity, blockSel)) {
      handHandling = EnumHandHandling.PreventDefault;
      return;
    }

    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handHandling
    );
  }

  // Charcoal or coke in the off hand covers the metal in the carried ladle, as a click of it covers a placed one;
  // a click aimed where the ladle would be set down is the placing's.
  private bool TryCoverHeld(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection? blockSel
  ) {
    ItemSlot? fuel = byEntity.LeftHandItemSlot;
    string failure = "";
    if (
      slot.Itemstack is not { } ladle
      || (
        blockSel != null
        && CanPlaceBlock(
          byEntity.World,
          (byEntity as EntityPlayer)?.Player!,
          byEntity
            .World.BlockAccessor.GetBlock(blockSel.Position)
            .IsReplacableBy(this)
            ? blockSel
            : blockSel.AddPosCopy(blockSel.Face.Normali),
          ref failure
        )
      )
      || LadleCover.FuelOf(fuel?.Itemstack) is not { } kind
    )
      return false;
    (ItemStack? content, int units) = MoltenContents.Read(
      ladle,
      MoltenContents.BarrelUnitsKey,
      byEntity.World
    );
    if (content == null || units <= 0 || LadleCover.Of(ladle) != null)
      return false;
    int slag = SlagOf(ladle);
    if (
      byEntity.World.Side == EnumAppSide.Server
      && LadleCover.Pay(
        (byEntity as EntityPlayer)?.Player,
        fuel!,
        IiexValues.ShankLadleCoverItems
      )
    ) {
      MoltenMetal.SyncCooldownSpeed(
        byEntity.World,
        content,
        LadleCooling.ShankRate(units + slag, kind)
      );
      Store(ladle, content, units, slag, kind);
      slot.MarkDirty();
    }
    return true;
  }

  /// <inheritdoc/>
  public override bool OnHeldInteractStep(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel
  ) {
    if (
      !TryAim(
        slot,
        byEntity,
        blockSel,
        out ILiquidMetalSink sink,
        out ItemStack metal,
        out int units
      )
    )
      return false;
    PosePour(slot, byEntity, secondsUsed);
    if (
      secondsUsed <= PourLeadSeconds
      || byEntity.World.Side != EnumAppSide.Server
    )
      return true;
    PourEffects(
      byEntity.World,
      blockSel.Position.ToVec3d().Add(blockSel.HitPosition),
      MoltenMetal.GetTemperature(byEntity.World, metal)
    );

    ITreeAttribute attributes = slot.Itemstack!.Attributes;
    int slag = SlagOf(slot.Itemstack);
    int metered = PourMetered(secondsUsed, IiexValues.ShankLadlePourRate);
    int offered = Math.Min(metered - attributes.GetInt(PouredKey), units);
    if (offered <= 0)
      return true;

    attributes.SetInt(PouredKey, attributes.GetInt(PouredKey) + offered);
    int left = offered;
    sink.ReceiveLiquidMetal(
      metal,
      ref left,
      MoltenMetal.GetTemperature(byEntity.World, metal)
    );

    int remaining = units - (offered - left);
    string? cover = LadleCover.Of(slot.Itemstack!);
    if (remaining > 0) {
      MoltenMetal.SyncCooldownSpeed(
        byEntity.World,
        metal,
        LadleCooling.ShankRate(remaining + slag, cover)
      );
      Store(slot.Itemstack!, metal, remaining, slag, cover);
    } else if (
        slag > 0
        && MoltenMetal.CreateStack(
          byEntity.World,
          MetalRegistry.MoltenItemOf("slag").ToString(),
          MoltenMetal.GetTemperature(byEntity.World, metal),
          LadleCooling.ShankRate(slag, cover)
        )
          is { } floated
      ) {
      Store(slot.Itemstack!, floated, slag, 0, cover);
    } else {
      attributes.RemoveAttribute("blockEntityAttributes");
    }
    slot.MarkDirty();
    return remaining > 0;
  }

  /// <inheritdoc/>
  public override void OnHeldInteractStop(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel
  ) {
    ITreeAttribute? attributes = slot.Itemstack?.Attributes;
    BlockPos? aimed =
      attributes != null && attributes.HasAttribute(AimXKey)
        ? new BlockPos(
          attributes.GetInt(AimXKey),
          attributes.GetInt(AimYKey),
          attributes.GetInt(AimZKey),
          byEntity.Pos.Dimension
        )
        : null;
    attributes?.RemoveAttribute(PouredKey);
    attributes?.RemoveAttribute(PourFrameKey);
    attributes?.RemoveAttribute(AimXKey);
    attributes?.RemoveAttribute(AimYKey);
    attributes?.RemoveAttribute(AimZKey);
    slot.MarkDirty();
    if (aimed != null)
      MoltenSinks.SinkAt(byEntity.World, aimed, out _)?.OnPourOver();
  }

  /// <inheritdoc/>
  public override bool OnHeldInteractCancel(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    EnumItemUseCancelReason cancelReason
  ) {
    slot.Itemstack?.Attributes.RemoveAttribute(PouredKey);
    slot.Itemstack?.Attributes.RemoveAttribute(PourFrameKey);
    return base.OnHeldInteractCancel(
      secondsUsed,
      slot,
      byEntity,
      blockSel,
      entitySel,
      cancelReason
    );
  }

  #endregion

  private readonly ClickPipeline _clicks;

  public BlockShankLadle() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Rule("chisel", ChipOut)
      .Rule("cover", Cover)
      .Rule("pickup", PickUp);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityShankLadle? EntityOf(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
    as BlockEntityShankLadle;

  private static bool HoldsChisel(StructureClick click) =>
    MoltenChisel.IsTool(click.Held, EnumTool.Chisel);

  private static ClickAnswer Crowbar(StructureClick click) =>
    EntityOf(click) != null
    && MoltenBar.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  // Chips hardened metal out, 10 units per bit, no tool wear; no-op while the metal is not hardened.
  private static ClickAnswer ChipOut(StructureClick click) =>
    HoldsChisel(click)
    && EntityOf(click) is { } be
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      be,
      ExSounds.AnvilHit,
      damageChisel: false,
      yOffset: 0.5
    ) != ChiselOutcome.NotChiseling
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer Cover(StructureClick click) =>
    !HoldsChisel(click)
    && !click.Shift
    && EntityOf(click) is { } be
    && be.TryCover(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer PickUp(StructureClick click) {
    if (HoldsChisel(click) || !click.Shift || EntityOf(click) is not { } be)
      return ClickAnswer.Pass;
    if (click.World.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    BlockPos pos = click.PrincipalSelection.Position;
    if (!CellClaims.MayTake(click.World, click.Player, pos))
      return ClickAnswer.Taken;
    ItemStack stack = ToStack(
      click.World,
      be.MetalContent,
      be.CurrentUnitAmount,
      be.Cover,
      be.SlagUnits
    );
    click.World.GiveOrDrop(
      click.Player,
      stack,
      pos.ToVec3d().Add(0.5, 1.0, 0.5)
    );
    click.World.BlockAccessor.SetBlock(0, pos);
    return ClickAnswer.Taken;
  }

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Whether a crowbar would break set metal out of this cell, see <see cref="MoltenBar.Acts"/>.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    MoltenBar.Acts(blocks, pos);

  /// <summary>Ends the crowbar hold, breaking the set metal out; any other use is the base's.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, blockSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);

    if (byItemStack == null)
      return;

    if (
      world.BlockAccessor.GetBlockEntity(blockPos) is BlockEntityShankLadle be
    ) {
      // Assigns fields directly; FromTreeAttributes rebuilds Pos from a tree missing posx/posy/posz.
      (be.MetalContent, be.CurrentUnitAmount) = MoltenContents.Read(
        byItemStack,
        MoltenContents.BarrelUnitsKey,
        world
      );
      be.SlagUnits =
        be.CurrentUnitAmount > 0
          ? (
            byItemStack.Attributes["blockEntityAttributes"] as ITreeAttribute
          )?.GetInt(BlockEntityShankLadle.SlagKey) ?? 0
          : 0;
      be.Cover = LadleCover.Of(byItemStack);
      be.MarkDirty();
    }
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);

    if (inSlot.Itemstack?.Attributes?["blockEntityAttributes"] == null)
      return;

    var (metalContent, currentUnits) = MoltenContents.Read(
      inSlot.Itemstack,
      MoltenContents.BarrelUnitsKey,
      world
    );
    int maxUnits = MaxUnits;

    if (currentUnits <= 0) {
      dsc.AppendLine(Lang.Get(IiexLang.MoltenshankladleInfoEmpty, maxUnits));
      return;
    }

    if (metalContent == null) {
      dsc.AppendLine(
        Lang.Get(IiexLang.MoltenshankladleInfoUnits, currentUnits, maxUnits)
      );
      return;
    }

    dsc.AppendLine(
      ContentLine(
        world,
        metalContent,
        currentUnits,
        SlagOf(inSlot.Itemstack),
        maxUnits
      )
    );
    if (LadleCover.Of(inSlot.Itemstack) is { } cover)
      dsc.AppendLine(Lang.Get("iiex:ladle-info-cover-" + cover));
  }

  // The readout line of a carried bath: metal and units, slag beside them when it floats, state and heat.
  internal static string ContentLine(
    IWorldAccessor world,
    ItemStack metalContent,
    int currentUnits,
    int slag,
    int maxUnits
  ) {
    string state = Lang.Get(
      MoltenMetal.StateOf(world, metalContent) switch {
        MoltenState.Liquid => "iiex:metalstate-liquid",
        MoltenState.Hardened => "iiex:metalstate-hardened",
        _ => "iiex:metalstate-soft",
      }
    );

    string name = MoltenMetal.DisplayName(
      metalContent.Collectible.Code.ToString()
    );
    string temperature = MoltenMetal.FormatTemperature(
      MoltenMetal.GetTemperature(world, metalContent)
    );
    return slag > 0
      ? Lang.Get(
        IiexLang.LadleInfoBathSlag,
        name,
        currentUnits,
        slag,
        maxUnits,
        state,
        temperature
      )
      : Lang.Get(
        "iiex:moltenshankladle-info-content",
        currentUnits,
        maxUnits,
        name,
        state,
        temperature
      );
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var interactions =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];

    var be =
      world.BlockAccessor.GetBlockEntity(selection.Position)
      as BlockEntityShankLadle;
    bool isHardened = be?.IsHardened ?? false;

    var result = new List<WorldInteraction>(interactions)
    {
      new()
      {
        ActionLangCode = "iiex:blockhelp-shankladle-pickup",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
      },
    };

    result.AddRange(MoltenBar.Help(world, selection.Position));

    if (be is { Held: > 0, Cover: null })
      result.Add(
        new WorldInteraction {
          ActionLangCode = IiexLang.BlockhelpLadleCover,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = LadleCover.Stacks(world),
        }
      );

    if (be is { CanReceiveAny: true }) {
      result.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-shankladle-pour",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = _smeltedCrucibles,
        }
      );
    }

    if (isHardened)
      result.Add(
        MoltenChisel.ChiselHelp(world, "iiex:blockhelp-shankladle-chisel")
      );

    return result.ToArray();
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    // Molten metal hits the ground and sizzles when a still-liquid ladle breaks.
    MoltenSpill.Charge? spill = null;
    MoltenSpill.Charge? slagSpill = null;
    if (
      world.Side == EnumAppSide.Server
      && world.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityShankLadle { SurfaceLiquid: true } be
    ) {
      spill = new MoltenSpill.Charge(
        be.MetalContent!.Collectible.Code.ToString(),
        be.Temperature,
        be.CurrentUnitAmount
      );
      if (be.SlagUnits > 0)
        slagSpill = new MoltenSpill.Charge(
          MetalRegistry.MoltenItemOf("slag").ToString(),
          be.Temperature,
          be.SlagUnits
        );
    }

    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;

    if (spill is { } charge) {
      ExSounds.PlayAt(world, pos, ExSounds.Sizzle, range: 24f);
      MoltenSpill.Land(
        world,
        pos,
        charge.Metal,
        charge.Temperature,
        charge.Units,
        byPlayer?.PlayerUID ?? ""
      );
    }
    if (slagSpill is { } floated)
      MoltenSpill.Land(
        world,
        pos,
        floated.Metal,
        floated.Temperature,
        floated.Units,
        byPlayer?.PlayerUID ?? ""
      );
  }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var drops = new List<ItemStack>
    {
      new ItemStack(world.GetBlock(CodeFacing("n")) ?? this),
    };

    if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityShankLadle be)
      drops.AddRange(be.GetMetalDrops());

    return drops.ToArray();
  }
}
