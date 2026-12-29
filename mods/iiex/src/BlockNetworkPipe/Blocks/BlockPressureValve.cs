using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

/// <summary>Pressure valve: a network endpoint that spills its input network's overflow into the output network.</summary>
[BlockRegister]
public partial class BlockPressureValve : BlockValve, IHandAssemblyPart {
  /// <summary>The pressure-valve blocktype.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [PressureValve(domain)];

  private static ExBlockDef PressureValve(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "pipe", "pipe/pressurevalve")
      .Class<BlockPressureValve>()
      .EntityClass<BlockEntityPressureValve>()
      .HandAssembly("game:wrench-*", "iiex:bolt", 2, "iiex:pipecap-cast")
      .EntityBehavior("ClipActions")
      .Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .MaxStackSize(1)
      .CreativeTab("general", "*-pressurevalve-sn-e")
      .CreativeTab("iiex", "*-pressurevalve-sn-e")
      .Behavior("Lockable")
      // The tier caps MaxGatePressure at its material rating; the valve never bursts itself.
      .VariantGroup("tier", BlockPipe.CastTier)
      .VariantGroup("type", "pressurevalve")
      .VariantGroup("orientation", "ns", "we", "ud", "sn", "ew", "du")
      .VariantGroup("turn", "u", "d", "n", "s", "e", "w")
      .NetworkOriented()
      .SkipVariants(
        PipeTurns.Skipped(
          [.. Orientations.Select(o => o.Orientation)],
          PipeTurns.PressureValve
        )
      )
      .RenderPass("OpaqueNoCull")
      .FaceCullMode("NeverCull")
      .LightAbsorption(0)
      .SideSolid(false)
      .SideOpaque(false);

