using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The build-outline projection resolves from a component of a furnace multiblock, not only
/// the anchor: the blast furnace's top and the puddling furnace's parts each scan to the anchor whose
/// layout owns their cell.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class MultiblockProjectionTests {
  #region Standup

  private static BlockEntityBlastFurnaceCold Furnace(
    TestWorld world,
    bool complete
  ) {
    var block = TestBlocks.Configure(
      new Block(),
      "iiex:furnace-coldblasthearth-n",
      1,
      ("side", "north")
    );
    // Carries the real multiblock layout; OwnsCell reads the same transformed offsets the game builds.
    block.Attributes = new JsonObject(
      (JObject)
        BlockColdBlastHearth.Definitions("iiex").Single().ToJson()[
          "attributes"
        ]!
    );

    var be = new BlockEntityBlastFurnaceCold();
    world.Place(new BlockPos(0, 16, 0), block, be);
    world.Attach(be);
    // Primes _structure, the layout OwnsCell walks. Completeness is set explicitly: the resolver
    // gates on the StructureComplete flag, not a live recount.
    be.ApplyStructureRotation();
    ReflectionHelpers.SetProperty(be, nameof(be.StructureComplete), complete);
    return be;
  }

  private static BlockEntityTunnelDoor Hopper(TestWorld world, BlockPos pos) {
    var be = new BlockEntityTunnelDoor();
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), "iiex:furnace-coldblasttop-n", 5),
      be
    );
    world.Attach(be);
    be.Toggle();
    return be;
  }

  // North furnace: structure-local == world-relative.
  private static BlockPos Global(BlockEntity be, int x, int y, int z) =>
    (BlockPos)ReflectionHelpers.Invoke(be, "GetGlobalPos", x, y, z)!;

  private static BlockEntityMultiblockStructure? Resolve(
    TestWorld world,
    BlockPos pos
  ) =>
    BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(world.World, pos);

  #endregion

  #region Incomplete: projects from every functional component

  [Fact]
  public void An_incomplete_furnace_projects_from_the_tunnel_door() {
    var world = new TestWorld();
    var furnace = Furnace(world, complete: false);
    // The cold furnace's top part sits at structure-local (-1, 10, 0).
    var hopper = Hopper(world, Global(furnace, -1, 10, 0));

    Assert.Same(furnace, Resolve(world, hopper.Pos));
  }

  #endregion

  #region The projection a component resolves is the core's

  [Fact]
  public void A_component_resolves_the_same_anchor_the_core_does() {
    var world = new TestWorld();
    var furnace = Furnace(world, complete: false);
    var hopper = Hopper(world, Global(furnace, -1, 10, 0));

    // The gesture on the hearth and on the top resolve the same instance.
    Assert.Same(Resolve(world, furnace.Pos), Resolve(world, hopper.Pos));
    Assert.Same(furnace, Resolve(world, furnace.Pos));
  }

  #endregion

  #region Complete: projects from none

  [Fact]
  public void A_complete_furnace_does_not_project_from_a_component() {
    var world = new TestWorld();
    var furnace = Furnace(world, complete: true);
    var hopper = Hopper(world, Global(furnace, -1, 10, 0));

    Assert.Null(Resolve(world, hopper.Pos));
    // Nor from the core.
    Assert.Null(Resolve(world, furnace.Pos));
  }

  #endregion

  #region No furnace: resolves nothing

  [Fact]
  public void A_component_with_no_furnace_resolves_no_anchor() {
    var world = new TestWorld();
    var hopper = Hopper(world, new BlockPos(40, 20, 40)); // nothing around it

    Assert.Null(Resolve(world, hopper.Pos));
  }

  #endregion

  #region Puddling: the gesture on any part projects from the hearth

  private static readonly BlockPos Anchor = new(0, 16, 0);

  public enum Part {
    Hearth,
    Firebox,
    Roof,
    Damper,
  }

  // A puddling furnace stood complete at north with a real block and entity at each part's principal cell; the
  // anchor's flag is then cleared so the gesture's recount is the only thing that can set it again.
  private static (
    BlockEntityPuddlingFurnace Furnace,
    TestWorld World,
    Dictionary<Part, BlockPos> Principals
  ) PuddlingStood() {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    Dictionary<Vec3i, string> layout = RotatedLayoutOf(
      BlockPuddlingHearth.Definitions("iiex").Single(),
      0
    );
    BlockPos PrincipalOf(string code) {
      Vec3i at = layout.Single(c => c.Value.StartsWith(code)).Key;
      return Anchor.AddCopy(at.X, at.Y, at.Z);
    }
    var principals = new Dictionary<Part, BlockPos> {
      [Part.Hearth] = Anchor,
      [Part.Firebox] = PrincipalOf("iiex:furnace-puddlingfirebox"),
      [Part.Roof] = PrincipalOf("iiex:furnace-puddlingroof"),
      [Part.Damper] = Anchor.AddCopy(3, 12, -1),
    };
    furnace.Block = TestBlocks.Configure(
      new BlockPuddlingHearth(),
      "iiex:furnace-puddlinghearth-n",
      9,
      ("type", "puddlinghearth"),
      ("side", "n")
    );
    rig.World.Place(Anchor, furnace.Block, furnace);
    PlacePart(
      rig,
      principals[Part.Firebox],
      new BlockPuddlingFirebox(),
      "puddlingfirebox",
      new BlockEntityPuddlingFirebox()
    );
    var roof = new BlockPuddlingRoof();
    PlacePart(
      rig,
      principals[Part.Roof],
      roof,
      "puddlingroof",
      new BlockEntityPuddlingRoof()
    );
    var structure = new BlockBehaviorMultiblockStructure(roof);
    roof.BlockBehaviors = [structure];
    roof.CollectibleBehaviors = [structure];
    ReflectionHelpers.SetProperty(
      furnace,
      nameof(furnace.StructureComplete),
      false
    );
    return (furnace, rig.World, principals);
  }

  private static void PlacePart(
    StructureRig rig,
    BlockPos at,
    Block block,
    string type,
    BlockEntity be
  ) {
    be.Pos = at.Copy();
    rig.Occupy(
      at,
      TestBlocks.Configure(
        block,
        $"iiex:furnace-{type}-n",
        10 + at.GetHashCode() % 7,
        ("type", type),
        ("side", "north")
      ),
      be
    );
  }

  // Clicks the part's principal cell with Ctrl and Shift held, through the entry the filler cell forwards to.
  private static bool Gesture(TestWorld world, BlockPos principal) {
    TestPlayer player = world.Player();
    player.Entity.Controls.CtrlKey = true;
    player.Entity.Controls.ShiftKey = true;
    Block block = world.GetBlock(principal);
    var sel = new BlockSelection { Position = principal.Copy() };
    return block is IFillerInteractionTarget target
      ? target.OnFillerInteractStart(
        world.World,
        player.Player,
        sel,
        principal.Copy()
      )
      : block.OnBlockInteractStart(world.World, player.Player, sel);
  }

  // Fails when a part block skips the projection toggle: the gesture then neither consumes the click nor
  // reaches the anchor, whose recount is what sets the flag again.
  [Theory]
  [InlineData(Part.Hearth)]
  [InlineData(Part.Firebox)]
  [InlineData(Part.Roof)]
  [InlineData(Part.Damper)]
  public void Puddling_GestureOnAPartProjectsFromTheHearth(Part part) {
    var (furnace, world, principals) = PuddlingStood();
    Assert.False(furnace.StructureComplete);

    Assert.True(Gesture(world, principals[part]));

    Assert.True(furnace.StructureComplete);
  }

  // Fails when the block info or the help says "complete" again, with the structure flag or the casing varied alone.
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public void Puddling_BlockInfoNeverSaysComplete(bool structure, bool casing) {
    TestLang.Init();
    CasingRig rig = CasingRig.Stand();
    if (casing)
      CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    ReflectionHelpers.SetProperty(
      rig.Furnace,
      nameof(rig.Furnace.StructureComplete),
      structure
    );
    var hearth = (IFillerInteractionTarget)rig.Furnace.Block;

    WorldInteraction[] help = hearth.GetFillerInteractionHelp(
      rig.World.World,
      new BlockSelection { Position = rig.Furnace.Pos.Copy() },
      rig.Player.Player,
      rig.Furnace.Pos.Copy()
    );
    var info = new System.Text.StringBuilder();
    rig.Furnace.GetBlockInfo(rig.Player.Player, info);

    Assert.DoesNotContain("puddlinghearth-complete", info.ToString());
    Assert.DoesNotContain(
      help,
      i => i.ActionLangCode.Contains("puddlinghearth-complete")
    );
  }

  #endregion

  #region Hearths: the gesture projects and the help names it

  // A hearth part finished in a complete furnace whose flag is then cleared, so only the gesture's recount sets it.
  private static (
    BlockEntityMultiblockStructure Furnace,
    TestWorld World
  ) HearthStood(string hearth) {
    (BlockEntityMultiblockStructure furnace, TestWorld world) = hearth switch {
      "coldblast" => ColdBlastFurnaceScenes.CompleteUnlit() is var cold
        ? ((BlockEntityMultiblockStructure)cold.Core, cold.World)
        : default,
      "cupola" => new CupolaRig(charge: -1).World is var stood
        ? (
          CupolaScenes
            .StandCupola(
              stood,
              new BlockPos(20, 16, 20),
              0,
              DefinitionStages.Last(BlockCupolaHearth.Definitions),
              DefinitionStages.Last(BlockCupolaTop.Definitions)
            )
            .Furnace,
          stood
        )
        : default,
      _ => CasingRig.Stand() is var puddling
        ? (puddling.Furnace, puddling.World)
        : default,
    };
    ReflectionHelpers.SetProperty(
      furnace,
      nameof(furnace.StructureComplete),
      false
    );
    return (furnace, world);
  }

  // Fails when a hearth part skips the projection toggle (mutant: drop TryToggleProjection from the cold blast or
  // the cupola hearth's HandleInteract): the finished part eats the click and the anchor never recounts.
  [Theory]
  [InlineData("coldblast")]
  [InlineData("cupola")]
  public void A_gesture_on_a_finished_hearth_projects_the_furnace(string hearth) {
    var (furnace, world) = HearthStood(hearth);

    Assert.True(Gesture(world, furnace.Pos));

    Assert.True(furnace.StructureComplete);
  }

  // Fails when a hearth's help leaves out the projection line (mutant: HearthPartStages.ProjectionHelp returns
  // none), or keeps it once the furnace is complete (mutant: it ignores the anchor).
  [Theory]
  [InlineData("coldblast", false)]
  [InlineData("cupola", false)]
  [InlineData("puddling", false)]
  [InlineData("coldblast", true)]
  [InlineData("cupola", true)]
  [InlineData("puddling", true)]
  public void A_hearth_names_the_projection_while_the_furnace_is_incomplete(
    string hearth,
    bool complete
  ) {
    TestLang.Init();
    var (furnace, world) = HearthStood(hearth);
    ReflectionHelpers.SetProperty(
      furnace,
      nameof(furnace.StructureComplete),
      complete
    );

    WorldInteraction[] help = furnace.Block.GetPlacedBlockInteractionHelp(
      world.World,
      new BlockSelection { Position = furnace.Pos.Copy() },
      world.Player().Player
    );

    Assert.Equal(
      complete ? 0 : 1,
      help.Count(i => i.HotKeyCodes is ["ctrl", "shift"])
    );
  }

  // Fails when a complete furnace leaves the gesture unanswered (mutant: TryTellComplete answers false), or takes it
  // from a held item (mutant: the empty hand dropped).
  [Theory]
  [InlineData("coldblast")]
  [InlineData("cupola")]
  [InlineData("puddling")]
  public void A_complete_furnace_takes_the_gesture_of_an_empty_hand_only(
    string hearth
  ) {
    var (furnace, world) = HearthStood(hearth);
    ReflectionHelpers.SetProperty(
      furnace,
      nameof(furnace.StructureComplete),
      true
    );
    TestPlayer player = world.Player();
    player.ActiveSlot.Itemstack = null;

    Assert.True(
      BlockBehaviorMultiblockStructure.TryTellComplete(
        world.World,
        Gesturing(player),
        furnace.Pos
      )
    );
    player.Hold(new ItemStack(world.RegisterItem("game:stick")));
    Assert.False(
      BlockBehaviorMultiblockStructure.TryTellComplete(
        world.World,
        Gesturing(player),
        furnace.Pos
      )
    );
  }

  // Fails when a finished part swallows the gesture (mutant: its exception dropped from a TapHole, ChargingFace or
  // Rows), or the line outranks what the part does (mutant: TryTellComplete at the head of ClickPipeline.Answer).
  [Theory]
  [InlineData("coldblast", "complete")]
  [InlineData("cupola", "complete")]
  [InlineData("opentap", "complete")]
  [InlineData("stoppedtap", null)]
  [InlineData("hopper", "complete")]
  [InlineData("firebox", "complete")]
  [InlineData("chargedoor", null)]
  [InlineData("heatinghearth", "complete")]
  public void The_gesture_on_a_finished_furnaces_part_tells_it_or_works_the_part(
    string part,
    string? line
  ) {
    TestLang.Init();
    var (furnace, world) = HearthStood(
      part == "cupola" ? "cupola" : "coldblast"
    );
    ReflectionHelpers.SetProperty(
      furnace,
      nameof(furnace.StructureComplete),
      true
    );
    BlockPos principal = furnace.Pos;
    BlockPos clicked = furnace.Pos;
    BlockEntityChargeDoor? door = null;
    if (part is "opentap" or "stoppedtap") {
      FurnaceTapHole tap = ((BlockEntityBlastFurnaceCold)furnace).IronHole;
      tap.SetPlugged(part == "stoppedtap");
      clicked = tap.Pos;
    } else if (part is "hopper" or "firebox" or "chargedoor" or "heatinghearth") {
      principal = clicked = Global(furnace, -1, 10, 0);
      (Block block, BlockEntity entity) = part switch {
        "hopper" => (
          (Block)new BlockHopperTop(),
          (BlockEntity)new BlockEntityHopperTop()
        ),
        "firebox" => (new BlockFirebox(), new BlockEntityFirebox()),
        "heatinghearth" => (
          new BlockHeatingHearth(),
          new BlockEntityHeatingHearth()
        ),
        _ => (new BlockChargeDoor(), door = new BlockEntityChargeDoor()),
      };
      entity.Pos = principal.Copy();
      entity.Block = TestBlocks.Configure(
        block,
        $"iiex:furnace-{part}-n",
        9695,
        ("type", part),
        ("side", "north")
      );
      world.Place(principal, entity.Block, entity);
      world.Attach(entity);
    }
    var notices = new ExNoticeModSystem();
    world.Mods.Register(notices);
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(world.Mods);
    furnace.Api = world.ClientApi;

    Assert.True(
      ((IClickPipelineHost)world.GetBlock(principal)).Clicks.Run(
        world.World,
        Gesturing(world.Player()),
        new BlockSelection {
          Position = principal.Copy(),
          Face = BlockFacing.UP,
        },
        clicked.Copy()
      )
    );

    Assert.Equal(line, notices.Line.Code);
    Assert.Equal(part == "chargedoor", door?.MainOpen == true);
  }

  private static IPlayer Gesturing(TestPlayer player) {
    player.Entity.Controls.CtrlKey = true;
    player.Entity.Controls.ShiftKey = true;
    return player.Player;
  }

  #endregion
}
