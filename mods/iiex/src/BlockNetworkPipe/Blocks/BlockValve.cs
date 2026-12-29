using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

/// <summary>Manually-toggled in-line valve on a pipe run; closed, it severs the run at its cell.</summary>
[BlockRegister]
public partial class BlockValve : BlockPipe, IClickPipelineHost {
  /// <summary>The in-line valve blocktype.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Valve(domain)];

  private static ExBlockDef Valve(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "pipe", "pipe/valve")
      .Class<BlockValve>()
      .EntityClass<BlockEntityValve>()
      .HandAssembly("game:wrench-*", "iiex:bolt", 2, "iiex:pipecap-cast")
      .AttributeByType(
        "handAssemblyByType",
        $"*-{BlockPipe.RivetedTier}-*",
        new JObject {
          ["tool"] = "game:wrench-*",
          ["fastener"] = "iiex:bolt",
          ["perJoint"] = 2,
          ["cap"] = $"{domain}:{PipeCapItemDefinitions.RivetedCode}",
        }
      )
      .EntityBehavior("ClipActions")
      .Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .MaxStackSize(1)
      .CreativeTab("general", "*-valve-sn-u")
      .CreativeTab("iiex", "*-valve-sn-u")
      .Behavior("Lockable")
      // Cast and riveted differ only in art; the mechanism is shared.
      .VariantGroup("tier", BlockPipe.CastTier, BlockPipe.RivetedTier)
      .VariantGroup("type", "valve")
      .VariantGroup("orientation", "ns", "we", "ud", "sn", "ew", "du")
      .VariantGroup("turn", "u", "d", "n", "s", "e", "w")
      .NetworkOriented()
      .SkipVariants(
        "*-ns-n",
        "*-ns-s",
        "*-sn-n",
        "*-sn-s",
        "*-we-e",
        "*-we-w",
        "*-ew-e",
        "*-ew-w",
        "*-ud-u",
        "*-ud-d",
        "*-du-u",
        "*-du-d"
      )
      .LayoutByType($"*-{BlockPipe.CastTier}-valve-*", "iiex:pipe/castvalve")
      .LayoutByType(
        $"*-{BlockPipe.RivetedTier}-valve-*",
        "iiex:pipe/rivetedvalve"
      )
      .RenderPass("OpaqueNoCull")
      .FaceCullMode("NeverCull")
      .LightAbsorption(0)
      .SideSolid(false)
      .SideOpaque(false);

    // The cast shape kept its pre-tiered path; only the riveted art moved under its own tier folder.
    var shapeByTier = new Dictionary<string, string> {
      [BlockPipe.CastTier] = "iiex:pipe/valve",
      [BlockPipe.RivetedTier] = "iiex:pipe/riveted/valve",
    };
    foreach (string tier in shapeByTier.Keys) {
      string s = shapeByTier[tier];
      foreach (var (orientation, rotX, rotY) in Orientations)
        foreach (string turn in PipeTurns.Across(orientation)) {
          int rotZ = PipeTurns.Angle(rotX, rotY, new Vec3i(0, 1, 0), turn);
          def.ShapeByType(
            $"*-{tier}-valve-{orientation}-{turn}",
            s,
            rotateX: rotX == 0 ? null : rotX,
            rotateY: rotY == 0 ? null : rotY,
            rotateZ: rotZ == 0 ? null : rotZ
          );
        }
    }
    def.ClipActionByType(
      $"*-{BlockPipe.CastTier}-valve-*",
      new ClipAction("open") {
        State = "valveOpen",
        By = ["iiex:blockhelp-valve-toggle"],
        Seconds = 1f,
      }
    );
    def.ClipActionByType(
      $"*-{BlockPipe.RivetedTier}-valve-*",
      new ClipAction("open") {
        State = "valveOpen",
        By = ["iiex:blockhelp-valve-toggle"],
        Seconds = 0.75f,
      }
    );
    return def;
  }

  /// <summary>Each orientation token with its shape's rotation about X and Y.</summary>
  protected static readonly (
    string Orientation,
    int RotX,
    int RotY
  )[] Orientations =
  [
    ("ns", 0, 0),
    ("we", 0, 90),
    ("ud", 90, 0),
    ("sn", 0, 180),
    ("ew", 0, -90),
    ("du", 90, 180),
  ];

  private readonly ClickPipeline clicks = new ClickPipeline().Controls(
    new ControlRouter()
      .Verb("handwheel", EmptyHand, Toggle)
      .Verb("gate", EmptyHand, Toggle)
  );

  /// <inheritdoc/>
  public virtual ClickPipeline Clicks => clicks;

  /// <summary>The valve's own control turns it, with an empty hand; a click on the body takes no valve verb.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  /// <summary>The 3D rotation of <paramref name="orientation"/>; <c>du</c> turns as its shape does.</summary>
  protected override void GetRotations(
    string orientation,
    out float rotX,
    out float rotY,
    out float rotZ
  ) {
    base.GetRotations(orientation, out rotX, out rotY, out rotZ);
    if (orientation == "du") {
      rotX = 90;
      rotY = 180;
    }
  }

  /// <summary>The 3D rotation of <paramref name="orientation"/> with the handwheel turned to <paramref name="turn"/>.</summary>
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
    int angle = PipeTurns.Angle((int)rotX, (int)rotY, new Vec3i(0, 1, 0), turn);
    if (angle >= 0)
      rotZ = angle;
  }

  /// <summary>Whether the active slot is empty.</summary>
  protected static bool EmptyHand(ItemStack? held) => held == null;

  private static ClickAnswer Toggle(StructureClick context) {
    IWorldAccessor world = context.World;
    if (
      world.BlockAccessor.GetBlockEntity(context.PrincipalSelection.Position)
      is BlockEntityValve be
    ) {
      ControlPress.Take(context.Player, context.PrincipalSelection.Position);
      // ToggleOpen re-walks the network, applying the connectivity change immediately.
      if (world.Side == EnumAppSide.Server)
        be.ToggleOpen();

      ExSounds.PlayAt(
        world,
        context.PrincipalSelection.Position,
        ExSounds.CokeOvenDoorOpen,
        context.Player
      );
    }
    return ClickAnswer.Taken;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];

    ControlHit hit = ControlHit.Of(
      this,
      world.BlockAccessor.GetBlockEntity(selection.Position),
      selection
    );
    if (!hit.Ids.Contains("handwheel") && !hit.Ids.Contains("gate"))
      return baseHelp;

    var toggleHelp = new WorldInteraction {
      ActionLangCode = "iiex:blockhelp-valve-toggle",
      MouseButton = EnumMouseButton.Right,
    };

    return baseHelp.Append(toggleHelp).ToArray();
  }
}