    const string tier = BlockPipe.CastTier;
    const string shape = "iiex:pipe/pressurevalve";
    foreach (var (orientation, rotX, rotY) in Orientations)
      foreach (string turn in PipeTurns.PressureValve(orientation)) {
        bool riser = orientation is "ud" or "du";
        int rotZ = riser ? 0 : PipeTurns.Angle(rotX, rotY, LeverDrawn, turn);
        int riserY = riser ? PipeTurns.AngleY(LeverDrawn, turn) : 0;
        def.ShapeByType(
          $"*-{tier}-pressurevalve-{orientation}-{turn}",
          riser ? $"{shape}-riser-{orientation}" : shape,
          rotateX: riser || rotX == 0 ? null : rotX,
          rotateY: riser
            ? (riserY == 0 ? null : riserY)
            : (rotY == 0 ? null : rotY),
          rotateZ: rotZ == 0 ? null : rotZ
        );
      }
    // A variant takes the attributes of the first wildcard it matches; the risers precede the catch-all.
    (string Wildcard, string Layout)[] plans =
    [
      (
        $"*-{BlockPipe.CastTier}-pressurevalve-ud-*",
        "iiex:pipe/pressurevalve-riser-ud"
      ),
      (
        $"*-{BlockPipe.CastTier}-pressurevalve-du-*",
        "iiex:pipe/pressurevalve-riser-du"
      ),
      ($"*-{BlockPipe.CastTier}-pressurevalve-*", "iiex:pipe/pressurevalve"),
    ];
    foreach (var (wildcard, layout) in plans) {
      def.LayoutByType(wildcard, layout);
      def.ClipActionByType(
        wildcard,
        new ClipAction("gate") {
          By =
          [
            "iiex:blockhelp-pressurevalve-increase",
            "iiex:blockhelp-pressurevalve-decrease",
          ],
          Seconds = 2f,
        }
      );
      def.ClipActionByType(
        wildcard,
        new ClipAction("lift") { State = "venting" }
      );
    }
    return def;
  }

  bool IHandAssemblyPart.Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = null;
    return true;
  }

  /// <summary>The valve with its weight where a valve just laid holds it.</summary>
  IReadOnlyList<HandFitMesh>? IHandAssemblyPart.LaidGhost(
    ICoreClientAPI capi,
    BlockPos pos
  ) {
    float share = BlockEntityPressureValve.GateShare(
      BlockEntityPressureValve.NewGatePressure,
      BurstPressure
    );
    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      this,
      $"laid|{share}",
      () => {
        if (
          ExMeshCache.SharedShape(capi, ExMeshCache.ShapePathOf(this))?.Clone()
          is not { } shape
        )
          return null;
        double travel =
          shape
            .Animations?.FirstOrDefault(a => a.Code == "gate")
            ?.KeyFrames[^1]
            .Elements.GetValueOrDefault("Ball")
            ?.OffsetZ
          ?? 0;
        if (shape.GetElementByName("Ball") is { From: { } from, To: { } to }) {
          from[2] += travel * share;
          to[2] += travel * share;
        }
        capi.Tesselator.TesselateShape(
          Code.ToString(),
          shape,
          out MeshData drawn,
          capi.Tesselator.GetTextureSource(this),
          new Vec3f(Shape.rotateX, Shape.rotateY, Shape.rotateZ),
          selectiveElements: Shape.SelectiveElements
        );
        return drawn;
      }
    );
    return mesh == null ? null : [new HandFitMesh(mesh, new Vec3d(0, 0, 0))];
  }

  // The lever of the shapes as drawn points east.
  private static readonly Vec3i LeverDrawn = new(1, 0, 0);

  public override bool IsNetworkEndPoint => true;

  private readonly ClickPipeline clicks = new ClickPipeline().Controls(
    new ControlRouter().Verb("lever", EmptyHand, AdjustGate)
  );

  /// <summary>The lever adjusts the gate pressure, with an empty hand; a click on the body takes no valve verb.</summary>
  public override ClickPipeline Clicks => clicks;

  /// <summary>The 3D rotation of <paramref name="orientation"/>; the riser shapes are drawn upright in their own facing and take none.</summary>
  protected override void GetRotations(
    string orientation,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    base.GetRotations(orientation, out rotX, out rotY, out rotZ);
    if (orientation is "ud" or "du")
      rotX = rotY = rotZ = 0;
  }

  /// <summary>The 3D rotation of <paramref name="orientation"/> with the lever turned to <paramref name="turn"/>; a riser turns about Y alone.</summary>
  protected override void GetTurnedRotations(
    string orientation,
    string? turn,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    GetRotations(orientation, out rotX, out rotY, out rotZ);
    if (turn == null)
      return;
    if (orientation is "ud" or "du") {
      int riserY = PipeTurns.AngleY(LeverDrawn, turn);
      if (riserY >= 0)
        rotY = riserY;
      return;
    }
    int angle = PipeTurns.Angle((int)rotX, (int)rotY, LeverDrawn, turn);
    if (angle >= 0)
      rotZ = angle;
  }

  private static ClickAnswer AdjustGate(StructureClick context) {
    IWorldAccessor world = context.World;
    if (
      world.BlockAccessor.GetBlockEntity(context.PrincipalSelection.Position)
      is not BlockEntityPressureValve be
    )
      return ClickAnswer.Pass;

    if (world.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    bool increase = !context.Player.Entity.Controls.ShiftKey;
    if (be.AdjustGatePressure(increase))
      ExSounds.PlayAt(
        world,
        context.PrincipalSelection.Position,
        ExSounds.ToggleSwitch
      );

    return ClickAnswer.Taken;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp = base.GetPlacedBlockInteractionHelp(
      world,
      selection,
      forPlayer
    );
    ControlHit hit = ControlHit.Of(
      this,
      world.BlockAccessor.GetBlockEntity(selection.Position),
      selection
    );
    if (!hit.Ids.Contains("lever"))
      return baseHelp;

    return baseHelp
      .Append(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-pressurevalve-increase",
          MouseButton = EnumMouseButton.Right,
        }
      )
      .Append(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-pressurevalve-decrease",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
        }
      )
      .ToArray();
  }
}
